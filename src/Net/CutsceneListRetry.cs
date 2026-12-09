// Host: when to look for a story cutscene's playback list in the mission's memory again.
// An intro cutscene starts before the game names the running mission (8 Dec 2026: MUD3_INT was sent with
// "NormalStart", 5.7 s, and only ARTHUR as cast, one second before "story mission running: mudtown3"), so the
// first look finds nothing and the guests got the wrong list. Look again once the mission is known, then about
// once a second for a while, until the list is found.
namespace RDR2Coop.Net
{
    public static class CutsceneListRetry
    {
        public const long EveryMs = 1000;
        /// <summary>Stop looking this long after the cutscene began (the list never moves after that).</summary>
        public const long GiveUpAfterMs = 15000;

        /// <param name="found">the list was found for this cutscene</param>
        /// <param name="mission">the running mission now (null: not known yet)</param>
        /// <param name="lastTriedMission">the mission the last look was made with (null: none or not known)</param>
        /// <param name="sinceMs">when this cutscene was first sent</param>
        /// <param name="lastTryMs">when the last look was made</param>
        public static bool Again(bool found, string mission, string lastTriedMission, long sinceMs, long lastTryMs, long now) =>
            !found && mission != null && now - sinceMs < GiveUpAfterMs
            && (mission != lastTriedMission || now - lastTryMs >= EveryMs);
    }
}
