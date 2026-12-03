// Ride double ([Convenience] RideDouble): sit behind a partner on their horse. Next to their horse
// (3 m, them in the saddle) the game's mount key (F) or [Keys] RideDouble puts us in the seat behind
// the rider. In our game their horse is their stand-in's (Puppet), so we send RidingWith = them
// (Riding.AsPassenger) and their game sits our stand-in behind them on their real horse (Carry).
// The game's dismount key or RideDouble again gets us off, and so does their getting off or leaving.
// Nothing else does: whatever the horse here does, we're put straight back on (RideSeat), and that horse
// rides the way they went (Puppet, RideTrail) instead of being snapped after them.
// Seats as Rockstar's own scripts use them: -1 is the rider, 0 the seat behind (SET_PED_ONTO_MOUNT);
// a ped comes off at once with _REMOVE_PED_FROM_MOUNT. [Gameplay] RideAnimations (community build, the natives as
// zzyrrup's fork uses them): getting on behind the rider and off again plays the game's own get-on and get-off
// (TASK_MOUNT_ANIMAL seat 0, TASK_DISMOUNT_ANIMAL; our own API declares both, so the old worry about
// ScriptHookRDR2DotNet builds declaring TASK_DISMOUNT_ANIMAL differently is gone), here and on our stand-in in the
// partners' games (Carry), finished the old way if the game hasn't done it in time (RideAnim). Being thrown, going
// down, a cutscene, co-op moving us or the horse going stay at once.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using RDR2.Native;
using RDR2Coop.Net;
using Screen = RDR2.UI.Screen;

namespace RDR2Coop.Mod
{
    sealed class RideDouble
    {
        const int Seat = 0;                      // behind the rider
        const float Reach = 3f;
        const uint MountKey = 0xCEFD9220;        // INPUT_ENTER: mount (F)
        const uint DismountKey = 0xCBDB82A8;     // INPUT_HORSE_EXIT

        public Keys Key = Keys.None;             // [Keys] RideDouble
        public static byte With { get; private set; }   // whose horse we sit on, 0 = nobody's
        public static int Horse { get; private set; }   // their stand-in's horse we sit on, in our game (0: none)
        static bool _leaving;                    // we asked to get off (or co-op moved us): never put back on
        string _withName = "";
        byte _near;                              // a partner whose horse we could get on now (looked for every 200 ms)
        int _nearHorse;
        bool _takeMountKey, _keyPressed, _keyHeld, _guarded;
        long _lastLook, _offAt, _lastBackLog = -10000, _lastPutBackLog = -10000, _dismountAt = -1;
        readonly RideSeat _seat = new RideSeat();
        // Partners whose stand-in we sat behind a rider here (on our horse, or another stand-in's), and when.
        readonly Dictionary<byte, (int horse, long at)> _carried = new Dictionary<byte, (int horse, long at)>();
        // Partners' stand-ins climbing on behind a rider (on: true) or down again (RideAnimations), on which horse, since when.
        readonly Dictionary<byte, (int horse, bool on, long since)> _moves = new Dictionary<byte, (int horse, bool on, long since)>();

        public bool OnKey(Keys k)
        {
            if (!Extras.RideDouble || Key == Keys.None || k != Key) return false;
            _keyPressed = true;   // acted on in the tick
            return true;
        }

        // Our own seat, every tick. puppets: the other players' stand-ins here; stateOf: their latest states.
        public void Tick(int me, bool down, IDictionary<byte, Puppet> puppets, Func<byte, PlayerState> stateOf, ServerLink link, long now)
        {
            if (!Extras.RideDouble) return;
            if (With != 0) { WhileRiding(me, down, puppets, stateOf, now); return; }
            if (now - _lastLook >= 200 || _keyPressed) { _lastLook = now; Look(me, down, puppets, stateOf); }
            bool go = _keyPressed;
            _keyPressed = false;
            if (_near == 0)
            {
                if (go) Screen.DisplaySubtitle("Co-op: stand next to a partner on their horse to ride with them");
                return;
            }
            if (_takeMountKey)
            {
                PAD.DISABLE_CONTROL_ACTION(0, MountKey, false);   // F by their horse sits us behind them, never pulls them off
                go |= PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, MountKey);
            }
            if (!go || !Peds.Exists(_nearHorse)) return;   // (gone since the last look: the next one finds out)
            bool animate = Sync.RideAnimations;
            if (animate)
            {
                // The game's own get-on behind the rider: we walk up and climb on (its timer puts us on if it can't), and
                // RideSeat puts us straight on if that hasn't seated us in RideAnim.BoardMs. The horse is their stand-in's,
                // one ours doesn't know: no refusing us (Puppet.GuardHorse does the rest once we're on).
                PED._SET_MOUNT_SECURITY_ENABLED(_nearHorse, false);
                TASK.TASK_MOUNT_ANIMAL(me, _nearHorse, RideAnim.BoardMs, Seat, 1.5f, 1, 0, 0);
            }
            else
            {
                TASK.CLEAR_PED_TASKS_IMMEDIATELY(me, false, true);
                PED.SET_PED_ONTO_MOUNT(me, _nearHorse, Seat, true);
            }
            With = _near; Horse = _nearHorse; _near = 0; _withName = Clean(link.NameOf(With));
            Guard(me, true);
            _lastLook = now; _offAt = 0; _keyHeld = true; _leaving = false; _dismountAt = -1;
            _seat.Start(now, animate);
            Screen.DisplaySubtitle($"Co-op: riding with {_withName} (dismount to get off)");
            CoopScript.Log($"ride double: behind {_withName}");
        }

        // While we ride behind someone: never knocked off (at a canter the game threw the passenger off its partner's
        // stand-in's horse, tested 30 Oct), and no ragdoll of our own (a bump, a branch, a jump or a shot near the horse
        // here would fall us out of the seat). The game's own again afterwards.
        void Guard(int me, bool on)
        {
            if ((!on && !_guarded) || !Peds.Exists(me)) return;   // while on: set again at every look
            _guarded = on;
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(me, on ? 1 : 0);
            PED.SET_PED_CAN_RAGDOLL(me, !on || !Extras.RideDoubleKeepOn);
        }

        // We're on their horse here (the stand-in's), and ride with them.
        // A partner's stand-in sits in the seat behind its rider here (not climbing on or off).
        public bool SeatedBehind(byte id) => _carried.ContainsKey(id) && !_moves.ContainsKey(id);

        public static bool Seated(int horse)
        {
            if (horse == 0 || horse != Horse) return false;
            int me = PLAYER.PLAYER_PED_ID();
            return PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == horse;
        }

        // The nearest partner's horse we could get on: them in the saddle, the seat behind free, us on foot
        // with empty arms (carrying something, F stows it on their horse as usual).
        void Look(int me, bool down, IDictionary<byte, Puppet> puppets, Func<byte, PlayerState> stateOf)
        {
            _near = 0;
            if (down || MissionProbe.InMissionScene || PED.IS_PED_ON_MOUNT(me) || PED.IS_PED_IN_ANY_VEHICLE(me, false)
                || ENTITY.IS_ENTITY_DEAD(me) || PED.IS_PED_CARRYING_SOMETHING(me)) return;
            var at = Peds.Position(me);
            float best = Reach;
            foreach (var kv in puppets)
            {
                int horse = kv.Value.HorseHandle;
                if (horse == 0 || !Riding.CanCarry(stateOf(kv.Key)) || PED.GET_MOUNT(kv.Value.Handle) != horse || !PED._IS_MOUNT_SEAT_FREE(horse, Seat)) continue;
                float d = Peds.Position(horse).DistanceTo(at);
                if (d > best) continue;
                best = d; _near = kv.Key; _nearHorse = horse;
            }
            if (_near == 0) return;
            // Our own horse nearer still: F mounts it as usual (RideDouble's key still works).
            int mine = PLAYER._GET_SADDLE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());
            _takeMountKey = !(Peds.Exists(mine) && Peds.Position(mine).DistanceTo(at) < best);
        }

        // Behind someone. RideDouble's key gets us off at once; the game's dismount key after a moment, if the
        // game hasn't let us down itself by then. Their getting off (or being thrown, or going down), leaving, their
        // horse going, our going down, a cutscene: off too. Anything else that takes us off (the horse here stumbling
        // or rearing, a bump, the game's own reactions to a horse that isn't ours) puts us straight back on (RideSeat).
        // Before, the horse here going ragdoll for a moment, or one state of theirs without Mounted, ended the ride.
        void WhileRiding(int me, bool down, IDictionary<byte, Puppet> puppets, Func<byte, PlayerState> stateOf, long now)
        {
            // The mount key that sat us behind them is still down for a few frames: on a horse the same key is the
            // game's dismount, and it took us straight off again (a tester's ride ended within a second every time,
            // 30 Oct; our own tests used RideDouble's key). Held off until the key is let go.
            if (_keyHeld)
            {
                PAD.DISABLE_CONTROL_ACTION(0, MountKey, false);
                PAD.DISABLE_CONTROL_ACTION(0, DismountKey, false);
                _keyHeld = PAD.IS_DISABLED_CONTROL_PRESSED(0, MountKey) || PAD.IS_DISABLED_CONTROL_PRESSED(0, DismountKey);
            }
            else if (_keyPressed) { _keyPressed = false; _leaving = true; GetOff(me, now, true); }
            else if (_offAt == 0 && !_leaving && (JustPressed(DismountKey) || JustPressed(MountKey)))
            {
                _leaving = true;   // ours to get off: never put back
                if (Sync.RideAnimations) GetOff(me, now, true);   // the get-off at once, the same on every screen
                else _offAt = now + 1500;
            }
            else if (_offAt != 0 && now >= _offAt) { _offAt = 0; Off(me); }

            bool on = Seated(Horse);
            if (on && now - _lastLook < 200) return;   // 5 times a second while on; every tick once off, so a fall is caught early
            _lastLook = now;

            puppets.TryGetValue(With, out var p);
            string why = down ? "we're down or busy" : ENTITY.IS_ENTITY_DEAD(me) ? "we died" : MissionProbe.InMissionScene ? "a mission scene"
                       : Cutscenes.Playing ? "a cutscene" : p == null || !p.Exists ? "their stand-in went" : null;
            if (why != null && !_leaving) { CoopScript.Log($"ride double: getting off {_withName}'s horse: {why}"); _leaving = true; Guard(me, false); Off(me); }
            if (why == null && !_leaving && p.HorseHandle != Horse && Peds.Exists(p.HorseHandle))
            {
                // Their horse made anew here (it went with us on it: LetGo): onto the new one.
                CoopScript.Log($"ride double: {_withName}'s horse here was made anew ({Horse} -> {p.HorseHandle}): onto the new one");
                Horse = p.HorseHandle;
                on = false;
            }

            int horse = Horse;
            bool there = Peds.Exists(horse) && !ENTITY.IS_ENTITY_DEAD(horse);
            float gap = there ? Peds.Position(me).DistanceTo(Peds.Position(horse)) : float.MaxValue;
            var rs = stateOf(With);
            var step = _seat.Next(on, _leaving, there, there && !PED.IS_PED_RAGDOLL(horse), there && PED._IS_MOUNT_SEAT_FREE(horse, Seat), gap, rs, now);
            switch (step)
            {
                case SeatStep.Stay:
                    if (on && !_leaving) Guard(me, true);
                    if (on && _leaving && _offAt == 0) GetOff(me, now, true);   // asked off, still on: again (a get-off playing is waited for)
                    return;
                case SeatStep.Reseat:
                    if (_seat.EverOn && !Extras.RideDoubleKeepOn) { End(me, "came off without asking (RideDoubleKeepOn=No: not put back)"); return; }
                    if (!_seat.EverOn) CoopScript.Log($"ride double: the get-on behind {_withName} didn't seat us in {RideAnim.BoardMs / 1000} s ({gap:0.0} m from the horse): put on");
                    else if (now - _lastBackLog > 2000)
                    {
                        _lastBackLog = now;
                        int stand = p != null ? p.Handle : 0;
                        CoopScript.Log($"ride double: came off {_withName}'s horse without asking: back on (we ragdoll {PED.IS_PED_RAGDOLL(me)}, now on {PED.GET_MOUNT(me)}, "
                                     + $"{gap:0.0} m from it, it moves {ENTITY.GET_ENTITY_SPEED(horse):0.0} m/s, their stand-in in its saddle {stand != 0 && PED.GET_MOUNT(stand) == horse}, "
                                     + $"they're mounted {rs.Mounted}, pose {rs.Pose})");
                    }
                    TASK.CLEAR_PED_TASKS_IMMEDIATELY(me, false, true);
                    PED.SET_PED_ONTO_MOUNT(me, horse, Seat, true);
                    Guard(me, true);
                    return;
                case SeatStep.GetOff:
                    CoopScript.Log($"ride double: getting off {_withName}'s horse: they got off (mounted {rs.Mounted}, flags {rs.Flags})");
                    _leaving = true;
                    GetOff(me, now, (rs.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0);   // they went down: off at once
                    return;
                case SeatStep.Thrown:
                    // Their game threw them (their horse fell or died): we tumble off too, as a rider would.
                    CoopScript.Log($"ride double: thrown off {_withName}'s horse: they were thrown");
                    _leaving = true;
                    Guard(me, false);
                    Off(me);
                    PED.SET_PED_TO_RAGDOLL(me, 1500, 3000, 0, false, false, null);
                    return;
                default:
                    End(me, !there ? "their horse is gone here" : _leaving ? "we got off" : !_seat.EverOn ? "never got on"
                          : $"came off and couldn't go back on ({gap:0.0} m from it, seat free {PED._IS_MOUNT_SEAT_FREE(horse, Seat)})");
                    return;
            }
        }

        // The ride is over: whatever took us off, the game's own rules for us again.
        void End(int me, string why)
        {
            if (Seated(Horse)) Off(me);
            else if (!_seat.EverOn && Sync.RideAnimations && Peds.Exists(me) && !PED.IS_PED_ON_MOUNT(me)) TASK.CLEAR_PED_TASKS(me, false, false);   // a get-on still under way: not onto it after all
            Guard(me, false);
            if (!_seat.EverOn) Screen.DisplaySubtitle($"Co-op: couldn't get on {_withName}'s horse");
            else if (!_leaving) Screen.DisplaySubtitle($"Co-op: couldn't keep you on {_withName}'s horse");
            CoopScript.Log($"ride double: off {_withName}'s horse ({why}; now on {PED.GET_MOUNT(me)})");
            With = 0; Horse = 0; _offAt = 0; _leaving = false; _dismountAt = -1;
        }

        // Off the horse we sit on behind them. animate ([Gameplay] RideAnimations): the game's own get-off, and if it hasn't
        // taken us off in RideAnim.DismountMs, off at once; called again meanwhile, it waits for the one playing. Else at once.
        void GetOff(int me, long now, bool animate)
        {
            if (!PED.IS_PED_ON_MOUNT(me)) return;
            if (animate && Sync.RideAnimations)
            {
                if (_dismountAt < 0) { TASK.TASK_DISMOUNT_ANIMAL(me, 0, 0, 0, 0, 0); _dismountAt = now; return; }
                if (RideAnim.Playing(_dismountAt, now, RideAnim.DismountMs)) return;
                CoopScript.Log($"ride double: the get-off from {_withName}'s horse didn't take us off in {RideAnim.DismountMs / 1000.0:0.#} s: off at once");
            }
            Off(me);
        }

        static bool JustPressed(uint control) => PAD.IS_CONTROL_JUST_PRESSED(0, control) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, control);

        // A partner's game says they sit behind st.RidingWith: put their stand-in in the seat behind that rider
        // here (on our own horse when it's us), or take it down once they've got off. True while it sits
        // there: nothing else may steer it then.
        public bool Carry(byte id, Puppet p, PlayerState st, byte myId, Puppet riderPuppet, long now)
        {
            if (!Extras.RideDouble) return false;
            _carried.TryGetValue(id, out var c);
            bool moving = _moves.TryGetValue(id, out var mv);   // climbing on or off (RideAnimations)
            if (st.RidingWith == 0 && c.horse == 0 && !moving) return false;          // the usual case costs nothing
            if (st.RidingWith != 0 && c.horse != 0 && now - c.at < 250) return true;  // sitting there: looked at 4 times a second
            if (!p.Exists) { _moves.Remove(id); return false; }
            int horse = st.RidingWith == 0 ? 0 : st.RidingWith == myId ? MyMount() : riderPuppet?.HorseHandle ?? 0;
            if (WaitingHorses.All.Contains(horse)) horse = 0;   // the rider got off and left it waiting (Visuals.Horses)
            int on = PED.GET_MOUNT(p.Handle);
            if (horse != 0 && on == horse) { _moves.Remove(id); _carried[id] = (horse, now); return true; }
            _carried.Remove(id);
            bool putBack = c.horse != 0 && st.RidingWith != 0;   // something here took it off: straight back on, as before
            if (c.horse != 0)
            {
                PED.SET_PED_CAN_RAGDOLL(p.Handle, true);   // on foot again: falls and stumbles as their game has them
                if (on == c.horse)
                {
                    // They got off calmly in their game: the game's get-off here too, not steered meanwhile.
                    if (st.RidingWith == 0 && Sync.RideAnimations && RideAnim.Calm(st))
                    {
                        TASK.TASK_DISMOUNT_ANIMAL(p.Handle, 0, 0, 0, 0, 0);
                        _moves[id] = (c.horse, false, now);
                        return true;
                    }
                    PED._REMOVE_PED_FROM_MOUNT(p.Handle, true, false);   // off the last one: Follow walks it on
                }
            }
            if (putBack) p.RearUnseated(now);   // an aim order from that seat can be what took it off (AimShots.cs)
            bool snapOn = false;
            if (moving)
            {
                _moves.Remove(id);
                if (!mv.on)   // a get-off playing
                {
                    if (st.RidingWith == 0 && on == mv.horse && RideAnim.Playing(mv.since, now, RideAnim.DismountMs) && RideAnim.Calm(st)) { _moves[id] = mv; return true; }
                    if (on == mv.horse) PED._REMOVE_PED_FROM_MOUNT(p.Handle, true, false);   // didn't take (or they went down meanwhile): off at once
                }
                else if (horse == mv.horse && st.RidingWith != 0)   // a get-on playing (once seated: caught above)
                {
                    if (RideAnim.Playing(mv.since, now, RideAnim.BoardMs)) { _moves[id] = mv; return true; }
                    CoopScript.Log($"ride double: a partner's stand-in didn't get on behind its rider in {RideAnim.BoardMs / 1000} s: put on");
                    snapOn = true;
                }
                else if (Peds.Exists(mv.horse) && !PED.IS_PED_ON_MOUNT(p.Handle)) TASK.CLEAR_PED_TASKS(p.Handle, false, false);   // they didn't get on after all
            }
            // Onto the horse they sit on now (again, if something here took it off), unless its seat is taken or
            // they're nowhere near it (a stale or bad state). Their own horse here can trail ours by a few lengths.
            // (After a get-on that ran out of time the seat can still read as taken by the stand-in's own get-on.)
            if (horse == 0 || (!snapOn && !PED._IS_MOUNT_SEAT_FREE(horse, Seat)) || !Riding.CanSeatBehind(Peds.Position(horse).DistanceTo(CoopScript.ToGame(st.Position)))) return false;
            // Getting on for this ride: the game's own get-on from where the stand-in stands, unless it's far off.
            if (!snapOn && Sync.RideAnimations && RideAnim.WalksOn(!putBack, Peds.Position(horse).DistanceTo(p.Position))
                && RideAnim.Calm(st) && !PED.IS_PED_IN_ANY_VEHICLE(p.Handle, false) && !PED.IS_PED_RAGDOLL(p.Handle))
            {
                if (PED.IS_PED_ON_MOUNT(p.Handle)) PED._REMOVE_PED_FROM_MOUNT(p.Handle, true, false);   // still on a horse of its own here
                TASK.TASK_MOUNT_ANIMAL(p.Handle, horse, RideAnim.BoardMs, Seat, 1.5f, 1, 0, 0);
                _moves[id] = (horse, true, now);
                return true;
            }
            TASK.CLEAR_PED_TASKS_IMMEDIATELY(p.Handle, false, true);
            PED.SET_PED_ONTO_MOUNT(p.Handle, horse, Seat, true);
            PED.SET_PED_CAN_RAGDOLL(p.Handle, false);   // never knocked off (Puppet.Spawn), nor fallen off: their game decides
            if (c.horse != 0 && now - _lastPutBackLog > 5000) { _lastPutBackLog = now; CoopScript.Log("ride double: a partner's stand-in came off the horse it sits behind on here: put back"); }
            _carried[id] = (horse, now);
            return true;
        }

        // A stand-in's horse is about to be deleted (they got off, left or changed horse): get us off it first.
        // Not a ride's end by itself: a horse made anew for the same rider takes us on (WhileRiding).
        public static void LetGo(int horse)
        {
            if (!Extras.RideDouble || horse == 0) return;
            int me = PLAYER.PLAYER_PED_ID();
            if (PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == horse) PED._REMOVE_PED_FROM_MOUNT(me, true, false);
        }

        // What moves when co-op takes us somewhere (F9, the party fetching us, the host joining a guest): our
        // horse with us on it, else us. Behind a partner we get off first: that horse is their stand-in's, which
        // goes straight back to them, and would take us with it.
        public static int Mover(RDR2.Ped me)
        {
            if (With != 0) _leaving = true;   // never put back on that horse afterwards
            if (!me.IsOnMount || me.CurrentMount == null) return me.Handle;
            if (With == 0) return me.CurrentMount.Handle;
            PED._REMOVE_PED_FROM_MOUNT(me.Handle, true, false);   // at once, as Rockstar's scripts do right before moving a rider
            return me.Handle;
        }

        // What we send while behind someone: on foot, RidingWith set.
        // Getting off with RideAnimations: sent as off at once, so our stand-in's get-off starts with ours on every screen.
        public void Fill(ref PlayerState s) { if (With != 0 && !(Sync.RideAnimations && _leaving)) s = Riding.AsPassenger(s, With); }

        // Session over (or the mod stopping): the stand-ins and their horses are gone (LetGo got us off ours first).
        public void Clear()
        {
            Guard(PLAYER.PLAYER_PED_ID(), false);
            With = 0; Horse = 0; _near = 0; _offAt = 0; _leaving = false; _dismountAt = -1; _carried.Clear(); _moves.Clear();
        }

        static int MyMount() { int me = PLAYER.PLAYER_PED_ID(); return PED.IS_PED_ON_MOUNT(me) ? PED.GET_MOUNT(me) : 0; }

        static void Off(int me) { if (PED.IS_PED_ON_MOUNT(me)) PED._REMOVE_PED_FROM_MOUNT(me, true, false); }

        // Names come from strangers: no game markup in what we draw.
        static string Clean(string name) => new string(name.Where(ch => ch != '~' && ch != '<' && ch != '>').ToArray());
    }
}
