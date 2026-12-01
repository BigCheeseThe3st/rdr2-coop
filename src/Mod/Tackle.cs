// Partner-to-partner tackle/grapple sync (#21): detects when our local player tackles or
// grapples a partner's stand-in (native grapple, or sprinting + melee within 2.5 m since
// stand-ins are non-targettable friendly peds) and puts both peds into a real RDR2 grapple
// via TASK_PUT_PED_DIRECTLY_INTO_GRAPPLE, sending ActionKind.Tackle (EntityId 0) to the
// partner. Falls back to a ragdoll knockdown only if the scripted grapple fails to engage
// after 400 ms (e.g. steep slope or blocked geometry).
using System.Collections.Generic;
using System.Linq;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class TackleSync
    {
        const float SprintTackleRange = 2.5f;
        const int GrappleGraceMs = 1500;
        static uint _meleeInput, _grappleInput, _tackleStyle, _directStyle;

        readonly HashSet<byte> _grappling = new HashSet<byte>();
        readonly Dictionary<byte, long> _sentAt = new Dictionary<byte, long>();
        readonly Dictionary<byte, BlastGate> _gates = new Dictionary<byte, BlastGate>();
        long _lastTakenMs = -TackleRules.CooldownMs;

        // Pending incoming grapple check: TASK_GRAPPLE plays the standing-to-ground takedown
        // animation asynchronously, so we only fall back to ragdoll if it hasn't engaged after 800 ms.
        int _pendingTarget;
        Vector3 _pendingFrom;
        string _pendingName;
        long _pendingAt;

        static uint MeleeInput => _meleeInput != 0 ? _meleeInput : (_meleeInput = MISC.GET_HASH_KEY("INPUT_MELEE_ATTACK"));
        static uint GrappleInput => _grappleInput != 0 ? _grappleInput : (_grappleInput = MISC.GET_HASH_KEY("INPUT_MELEE_GRAPPLE"));
        static uint TackleStyle => _tackleStyle != 0 ? _tackleStyle : (_tackleStyle = MISC.GET_HASH_KEY("AR_GRAPPLE_MOUNT_STANDING_FROM_FRONT"));
        static uint DirectStyle => _directStyle != 0 ? _directStyle : (_directStyle = MISC.GET_HASH_KEY("AR_GRAPPLE_MOUNT_FACEUP_FROM_FRONT"));

        internal static void StartGrapple(int attacker, int target)
        {
            if (!TASK.TASK_GRAPPLE(attacker, target, TackleStyle, 0, 0f, 0, 0))
                TASK.TASK_PUT_PED_DIRECTLY_INTO_GRAPPLE(attacker, target, DirectStyle, 0f, 0f, false, 0);
        }

        public void Tick(ServerLink link, int me, Dictionary<byte, Puppet> puppets, long now)
        {
            TickPending(now);
            if (link.Roster.Count < 2 || MissionProbe.InMissionScene || Cutscenes.Playing) return;
            bool press = PAD.IS_CONTROL_JUST_PRESSED(0, MeleeInput) || PAD.IS_CONTROL_JUST_PRESSED(0, GrappleInput);
            bool sprintMelee = press && !PED.IS_PED_ON_MOUNT(me) && !PED.IS_PED_IN_ANY_VEHICLE(me, false)
                && !PED.GET_PED_IS_BEING_GRAPPLED(me) && (TASK.IS_PED_SPRINTING(me) || TASK.IS_PED_RUNNING(me));
            var myPos = sprintMelee ? Peds.Position(me) : default(Vector3);

            foreach (var kv in puppets)
            {
                byte id = kv.Key;
                var puppet = kv.Value;
                if (!puppet.Exists) { _grappling.Remove(id); continue; }

                bool grappled = PED.GET_PED_IS_BEING_GRAPPLED(puppet.Handle) && PED._GET_PED_GRAPPLER(puppet.Handle) == me;
                if (grappled)
                {
                    if (_grappling.Add(id)) TrySend(link, id, now, "grappled");
                    continue;
                }
                _grappling.Remove(id);

                if (sprintMelee && !PED.IS_PED_RAGDOLL(puppet.Handle) && !PED.IS_PED_ON_MOUNT(puppet.Handle)
                    && !PED.IS_PED_IN_ANY_VEHICLE(puppet.Handle, false)
                    && puppet.Position.DistanceTo(myPos) <= SprintTackleRange)
                {
                    if (TrySend(link, id, now, "tackled"))
                    {
                        StartGrapple(me, puppet.Handle);
                        _grappling.Add(id);
                        sprintMelee = false;   // one partner per tackle press
                    }
                }
            }
        }

        void TickPending(long now)
        {
            if (_pendingTarget == 0) return;
            if (!Peds.Exists(_pendingTarget) || ENTITY.IS_ENTITY_DEAD(_pendingTarget)) { _pendingTarget = 0; return; }
            if (PED.GET_PED_IS_BEING_GRAPPLED(_pendingTarget))
            {
                CoopScript.Log($"tackle: {_pendingName} tackled us (grapple)");
                _pendingTarget = 0;
                return;
            }
            if (now - _pendingAt < GrappleGraceMs) return;
            KnockDown(_pendingTarget, _pendingFrom);
            CoopScript.Log($"tackle: {_pendingName} tackled us (ragdoll fallback)");
            _pendingTarget = 0;
        }

        bool TrySend(ServerLink link, byte id, long now, string verb)
        {
            if (_sentAt.TryGetValue(id, out long last) && now - last < TackleRules.CooldownMs) return false;
            _sentAt[id] = now;
            link.SendAction(id, ActionKind.Tackle, 0);
            CoopScript.Log($"tackle: {verb} {link.NameOf(id)}'s stand-in: told their game");
            return true;
        }

        public void OnPartnerTackle(byte from, ServerLink link, Puppet actor, int me, bool blocked, long now)
        {
            if (actor == null || !actor.Exists) return;
            if (!_gates.TryGetValue(from, out var gate)) _gates[from] = gate = new BlastGate();
            if (!gate.Allow(now)) return;

            bool downOrDead = ENTITY.IS_ENTITY_DEAD(me) || PED.IS_PED_INCAPACITATED(me) || PED.IS_PED_HOGTIED(me)
                || PED.IS_PED_RAGDOLL(me) || PED.GET_PED_IS_BEING_GRAPPLED(me);
            bool mountedOrVeh = PED.IS_PED_ON_MOUNT(me) || PED.IS_PED_IN_ANY_VEHICLE(me, false);
            var actorPos = CoopScript.ToNet(actor.Position);
            var myPos = CoopScript.ToNet(Peds.Position(me));
            if (!TackleRules.CanAccept(downOrDead, mountedOrVeh, blocked, actorPos, myPos, _lastTakenMs, now))
            {
                CoopScript.Log($"tackle: ignored tackle from {link.NameOf(from)} (blocked or out of range)");
                return;
            }
            _lastTakenMs = now;
            actor.HoldForGrapple(GrappleGraceMs);
            StartGrapple(actor.Handle, me);
            _pendingTarget = me;
            _pendingFrom = actor.Position;
            _pendingName = link.NameOf(from);
            _pendingAt = now;
            CoopScript.Say($"Co-op: {link.NameOf(from)} tackled you");
        }

        internal static unsafe void KnockDown(int target, Vector3 fromPos)
        {
            PED.SET_PED_TO_RAGDOLL(target, 2000, 2000, 0, false, false, null);
            var dir = Peds.Position(target) - fromPos;
            dir.Z = 0f;
            float len = dir.Length();
            if (len > 0.05f)
            {
                dir = dir * (1f / len);
                ENTITY.APPLY_FORCE_TO_ENTITY(target, 1, dir.X * 6f, dir.Y * 6f, 1.5f, 0f, 0f, 0f, 0, false, true, true, false, true);
            }
        }

        public void OnRoster(HashSet<byte> ids)
        {
            foreach (byte id in _gates.Keys.Where(k => !ids.Contains(k)).ToList())
            {
                _gates.Remove(id);
                _grappling.Remove(id);
                _sentAt.Remove(id);
            }
        }

        public void Clear()
        {
            _grappling.Clear();
            _sentAt.Clear();
            _gates.Clear();
            _pendingTarget = 0;
        }
    }
}
