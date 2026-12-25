// Real bullets with their damage set to 0 (0.9.0-beta.8.7). Before, a stand-in's shot was a
// muzzle flash and one borrowed sound for every gun, and a copy's shots were real but aimed
// over everyone's head so they couldn't count as local hits. SHOOT_SINGLE_BULLET_BETWEEN_COORDS
// makes the game's own bullet with the weapon's own sound, tracer and impact, at 0 damage:
// nothing here is hurt by it (the damage traps read lost health, and a 0-damage bullet loses
// none), so the owner's game stays the only source of damage and nothing is counted twice.
using System;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    // One shooter: a queue of shots to show, paced so a burst arrives as a burst,
    // not as one frame of simultaneous bullets.
    sealed class Gunfire
    {
        public static float BulletSpeed = -1f;   // -1: the weapon's own speed (SHDN's ShootBullet default)
        const int IntervalMs = 90;               // a repeater's roughly 8 shots a second; bursts bunch up a little
        const int MaxQueued = 12;

        int _pending;
        long _nextMs;
        readonly Random _rng = new Random();

        // shots: how many new shots the shooter made (from a wrapping counter).
        public void Add(int shots)
        {
            if (shots <= 0) return;
            _pending = Math.Min(_pending + shots, MaxQueued);
        }

        public void Clear() => _pending = 0;
        public int Pending => _pending;
        public bool NoMuzzle { get; private set; }   // the last bullet left from the body: no gun entity in hand, or no muzzle on it (for the log)

        // Fires at most one queued bullet this tick: from the gun in the shooter's hand at
        // `target` (spread in metres at the target). The weapon must already be in its hand.
        // True when it fired one.
        public bool Tick(int ped, uint weapon, Vector3 target, float spread, long now)
        {
            if (_pending <= 0 || now < _nextMs || !Peds.Exists(ped)) return false;
            _pending--;
            _nextMs = now + IntervalMs;
            int gun = WEAPON.GET_CURRENT_PED_WEAPON_ENTITY_INDEX(ped, 0);
            int muzzle = Peds.Exists(gun) ? ENTITY.GET_ENTITY_BONE_INDEX_BY_NAME(gun, "Gun_Muzzle") : -1;
            NoMuzzle = muzzle < 0;
            var from = muzzle >= 0 ? ENTITY.GET_WORLD_POSITION_OF_ENTITY_BONE(gun, muzzle)
                                   : Peds.Position(ped) + new Vector3(0f, 0f, 1.4f);
            if (spread > 0f)
                target += new Vector3((float)(_rng.NextDouble() * 2 - 1) * spread,
                                      (float)(_rng.NextDouble() * 2 - 1) * spread,
                                      (float)(_rng.NextDouble() * 2 - 1) * spread * 0.5f);
            MISC.SHOOT_SINGLE_BULLET_BETWEEN_COORDS(from, target, 0, true, weapon, ped, true, false, BulletSpeed, false);
            return true;
        }

        // Where a shot goes when the shooter wasn't aiming (hip fire): ahead of them.
        public static Vector3 HipFireTarget(Vec3 position, float heading) =>
            CoopScript.ToGame(position + new Vec3((float)-Math.Sin(heading * Math.PI / 180.0), (float)Math.Cos(heading * Math.PI / 180.0), 0f) * 30f + new Vec3(0, 0, 1.2f));
    }
}
