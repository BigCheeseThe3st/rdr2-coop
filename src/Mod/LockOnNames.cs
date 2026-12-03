// Names on the game's own lock-on prompt ([Visuals] LockOnNames): hold aim at someone with your hands
// empty and the game names them the way it names everyone you focus on. A partner's stand-in carries
// their name; a copy of one of the host's people carries the name the host's enRage gave him (notice
// Names); and in the game running enRage, a person enRage named carries it when we lock on to him.
//
// _SET_PED_PROMPT_NAME (0x4A48B6E03BABB4AC) sets that name. The game may keep the pointer, so the
// text stays in memory for good (Ui.Keep). Stand-ins are spawned untargetable (Puppet.Spawn), so with
// this on they can be focused, but only while our hands are empty (holstered or unarmed, the game's
// interaction lock-on): with a gun out, aim assist would snap to a partner in a fight.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class LockOnNames
    {
        const ulong SetPedPromptName = 0x4A48B6E03BABB4AC;
        static readonly Dictionary<int, string> Named = new Dictionary<int, string>();     // ped -> the prompt name we gave it
        static readonly Dictionary<int, bool> Lockable = new Dictionary<int, bool>();      // stand-in -> targetable as we last set it
        static long _lookMs, _sweepMs, _hostMs;
        static bool _said;

        /// <summary>Gives a ped a lock-on name (once per ped and name).</summary>
        public static void Name(int ped, string name)
        {
            if (!Visuals.LockOnNames || ped == 0 || string.IsNullOrEmpty(name)) return;
            if (Named.TryGetValue(ped, out var had) && had == name) return;
            if (!Peds.Exists(ped)) return;
            var text = Ui.Keep(name);
            if (text == IntPtr.Zero) return;
            Function.Call(SetPedPromptName, ped, new InputArgument((ulong)text.ToInt64()));
            Named[ped] = name;
            if (!_said) { _said = true; CoopScript.Log("lock-on names: on (partners' names, and enRage's names on its people, show on the game's lock-on prompt)"); }
        }

        /// <summary>Partners' stand-ins: their names, and focusable only while our hands are empty.</summary>
        public static void Puppets(IDictionary<byte, Puppet> puppets, Func<byte, string> nameOf, int me, long now)
        {
            if (now - _lookMs < 250) return;
            _lookMs = now;
            Sweep(now);
            if (!Visuals.LockOnNames) { Release(); return; }
            bool emptyHands = me != 0 && CoopScript.WeaponInHand(me) == 0;
            int player = PLAYER.PLAYER_ID();
            foreach (var kv in puppets)
            {
                var p = kv.Value;
                if (p == null || !p.Exists) continue;
                int h = p.Handle;
                Name(h, NameTag.Clean(nameOf(kv.Key)));
                if (h == Duels.StandIn) { Lockable.Remove(h); continue; }   // a duel makes its own stand-in targetable
                if (Lockable.TryGetValue(h, out bool was) && was == emptyHands) continue;
                PED.SET_PED_CAN_BE_TARGETTED(h, emptyHands);
                PED.SET_PED_CAN_BE_TARGETTED_BY_PLAYER(h, player, emptyHands);
                Lockable[h] = emptyHands;
            }
        }

        /// <summary>In the game running enRage: the person we lock on to gets enRage's name for him, if he has one.</summary>
        public static unsafe void HostTarget(long now)
        {
            if (!Visuals.LockOnNames || !EnrageLink.EnrageHere || now - _hostMs < 200) return;
            _hostMs = now;
            if (!(AppDomain.CurrentDomain.GetData("rdr2coop.nameOf") is Func<int, string> nameOf)) return;
            int player = PLAYER.PLAYER_ID(), target = 0;
            if (!PLAYER.GET_PLAYER_INTERACTION_TARGET_ENTITY(player, &target, true, true) || target == 0)
                if (!PLAYER.GET_PLAYER_TARGET_ENTITY(player, &target) || target == 0) return;
            if (!ENTITY.IS_ENTITY_A_PED(target) || Named.ContainsKey(target)) return;
            string name;
            try { name = nameOf(target); } catch (Exception) { return; }
            if (!string.IsNullOrEmpty(name)) Name(target, NameTag.Clean(name));
        }

        // Handles of people who are gone come out, so a handle the game hands out again starts unnamed.
        static void Sweep(long now)
        {
            if (now - _sweepMs < 5000) return;
            _sweepMs = now;
            foreach (int h in Named.Keys.Where(h => !Peds.Exists(h)).ToList()) Named.Remove(h);
            foreach (int h in Lockable.Keys.Where(h => !Peds.Exists(h)).ToList()) Lockable.Remove(h);
        }

        // Stand-ins back to untargetable, as Puppet.Spawn leaves them (switched off, or the session ended).
        public static void Release()
        {
            if (Lockable.Count == 0) return;
            int player = PLAYER.PLAYER_ID();
            foreach (var kv in Lockable)
                if (kv.Value && Peds.Exists(kv.Key) && kv.Key != Duels.StandIn)
                {
                    PED.SET_PED_CAN_BE_TARGETTED(kv.Key, false);
                    PED.SET_PED_CAN_BE_TARGETTED_BY_PLAYER(kv.Key, player, false);
                }
            Lockable.Clear();
        }

        public static void Clear()
        {
            Release();
            Named.Clear();
        }
    }
}
