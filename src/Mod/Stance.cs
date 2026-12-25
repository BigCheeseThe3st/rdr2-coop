// How a player stands and moves, for their stand-in in the others' games (0.8.0, [Visuals] Stance):
// crouching, jumps, climbs and vaults, swimming, falls and being knocked over. We send our own ped's
// pose with our position; a partner's puppet crouches when they do, makes the move they make
// (StanceTracker decides when) and swims after them instead of drowning. In cover (#44) it crouches
// where they are. Nothing is created here,
// so there is nothing to clean up: the settings go with the puppet.
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Stance
    {
        const PoseFlags Moves = PoseFlags.Jumping | PoseFlags.Climbing | PoseFlags.Falling | PoseFlags.Ragdoll;

        // ---- our own pose, sent with every state ----
        static long _readMs = -1000;
        static PoseFlags _pose;

        // Read every 100 ms: a jump lasts most of a second, so none is missed.
        public static unsafe PoseFlags Read(int ped, long now)
        {
            if (!Visuals.Stance) return PoseFlags.None;
            if (now - _readMs < 100) return _pose;
            _readMs = now;
            var f = PoseFlags.None;
            if (PED.GET_PED_CROUCH_MOVEMENT(ped)) f |= PoseFlags.Crouching;
            if (PED.IS_PED_JUMPING(ped)) f |= PoseFlags.Jumping;
            if (PED.IS_PED_CLIMBING(ped) || PED.IS_PED_VAULTING(ped) || PED._IS_PED_CLIMBING_LADDER(ped)) f |= PoseFlags.Climbing;
            if (PED.IS_PED_SWIMMING(ped)) f |= PoseFlags.Swimming;
            if (PED.IS_PED_FALLING(ped)) f |= PoseFlags.Falling;
            if (PED.IS_PED_RAGDOLL(ped)) f |= PoseFlags.Ragdoll;
            if (PED.IS_PED_DIVING(ped)) f |= PoseFlags.Diving;
            int from = 0;
            if (PED.IS_PED_EVASIVE_DIVING(ped, &from)) f |= PoseFlags.Evading;
            if (PED.IS_PED_IN_COVER(ped, false, false) || PED.IS_PED_GOING_INTO_COVER(ped))   // aiming from cover counts too
            {
                f |= PoseFlags.Cover;
                if (PED.IS_PED_IN_COVER_FACING_LEFT(ped)) f |= PoseFlags.CoverLeft;
            }
            LogDive(f);
            return _pose = f;
        }

        // What the game called our first dive of each kind this session, for testing (which checks see which dive).
        static bool _loggedDive, _loggedEvade;
        static void LogDive(PoseFlags f)
        {
            string also = $"(jumping {(f & PoseFlags.Jumping) != 0}, falling {(f & PoseFlags.Falling) != 0}, swimming {(f & PoseFlags.Swimming) != 0})";
            if ((f & PoseFlags.Evading) != 0 && !_loggedEvade) { _loggedEvade = true; CoopScript.Log("our move: diving out of the way " + also); }
            else if ((f & PoseFlags.Diving) != 0 && !_loggedDive) { _loggedDive = true; CoopScript.Log("our move: a dive " + also); }
        }

        // ---- a partner's puppet ----
        readonly StanceTracker _moves = new StanceTracker();
        long _diveCheckAt = -1;
        string _diveKind;
        static readonly System.Collections.Generic.HashSet<string> _shownKinds = new System.Collections.Generic.HashSet<string>();

        // What they dived away from, here: the nearest wagon, or horse, within 8 m of the stand-in.
        static int Threat(int ped)
        {
            var at = Peds.Position(ped);
            int best = 0; float bestD = 8f;
            foreach (var v in EntityScan.Vehicles(new[] { at }, 8f)) Consider(v);
            foreach (var p in EntityScan.Peds(new[] { at }, 8f)) if (p != ped && !PED.IS_PED_HUMAN(p)) Consider(p);   // horses (and animals)
            return best;
            void Consider(int e)
            {
                float d = ENTITY.GET_ENTITY_COORDS(e, true, true).DistanceTo(at);
                if (d < bestD) { bestD = d; best = e; }
            }
        }
        bool _ready, _crouched;
        long _crouchMs;
        bool _inCover;
        long _coverLogMs = -10000;

        // Every tick while the puppet is on foot. True while a move plays: steering then only snaps it.
        public bool Show(int ped, PlayerState s, long now)
        {
            if (!Visuals.Stance) return false;
            if (!_ready)
            {
                _ready = true;
                PED.SET_PED_CONFIG_FLAG(ped, 265, false);   // PCF_DrownsInWater: it swims after them
                PED.SET_PED_CONFIG_FLAG(ped, 266, false);   // PCF_DiesInstantlyWhenSwimming
            }
            bool cover = (s.Pose & PoseFlags.Cover) != 0;
            if (cover != _inCover)
            {
                _inCover = cover;
                if (cover && now - _coverLogMs > 10000) { _coverLogMs = now; CoopScript.Log($"stand-in {ped}: they're in cover, shown crouched there ({Peds.Position(ped).DistanceTo(CoopScript.ToGame(s.Position)):0.0} m from them)"); }
            }
            // Never TASK_PUT_PED_DIRECTLY_INTO_COVER on a stand-in: it crashes the game (players' logs, Dec 2026).
            // Crouched when they are, or in cover; once a second, check it still is (a dismount or a teleport stands it up).
            bool crouch = StanceTracker.Low(s.Pose);
            if (crouch != _crouched || now - _crouchMs > 1000)
            {
                if (crouch != _crouched || PED.GET_PED_CROUCH_MOVEMENT(ped) != crouch) PED._SET_PED_CROUCH_MOVEMENT(ped, crouch, 0, false);
                _crouched = crouch;
                _crouchMs = now;
            }
            var them = CoopScript.ToGame(s.Position);
            bool near = (s.Pose & Moves) != 0 && Peds.Position(ped).DistanceTo(them) < 3f;   // only read while they make a move
            var step = _moves.Update(s.Pose, near, now);
            if ((step & StanceStep.Jump) != 0) TASK.TASK_JUMP(ped, true);
            if ((step & StanceStep.Dive) != 0) { TASK.TASK_JUMP(ped, true); _diveCheckAt = now + 300; _diveKind = "a dive"; }   // a leap from where it runs: off the edge into the water, or forward
            if ((step & StanceStep.Evade) != 0)
            {
                int threat = Threat(ped);
                if (threat != 0) TASK.TASK_EVASIVE_ANIM(ped, threat, 0);
                else TASK.TASK_JUMP(ped, true);   // nothing here to dive away from: at least the leap
                _diveCheckAt = now + 300; _diveKind = threat != 0 ? "diving out of the way" : "diving out of the way (nothing near to dive from: a jump)";
            }
            if (_diveCheckAt >= 0 && now >= _diveCheckAt)   // once per kind: did the stand-in really make the move? (for testing)
            {
                _diveCheckAt = -1;
                if (_shownKinds.Add(_diveKind))
                    CoopScript.Log($"a stand-in's {_diveKind}: diving {PED.IS_PED_DIVING(ped)}, jumping {PED.IS_PED_JUMPING(ped)}, ragdoll {PED.IS_PED_RAGDOLL(ped)}");
            }
            if ((step & StanceStep.Climb) != 0) TASK.TASK_CLIMB(ped, true);   // climbs or vaults the nearest thing: what they climbed
            if ((step & StanceStep.Ragdoll) != 0) PED.SET_PED_TO_RAGDOLL(ped, 1000, StanceTracker.RagdollMs, 0, false, false, null);
            // Still below the wall they climbed, or up where they jumped or fell from: put it beside them.
            if ((step & StanceStep.CheckLevel) != 0 && StanceTracker.OffLevel(CoopScript.ToNet(Peds.Position(ped)), s.Position))
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, them, s.Heading, false, false, false);
            return (step & StanceStep.Hold) != 0;
        }
    }
}
