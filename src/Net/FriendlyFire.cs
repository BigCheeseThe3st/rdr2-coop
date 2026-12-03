// Optional friendly fire between partners ([Gameplay] FriendlyFire=Yes, off by default; from Erekle2909's fork).
// The host's setting counts for everyone (community build: it used to need every player to switch it on, and one
// who hadn't just never got hurt, with nothing said): a guest's game follows the PoseFlags.FriendlyFire the host's
// game advertises (Effective), and each game advertises the setting it follows. It still only applies between two
// players who both advertise it (Mutual), so an older guest with its own setting off is never hurt either. Our shot on a partner's stand-in goes to them
// as a plain Hit with EntityId 0 and Hit.FriendlyFireFlag set in Weapon (an NPC's hit on a player carries 0 or
// Hit.RagdollFlag there). An older build never advertises the flag, so it is never sent one: no protocol change.
using System;

namespace RDR2Coop.Net
{
    /// <summary>A guest's side: the host's friendly fire as it changes, for a line on screen.</summary>
    public sealed class HostFriendlyFire
    {
        bool? _last;

        /// <summary>The host's setting now. +1: it's on (turned on, or on when first heard); -1: turned off; 0: nothing to say.</summary>
        public int Heard(bool on)
        {
            bool? was = _last;
            _last = on;
            if (was == null) return on ? 1 : 0;
            return was == on ? 0 : on ? 1 : -1;
        }

        public void Reset() => _last = null;
    }

    public static class FriendlyFireRules
    {
        public const float MaxRange = 150f;
        public const int HeadshotMinDamage = 250;

        /// <summary>Friendly fire in this game now: the host's own setting, and the host's for a guest (off until the
        /// host's state arrives, and from an older host that never advertises it).</summary>
        public static bool Effective(bool mine, bool iAmHost, PoseFlags? hostPose)
            => iAmHost ? mine : hostPose.HasValue && (hostPose.Value & PoseFlags.FriendlyFire) != 0;

        /// <summary>Both of us have friendly fire on.</summary>
        public static bool Mutual(bool mine, PoseFlags theirs) => mine && (theirs & PoseFlags.FriendlyFire) != 0;

        /// <summary>A hit on our player that a partner's own shot made (not an NPC in their game).</summary>
        public static bool IsPartnerShot(Hit hit) => hit.EntityId == 0 && (hit.Weapon & Hit.FriendlyFireFlag) != 0;

        /// <summary>A partner's shot we take: both on, we're up and not busy (a table, a cutscene...), and they're near.</summary>
        public static bool CanAccept(bool mutual, bool targetDownOrDead, bool busyOrCutscene, Vec3 shooterPos, Vec3 targetPos)
        {
            if (!mutual || targetDownOrDead || busyOrCutscene) return false;
            return Vec3.Distance(shooterPos, targetPos) <= MaxRange;
        }

        /// <summary>The damage a partner's shot does: a head shot at least HeadshotMinDamage, never more than a gun can.</summary>
        public static int EffectiveDamage(int damage, int bone)
        {
            if (damage <= 0) return 0;
            int d = bone == Hit.HeadBone ? Math.Max(damage, HeadshotMinDamage) : damage;
            return Math.Min(d, Hit.MaxDamage);
        }
    }
}
