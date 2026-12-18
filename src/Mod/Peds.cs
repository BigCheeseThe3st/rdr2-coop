// Helpers shared by the partner puppet and the guest's copies of the host's
// NPCs: spawning, steering towards network positions, and a damage trap that
// reports hits instead of letting the local game decide who dies.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class Peds
    {
        public const float TeleportDistance = 8f;   // further than this: snap, don't walk
        public static int RetaskEveryMs = 150;      // re-issuing a task every frame resets its animation

        // Model streaming is asynchronous; ask and check, giving up after a
        // short wait so a bad model can't hang the game tick.
        // wait false: no Script.Yield, which throws when the mod is stopping (Insert/unload): only an already-loaded model works.
        public static bool Load(uint model, bool wait = true)
        {
            if (model == 0 || !new Model(model).IsInCdImage) return false;
            if (!STREAMING.IS_MODEL_A_PED(model) && !STREAMING.IS_MODEL_A_VEHICLE(model)) return false;   // no props from the wire
            if (STREAMING.HAS_MODEL_LOADED(model)) return true;
            STREAMING.REQUEST_MODEL(model, false);
            for (int i = 0; wait && i < 20 && !STREAMING.HAS_MODEL_LOADED(model); i++) Script.Yield();
            return STREAMING.HAS_MODEL_LOADED(model);
        }

        // A ped that only does what we tell it. 0 if the model isn't available.
        // Every ped the mod made (copies, stand-ins, their horses, wagon drivers, carried bodies, ambushers): mission
        // entities like the game's own script peds, so MirrorWorld's hiding of a guest's own script people must skip them.
        public static readonly HashSet<int> Ours = new HashSet<int>();

        public static int Spawn(uint model, Vector3 at, float heading)
        {
            if (!STREAMING.IS_MODEL_A_PED(model) || !Load(model)) return 0;
            CoopScript.Trace("spawn: create");
            int ped = PED.CREATE_PED(model, at, heading, false, false, false, false);
            // The model is released only once the ped is set up, as the game's scripts do: released first, the outfit
            // step could use model data the game had already let go (crashes inside spawns, 0.9.2 / 0.9.3 logs).
            if (ped == 0) { STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(model); return 0; }
            CoopScript.Trace("spawn: outfit");
            PED._SET_RANDOM_OUTFIT_VARIATION(ped, true);   // script peds are invisible without an outfit
            CoopScript.Trace("spawn: set up");
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, true, true);
            ENTITY.SET_ENTITY_LOAD_COLLISION_FLAG(ped, true);
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, true);
            PED.SET_PED_KEEP_TASK(ped, true);
            STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(model);
            Ours.Add(ped);
            if (Ours.Count > 4096) Ours.RemoveWhere(h => !Exists(h));   // handles of peds gone some other way
            return ped;
        }

        public static bool Exists(int ped) => ped != 0 && ENTITY.DOES_ENTITY_EXIST(ped);

        public static unsafe uint CurrentWeapon(int ped)
        {
            uint hash = 0;
            return WEAPON.GET_CURRENT_PED_WEAPON(ped, &hash, false, 0, false) ? hash : 0;
        }

        public static Vector3 Position(int ped) => ENTITY.GET_ENTITY_COORDS(ped, true, true);

        public static void Delete(int ped)
        {
            Ours.Remove(ped);
            if (Exists(ped)) Entity.FromHandle(ped)?.Delete();
        }

        // Walks, runs or rides `ped` towards a networked position. Horses use
        // wider gait bands. Returns the new last-task time.
        // standing: whether the ped already has its standing order (callers
        // reset lastTaskMs to 0 after giving it any other task).
        // ridden: a horse a copied rider sits on. The game's horse follows its rider, not orders given to the horse
        // (it stood still and was teleported every 1.5 s: "a horse 10+ m short", 13 Dec logs), so only the snaps apply.
        public static long Steer(int ped, Vec3 position, Vec3 velocity, float heading, bool horse, long lastTaskMs, ref bool standing, long now, bool ridden = false)
        {
            // Sitting in a wagon or on a horse: it goes where that goes. Pulled or jumped on its own, it left its seat
            // (beta.7/8 logs: the copies jumped most were often seated).
            if (PED.IS_PED_IN_ANY_VEHICLE(ped, false) || (!horse && PED.IS_PED_ON_MOUNT(ped))) return lastTaskMs;
            // Where the owner's ped is now, not where it was: the stream is drawn SmoothingMs in the past and arrives
            // a little later still (RAGECOOP-V predicts the same way, MIT).
            var target = CoopScript.ToGame(position + velocity * LeadSec);
            var at = Position(ped);
            float gap = at.DistanceTo(target);
            float speed = velocity.Length;
            if (lastTaskMs == 0) standing = false;
            Report(now);
            _gapSum += gap; _gapN++; if (gap > _gapMax) _gapMax = gap;
            bool seen = ENTITY.IS_ENTITY_ON_SCREEN(ped);

            // Jumped when the error adds up (RAGECOOP-V's rule): metres beyond a tolerance, summed over time. A copy a
            // little off for long, or far off briefly, is put in place; a stumble isn't. In view the tolerance is the old
            // far-jump distance, so walking round things (below) still gets its chance first.
            float snapAt = TeleportDistance * (horse ? 2f : 1f);
            float tol = seen ? snapAt : (horse ? 5f : 3f);
            _off.TryGetValue(ped, out var off);
            float dt = off.ms == 0 ? 0f : System.Math.Min(0.1f, (now - off.ms) / 1000f);
            float acc = System.Math.Max(0f, off.acc + (gap - tol) * dt * 60f);   // RAGECOOP adds per frame; this is per 60th of a second
            if (_off.Count > 1024) _off.Clear();
            _off[ped] = (acc, now);
            // At most one far jump a second per copy: some copies were put in place every frame (3,000 a minute in
            // beta.6 logs) because the jump didn't hold; between jumps they're pulled to catch up instead.
            if ((acc >= OffLimit || gap > snapAt * 4f)
                && (!_lastFar.TryGetValue(ped, out long lastFar) || now - lastFar >= 1000))
            {
                _off[ped] = (0f, now);
                if (_lastFar.Count > 512) _lastFar.Clear();
                _lastFar[ped] = now;
                _farBy.TryGetValue(ped, out var fb);
                _farBy[ped] = (fb.n + 1, gap, target, horse);
                if (seen) _jumpFarSeen++;   // the rest happen out of view: nobody sees them
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                _jumpFar++;
                _nav.Remove(ped);
                standing = false;
                return 0;
            }
            if (!ridden && !_nav.ContainsKey(ped)) Pull(ped, target, at, velocity, heading, horse, speed, gap);
            if (now - lastTaskMs < RetaskEveryMs) return lastTaskMs;

            // Finding its way round something (below): re-aimed each second at where the owner's ped is now.
            if (!ridden && _nav.TryGetValue(ped, out var nav))
            {
                if (gap < NavDone) { _nav.Remove(ped); _navOk++; }
                else if (now - nav.start > NavMs)
                {
                    _nav.Remove(ped);
                    if (Position(ped).DistanceTo(nav.from) < 1f)
                    {
                        _navGaveUp++;
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                        NoteStuck(horse, gap, now);
                        standing = false;
                        return 0;
                    }
                    _navOk++;   // it got moving: plain steering again
                }
                else
                {
                    if (now - nav.issued >= 1000) { NavTo(ped, target, speed, horse, heading); _nav[ped] = (nav.start, now, nav.from); }
                    standing = false;
                    return now;
                }
            }

            if (ridden)
            {
                if (Stuck(ped, gap, now)) { ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false); NoteStuck(true, gap, now, true); return 0; }
                return lastTaskMs;
            }

            if (speed < 0.3f && gap < (horse ? 1f : 0.6f))
            {
                // One standing order, then leave it be so its idle animations
                // play; turn (walking round, not spinning) only when the
                // owner's has turned.
                float turn = ((heading - ENTITY.GET_ENTITY_HEADING(ped)) % 360f + 540f) % 360f - 180f;
                if (System.Math.Abs(turn) > 30f) TASK.TASK_ACHIEVE_HEADING(ped, heading, 1500);
                else if (!standing) TASK.TASK_STAND_STILL(ped, -1);
                else return lastTaskMs;
                standing = true;
                return now;
            }

            // Walking into something only it has here (a door closed in this game, a cart, a fence): it walks on the
            // spot until it's far behind (#98). Ordered to move but not moving for StuckMs: put it where it should be.
            if (Stuck(ped, gap, now))
            {
                // In view: let the game's pathfinding walk it round what's in the way first; jumped only if that fails.
                if (ENTITY.IS_ENTITY_ON_SCREEN(ped))
                {
                    if (_nav.Count > 256) _nav.Clear();
                    _nav[ped] = (now, now, Position(ped));
                    _navTried++;
                    NavTo(ped, target, speed, horse, heading);
                    standing = false;
                    return now;
                }
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, target, heading, false, false, false);
                NoteStuck(horse, gap, now);
                standing = false;
                return 0;
            }

            // Aim a little ahead so the ped doesn't stop and start between
            // snapshots. Blend 1 = walk, 2 = run/canter, 3 = sprint/gallop.
            var ahead = CoopScript.ToGame(position + velocity * (LeadSec + (horse ? 0.6f : 0.5f)));
            float blend = gap > snapAt ? 3f
                        : horse ? (speed > 9f ? 3f : speed > 3.5f ? 2f : 1f)
                                : (speed > 5.5f ? 3f : speed > 2.2f ? 2f : 1f);
            TASK.TASK_GO_STRAIGHT_TO_COORD(ped, ahead, blend, -1, heading, horse ? 0.5f : 0.2f, 0);
            standing = false;
            return now;
        }

        // A mounted ped ridden after a networked position by ordering the rider, never the horse, and never moved by
        // coordinates (that would throw off whoever sits behind): ride double. Returns the new last-task time.
        public const int StuckMs = 1500;
        static long _stuckLogMs = -10000; static int _stuckCount;
        public const float StuckGap = 1.5f, StuckMoved = 0.3f;
        static readonly System.Collections.Generic.Dictionary<int, (RDR2.Math.Vector3 at, long since)> _stuck = new System.Collections.Generic.Dictionary<int, (RDR2.Math.Vector3, long)>();

        const int NavMs = 5000;
        const float NavDone = 3f;
        static readonly System.Collections.Generic.Dictionary<int, (long start, long issued, RDR2.Math.Vector3 from)> _nav =
            new System.Collections.Generic.Dictionary<int, (long, long, RDR2.Math.Vector3)>();

        /// <summary>How far ahead copies are drawn, in seconds: SmoothingMs plus a typical one-way trip (set at start).</summary>
        public static float LeadSec = 0.12f;
        const float OffLimit = 30f;
        static readonly System.Collections.Generic.Dictionary<int, (float acc, long ms)> _off = new System.Collections.Generic.Dictionary<int, (float, long)>();

        // Every frame: the owner's speed plus a pull towards where it should be, stronger the further off (RAGECOOP-V:
        // velocity = v + 5 x distance x error). The walk/run task gives the animation; this keeps the position. Up and
        // down stay the game's (ground, stairs, falling).
        static void Pull(int ped, RDR2.Math.Vector3 target, RDR2.Math.Vector3 at, Vec3 velocity, float heading, bool horse, float speed, float gap)
        {
            if (speed < 0.3f && gap < (horse ? 1f : 0.6f)) return;   // standing: its idle animations play
            if (PED.IS_PED_RAGDOLL(ped) || ENTITY.IS_ENTITY_DEAD(ped) || ENTITY.IS_ENTITY_ATTACHED(ped) || TASK.IS_PED_GETTING_UP(ped)) return;
            float ex = target.X - at.X, ey = target.Y - at.Y;
            float d = (float)System.Math.Sqrt(ex * ex + ey * ey);
            float k = 5f * d, px = ex * k, py = ey * k;
            float cap = horse ? 8f : 4f, pl = (float)System.Math.Sqrt(px * px + py * py);
            if (pl > cap) { px *= cap / pl; py *= cap / pl; }
            var cur = ENTITY.GET_ENTITY_VELOCITY(ped, 0);
            ENTITY.SET_ENTITY_VELOCITY(ped, new RDR2.Math.Vector3(velocity.X + px, velocity.Y + py, cur.Z));
            if (!horse && speed > 0.3f)   // half the turn each frame, as RAGECOOP-V does
            {
                float h = ENTITY.GET_ENTITY_HEADING(ped);
                float turn = ((heading - h) % 360f + 540f) % 360f - 180f;
                ENTITY.SET_ENTITY_HEADING(ped, h + turn / 2f);
            }
        }

        static void NavTo(int ped, RDR2.Math.Vector3 target, float speed, bool horse, float heading)
        {
            float move = horse ? (speed > 9f ? 3f : speed > 3.5f ? 2f : 1f) : (speed > 5.5f ? 3f : speed > 2.2f ? 2f : 1f);
            TASK.TASK_FOLLOW_NAV_MESH_TO_COORD(ped, target, move, -1, 0.5f, 0, heading);
        }

        // Desync numbers for the log, once a minute: how far copies trail the owner's people and how often they're jumped.
        static double _gapSum; static long _gapN; static float _gapMax;
        static int _jumpFar, _jumpFarSeen, _jumpStuck, _navTried, _navOk, _navGaveUp, _scenWanted, _scenPlaying;
        static long _reportMs;
        static readonly System.Collections.Generic.Dictionary<int, long> _lastFar = new System.Collections.Generic.Dictionary<int, long>();
        static readonly System.Collections.Generic.Dictionary<int, (int n, float gap, RDR2.Math.Vector3 to, bool horse)> _farBy =
            new System.Collections.Generic.Dictionary<int, (int, float, RDR2.Math.Vector3, bool)>();

        // The copy jumped most this minute, and what state it's in: why its jumps don't hold.
        static void ReportWorstJumper()
        {
            int worst = 0; (int n, float gap, RDR2.Math.Vector3 to, bool horse) w = default;
            foreach (var kv in _farBy) if (kv.Value.n > w.n) { worst = kv.Key; w = kv.Value; }
            _farBy.Clear();
            if (w.n < 5) return;
            if (!Exists(worst)) { CoopScript.Log($"desync: copy {worst} was jumped far {w.n}x (last {w.gap:0} m) and is gone now"); return; }
            var at = Position(worst);
            CoopScript.Log($"desync: copy {worst} (model {ENTITY.GET_ENTITY_MODEL(worst):X8}, {(w.horse ? "animal" : "person")}) was jumped far {w.n}x, last {w.gap:0} m; " +
                           $"now {at.DistanceTo(w.to):0.0} m from where it was put ({at.Z - w.to.Z:+0.0;-0.0} m up), on a mount {PED.IS_PED_ON_MOUNT(worst)}, " +
                           $"in a vehicle {PED.IS_PED_IN_ANY_VEHICLE(worst, false)}, attached {ENTITY.IS_ENTITY_ATTACHED(worst)}, ragdoll {PED.IS_PED_RAGDOLL(worst)}, " +
                           $"dead {ENTITY.IS_ENTITY_DEAD(worst)}, on screen {ENTITY.IS_ENTITY_ON_SCREEN(worst)}, {Position(PLAYER.PLAYER_PED_ID()).DistanceTo(at):0} m from us");
        }
        public static void NoteScenario(bool playing) { _scenWanted++; if (playing) _scenPlaying++; }
        static void Report(long now)
        {
            if (_reportMs == 0) { _reportMs = now; return; }
            if (now - _reportMs < 60000) return;
            _reportMs = now;
            ReportWorstJumper();
            if (_gapN == 0) return;
            string scen = _scenWanted == 0 ? "none busy" : $"{100.0 * _scenPlaying / _scenWanted:0}% of busy-copy checks were playing it";
            CoopScript.Log($"desync: copies trail by {_gapSum / _gapN:0.0} m on average, {_gapMax:0.0} m at most; jumped {_jumpFar}x far behind ({_jumpFarSeen} in view), {_jumpStuck}x stuck; " +
                           $"pathfinding {_navTried}x ({_navOk} got going, {_navGaveUp} gave up); scenarios: {scen}");
            _gapSum = 0; _gapN = 0; _gapMax = 0; _jumpFar = _jumpFarSeen = _jumpStuck = _navTried = _navOk = _navGaveUp = _scenWanted = _scenPlaying = 0;
        }

        static void NoteStuck(bool horse, float gap, long now, bool ridden = false)
        {
            _jumpStuck++;
            _stuckCount++;
            if (now - _stuckLogMs > 5000)
            {
                CoopScript.Log($"steer: {_stuckCount} ped(s) stuck walking short of where they should be (a door or something only in this game?): moved there; last {(ridden ? "a ridden horse" : horse ? "an animal" : "a ped")} {gap:0.0} m short");
                _stuckLogMs = now; _stuckCount = 0;
            }
        }

        // True once a ped kept StuckGap or more from where it's sent and moved less than StuckMoved for StuckMs.
        static bool Stuck(int ped, float gap, long now)
        {
            var at = Position(ped);
            if (gap < StuckGap || !_stuck.TryGetValue(ped, out var s) || at.DistanceTo(s.at) > StuckMoved)
            {
                if (_stuck.Count > 256) _stuck.Clear();
                _stuck[ped] = (at, now);
                return false;
            }
            if (now - s.since < StuckMs) return false;
            _stuck.Remove(ped);
            return true;
        }

        public static long SteerRider(int rider, Vec3 position, Vec3 velocity, float heading, long lastTaskMs, ref bool standing, long now)
        {
            if (lastTaskMs == 0) standing = false;
            if (now - lastTaskMs < RetaskEveryMs) return lastTaskMs;
            float speed = velocity.Length;
            if (speed < 0.3f && Position(rider).DistanceTo(CoopScript.ToGame(position)) < 1.5f)
            {
                if (standing) return lastTaskMs;   // one standing order, then left be
                TASK.TASK_STAND_STILL(rider, -1);
                standing = true;
                return now;
            }
            var ahead = CoopScript.ToGame(position + velocity * 0.6f);
            float blend = speed > 9f ? 3f : speed > 3.5f ? 2f : 1f;
            TASK.TASK_GO_STRAIGHT_TO_COORD(rider, ahead, blend, -1, heading, 0.5f, 0);
            standing = false;
            return now;
        }

        // The vehicle a ped sits in, or 0.
        public static int VehicleOf(int ped) =>
            Exists(ped) && PED.IS_PED_IN_ANY_VEHICLE(ped, false) ? PED.GET_VEHICLE_PED_IS_IN(ped, false) : 0;

        // Seat index of `ped` in `vehicle` (-1 = driver), or sbyte.MinValue.
        public static sbyte SeatOf(int vehicle, int ped)
        {
            int n = VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle);
            for (int seat = -1; seat < n; seat++)
                if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat) == ped) return (sbyte)seat;
            return sbyte.MinValue;
        }

        // Puts `ped` in a seat unless it is already there; false while the seat is taken.
        // Getting in (a suggestion in #suggestions, 6 Dec 2026: copies "walk to the wagon, then teleport into it"): next to a
        // still vehicle the copy climbs in with the game's own enter task; far off, the vehicle moving, or not in after
        // BoardMs, it's put in the seat as before. True while it's on its way in, so callers don't steer it meanwhile.
        const float BoardWithin = 8f, StillBelow = 1f;
        const int BoardMs = 6000;
        static readonly Dictionary<int, long> _boarding = new Dictionary<int, long>();
        static int _walkedIn, _putIn, _seatTaken;
        static long _boardLogMs;

        public static bool SitIn(int ped, int vehicle, int seat, long now)
        {
            if (!Exists(ped) || !Exists(vehicle)) return false;
            if (seat < -1 || seat >= VEHICLE.GET_VEHICLE_MAX_NUMBER_OF_PASSENGERS(vehicle)) return false;   // a seat from the network it hasn't got
            int there = VEHICLE.GET_PED_IN_VEHICLE_SEAT(vehicle, seat);
            if (there == ped)
            {
                if (_boarding.Remove(ped)) _walkedIn++;
                return true;
            }
            if (there != 0)
            {
                if (_seatTaken++ % 50 == 0) CoopScript.Log($"boarding: seat {seat} of {ENTITY.GET_ENTITY_MODEL(vehicle):X8} is taken by {(Ours.Contains(there) ? "another copy" : "one of this game's own people")} ({ENTITY.GET_ENTITY_MODEL(there):X8}); {ENTITY.GET_ENTITY_MODEL(ped):X8} stays out ({_seatTaken}x)");
                return false;
            }
            bool near = Position(ped).DistanceTo(ENTITY.GET_ENTITY_COORDS(vehicle, true, true)) < BoardWithin && ENTITY.GET_ENTITY_SPEED(vehicle) < StillBelow;
            if (near && !PED.IS_PED_IN_ANY_VEHICLE(ped, false))
            {
                if (!_boarding.TryGetValue(ped, out long since))
                {
                    if (_boarding.Count > 256) _boarding.Clear();   // copies gone some other way
                    _boarding[ped] = now;
                    TASK.TASK_ENTER_VEHICLE(ped, vehicle, BoardMs, seat, 1f, 1, 0);
                    return true;
                }
                if (now - since < BoardMs) return true;   // still climbing in
            }
            _boarding.Remove(ped);
            _putIn++;
            PED.SET_PED_INTO_VEHICLE(ped, vehicle, seat);
            if (now - _boardLogMs > 60000) { _boardLogMs = now; CoopScript.Log($"boarding: copies climbed in {_walkedIn}x, put in their seat {_putIn}x (far, moving or stuck), seat taken {_seatTaken}x"); }
            return true;
        }

        // Damage trap: a huge health pool so the local game never kills the
        // ped; each tick the lost health is read, reported and refilled.
        public const int TrapHealth = 10000;

        public static void ArmTrap(int ped)
        {
            ENTITY.SET_ENTITY_INVINCIBLE(ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, true);
            PED.SET_PED_MAX_HEALTH(ped, TrapHealth);
            ENTITY.SET_ENTITY_HEALTH(ped, TrapHealth, 0);
        }

        // Damage dealt by a ped since the last check (0 if none). `attacker`
        // restricts it to one ped; `ignore` skips one ped (friendly fire).
        public static unsafe int TakeTrapped(int ped, int attacker, int ignore, out int bone, ICollection<int> ignoreAlso = null)
        {
            bone = 0;
            int health = ENTITY.GET_ENTITY_HEALTH(ped);
            if (health >= TrapHealth) return 0;

            bool byPed = attacker != 0
                ? ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, attacker, true, true)
                : ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ANY_PED(ped);
            if (ignore != 0 && ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, ignore, true, true)) byPed = false;
            if (byPed && ignoreAlso != null) foreach (int h in ignoreAlso) if (ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, h, true, true)) { byPed = false; break; }   // only once damaged: rare

            int b = 0;
            if (PED.GET_PED_LAST_DAMAGE_BONE(ped, &b)) bone = b;

            ENTITY.SET_ENTITY_HEALTH(ped, TrapHealth, 0);
            ENTITY.CLEAR_ENTITY_LAST_DAMAGE_ENTITY(ped);
            PED.CLEAR_PED_LAST_DAMAGE_BONE(ped);
            return byPed ? TrapHealth - health : 0;
        }
    }
}
