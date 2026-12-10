// Host: keep inviting the players who haven't answered the mission party's invite.
// The invite went out once, when the party started or someone joined. A guest that joins through the relay
// learns who the host is a second or more after that (8 Dec 2026), and takes invites only from the host, so the
// one invite was dropped and the guest stayed out of the party for good: no cutscenes, no "invited by" (#118).
// Duplicates are harmless: a guest already in answers again and stays in.
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    public static class PartyInvites
    {
        public const long EveryMs = 3000;
        /// <summary>How long to keep asking after the party starts or the roster changes.</summary>
        public const long ForMs = 120000;

        /// <summary>Time to ask again (cheap; check who is waiting only then).</summary>
        public static bool Due(long lastSentMs, long untilMs, long now) => now < untilMs && now - lastSentMs >= EveryMs;

        /// <summary>Players on the server, other than us, who haven't accepted this party.</summary>
        public static List<byte> Waiting(IEnumerable<byte> roster, byte me, ICollection<byte> members) =>
            roster.Where(id => id != me && !members.Contains(id)).Distinct().ToList();
    }
}
