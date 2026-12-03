// Partners aim and fire (0.8.0, [Visuals] Aiming). We send whether we aim, where at
// (what we're locked on to or aiming at, else a point 50 m along the camera) and a
// count of our shots. Their stand-in raises its gun to that point, walking too, and
// each shot is the game's own bullet at 0 damage (Gunfire.cs): the weapon's own sound,
// tracer and impact, while the damage only ever comes from the shooter's own game.
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    // Our side: what goes into the state we send.
    static class AimSender
    {
        static byte _shots;
        static bool _wasShooting;

        // Every frame: IS_PED_SHOOTING is true only around the frame a shot leaves.
        public static void CountShots(int me)
        {
            if (!Visuals.Aiming) return;
            bool shooting = PED.IS_PED_SHOOTING(me);
            if (shooting && !_wasShooting) _shots++;
            _wasShooting = shooting;
        }

        // Once Weapon is filled in.
        public static unsafe void Capture(ref PlayerState s)
        {
            if (!Visuals.Aiming) return;
            s.Shots = _shots;
            if (s.Weapon == 0) return;   // aiming empty-handed only picks someone to talk to
            int player = Game.Player.Handle;
            bool locked = PLAYER.IS_PLAYER_TARGETTING_ANYTHING(player);
            if (!locked && !PLAYER.IS_PLAYER_FREE_AIMING(player)) return;
            s.Pose |= PoseFlags.Aiming;
            int target = 0;
            bool on = locked ? PLAYER.GET_PLAYER_TARGET_ENTITY(player, &target) : PLAYER.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT(player, &target);
            s.AimAt = on && Peds.Exists(target) ? CoopScript.ToNet(Peds.Position(target))
                    : Aim.Along(CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_COORD()), CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_ROT(2)));
            // The "target" can be our own horse or wagon (aiming from the saddle or a seat): that's a point on
            // ourselves, which partners' games refuse ("the aim point is on the stand-in"). Aim along the camera then.
            // Riding double, the horse we sit on and the rider in front of us count as ourselves too (MountedAim).
            int me = PLAYER.PLAYER_PED_ID(), mount = PED.IS_PED_ON_MOUNT(me) ? PED.GET_MOUNT(me) : 0;
            bool ours = on && target != 0 && mount != 0 && Peds.Exists(target) && (target == mount || (PED.IS_PED_ON_MOUNT(target) && PED.GET_MOUNT(target) == mount));
            if (ours || Vec3.Distance(s.AimAt, s.Position) < 1.5f)
                s.AimAt = Aim.Along(CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_COORD()), CoopScript.ToNet(CAM.GET_GAMEPLAY_CAM_ROT(2)));
        }
    }

    // Their side, one per stand-in.
    sealed class PuppetAim
    {
        // TASK_GO_TO_COORD_WHILE_AIMING_AT_COORD by hash: ScriptHookRDR2DotNet declares its floats as integers.
        const ulong GoWhileAiming = 0x11315AB3385B8AC0;
        const uint BurstFire = 0xD6FF6D61;   // FIRING_PATTERN_BURST_FIRE, what Rockstar passes; unused, it never shoots
        readonly Gunfire _fire = new Gunfire();   // their shots as real 0-damage bullets (Gunfire.cs)

        int _lastShots = -1;
        bool _aiming, _still, _mountAiming;   // it has our aim order; the standing one; aiming in the saddle
        Vec3 _aimedAt, _mountAimedAt;
        long _seenMs, _nextMs, _mountNextMs, _mountRenewMs;

        // On foot: true while it aims (its aim order then also walks it, in place of Steer's).
        public bool OnFoot(int ped, PlayerState s, long now, ref long lastTaskMs)
        {
            _mountAiming = false;
            if (now - _seenMs > 250) Stop(ref lastTaskMs);   // it rode, sat or lay down meanwhile: start afresh
            _seenMs = now;
            if (!Visuals.Aiming || (s.Pose & PoseFlags.Aiming) == 0 || s.Weapon == 0) return Stop(ref lastTaskMs);
            if (now < _nextMs) return _aiming;
            _nextMs = now + Peds.RetaskEveryMs;

            var from = CoopScript.ToNet(Peds.Position(ped));
            float gap = Vec3.Distance(from, s.Position);
            uint held = Peds.CurrentWeapon(ped);   // what ShowWeapon gave it (checked), not the hash off the wire
            // Far behind: Steer catches it up first. Guns and bows only, not a lasso or dynamite.
            // Whatever gun the stand-in ended up holding aims (the game sometimes keeps the previous one in hand for a
            // while after a weapon change, or hands out a base model for a unique variant); only no gun at all stops it.
            if (held != s.Weapon && held != _mismatchLogged) { _mismatchLogged = held; CoopScript.Log($"aiming with the stand-in's {held:X8} while they hold {s.Weapon:X8}"); }
            string why = gap > Peds.TeleportDistance ? "the stand-in is far behind" : Vec3.Distance(from, s.AimAt) < 1f ? "the aim point is on the stand-in"
                       : held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held)) ? $"the stand-in holds {held:X8}, not a gun or bow" : null;
            if (why != null)
            {
                if (s.Weapon != _whyLogged) { _whyLogged = s.Weapon; CoopScript.Log($"no aim shown for weapon {s.Weapon:X8}: {why}"); }   // diagnostics (0.9.0), once per weapon
                return Stop(ref lastTaskMs);
            }

            bool still = s.Velocity.Length < 0.3f && gap < 0.6f;
            if (still)
            {
                if (_aiming && _still && !Aim.Moved(from, _aimedAt, s.AimAt)) return true;
                TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, -1, false, false);
            }
            else
            {
                // As Steer walks it: to a little ahead of them, walking or jogging (nobody sprints aiming).
                var to = s.Position + s.Velocity * 0.5f;
                Function.Call(GoWhileAiming, ped, to.X, to.Y, to.Z, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, s.Velocity.Length > 2.2f ? 2f : 1f,
                              false, 0.2f, 0.2f, false, 0, false, BurstFire, 0);
            }
            _aiming = true;
            _still = still;
            _aimedAt = s.AimAt;
            lastTaskMs = now;
            return true;
        }

        uint _whyLogged, _mismatchLogged, _mountWhyLogged, _mountAimLogged;

        // On horseback (Erekle2909's fork, #17): the horse itself is steered by Peds.Steer, leaving the rider free to aim.
        // Uses a finite task duration renewed while aiming so stopping or dismounting ends it cleanly.
        public void Mounted(int ped, PlayerState s, long now)
        {
            if (!Sync.MountedAim || !Visuals.Aiming || (s.Pose & PoseFlags.Aiming) == 0 || s.Weapon == 0)
            {
                StopMounted(ped);
                return;
            }
            if (now < _mountNextMs) return;
            _mountNextMs = now + Peds.RetaskEveryMs;

            var from = CoopScript.ToNet(Peds.Position(ped));
            uint held = Peds.CurrentWeapon(ped);
            string why = Vec3.Distance(from, s.AimAt) < 1f ? "the aim point is on the stand-in"
                       : held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held)) ? $"the stand-in holds {held:X8}, not a gun or bow" : null;
            if (why != null)
            {
                if (s.Weapon != _mountWhyLogged) { _mountWhyLogged = s.Weapon; CoopScript.Log($"no mounted aim shown for weapon {s.Weapon:X8}: {why}"); }
                StopMounted(ped);
                return;
            }
            if (_mountAiming && !Aim.Moved(from, _mountAimedAt, s.AimAt) && now < _mountRenewMs) return;
            TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, 1200, false, false);
            if (!_mountAiming && held != _mountAimLogged) { _mountAimLogged = held; CoopScript.Log($"mounted aim shown for weapon {held:X8}"); }
            _mountAiming = true;
            _mountAimedAt = s.AimAt;
            _mountRenewMs = now + 800;
        }

        public void StopMounted(int ped)
        {
            if (!_mountAiming) return;
            _mountAiming = false;
            if (Peds.Exists(ped)) TASK.CLEAR_PED_SECONDARY_TASK(ped);
        }

        // Ride double, the two cases #17 left out ([Gameplay] MountedAim). Mounted above needs the horse steered by its
        // own orders, which is never so with someone sitting behind: horse orders threw the passenger off (29 Oct), so
        // that horse goes by orders to its rider instead (Puppet.RideWithUs, Peds.SteerRider), and Puppet stopped the aim
        // there altogether. And a passenger's stand-in sitting behind a rider only ever showed shots, never an aim.

        bool _rideAiming, _rideStill;
        Vec3 _rideAimedAt;
        long _rideNextMs, _rideSeenMs;
        uint _rideWhyLogged;

        // The rider's stand-in with our player sitting behind it: while they aim, the aim order is the steering too.
        // Standing: aim at their point; moving: go where the horse rides next (to, at gait: as SteerRider would) while
        // aiming (TASK_GO_TO_COORD_WHILE_AIMING_AT_COORD, as on foot; a rider's go-to moves the horse). True while it
        // aims (SteerRider then waits); stopping sets lastTaskMs to 0, so SteerRider's next order ends the aim at once.
        public bool Riding(int ped, PlayerState s, Vector3 to, float gait, ref long lastTaskMs, long now)
        {
            if (now - _rideSeenMs > 250) _rideAiming = false;   // we got off (or on) meanwhile: start afresh
            _rideSeenMs = now;
            if (!Sync.MountedAim || !Visuals.Aiming || (s.Pose & PoseFlags.Aiming) == 0 || s.Weapon == 0) return StopRiding(ref lastTaskMs);
            var from = CoopScript.ToNet(Peds.Position(ped));
            uint held = Peds.CurrentWeapon(ped);
            string why = Vec3.Distance(from, s.AimAt) < 1.5f ? "the aim point is on the stand-in"
                       : held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held)) ? $"the stand-in holds {held:X8}, not a gun or bow" : null;
            if (why != null)
            {
                if (s.Weapon != _rideWhyLogged) { _rideWhyLogged = s.Weapon; CoopScript.Log($"ride double: no aim shown for the rider we sit behind (weapon {s.Weapon:X8}): {why}"); }
                return StopRiding(ref lastTaskMs);
            }
            bool still = gait <= 0f;
            if (_rideAiming && now < _rideNextMs) return true;
            if (_rideAiming && still && _rideStill && !Aim.Moved(from, _rideAimedAt, s.AimAt)) return true;   // a new order restarts the pose
            _rideNextMs = now + Peds.RetaskEveryMs;
            if (still) TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, -1, false, false);
            else Function.Call(GoWhileAiming, ped, to.X, to.Y, to.Z, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, System.Math.Min(3f, gait),
                               false, 0.5f, 0.5f, false, 0, false, BurstFire, 0);
            if (!_rideAiming) CoopScript.Log($"ride double: the rider we sit behind aims ({held:X8}, {(still ? "standing" : "riding")})");
            _rideAiming = true;
            _rideStill = still;
            _rideAimedAt = s.AimAt;
            lastTaskMs = now;
            return true;
        }

        bool StopRiding(ref long lastTaskMs)
        {
            if (_rideAiming) { _rideAiming = false; lastTaskMs = 0; }
            return false;
        }

        bool _rearAiming;
        Vec3 _rearAimedAt;
        long _rearNextMs, _rearRenewMs, _rearTaskMs = -1, _rearOffUntil;
        uint _rearWhyLogged;

        // A passenger's stand-in, seated behind a rider (RideDouble.Carry): it aims where they aim, with a short aim
        // order renewed while they do (as Mounted: nothing to clear when they stop, which could unseat it).
        public void Rear(int ped, PlayerState s, long now)
        {
            if (!Sync.MountedAim || !Visuals.Aiming || !Aim.FromRearSeat(s) || now < _rearOffUntil) { _rearAiming = false; return; }
            if (now < _rearNextMs) return;
            _rearNextMs = now + Peds.RetaskEveryMs;
            var from = CoopScript.ToNet(Peds.Position(ped));
            uint held = Peds.CurrentWeapon(ped);
            string why = Vec3.Distance(from, s.AimAt) < 1.5f ? "the aim point is on the stand-in"
                       : held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held)) ? $"the stand-in holds {held:X8}, not a gun or bow" : null;
            if (why != null)
            {
                if (s.Weapon != _rearWhyLogged) { _rearWhyLogged = s.Weapon; CoopScript.Log($"ride double: no aim shown for a passenger (weapon {s.Weapon:X8}): {why}"); }
                _rearAiming = false;
                return;
            }
            if (_rearAiming && !Aim.Moved(from, _rearAimedAt, s.AimAt) && now < _rearRenewMs) return;
            TASK.TASK_AIM_GUN_AT_COORD(ped, s.AimAt.X, s.AimAt.Y, s.AimAt.Z, 1200, false, false);
            if (!_rearAiming) CoopScript.Log($"ride double: a passenger aims from the seat behind ({held:X8})");
            _rearAiming = true;
            _rearAimedAt = s.AimAt;
            _rearRenewMs = now + 800;
            _rearTaskMs = now;
        }

        // RideDouble.Carry had to put this passenger's stand-in back in its seat. Right after an aim order, the aim took
        // it off: no aim from that seat for 30 s (their shots still show), rather than off and on again all the while.
        public void RearUnseated(long now)
        {
            if (_rearTaskMs < 0 || now - _rearTaskMs > 2000) return;
            _rearOffUntil = now + 30000;
            _rearAiming = false;
            _rearTaskMs = -1;
            CoopScript.Log("ride double: a passenger's stand-in came off its seat right after an aim order: no aim from the seat behind for 30 s");
        }

        bool Stop(ref long lastTaskMs)
        {
            if (_aiming) { _aiming = false; lastTaskMs = 0; }   // Steer then gives its own order at once, ending the aim
            return false;
        }

        // Each new shot of theirs with a gun: the game's own bullet, at 0 damage, with the
        // weapon's own sound, tracer and impact (Gunfire.cs). Hits and their damage come from
        // the shooter's own game, as before; a 0-damage bullet is invisible to the damage traps.
        public void ShowShots(int ped, PlayerState s, long now)
        {
            if (!Visuals.Aiming) return;
            int fired = Shots.NewShots(_lastShots, s.Shots);
            _lastShots = s.Shots;
            _fire.Add(fired);
            uint held = Peds.CurrentWeapon(ped);
            if (held == 0 || !(WEAPON.IS_WEAPON_A_GUN(held) || WEAPON.IS_WEAPON_BOW(held))) { _fire.Clear(); return; }
            var target = (s.Pose & PoseFlags.Aiming) != 0 && (s.AimAt.X != 0f || s.AimAt.Y != 0f)
                ? CoopScript.ToGame(s.AimAt)
                : Gunfire.HipFireTarget(s.Position, s.Heading);
            _fire.Tick(ped, held, target, 0.15f, now);
        }
    }
}
