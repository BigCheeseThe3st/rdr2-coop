// Team votes (community build, [Gameplay] SkipVote and ChoiceVote): the story mission runs only in the host's game, so
// two of its moments used to be the host's alone: skipping a story cutscene everyone is watching, and the mission's
// choices (how Arthur answers, take the lead or send the gang, choke or spare). Now everyone in the mission party votes
// and the host's game acts on the result. This file is the counting and the wire, pure so it can be tested; the game
// side (reading the prompts, blocking the host's keys, making the choice) is src/Mod/TeamVotes.cs.
//
// Rules (15 s, a player who doesn't answer abstains; older builds never answer, so they abstain too):
//   skip    passes when more players say skip than watch. A tie watches (nobody is made to miss a scene they
//           want to see). Two players: both say skip, or the other doesn't object within 15 s.
//   choice  the option with the most votes wins. A tie goes to the host's vote if the host voted for one of the
//           tied options, else to the first of them (the mission's own order). Nobody voted: no result, the host
//           picks alone as before.
// Either ends early as soon as the remaining voters can't change the outcome.
//
// Wire: NoticeKind.TeamVote (48), lines of text; older builds ignore the kind, newer ones ignore words they don't know.
//   ask skip                                       a guest wants to skip (to the host)
//   deny skip [watch]                              the host's cutscene can't be skipped now, or the team just chose to
//                                                  watch it (to that guest)
//   open <id> <kind> <by> <leftMs> <counts> <voted> <eligible>\n<option>...   the host's vote, every 2 s while it's open
//   ballot <id> <option>                           a vote (to the host, sent twice)
//   result <id> <winner> <how> <counts> <kind>\n<option>...                  it's over (to everyone, sent twice)
// kind: skip or choice; counts: c0,c1,... ; voted and eligible: player ids a,b,... or "-" ; winner: option index or
// -1 (no result); how: votes, time, gone (what it was about went away) or nobody (nobody voted).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RDR2Coop.Net
{
    public enum VoteKind : byte { Skip, Choice }

    /// <summary>How a vote ended: Open while it runs.</summary>
    public enum VoteEnd : byte { Open, Votes, Time, Gone, Nobody }

    public sealed class TeamVote
    {
        public const int DurationMs = 15000;
        public const int MaxOptions = 4;
        public const int Skip = 0, Watch = 1;   // a skip vote's two options

        public readonly int Id;
        public readonly VoteKind Kind;
        public readonly byte By, Host;
        public readonly string[] Options;
        public readonly long OpenedMs;
        readonly HashSet<byte> _eligible;
        readonly Dictionary<byte, int> _ballots = new Dictionary<byte, int>();

        public VoteEnd End { get; private set; }
        public int Winner { get; private set; } = -1;
        public bool Done => End != VoteEnd.Open;

        public TeamVote(int id, VoteKind kind, byte by, byte host, IList<string> options, IEnumerable<byte> eligible, long now)
        {
            Id = id; Kind = kind; By = by; Host = host; OpenedMs = now;
            Options = kind == VoteKind.Skip ? new[] { "Skip", "Watch" } : options.Take(MaxOptions).Select(Clean).ToArray();
            _eligible = new HashSet<byte>(eligible);
        }

        /// <summary>A player's vote (a later one replaces theirs). False: not a voter here, no such option, or over.</summary>
        public bool Cast(byte from, int option)
        {
            if (Done || !_eligible.Contains(from) || option < 0 || option >= Options.Length) return false;
            _ballots[from] = option;
            return true;
        }

        /// <summary>Who may vote now (the host and the mission party): a player who left takes their vote with them.</summary>
        public void SetEligible(IEnumerable<byte> ids)
        {
            _eligible.Clear();
            foreach (var id in ids) _eligible.Add(id);
            foreach (var id in _ballots.Keys.Where(k => !_eligible.Contains(k)).ToList()) _ballots.Remove(id);
        }

        public int[] Counts
        {
            get
            {
                var c = new int[Options.Length];
                foreach (int o in _ballots.Values) c[o]++;
                return c;
            }
        }

        public int BallotOf(byte id) => _ballots.TryGetValue(id, out int o) ? o : -1;
        public List<byte> Voted => _ballots.Keys.OrderBy(k => k).ToList();
        public List<byte> Eligible => _eligible.OrderBy(k => k).ToList();
        public long LeftMs(long now) => Math.Max(0, DurationMs - (now - OpenedMs));

        /// <summary>Each tick: true once, when it has just ended (End and Winner say how).</summary>
        public bool Tick(long now)
        {
            if (Done) return false;
            bool final = now - OpenedMs >= DurationMs;
            int remaining = Math.Max(0, _eligible.Count - _ballots.Count);
            int w = Decide(Kind, Counts, remaining, BallotOf(Host), final, out bool settled);
            if (!settled) return false;
            Winner = w;
            End = w < 0 ? VoteEnd.Nobody : remaining == 0 || !final ? VoteEnd.Votes : VoteEnd.Time;
            return true;
        }

        /// <summary>What the vote was about went away (the cutscene ended, the mission took the prompts down).</summary>
        public void Cancel() { if (!Done) { End = VoteEnd.Gone; Winner = -1; } }

        /// <summary>The rules. remaining: eligible players who haven't voted. hostBallot: the host's option or -1. final:
        /// the time is up. settled: the outcome can't change any more. Returns the winning option, -1 for none.</summary>
        public static int Decide(VoteKind kind, int[] counts, int remaining, int hostBallot, bool final, out bool settled)
        {
            if (final) remaining = 0;
            if (kind == VoteKind.Skip)
            {
                int yes = counts[Skip], no = counts[Watch];
                if (yes > no + remaining) { settled = true; return Skip; }
                if (yes + remaining <= no) { settled = true; return Watch; }   // a tie watches
                settled = false;
                return -1;
            }
            int total = counts.Sum();
            if (total == 0) { settled = remaining == 0; return -1; }
            int best = counts.Max();
            var tied = Enumerable.Range(0, counts.Length).Where(i => counts[i] == best).ToList();
            int leader = tied.Contains(hostBallot) ? hostBallot : tied[0];
            int second = Enumerable.Range(0, counts.Length).Where(i => i != leader).Select(i => counts[i]).DefaultIfEmpty(0).Max();
            settled = remaining == 0 || counts[leader] > second + remaining;
            return settled ? leader : -1;
        }

        /// <summary>An option's text as it may travel: one line, at most 48 characters, never empty.</summary>
        public static string Clean(string s)
        {
            s = new string((s ?? "").Where(c => c != '\n' && c != '\r' && c != '\t').ToArray()).Trim();
            if (s.Length > 48) s = s.Substring(0, 48);
            return s.Length == 0 ? "?" : s;
        }
    }

    public sealed class VoteMsg
    {
        public const string Ask = "ask", Deny = "deny", Open = "open", Ballot = "ballot", Result = "result";
        static readonly string[] Ends = { "open", "votes", "time", "gone", "nobody" };

        public string Word;
        public int Id;
        public VoteKind Kind;
        public byte By;
        public int LeftMs;
        public int Option = -1;            // ballot: the vote; result: the winner (-1 none)
        public VoteEnd End;
        public int[] Counts = new int[0];
        public byte[] Voted = new byte[0], Eligible = new byte[0];
        public string[] Options = new string[0];
        public bool Watching;              // deny: the team just chose to watch this cutscene

        public static VoteMsg AskSkip() => new VoteMsg { Word = Ask, Kind = VoteKind.Skip };
        public static VoteMsg DenySkip(bool watching) => new VoteMsg { Word = Deny, Kind = VoteKind.Skip, Watching = watching };
        public static VoteMsg BallotFor(int id, int option) => new VoteMsg { Word = Ballot, Id = id, Option = option };

        public static VoteMsg OpenOf(TeamVote v, long now) => new VoteMsg
        {
            Word = Open, Id = v.Id, Kind = v.Kind, By = v.By, LeftMs = (int)v.LeftMs(now), Counts = v.Counts,
            Voted = v.Voted.ToArray(), Eligible = v.Eligible.ToArray(), Options = v.Options,
        };

        public static VoteMsg ResultOf(TeamVote v) => new VoteMsg
        {
            Word = Result, Id = v.Id, Kind = v.Kind, By = v.By, Option = v.Winner, End = v.End, Counts = v.Counts, Options = v.Options,
        };

        public string Write()
        {
            var inv = CultureInfo.InvariantCulture;
            switch (Word)
            {
                case Ask: return "ask skip";
                case Deny: return Watching ? "deny skip watch" : "deny skip";
                case Ballot: return $"ballot {Id.ToString(inv)} {Option.ToString(inv)}";
                case Open:
                    return $"open {Id.ToString(inv)} {KindWord(Kind)} {By.ToString(inv)} {LeftMs.ToString(inv)} {Ints(Counts)} {Ids(Voted)} {Ids(Eligible)}" + Lines(Options);
                case Result:
                    return $"result {Id.ToString(inv)} {Option.ToString(inv)} {Ends[(int)End]} {Ints(Counts)} {KindWord(Kind)}" + Lines(Options);
            }
            return "";
        }

        /// <summary>Null for anything that isn't a well-formed message (fields after these are left for newer builds).</summary>
        public static VoteMsg Read(string text)
        {
            var lines = (text ?? "").Split('\n');
            var f = lines[0].Trim().Split(' ');
            var m = new VoteMsg { Word = f[0] };
            switch (f[0])
            {
                case Ask: case Deny:
                    m.Watching = f.Length >= 3 && f[2] == "watch";
                    return f.Length >= 2 && f[1] == "skip" ? m : null;
                case Ballot:
                    if (f.Length < 3 || !Int(f[1], out m.Id) || !Int(f[2], out m.Option) || m.Option < 0 || m.Option >= TeamVote.MaxOptions) return null;
                    return m;
                case Open:
                    if (f.Length < 8 || !Int(f[1], out m.Id) || !KindOf(f[2], out m.Kind) || !byte.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out m.By)
                        || !Int(f[4], out m.LeftMs) || m.LeftMs < 0 || m.LeftMs > TeamVote.DurationMs
                        || !ReadInts(f[5], out m.Counts) || !ReadIds(f[6], out m.Voted) || !ReadIds(f[7], out m.Eligible)) return null;
                    break;
                case Result:
                    if (f.Length < 6 || !Int(f[1], out m.Id) || !Int(f[2], out m.Option) || m.Option < -1 || m.Option >= TeamVote.MaxOptions) return null;
                    int e = Array.IndexOf(Ends, f[3]);
                    if (e <= 0 || !ReadInts(f[4], out m.Counts) || !KindOf(f[5], out m.Kind)) return null;
                    m.End = (VoteEnd)e;
                    break;
                default: return null;
            }
            m.Options = lines.Skip(1).Take(TeamVote.MaxOptions).Select(TeamVote.Clean).ToArray();
            int n = m.Kind == VoteKind.Skip ? 2 : m.Options.Length;
            if (m.Kind == VoteKind.Skip && m.Options.Length != 2) return null;
            if (n < 2 || m.Counts.Length != n || m.Option >= n) return null;
            return m;
        }

        static string KindWord(VoteKind k) => k == VoteKind.Skip ? "skip" : "choice";
        static bool KindOf(string s, out VoteKind k) { k = s == "choice" ? VoteKind.Choice : VoteKind.Skip; return s == "skip" || s == "choice"; }
        static bool Int(string s, out int v) => int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v);
        static string Ints(int[] v) => v.Length == 0 ? "-" : string.Join(",", v.Select(x => x.ToString(CultureInfo.InvariantCulture)));
        static string Ids(byte[] v) => v.Length == 0 ? "-" : string.Join(",", v.Select(x => x.ToString(CultureInfo.InvariantCulture)));
        static string Lines(string[] options)
        {
            var sb = new StringBuilder();
            foreach (var o in options) sb.Append('\n').Append(TeamVote.Clean(o));
            return sb.ToString();
        }

        static bool ReadInts(string s, out int[] v)
        {
            v = new int[0];
            if (s == "-") return true;
            var parts = s.Split(',');
            if (parts.Length > TeamVote.MaxOptions) return false;
            v = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out v[i]) || v[i] > 255) return false;
            return true;
        }

        static bool ReadIds(string s, out byte[] v)
        {
            v = new byte[0];
            if (s == "-") return true;
            var parts = s.Split(',');
            if (parts.Length > 64) return false;
            v = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out v[i])) return false;
            return true;
        }
    }
}
