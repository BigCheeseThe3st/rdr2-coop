// Companion play in the host's story missions (0.9.0-beta.8.6, Mod/MissionCompanion.cs).
// Story missions are scripted for the player plus companions (Dutch, Bill...): while the host
// runs a mission and party members are near, each guest takes one companion over — the host's
// game drives that mission ped after the guest's own player state, so the mission still sees
// exactly its cast and the guest rides, shoots and brawls as the companion. The companion leaves
// the host's world stream meanwhile (the guest's own stand-in carries the picture for everyone
// else), so the assignment only has to be the same on every game: this pure pairing is all the
// wire needs beyond a NoticeKind.Companion "you play <name>" line.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public static class Companion
    {
        // Guests by rising id take companions by rising handle; every game computes the same
        // pairs from the same inputs, so nothing about the pairing crosses the wire.
        public static List<KeyValuePair<byte, int>> Assign(IReadOnlyList<byte> guests, IReadOnlyList<int> companions)
        {
            var g = new List<byte>(guests); g.Sort();
            var c = new List<int>(companions); c.Sort();
            var pairs = new List<KeyValuePair<byte, int>>(System.Math.Min(g.Count, c.Count));
            for (int i = 0; i < g.Count && i < c.Count; i++) pairs.Add(new KeyValuePair<byte, int>(g[i], c[i]));
            return pairs;
        }
    }
}
