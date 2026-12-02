// Pulling a guest into the host's story and next to the host, whatever stage each of them is at (the user, 2 Dec:
// "if we are at different stages in the game he gets pulled into my bubble", "we should both start in the same
// place"). The game side is Mod/HostWorld.cs; these are its rules, pure so they're tested:
//  - when a guest may take the host's story: calm (no cutscene, fade, death or save running), and either no mission
//    of its own running, or one of its own story missions it can end for the join (a save in Chapter 1 is always in
//    one, so before this a Chapter 1 guest never joined and stayed in the snow);
//  - when the host's game is settled enough to send its story (not mid checkpoint restart, loading or faded out: a
//    world read then is half restored, and the guest wrote it into its live globals);
//  - a guest back after a link blip in the same camp catches up live instead of a second restore;
//  - the mission party's "going to the host" prompt and moves wait while the host's world is on its way, so the
//    world is in before the guest is placed, and the guest is placed by HostWorld, behind a fade, with no prompt.
using System;

namespace RDR2Coop.Net
{
    public static class StoryPull
    {
        // How long the party waits for the host's world before its own prompt takes over (a guest whose game can't
        // join, e.g. one in a stranger mission): longer than the 2-minute checkpoint question a join waits for.
        public const int HoldPartyMs = 150000;
        // A guest closer than this to the host is next to them already: no fade, no move.
        public const float NextToM = 20f;

        /// <summary>Whether a guest may take the host's story now. ownStoryMission (asked only when needed) names a
        /// story mission of its own that the join can end, or null. keepOwnMissions (OwnMissionsAsGuest=Yes, or a
        /// build that can't end them): the guest waits for its mission to end, as before.</summary>
        public static bool CanJoin(bool calm, bool missionFlagClear, bool keepOwnMissions, Func<string> ownStoryMission)
        {
            if (!calm) return false;
            if (missionFlagClear) return true;
            return !keepOwnMissions && ownStoryMission() != null;
        }

        /// <summary>A world asked for again while in the host's story: written live (no restore) when the camp is
        /// the same and nothing asked for a restore (the camp moving does).</summary>
        public static bool CatchUpLive(bool live, ulong[] mine, ulong[] host) =>
            live && mine != null && host != null && WorldLayout.CampOf(mine) == WorldLayout.CampOf(host);

        /// <summary>Whether the mission party holds its prompt and moves: the host's story is being swapped in, the
        /// guest is about to be placed, or the host's world is on its way (for HoldPartyMs from when it was wanted).</summary>
        public static bool HoldParty(bool swapping, bool placing, bool waiting, long waitingSinceMs, long now) =>
            swapping || placing || (waiting && waitingSinceMs >= 0 && now - waitingSinceMs < HoldPartyMs);

        public static bool NeedsPlacing(float distanceToHost) => distanceToHost > NextToM;
    }

    /// <summary>The host's side: its story goes out only once its game has been settled (not busy: restarting a
    /// checkpoint, loading, faded out, dead) for SettleMs. Open from the start.</summary>
    public sealed class SettleGate
    {
        public const int SettleMs = 3000;
        long _calmSince;
        bool _everBusy;

        public bool IsOpen { get; private set; } = true;

        /// <summary>Every host tick. True when IsOpen changed.</summary>
        public bool Tick(bool busy, long now)
        {
            bool was = IsOpen;
            if (busy) { _everBusy = true; _calmSince = -1; IsOpen = false; }
            else
            {
                if (_everBusy && _calmSince < 0) _calmSince = now;
                IsOpen = !_everBusy || now - _calmSince >= SettleMs;
            }
            return IsOpen != was;
        }
    }
}
