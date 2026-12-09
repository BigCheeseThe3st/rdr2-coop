// Known story mission / stage IPL hashes synced from host to Joined guest while sharing a story world.
// Pure .NET (no game calls) so table validation, wire formatting/parsing, and diffs can be unit-tested in NetTests.
// Kept alongside MissionMap.cs / MissionMapData.cs so future chapters can add their mission IPL entries cleanly.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RDR2Coop.Net
{
    public struct MissionIplEntry
    {
        public readonly int Chapter;
        public readonly string Source;
        public readonly uint Hash;

        public MissionIplEntry(int chapter, string source, uint hash)
        {
            Chapter = chapter;
            Source = source;
            Hash = hash;
        }
    }

    public static class MissionIpls
    {
        public const int MaxPerNotice = 64;

        public static uint Joaat(string text)
        {
            uint h = 0;
            foreach (char c in text.ToLowerInvariant()) { h += c; h += h << 10; h ^= h >> 6; }
            h += h << 3; h ^= h >> 11; h += h << 15;
            return h;
        }

        // Verified against decompiled 1491.50 scripts (winter1.c, winter2.c, winter4.c, mudtown1.c, main.c:4892-5025).
        // Intentionally excludes WIN1_INTRO_CUTSCENE, -717025835, and WEATHERVOL_CHPT1_SNOWSTORM (managed by intro cullboxes/weather).
        public static readonly MissionIplEntry[] Entries =
        {
            // Chapter 1 missions
            new MissionIplEntry(0, "winter1", 0x13E8A477u),                       // 334010167: Adler Ranch shootout buildings (winter1.c:26305)
            new MissionIplEntry(0, "winter2", unchecked((uint)-78801135)),
            new MissionIplEntry(0, "winter2", Joaat("DIS_GRZ_00_DEAD_HORSE")),
            new MissionIplEntry(0, "winter4", Joaat("REG_HRT_00_WNT4_TRAIN_MILO")),
            new MissionIplEntry(0, "winter4", 1903595390u),
            new MissionIplEntry(0, "winter4", unchecked((uint)-24665995)),
            new MissionIplEntry(0, "winter4", 1634621556u),
            new MissionIplEntry(0, "mudtown1", 1948051928u),
            new MissionIplEntry(0, "mudtown1", 825179479u),
            new MissionIplEntry(0, "mudtown1", unchecked((uint)-855912354)),
            new MissionIplEntry(0, "mudtown1", unchecked((uint)-402976431)),

            // Chapter 1 Colter / Adler non-intro stage IPLs (main.c:4892-5025)
            new MissionIplEntry(0, "colter-stage", 474287981u),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-1670453688)),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-338553155)),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-1636879249)),
            new MissionIplEntry(0, "colter-stage", 1248111234u),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-323126593)),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-1316886711)),
            new MissionIplEntry(0, "colter-stage", 205214733u),
            new MissionIplEntry(0, "colter-stage", 867231253u),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-1306375743)),
            new MissionIplEntry(0, "colter-stage", unchecked((uint)-743781837)),
            new MissionIplEntry(0, "colter-stage", 2114706334u),
            new MissionIplEntry(0, "colter-stage", 847409839u),
        };

        public static readonly uint[] Known;
        static readonly HashSet<uint> KnownSet;

        static MissionIpls()
        {
            KnownSet = new HashSet<uint>();
            var list = new List<uint>(Entries.Length);
            for (int i = 0; i < Entries.Length; i++)
                if (KnownSet.Add(Entries[i].Hash)) list.Add(Entries[i].Hash);
            list.Sort();
            Known = list.ToArray();
        }

        public static bool IsKnown(uint hash) => KnownSet.Contains(hash);

        /// <summary>Formats active known IPL hashes as a compact NoticeKind.WorldShare line ("ipls" or "ipls h1 h2...").</summary>
        public static string FormatNotice(IEnumerable<uint> activeHashes)
        {
            if (activeHashes == null) return "ipls";
            var filtered = new SortedSet<uint>();
            foreach (uint h in activeHashes)
                if (IsKnown(h)) filtered.Add(h);
            if (filtered.Count == 0) return "ipls";
            var sb = new StringBuilder("ipls");
            int n = 0;
            foreach (uint h in filtered)
            {
                if (++n > MaxPerNotice) break;
                sb.Append(' ').Append(h.ToString("x8", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>Parses an "ipls ..." notice, keeping only known whitelisted mission IPL hashes.</summary>
        public static bool TryParseNotice(string text, out HashSet<uint> activeHashes)
        {
            activeHashes = null;
            if (string.IsNullOrEmpty(text)) return false;
            if (text == "ipls") { activeHashes = new HashSet<uint>(); return true; }
            if (!text.StartsWith("ipls ", StringComparison.Ordinal)) return false;
            var f = text.Split(' ');
            var parsed = new HashSet<uint>();
            for (int i = 1; i < f.Length; i++)
            {
                if (string.IsNullOrEmpty(f[i])) continue;
                if (!uint.TryParse(f[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint h)) return false;
                if (IsKnown(h) && parsed.Count < MaxPerNotice) parsed.Add(h);
            }
            activeHashes = parsed;
            return true;
        }

        /// <summary>Computes which known IPLs to request and which previously mod-requested IPLs to remove.</summary>
        public static void ComputeDiff(ICollection<uint> wanted, ICollection<uint> applied, List<uint> toRequest, List<uint> toRemove)
        {
            toRequest.Clear();
            toRemove.Clear();
            if (wanted != null)
            {
                foreach (uint h in wanted)
                    if (IsKnown(h) && (applied == null || !applied.Contains(h))) toRequest.Add(h);
            }
            if (applied != null)
            {
                foreach (uint h in applied)
                    if (wanted == null || !wanted.Contains(h)) toRemove.Add(h);
            }
        }
    }
}
