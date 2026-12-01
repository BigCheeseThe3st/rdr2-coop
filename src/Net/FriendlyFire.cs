// Pure rules for optional player-to-player friendly fire ([Gameplay] FriendlyFire=Yes, #2).
// Friendly-fire hits travel as standard Hit packets with EntityId == 0 and a weapon hash in Weapon
// (NPC hits on a player send 0 there; 1 stays free for a flag), so older clients/relays need no wire changes.
// Each game advertises its setting with PoseFlags.FriendlyFire; it only applies between two
// players who both have it on, so neither side sees a hostile stand-in the other can't hurt.
using System;

namespace RDR2Coop.Net
{
    public static class FriendlyFireRules
    {
        public const float MaxRange = 150f;
        public const int HeadshotMinDamage = 250;
        public const uint Unarmed = 0xA2719263;   // weapon_unarmed: fists still mark the hit as a partner's

        public static bool IsPartnerHit(Hit hit) => hit.EntityId == 0 && hit.Weapon > 1u;

        public static bool Mutual(bool mine, PoseFlags theirs) => mine && (theirs & PoseFlags.FriendlyFire) != 0;

        public static bool CanAccept(bool enabled, bool targetDownOrDead, bool busyOrCutscene, Vec3 shooterPos, Vec3 targetPos)
        {
            if (!enabled || targetDownOrDead || busyOrCutscene) return false;
            return Vec3.Distance(shooterPos, targetPos) <= MaxRange;
        }

        public static int EffectiveDamage(int damage, int bone)
        {
            if (damage <= 0) return 0;
            int d = bone == Hit.HeadBone ? Math.Max(damage, HeadshotMinDamage) : damage;
            return Math.Min(d, Hit.MaxDamage);
        }
    }
}
