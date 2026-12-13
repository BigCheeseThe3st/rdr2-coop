// Which playback list a guest's cutscene goes on to when its own list ends before the host's (Mod/Cutscenes.cs).
// 11 Dec 2026, Polite Society's MUD3_INT with a host whose save had done mudtown2: the host's scene ran its
// "NormalStart" for 76 s, the guest's ended after 6 s, and the guest went on to the first queued list,
// "2-IfMUD2NotComplete". That one ended at 0.0 s in that story, so the guest got a black screen instead of
// trying "1-IfMUD2Complete". A list that ends at once now counts as tried, and the next one gets its turn.
using System;
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class CutsceneNext
    {
        /// <summary>A list that ends this soon after we switched to it played nothing here.</summary>
        public const float EmptyListSeconds = 0.5f;

        /// <summary>
        /// The list to go on to, or null. candidates: the host's queued lists then its current one, in order.
        /// switchedBefore: we already went on to another list once; endedAt: where the list we play now ended.
        /// A second switch is allowed only when the list we switched to played nothing (ended under EmptyListSeconds).
        /// </summary>
        public static string Pick(IEnumerable<string> candidates, string playing, ICollection<string> tried,
                                  Func<string, bool> loaded, bool switchedBefore, float endedAt)
        {
            if (switchedBefore && endedAt >= EmptyListSeconds) return null;   // it played: the end really is the end
            foreach (var n in candidates)
            {
                if (string.IsNullOrEmpty(n) || n == playing || tried.Contains(n)) continue;
                if (loaded(n)) return n;
            }
            return null;
        }
    }
}
