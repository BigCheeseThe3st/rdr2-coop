// Your horse comes along ([Gameplay] HorseComesAlong; from the IceMunkz community build). When co-op moves a guest on foot (to the host's
// side for a mission, into the host's story, to a mission marker), their own horse used to stay where it was, often a
// long ride away, and the game's whistle doesn't reach that far. Now the player's own saddle horse, if the game still
// has it, is put just behind them. Never a horse someone's on, one tied to something, a dead one, or one already near.
// A rider moved on horseback brings it anyway (RideDouble.Mover). Pure: tested.
using System;

namespace RDR2Coop.Net
{
    public static class HorseAlongRules
    {
        public const float LeftBehindM = 120f;   // nearer than this, a whistle brings it: left where it is
        public const float BackM = 4f, SideM = 1.5f;

        public static bool ShouldBring(bool on, bool riding, bool exists, bool dead, bool ridden, bool attached, float distance)
            => on && !riding && exists && !dead && !ridden && !attached && distance > LeftBehindM;

        /// <summary>Where it goes, from the player: a few metres behind them and a little to the side (game heading in
        /// degrees: 0 faces +Y, turning left as it grows).</summary>
        public static (float dx, float dy) Spot(float headingDeg)
        {
            double h = headingDeg * Math.PI / 180.0;
            float fx = (float)-Math.Sin(h), fy = (float)Math.Cos(h);   // forward
            float rx = fy, ry = -fx;                                    // right
            return (-fx * BackM + rx * SideM, -fy * BackM + ry * SideM);
        }
    }
}
