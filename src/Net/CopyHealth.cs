// Copies of the owner's NPCs (MirrorWorld, #50): the health their damage trap holds, and when a copy that keeps
// dying on its own here is spawned afresh. The owner's game decides when its NPC dies; a copy only shows it.
// The likely cause: an NPC under 1% in the owner's game (shot and writhing, a hurt driver at a wagon crash) comes
// over as 0%, so its copy was held at 1 health of the trap's 10000. Anything at all on our side (a bump, a short
// fall) then kills it, it's stood up again at 1 and dies again: once a second, 54 times in a minute in one guest's
// log (1-2 Dec). The log line for such a death now says what the game saw, to confirm it. Pure: numbers, counting.
using System;

namespace RDR2Coop.Net
{
    public static class CopyHealth
    {
        /// <summary>The lowest share of the trap a live copy holds, in percent: 5% of the trap is still several times
        /// an ordinary person's health, so the local game can't finish it off, and it still limps like the real one.</summary>
        public const int FloorPct = 5;

        /// <summary>A copy that died here this many times (not by us, alive for the owner) within the window gets a
        /// fresh spawn at the owner's spot instead of being stood up where it fell again.</summary>
        public const int RespawnAfter = 3;
        public const long WindowMs = 30000;

        /// <summary>The health a live copy's trap is held at, from the owner's last word on its health.</summary>
        public static int Trap(int ownerPct, int trapHealth) =>
            Math.Max(FloorPct, Math.Min(100, ownerPct)) * (trapHealth / 100);

        /// <summary>Counts one death of a copy that the owner says lives; true when it's time for a fresh spawn
        /// (the fresh copy starts its own count).</summary>
        public static bool Died(ref int deaths, ref long firstMs, long now)
        {
            if (deaths == 0 || now - firstMs > WindowMs) { deaths = 0; firstMs = now; }
            return ++deaths >= RespawnAfter;
        }
    }
}
