// Small rules for guests in the host's story missions, the parts that need no game (from Erekle2909's fork, 4-player
// story co-op fixes). Used by Mod/MissionParty.cs (moving a guest next to the host) and Mod/CoopScript.cs (seats).
//  - Several guests put next to the host at once each get their own spot (they landed on one point, inside each other).
//  - Guarma is a separate world zone: a guest moved to a host there needs the game's Guarma horizon and sea switched
//    on (else they fell into an empty ocean), and back off when moved to the mainland again.
//  - After a move the guest is put on the ground found there (spawned under the ground or high above it).
//  - In the host's story mission a guest doesn't take the reins of the mission's wagon or a wagon the host drives:
//    the host's game would steer its real one after the guest, and the mission's own driver (or the host) lost it.
using System;

namespace RDR2Coop.Net
{
    public static class StoryMoves
    {
        /// <summary>South of this (game Y) is Guarma.</summary>
        public const float GuarmaY = -4500f;

        public static bool IsGuarma(float y) => y < GuarmaY;

        /// <summary>Sideways offset (metres) from the spot behind the host for this player id: -2, 0 or +2, so up to
        /// three guests stand side by side. Id 0 (unknown) stays in the middle.</summary>
        public static float Lateral(byte id) => id == 0 ? 0f : ((id % 3) - 1) * 2f;

        /// <summary>The spot behind a host facing headingDeg (x, y offsets from the host), fanned out for this id.</summary>
        public static (float dx, float dy) Beside(float headingDeg, byte id, float back = 2.5f)
        {
            double r = headingDeg * Math.PI / 180.0;
            float lateral = Lateral(id);
            return ((float)(Math.Sin(r) * back + Math.Cos(r) * lateral), (float)(-Math.Cos(r) * back + Math.Sin(r) * lateral));
        }

        /// <summary>After a move: put on the ground found there when under it or far from it.</summary>
        public static bool NeedsGroundSnap(float z, float groundZ) => z < groundZ - 0.5f || Math.Abs(z - groundZ) > 5f;

        /// <summary>A guest in the driver's seat goes to a passenger seat instead: the host's story mission runs, and the
        /// vehicle is the mission's (marked in the host's game) or the host drives it.</summary>
        public static bool KeepOutOfDriverSeat(bool iAmHost, bool hostInMission, int seat, bool missionVehicle, bool hostDriving) =>
            !iAmHost && hostInMission && seat == -1 && (missionVehicle || hostDriving);
    }
}
