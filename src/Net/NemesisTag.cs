// The full enRage tag over a copy of one of the host's named people ([Gameplay] GuestNemesisTraits):
// the names already reach guests (notice kind Names, "id=name"); this adds, per copy, a tag (whose
// nemesis he is, his rank) and the traits enRage gave him, as notice kind NemesisTags:
//   <id>=<tag>|<trait>,<trait>...     one line per person, the whole notice under NoticeMsg.MaxBytes
// Older builds ignore the kind and keep showing the bare name.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RDR2Coop.Net
{
    public static class NemesisTag
    {
        public const int MaxTag = 64, MaxTrait = 24, MaxTraits = 6, MaxLine = 110;

        public struct Entry
        {
            public string Tag;        // "Nemesis of Bob, rank 3"; "" when none
            public string[] Traits;   // never null
        }

        /// <summary>A part as it may travel: no ~codes~, markup, separators (commas only in a tag) or line breaks, cut to max.</summary>
        public static string Clean(string s, int max, bool commas = false)
        {
            s = Regex.Replace(s ?? "", "~[^~]*~", "");
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c == '\n' || c == '\r' || c == '|' || (c == ',' && !commas) || c == '=' || c == '~' || c == '<' || c == '>' || char.IsControl(c) ? ' ' : c);
            s = Regex.Replace(sb.ToString(), @"\s{2,}", " ").Trim();
            return s.Length > max ? s.Substring(0, max).TrimEnd() : s;
        }

        /// <summary>The notice text: one line per person with a tag or a trait, stopping before NoticeMsg.MaxBytes.</summary>
        public static string Encode(IEnumerable<KeyValuePair<ushort, Entry>> people)
        {
            var sb = new StringBuilder();
            int bytes = 0;
            foreach (var kv in people)
            {
                string tag = Clean(kv.Value.Tag, MaxTag, true);
                var traits = (kv.Value.Traits ?? new string[0]).Select(t => Clean(t, MaxTrait)).Where(t => t.Length > 0).Distinct().Take(MaxTraits).ToArray();
                if (tag.Length == 0 && traits.Length == 0) continue;
                string line = kv.Key.ToString(CultureInfo.InvariantCulture) + "=" + tag + "|" + string.Join(",", traits);
                int n = Encoding.UTF8.GetByteCount(line) + (sb.Length > 0 ? 1 : 0);
                if (bytes + n > NoticeMsg.MaxBytes) break;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
                bytes += n;
            }
            return sb.ToString();
        }

        /// <summary>Reads the notice; bad lines are skipped, the first line for an id wins.</summary>
        public static Dictionary<ushort, Entry> Parse(string text)
        {
            var d = new Dictionary<ushort, Entry>();
            foreach (var l in (text ?? "").Split('\n'))
            {
                int eq = l.IndexOf('=');
                if (eq <= 0 || !ushort.TryParse(l.Substring(0, eq), NumberStyles.None, CultureInfo.InvariantCulture, out ushort id) || d.ContainsKey(id)) continue;
                string rest = l.Substring(eq + 1);
                int bar = rest.IndexOf('|');
                string tag = Clean(bar < 0 ? rest : rest.Substring(0, bar), MaxTag, true);
                var traits = bar < 0 ? new string[0]
                    : rest.Substring(bar + 1).Split(',').Select(t => Clean(t, MaxTrait)).Where(t => t.Length > 0).Take(MaxTraits).ToArray();
                if (tag.Length > 0 || traits.Length > 0) d[id] = new Entry { Tag = tag, Traits = traits };
            }
            return d;
        }

        /// <summary>The line under the name: "tag - trait, trait", cut to MaxLine.</summary>
        public static string Line(Entry e)
        {
            string traits = string.Join(", ", e.Traits ?? new string[0]);
            string s = string.IsNullOrEmpty(e.Tag) ? traits : traits.Length == 0 ? e.Tag : e.Tag + " - " + traits;
            return s.Length > MaxLine ? s.Substring(0, MaxLine - 3).TrimEnd() + "..." : s;
        }

        /// <summary>A rank in one of enRage's lines ("RANK 3", "(rank 3)"), or 0.</summary>
        public static int RankIn(string line)
        {
            var m = Regex.Match(line ?? "", @"\brank\s*:?\s*(\d{1,3})\b", RegexOptions.IgnoreCase);
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }

        /// <summary>
        /// The tag for a named person from each player's nemesis list (enRage's own F11 lines, per player): whose
        /// nemesis he is and his rank, or "" when he's on nobody's list. A name is matched whole, ignoring case.
        /// </summary>
        public static string TagFor(string name, IEnumerable<KeyValuePair<string, string[]>> listsByPlayer)
        {
            name = Clean(name, 64);
            if (name.Length < 3 || listsByPlayer == null) return "";
            var whole = new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(name) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase);
            var players = new List<string>();
            int rank = 0;
            foreach (var kv in listsByPlayer)
            {
                var hit = (kv.Value ?? new string[0]).FirstOrDefault(l => l != null && whole.IsMatch(l));
                if (hit == null) continue;
                players.Add(Clean(kv.Key, 32));
                rank = Math.Max(rank, RankIn(hit));
            }
            if (players.Count == 0) return "";
            string tag = "Nemesis of " + string.Join(" & ", players);
            return rank > 0 ? tag + ", rank " + rank.ToString(CultureInfo.InvariantCulture) : tag;
        }
    }
}
