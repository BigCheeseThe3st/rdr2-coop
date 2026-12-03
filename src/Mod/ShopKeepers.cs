// Shops for every player ([Gameplay] GuestShops; why and the rules: src/Net/ShopClerks.cs). The game side: which of our
// own people is a shop's clerk. From Erekle2909's fork (MirrorWorld.IsShopClerk, 3 Dec), moved here so the bubbles'
// doubles rule (DoublesSync) keeps the clerk too. A clerk is either one of a shop script's own people, or (shop_general
// and most others make none) the town's persistent character (PERSCHAR) a running shop script sells through, counted
// only right by us: a town has many persistent characters (bartenders, the sheriff, townsfolk).
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class ShopKeepers
    {
        static HashSet<uint> _scripts;
        static bool _running;
        static long _runningAt = -10000;

        static HashSet<uint> Scripts
        {
            get
            {
                if (_scripts != null) return _scripts;
                _scripts = new HashSet<uint>();
                foreach (var n in ShopClerks.Scripts) _scripts.Add(MISC.GET_HASH_KEY(n));
                return _scripts;
            }
        }

        // A shop script runs in our game (looked at once a second at most).
        public static bool ShopRunning
        {
            get
            {
                long now = System.Environment.TickCount;
                if (now - _runningAt < 1000) return _running;
                _runningAt = now;
                _running = false;
                foreach (uint s in Scripts)
                    if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(s) > 0) { _running = true; break; }
                return _running;
            }
        }

        // One of our own people is a shop's clerk ([Gameplay] GuestShops): never hidden, deleted or copied over.
        public static unsafe bool Is(int h, Vector3 mePos)
        {
            if (!Sync.GuestShops || h == 0 || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || !PED.IS_PED_HUMAN(h)) return false;
            ulong* arg = stackalloc ulong[4];
            bool scripted = ENTITY.IS_ENTITY_A_MISSION_ENTITY(h) && Scripts.Contains(ENTITY._GET_ENTITY_SCRIPT(h, arg));
            if (scripted) return true;
            float d = Peds.Position(h).DistanceTo(mePos);
            if (d > ShopClerks.PersistentReach || !ShopRunning) return false;
            int pc = PERSCHAR._GET_PERSCHAR_INDEX_FROM_PED_INDEX(h);
            bool persistent = pc != 0 && PERSCHAR._IS_PERSISTENT_CHARACTER_VALID(pc) && PERSCHAR._GET_PERSCHAR_PED_INDEX(pc) == h;
            return ShopClerks.Keep(false, persistent, true, d);
        }

        public static bool Is(int h) => Is(h, Game.Player.Character.Position);
    }
}
