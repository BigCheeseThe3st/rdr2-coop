// What a copy does when the owner's game says the real one is dead but the copy here is still alive.
// Setting a copy's health to 0 again on every tick while it isn't dead yet crashed guests' games inside
// the native (coreclr.dll 0xc0000005 at the same offset, 7 and 8 Dec 2026; the crash trail showed the same
// O'Driscoll copy's "owner-dead" kill six ticks in a row). So: one kill, a wait, then the copy goes.
namespace RDR2Coop.Net
{
    public enum CopyDeathStep { Kill, Wait, Remove }

    public static class CopyDeath
    {
        /// <summary>How long a copy gets to die after its one kill before it is removed.</summary>
        public const long DieWithinMs = 1500;

        /// <summary>firstKillMs: when this copy got its kill (0: not yet). Never Kill twice for one death.</summary>
        public static CopyDeathStep Next(long firstKillMs, long now) =>
            firstKillMs == 0 ? CopyDeathStep.Kill
            : now - firstKillMs < DieWithinMs ? CopyDeathStep.Wait
            : CopyDeathStep.Remove;
    }
}
