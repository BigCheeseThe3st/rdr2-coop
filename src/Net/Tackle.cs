// Pure rules for tackle/grapple sync (#21) between partners and on mirrored NPCs.
// The game side is src/Mod/Tackle.cs, src/Mod/MirrorWorld.cs, and src/Mod/OwnedWorld.cs.
namespace RDR2Coop.Net
{
    public static class TackleRules
    {
        public const float MaxDistance = 8f;     // attacker must be close to the target
        public const int CooldownMs = 2000;      // one tackle per target every 2 s at most

        public static bool WithinRange(Vec3 attackerPos, Vec3 targetPos) =>
            Vec3.Distance(attackerPos, targetPos) <= MaxDistance;

        public static bool CanAccept(bool targetDownOrDead, bool targetMountedOrInVehicle, bool busyOrCutscene,
            Vec3 attackerPos, Vec3 targetPos, long lastTackleMs, long now)
        {
            if (targetDownOrDead || targetMountedOrInVehicle || busyOrCutscene) return false;
            if (now - lastTackleMs < CooldownMs) return false;
            return WithinRange(attackerPos, targetPos);
        }
    }
}
