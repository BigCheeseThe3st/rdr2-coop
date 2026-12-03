// Partners' honor on their name tags ([Visuals] HonorOnTags): each game reads its own
// player's honor and sends it now and then (notice kind PlayerInfo, "honor=<value>"); the
// others show it after the name. Older builds ignore the notice.
//
// The value is the story's own honor number, g_savedGlobals.f_11095.f_35 (Global_11170 in
// the 1491.50 scripts, the same slot SoftsaveProbe logs); the game's scripts turn it into
// the 16 steps of the honor meter as Rank does (event_area_appleseed_stg4 func_1022, b1436,
// via Halen84/RDR3-Script-Global-Research).
using System;
using System.Globalization;

namespace RDR2Coop.Net
{
    public static class Honor
    {
        public const int MinRaw = -10000, MaxRaw = 10000;   // the game's own stays within about +-400; anything past this is junk
        public const int SendEveryMs = 10000;               // again every 10 s, so a partner who joins later gets it

        /// <summary>The honor meter's step, 1 (lowest) to 16 (highest), as the game's scripts work it out.</summary>
        public static int Rank(int raw)
        {
            if (raw <= -320) return 1;
            if (raw <= -280) return 2;
            if (raw <= -240) return 3;
            if (raw <= -200) return 4;
            if (raw <= -160) return 5;
            if (raw <= -120) return 6;
            if (raw <= -80) return 7;
            if (raw < 0) return 8;
            if (raw <= 40) return 9;
            if (raw >= 320) return 16;
            if (raw >= 280) return 15;
            if (raw >= 240) return 14;
            if (raw >= 200) return 13;
            if (raw >= 160) return 12;
            if (raw >= 120) return 11;
            if (raw >= 80) return 10;
            return 9;
        }

        /// <summary>A few words for a rank: the meter's two ends, either side, and the middle.</summary>
        public static string Label(int rank) =>
            rank >= 13 ? "High honor" : rank >= 10 ? "Good honor" : rank >= 8 ? "Neutral honor" : rank >= 5 ? "Poor honor" : "Low honor";

        /// <summary>The notice text for our honor.</summary>
        public static string Wire(int raw) => "honor=" + Clamp(raw).ToString(CultureInfo.InvariantCulture);

        /// <summary>Reads a PlayerInfo notice: false when it has no honor (a later build's other news) or a bad number.</summary>
        public static bool TryParse(string text, out int raw)
        {
            raw = 0;
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var part in text.Split('\n', ' '))
            {
                if (!part.StartsWith("honor=", StringComparison.Ordinal)) continue;
                if (!int.TryParse(part.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out raw)) return false;
                if (raw < MinRaw || raw > MaxRaw) { raw = 0; return false; }
                return true;
            }
            return false;
        }

        static int Clamp(int raw) => Math.Max(MinRaw, Math.Min(MaxRaw, raw));
    }
}
