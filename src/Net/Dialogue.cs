// Story dialogue heard by guests ([Gameplay] Dialogue; game side: src/Mod/Dialogues.cs). A story mission's talk (riding
// out with Dutch, the O'Driscoll nags) is the game's scripted conversations: the mission script names one by its root
// ("DST1_RIDE"), adds its speakers (the ped and the character name the lines are written for: "ARTHUR", "dutch") and
// starts it; the game picks the lines and plays them from those peds. Only the host's game runs the mission, so the
// host says which conversation plays, with whom and how far it has got, and each guest starts the same conversation
// in their own game with their copies as the speakers (the host's stand-in for the host's character). The words are
// the game's own lines, played by the guest's game: nothing is made up, and a conversation the host can't name isn't
// played at all.
// The Dialogue notice, broadcast by the host while a conversation plays (on every change, and every few seconds):
//   say <seq> <root> <line> run|pause      conversation number <seq> (a new one each time a root starts), its root,
//                                          the line the host's is on (0 first), and whether the mission paused it
//   who <name> <entity id>                 one per line: a speaker, as the host's NPC with that id (world packets)
//   who <name> @                           ... or the host himself
//   who <name> -                           ... or someone guests have no copy of (not shared): the host's stand-in
//                                          voices their lines, so the conversation doesn't stall on them (the idea is
//                                          Erekle2909's fork's; builds before it skip the line)
//   end <seq> <root> <line>                it's over (finished or stopped) at that line
// Older builds don't know the notice kind and ignore it. Pure: format, checks, the roots table, the speaker table
// reader and the guest's timing rules are tested without the game.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RDR2Coop.Net
{
    public sealed class DialogueMsg
    {
        public const int MaxSpeakers = 24, MaxLine = 999;
        public const int KeepAliveMs = 2000;   // resent this often unchanged (UDP: a lost one, or a guest arriving mid-way)
        public const int StaleMs = 7000;       // no word for this long: the host is gone, treat it as over
        public const ushort Host = 0;          // speaker id meaning the host's own character
        public const ushort NoCopy = ushort.MaxValue;   // speaker id meaning nobody guests have a copy of ("-")

        public int Seq, Line;
        public string Root;
        public bool Paused, End;
        public readonly List<KeyValuePair<string, ushort>> Speakers = new List<KeyValuePair<string, ushort>>();

        public string Write()
        {
            string head = string.Format(CultureInfo.InvariantCulture, End ? "end {0} {1} {2}" : "say {0} {1} {2} {3}", Seq, Root, Line, Paused ? "pause" : "run");
            if (End) return head;
            var sb = new StringBuilder(head);
            foreach (var s in Speakers.Take(MaxSpeakers))
            {
                string line = "\nwho " + s.Key + " " + (s.Value == Host ? "@" : s.Value == NoCopy ? "-" : s.Value.ToString(CultureInfo.InvariantCulture));
                if (sb.Length + line.Length > NoticeMsg.MaxBytes) break;
                sb.Append(line);
            }
            return sb.ToString();
        }

        /// <summary>Null for anything that isn't a well-formed notice.</summary>
        public static DialogueMsg Read(string text)
        {
            var lines = (text ?? "").Split('\n');
            var f = lines[0].Split(' ');
            bool end = f[0] == "end";
            if (!(end && f.Length == 4) && !(f[0] == "say" && f.Length == 5)) return null;
            if (!int.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out int seq) || seq <= 0) return null;
            if (!IsRoot(f[2])) return null;
            if (!int.TryParse(f[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int line) || line < (end ? -1 : 0) || line > MaxLine) return null;
            var m = new DialogueMsg { Seq = seq, Root = f[2], Line = line, End = end };
            if (end) return m;
            if (f[4] != "run" && f[4] != "pause") return null;
            m.Paused = f[4] == "pause";
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines.Skip(1))
            {
                var p = l.Split(' ');
                if (p.Length != 3 || p[0] != "who" || !IsName(p[1]) || m.Speakers.Count >= MaxSpeakers || names.Contains(p[1])) continue;
                if (p[2] == "@") m.Speakers.Add(new KeyValuePair<string, ushort>(p[1], Host));
                else if (p[2] == "-") m.Speakers.Add(new KeyValuePair<string, ushort>(p[1], NoCopy));
                else if (ushort.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id != 0 && id != NoCopy) m.Speakers.Add(new KeyValuePair<string, ushort>(p[1], id));
                else continue;
                names.Add(p[1]);
            }
            return m;
        }

        /// <summary>A conversation root as the scripts write them (the game hashes it, so case doesn't matter).</summary>
        public static bool IsRoot(string s) => s != null && s.Length >= 3 && s.Length <= 32 && s.All(Ident);
        /// <summary>A speaker's character name: a script text label, 23 characters at most.</summary>
        public static bool IsName(string s) => s != null && s.Length >= 1 && s.Length <= 23 && s.All(Ident);
        static bool Ident(char c) => c == '_' || c < 128 && char.IsLetterOrDigit(c);
    }

    // The conversations each story mission can start (made by tools/make-dialogue-roots.py: DialogueRootsData.cs).
    // A table line: "<script>|<prefix>:<rest>,<rest>...;<prefix>:..." where each root is prefix + rest
    // ("odriscolls1|DST1_:RIDE,SETOFF;DTS1_:STEEP" is DST1_RIDE, DST1_SETOFF and DTS1_STEEP).
    public static class DialogueRoots
    {
        static Dictionary<string, string[]> _all;

        /// <summary>The mission's roots, or null for a script the table doesn't know.</summary>
        public static string[] For(string script)
        {
            if (_all == null) _all = Parse(DialogueRootsData.Lines);
            return script != null && _all.TryGetValue(script, out var r) ? r : null;
        }

        public static IEnumerable<string> Scripts()
        {
            if (_all == null) _all = Parse(DialogueRootsData.Lines);
            return _all.Keys;
        }

        static Dictionary<string, List<string>> _blocksByRoot;

        /// <summary>The subtitle blocks to load for a root: the one its code names ("DST1_RIDE": DST1AUD), then those of
        /// every mission that can start it (DialogueRootsData.Blocks: odriscolls5's ODR5_ lines are in DST5AUD,
        /// mudtown3b's MUD3B_ ones in MUD6AUD). Checked against the game's subtitle keys, these two cover all but 6 of
        /// the table's roots that have subtitles; before, the code's block alone missed 410 of them.</summary>
        public static List<string> Blocks(string root)
        {
            if (_blocksByRoot == null) _blocksByRoot = IndexBlocks(DialogueRootsData.Lines, DialogueRootsData.Blocks);
            var list = new List<string>();
            string own = DialogueRules.TextBlock(root);
            if (own != null) list.Add(own);
            if (root != null && _blocksByRoot.TryGetValue(root, out var more))
                foreach (var b in more) if (!list.Contains(b)) list.Add(b);
            return list;
        }

        /// <summary>root -> the subtitle blocks of the missions that can start it ("mission|CODE,CODE" lines: CODE + "AUD").</summary>
        public static Dictionary<string, List<string>> IndexBlocks(IEnumerable<string> rootLines, IEnumerable<string> blockLines)
        {
            var byMission = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in blockLines)
            {
                int bar = line.IndexOf('|');
                if (bar <= 0) continue;
                var codes = line.Substring(bar + 1).Split(',').Where(c => c.Length > 0 && c.Length <= 12 && c.All(ch => ch < 128 && char.IsLetterOrDigit(ch)))
                    .Select(c => c.ToUpperInvariant() + "AUD").ToArray();
                if (codes.Length > 0) byMission[line.Substring(0, bar)] = codes;
            }
            var index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in Parse(rootLines))
            {
                if (!byMission.TryGetValue(kv.Key, out var codes)) continue;
                foreach (var root in kv.Value)
                {
                    if (!index.TryGetValue(root, out var l)) index[root] = l = new List<string>();
                    foreach (var c in codes) if (!l.Contains(c)) l.Add(c);
                }
            }
            return index;
        }

        public static Dictionary<string, string[]> Parse(IEnumerable<string> lines)
        {
            var all = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines)
            {
                int bar = line.IndexOf('|');
                if (bar <= 0) continue;
                var roots = new List<string>();
                foreach (var group in line.Substring(bar + 1).Split(';'))
                {
                    int colon = group.IndexOf(':');
                    if (colon < 0) continue;
                    string prefix = group.Substring(0, colon);
                    foreach (var rest in group.Substring(colon + 1).Split(','))
                        if (rest.Length > 0 && DialogueMsg.IsRoot(prefix + rest)) roots.Add(prefix + rest);
                }
                if (roots.Count > 0) all[line.Substring(0, bar)] = roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            return all;
        }
    }

    // Who speaks: the mission keeps its speakers in a table in its script statics, and adds all of them to every
    // conversation it starts. Seen in the decompiled 1491.50 scripts' shared dialogue code (odriscolls1, abigail2_1,
    // cornwall1): an array of 24 entries of 4 slots, { ped, character name (a 24-byte text label, 3 slots) }, after the
    // array's length slot (24), then the number in use. odriscolls1 keeps one at static 9506 (Local_4196.f_5310) and
    // a second for its banter. Found by that shape, so no per-mission offsets are needed.
    public static class SpeakerTable
    {
        public const int Entries = 24, Size = 1 + Entries * 4 + 1;

        /// <summary>The table starting at <paramref name="at"/> (its length slot): its speakers, or null when the
        /// slots there aren't one. Peds are as the script wrote them (they may have gone since).</summary>
        public static List<KeyValuePair<int, string>> Read(ulong[] mem, int at, int count)
        {
            count = Math.Min(count, mem?.Length ?? 0);
            if (at < 0 || at + Size > count || mem[at] != Entries) return null;   // the array's length: written whole, as Cutscenes' cast list
            int used = (int)(uint)mem[at + Size - 1];   // script numbers live in the lower half of a slot
            if (used < 1 || used > Entries) return null;
            var list = new List<KeyValuePair<int, string>>(used);
            for (int k = 0; k < used; k++)
            {
                int slot = at + 1 + 4 * k;
                string name = Text(mem, slot + 1, 3);
                if (!DialogueMsg.IsName(name)) return null;
                list.Add(new KeyValuePair<int, string>((int)(uint)mem[slot], name));
            }
            return list;
        }

        /// <summary>Every table in mem[0..count): where each starts.</summary>
        public static List<int> Find(ulong[] mem, int count)
        {
            var found = new List<int>();
            count = Math.Min(count, mem?.Length ?? 0);
            for (int i = 0; i + Size <= count; i++)
                if (mem[i] == Entries && Read(mem, i, count) != null) { found.Add(i); i += Size - 1; }
            return found;
        }

        /// <summary>A text label kept inline in script slots (8 bytes each), up to its first zero byte.</summary>
        public static string Text(ulong[] mem, int at, int slots)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < slots * 8 && at >= 0 && at + i / 8 < mem.Length; i++)
            {
                byte b = (byte)(mem[at + i / 8] >> (8 * (i % 8)));
                if (b == 0) break;
                sb.Append((char)b);
            }
            return sb.ToString();
        }
    }

    // The guest's timing: its conversation starts a little after the host's (the notice, then loading the lines).
    public static class DialogueRules
    {
        public const int EndGraceMs = 8000;   // after the host's ended: the most we let ours run on to finish its line
        public const int LagMs = 2500;        // one line behind the host for this long: skip ahead (less is just the start's delay)
        public const int HandOverMs = 2000;   // the host's next conversation waits at most this long for ours to finish its last line
        public const int TextWaitMs = 2500;   // loaded lines wait at most this long for their subtitles' block before playing anyway
        public const int CastWaitMs = 1500;   // a speaker's copy not here yet: waited for this long, then the host's stand-in speaks for them
        public const int LoadMs = 10000;      // lines that never load in this time: given up

        /// <summary>Skip to the next line when ours is behind the host's, once for each line the host moves to
        /// (the guest's line counter can lag a moment after a skip; skipping again would cut a line twice). One line
        /// behind is only the start's delay (the notice, loading): ours finishes that line unless it stays behind for
        /// LagMs (before, every line the host moved to cut ours short: "choppy"). Two or more behind skips at once.</summary>
        public static bool Skip(int ours, int host, int skippedFor, long behindMs) =>
            ours >= 0 && host > ours && host != skippedFor && (host - ours >= 2 || behindMs >= LagMs);

        /// <summary>The host started its next conversation while ours is still on the host's last line of the one before
        /// (we started late): let ours finish that line, for HandOverMs at most, instead of cutting it.</summary>
        public static bool LetFinish(bool hostEndedOurs, int ours, int hostLast, long waitedMs) =>
            hostEndedOurs && ours >= 0 && ours <= hostLast && waitedMs < HandOverMs;

        /// <summary>Loaded (preloaded, as the missions do) lines start once their subtitles are in too, or after TextWaitMs.</summary>
        public static bool ReadyToStart(bool linesLoaded, bool textLoaded, long loadingMs) =>
            linesLoaded && (textLoaded || loadingMs >= TextWaitMs);

        /// <summary>Wait before making the conversation: for the host's stand-in while the host speaks in it (the notice
        /// stays fresh: it's there after a cutscene or a move), and briefly for copies of the others.</summary>
        public static bool WaitForCast(bool hostSpeaks, bool standInHere, int copiesMissing, long sinceNoticeMs) =>
            hostSpeaks && !standInHere || copiesMissing > 0 && sinceNoticeMs < CastWaitMs;

        /// <summary>After the host's conversation ended at hostLast: stop ours once it moves past that line (the host
        /// never said the rest), or after the grace (it hangs on, or the host's was cut short mid-line).</summary>
        public static bool StopAfterEnd(int ours, int hostLast, long sinceEndMs) => ours > hostLast || sinceEndMs >= EndGraceMs;

        /// <summary>The mission's subtitle block for a root: its code before the first '_' plus "AUD" ("DST1AUD"),
        /// which the mission script loads for its own subtitles. Null when the root has no code.</summary>
        public static string TextBlock(string root)
        {
            int cut = root?.IndexOf('_') ?? -1;
            return cut <= 0 ? null : root.Substring(0, cut).ToUpperInvariant() + "AUD";
        }
    }
}
