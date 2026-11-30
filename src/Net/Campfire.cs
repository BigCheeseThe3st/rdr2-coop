// Player campfires synced between partners (#19): when a player sets up a wilderness
// campfire, their game broadcasts its position and heading as a Campfire notice
// ("set x y z h" or "clear") so partners see the lit campfire prop in their world.
// Pure .NET so it can be unit-tested; the game side is src/Mod/Campfires.cs.
using System;
using System.Globalization;

namespace RDR2Coop.Net
{
    public struct CampfireMsg
    {
        public bool Clear;
        public Vec3 Position;
        public float Heading;

        public const string ClearText = "clear";
        public const float MaxFromPlayer = 30f;   // sender must be near the campfire they claim
        public const float ShowWithin = 250f;     // further off: outside our loaded area
        public const int RepeatMs = 5000;         // re-sent while active for late joiners
        public const int StaleMs = 20000;         // removed if the sender stops refreshing
        const float WorldLimit = 20000f;

        // Lit campfire prop spawned on partners' screens, and models recognised when a player sets up camp.
        public const string DefaultModel = "p_campfire02x";
        public static readonly string[] KnownModels =
        {
            "p_campfire02x", "p_campfire01x", "p_campfire03x", "p_campfire04x", "p_campfire05x",
            "p_campfire02x_script", "p_campfire02x_dynamic", "p_campfire02x_combo",
            "p_campfire01x_script", "p_campfire03x_script", "p_campfire05x_script",
            "p_campfirecombined01x", "p_campfirecombined02x", "p_campfirecombined03x", "p_campfirecombined04x",
        };

        public static string Write(Vec3 at, float heading)
        {
            float h = ((heading % 360f) + 360f) % 360f;
            return string.Format(CultureInfo.InvariantCulture, "set {0:0.00} {1:0.00} {2:0.00} {3:0.0}", at.X, at.Y, at.Z, h);
        }

        public static bool Read(string text, out CampfireMsg msg)
        {
            msg = default(CampfireMsg);
            var f = (text ?? "").Trim().Split(' ');
            if (f.Length == 1 && f[0] == ClearText) { msg.Clear = true; return true; }
            if (f.Length < 5 || f[0] != "set") return false;
            if (!Coord(f[1], out float x) || !Coord(f[2], out float y) || !Coord(f[3], out float z)) return false;
            if (!float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float h) || float.IsNaN(h) || float.IsInfinity(h)) return false;
            msg = new CampfireMsg { Position = new Vec3(x, y, z), Heading = ((h % 360f) + 360f) % 360f };
            return true;
        }

        public static bool WithinRange(Vec3 senderPos, Vec3 firePos) =>
            Vec3.Distance(senderPos, firePos) <= MaxFromPlayer;

        public static bool NearEnoughToShow(Vec3 myPos, Vec3 firePos) =>
            Vec3.Distance(myPos, firePos) <= ShowWithin;

        static bool Coord(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) <= WorldLimit;
    }
}
