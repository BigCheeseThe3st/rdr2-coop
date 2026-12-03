// Ride double (0.8.0): the rules both games agree on when a player sits behind a partner on
// their horse. The passenger is sent as on foot with RidingWith set, so their partner's game sits
// their stand-in behind the rider, and older versions show them beside the horse rather than on a
// second horse of their own. Pure .NET, for the tests and FakePlayer.
// In the passenger's game the horse they sit on is the rider's stand-in's, ridden after the rider's
// network position. RideTrail and RideCatchUp say where that horse goes and when it may be moved up;
// RideSeat says when the passenger stays on, goes back on, or gets off.
using System;
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class Riding
    {
        // The rider's game saying they're out of the saddle this long before we believe it: a state or two
        // without Mounted (a stumble, a jump, a late packet) put the passenger down before.
        public const int GlitchMs = 600;
        // The rider's game: a passenger's stand-in that came off is put back behind them while their player
        // says they sit there and is this close (their own horse can trail the real one by a few lengths).
        public const float SeatRange = 25f;

        // What we send while we sit behind `rider`: where we are and how fast we go, no horse of our own.
        public static PlayerState AsPassenger(PlayerState s, byte rider)
        {
            s.Flags &= ~StateFlags.Mounted;
            s.MountModel = 0;
            s.MountPosition = new Vec3(0, 0, 0);
            s.MountHeading = 0;
            s.RidingWith = rider;
            return s;
        }

        // A player who can carry someone behind them: in the saddle, not down or dead.
        public static bool CanCarry(PlayerState rider) =>
            rider.Mounted && (rider.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0;

        // The rider's stand-in stays in the saddle (with us behind) while their game has said "on foot" for less than this.
        public static bool HoldSeat(long offSaddleMs) => offSaddleMs >= 0 && offSaddleMs < GlitchMs;

        // Rider's game: put a passenger's stand-in (back) in the seat behind us?
        public static bool CanSeatBehind(float distance) => distance <= SeatRange;
    }

    // Getting on behind a rider and off again as the game plays it ([Gameplay] RideAnimations, community build; the
    // natives as zzyrrup's fork uses them): the passenger walks up and climbs on (TASK_MOUNT_ANIMAL, seat 0) and climbs
    // down (TASK_DISMOUNT_ANIMAL), in their own game and on their stand-in in every other one, where before they were put
    // on and taken off at once (SET_PED_ONTO_MOUNT / _REMOVE_PED_FROM_MOUNT, a visible snap on both screens). A move the
    // game hasn't finished in time is finished the old way.
    public static class RideAnim
    {
        public const int BoardMs = 4000;       // a get-on has this long to seat them
        public const int DismountMs = 2500;    // a get-off has this long to take them off
        public const float WalkOnReach = 6f;   // a stand-in further than this from the horse is put on at once

        // Getting off calmly plays the get-off; down, dead or thrown comes off at once.
        public static bool Calm(PlayerState s) =>
            (s.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0 && (s.Pose & PoseFlags.Ragdoll) == 0;

        // A partner's stand-in seated behind a rider: walk up and climb on? Only the first time for that ride (going
        // back on after something here took it off is at once, as before) and only from close by.
        public static bool WalksOn(bool firstTime, float distance) => firstTime && distance <= WalkOnReach;

        // A get-on or get-off started at `since` still has time to finish.
        public static bool Playing(long since, long now, int limitMs) => since >= 0 && now - since < limitMs;
    }

    // Where the horse under a rider's stand-in goes next while we sit behind them.
    public struct RidePlan
    {
        public Vec3 Target;   // ride for this point
        public float Behind;  // metres the horse is behind the rider along their way (negative: ahead of them)
        public float Gap;     // straight-line metres to the rider
        public float Gait;    // 0 stand, 1 walk, 2 canter, 3 gallop
        public float Rate;    // animation rate for the horse: a little faster to close a gap, slower when ahead
    }

    // The way the rider went, as their game sent it: the horse under their stand-in rides along it rather than
    // straight for them. Straight for a point that has gone round a corner, a lagging horse ran into the
    // trees and rocks the real one went round, fell, and threw whoever sat behind.
    public sealed class RideTrail
    {
        public const float Step = 1f;          // a point every metre they ride
        public const float Jumped = 30f;       // further than this between two states: they were moved, start again
        public const int MaxPoints = 150;      // the last 150 m of their way
        public const float OffTrail = 10f;     // the horse further than this from the way: straight for them instead
        public const float Lead = 0.6f;        // at their heels: aim this many seconds ahead of them
        public const float Still = 0.3f;       // m/s: they stand
        public const float StandWithin = 1.5f; // standing still this close: the horse stands too

        readonly List<Vec3> _points = new List<Vec3>();
        Vec3 _head;
        bool _any;

        public int Count => _points.Count;
        public void Clear() { _points.Clear(); _any = false; }

        // Each state of theirs (their horse's position).
        public void Add(Vec3 at)
        {
            if (_any && Vec3.Distance(_head, at) > Jumped) _points.Clear();
            if (_points.Count == 0 || Vec3.Distance(_points[_points.Count - 1], at) >= Step) _points.Add(at);
            if (_points.Count > MaxPoints) _points.RemoveRange(0, _points.Count - MaxPoints);
            _head = at;
            _any = true;
        }

        // From where the horse is (`from`), with their velocity: where to ride, how far behind, at what pace.
        public RidePlan Plan(Vec3 from, Vec3 velocity)
        {
            var plan = new RidePlan { Target = from, Rate = 1f };
            if (!_any) return plan;
            float speed = Flat(velocity);
            var path = new List<Vec3>(_points);
            if (path.Count == 0 || Vec3.Distance(path[path.Count - 1], _head) > 0.01f) path.Add(_head);
            plan.Gap = Vec3.Distance(from, _head);
            var ahead = _head + velocity * Lead;

            // The nearest point of the way; of nearly equal ones the latest pass (a way that crossed itself).
            var d = new float[path.Count];
            float best = float.MaxValue;
            for (int i = 0; i < path.Count; i++) best = Math.Min(best, d[i] = Vec3.Distance(from, path[i]));
            int near = 0;
            for (int i = path.Count - 1; i >= 0; i--)
                if (d[i] <= best + 1.5f) { near = i; while (near > 0 && d[near - 1] < d[near]) near--; break; }

            if (best > OffTrail)
            {
                plan.Behind = plan.Gap;
                plan.Target = ahead;
            }
            else
            {
                float along = 0f;
                for (int i = near; i < path.Count - 1; i++) along += Vec3.Distance(path[i], path[i + 1]);
                plan.Behind = along;
                if (near == path.Count - 1 && speed > Still)
                {
                    // At their heels: ahead of them or behind, by how far along their heading.
                    float dx = _head.X - from.X, dy = _head.Y - from.Y;
                    plan.Behind = (dx * velocity.X + dy * velocity.Y) / speed;
                }
                float look = Math.Max(3f, Math.Min(10f, speed * 0.6f + 2f));
                plan.Target = along <= look ? ahead : PointAlong(path, near, look);
            }

            float gait = speed > 9f ? 3f : speed > 3.5f ? 2f : speed > Still ? 1f : 0f;
            if (speed <= Still)
            {
                // They stopped: stand once at their side, else walk (or canter, a way off) up to them.
                gait = plan.Gap < StandWithin ? 0f : plan.Gap > 6f ? 2f : 1f;
                plan.Target = _head;
            }
            else if (plan.Behind > 12f) gait = 3f;
            else if (plan.Behind > 4f) gait = Math.Min(3f, Math.Max(2f, gait + 1f));
            else if (plan.Behind < -2f) gait = Math.Max(1f, gait - 1f);
            plan.Gait = gait;
            plan.Rate = speed <= Still ? 1f : 1f + Math.Max(-0.15f, Math.Min(0.3f, (plan.Behind - 2f) * 0.03f));
            return plan;
        }

        // `metres` further along the way from point `from`, or its end.
        static Vec3 PointAlong(List<Vec3> path, int from, float metres)
        {
            for (int i = from; i < path.Count - 1; i++)
            {
                float d = Vec3.Distance(path[i], path[i + 1]);
                if (d >= metres && d > 0f) return Vec3.Lerp(path[i], path[i + 1], metres / d);
                metres -= d;
            }
            return path[path.Count - 1];
        }

        static float Flat(Vec3 v) => (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
    }

    // When the horse under a rider's stand-in, with us on it, is moved up to the rider instead of ridden there.
    // Only when riding can't fix it: it's on our screen (we sit on it), so a move shows.
    public sealed class RideCatchUp
    {
        public const float Lost = 80f;        // this far from them: at once
        public const float FarBehind = 40f;   // this far behind along their way...
        public const int FarForMs = 3000;     // ...for this long
        public const float StuckBehind = 6f;  // behind and not moving (a fence they jumped, a rock)...
        public const float StuckSpeed = 0.5f;
        public const int StuckForMs = 4000;   // ...for this long

        long _farSince = -1, _stuckSince = -1;

        public void Reset() { _farSince = -1; _stuckSince = -1; }

        // horseSpeed: how fast the horse here moves (m/s). True: move it to them now.
        public bool Snap(float behind, float gap, float horseSpeed, long now)
        {
            if (gap >= Lost) { Reset(); return true; }
            bool far = behind >= FarBehind, stuck = behind >= StuckBehind && horseSpeed < StuckSpeed;
            if (!far) _farSince = -1; else if (_farSince < 0) _farSince = now;
            if (!stuck) _stuckSince = -1; else if (_stuckSince < 0) _stuckSince = now;
            if ((_farSince >= 0 && now - _farSince >= FarForMs) || (_stuckSince >= 0 && now - _stuckSince >= StuckForMs)) { Reset(); return true; }
            return false;
        }
    }

    public enum SeatStep
    {
        Stay,     // nothing to do
        Reseat,   // we came off without asking: straight back on
        GetOff,   // take us off (calmly)
        Thrown,   // take us off tumbling, as their game threw them
        End,      // we're off: the ride is over
    }

    // Our seat behind a partner (the passenger's game), looked at several times a second. Only our own
    // dismount, theirs, their going down, or the horse going away ends a ride; anything else that takes us
    // off (the game's own reactions to the horse here) is undone at once, a few times at most.
    public sealed class RideSeat
    {
        public const int GetOnMs = 1000;      // the first seating may take this long
        public const float ReseatGap = 6f;    // further from the horse than this: we were taken somewhere, not thrown
        public const int ReseatGapMs = 250;   // between two goes back on
        public const int MaxReseats = 4;      // in ReseatWindowMs: more and it's given up (something keeps taking us off)
        public const int ReseatWindowMs = 10000;
        public const int OffForMs = 4000;     // off this long (their horse here not steady yet): over

        long _start, _riderOffSince = -1, _offSince = -1;
        bool _everOn, _animated;
        int _getOnMs = GetOnMs;
        readonly Queue<long> _reseats = new Queue<long>();

        public bool EverOn => _everOn;

        // animated ([Gameplay] RideAnimations): we walk up and climb on with the game's own get-on (RideAnim.BoardMs at
        // most); if that hasn't seated us by then, one Reseat puts us straight on, and GetOnMs after it we give up.
        public void Start(long now, bool animated = false)
        {
            _start = now;
            _riderOffSince = _offSince = -1;
            _everOn = false;
            _animated = animated;
            _getOnMs = animated ? RideAnim.BoardMs : GetOnMs;
            _reseats.Clear();
        }

        // on: we sit on their horse here. leaving: we asked to get off (or co-op moved us).
        // horseThere: their horse exists here and lives; steady: not falling or righting itself.
        // seatFree: the seat behind is empty. gap: metres from us to it. rider: their latest state.
        public SeatStep Next(bool on, bool leaving, bool horseThere, bool steady, bool seatFree, float gap, PlayerState rider, long now)
        {
            if (on) { _everOn = true; _offSince = -1; }
            else if (_offSince < 0) _offSince = now;
            if (!horseThere) return SeatStep.End;
            if (leaving) return on ? SeatStep.Stay : SeatStep.End;
            if (!_everOn)
            {
                if (now - _start < _getOnMs) return SeatStep.Stay;
                if (!_animated) return SeatStep.End;
                _animated = false; _start = now; _getOnMs = GetOnMs;   // the get-on didn't seat us: straight on, once
                return SeatStep.Reseat;
            }
            if ((rider.Flags & (StateFlags.Downed | StateFlags.Dead)) != 0) return on ? SeatStep.GetOff : SeatStep.End;
            if (!rider.Mounted)
            {
                if (_riderOffSince < 0) _riderOffSince = now;
                if (now - _riderOffSince >= Riding.GlitchMs)
                    return !on ? SeatStep.End : (rider.Pose & PoseFlags.Ragdoll) != 0 ? SeatStep.Thrown : SeatStep.GetOff;
            }
            else _riderOffSince = -1;
            if (on) return SeatStep.Stay;

            // Off without asking.
            if (now - _offSince >= OffForMs || !seatFree || gap > ReseatGap) return SeatStep.End;
            if (!steady) return SeatStep.Stay;   // back on once it stands
            while (_reseats.Count > 0 && now - _reseats.Peek() >= ReseatWindowMs) _reseats.Dequeue();
            long last = -1;
            foreach (long t in _reseats) last = t;
            if (last >= 0 && now - last < ReseatGapMs) return SeatStep.Stay;   // the last go is still taking
            if (_reseats.Count >= MaxReseats) return SeatStep.End;
            _reseats.Enqueue(now);
            return SeatStep.Reseat;
        }
    }
}
