// A follower showing the owner's world deletes its own people and spawns a
// copy of each of the owner's NPCs (MirrorWorld). When the follower's own game
// has that very person already (a leftover from before suppression, one that
// wandered in, the same scenario ped both games placed), the follower binds
// its own ped as the copy instead: no spawn, no outfit rebuild, no pop.
// Pure: the game side gathers the candidates and filters out anything the mod
// or a game script owns; this only picks the match.
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public struct AdoptCandidate
    {
        public int Handle;
        public uint Model;
        public Vec3 Position;
    }

    public static class Adoption
    {
        public const float MaxDistance = 5f;   // same person, give or take a few steps between snapshots

        // The nearest candidate of the same model within MaxDistance of `at`, or 0.
        public static int Pick(IReadOnlyList<AdoptCandidate> cands, uint model, Vec3 at)
        {
            int best = 0;
            float bestD = MaxDistance;
            foreach (var c in cands)
            {
                if (c.Handle == 0 || c.Model != model) continue;
                float d = Vec3.Distance(c.Position, at);
                if (d <= bestD) { best = c.Handle; bestD = d; }
            }
            return best;
        }
    }
}
