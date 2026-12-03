// Tells players when their co-op builds differ (community build). The protocol number only stops games that can't
// talk at all; two builds with the same protocol (community.5-test1 and -test2, say) join fine and then some features
// just don't happen, with nothing on screen to say why. Each game now says its build (the VERSION file) to everyone
// as NoticeKind.Build every 10 s while anyone else is here; a partner's differing build is said once, and a partner
// who has been playing 25 s without saying one has a build from before this (older builds ignore the notice).
// Pure: tested.
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    public sealed class BuildCheck
    {
        public const int SendEveryMs = 10_000, QuietAfterMs = 25_000, MaxLength = 64;

        readonly string _mine;
        readonly Dictionary<byte, string> _heard = new Dictionary<byte, string>();
        readonly Dictionary<byte, long> _activeSince = new Dictionary<byte, long>();
        readonly HashSet<string> _said = new HashSet<string>();
        long _sentMs = long.MinValue / 2;

        public BuildCheck(string mine) { _mine = Clean(mine); }

        public string Mine => _mine;

        /// <summary>Time to tell everyone our build (players: how many are in the session, us included).</summary>
        public bool SendDue(int players, long now)
        {
            if (players < 2 || now - _sentMs < SendEveryMs) return false;
            _sentMs = now;
            return true;
        }

        /// <summary>Someone joined: tell them at the next tick, not in up to 10 s.</summary>
        public void SendSoon() => _sentMs = long.MinValue / 2;

        /// <summary>A partner's build arrived. The line to say (null: the same as ours, or already said).</summary>
        public string Heard(byte id, string name, string build)
        {
            build = Clean(build);
            if (build.Length == 0) return null;
            _heard[id] = build;
            if (build == _mine || !_said.Add(id + "|" + build)) return null;
            return $"Co-op: {Who(name)} has {Short(build)}, you have {Short(_mine)}. Use the same build, or some things won't work.";
        }

        /// <summary>Every tick. others: the partners here, with whether their positions are arriving (a partner on a
        /// loading screen sends nothing, so their clock waits). Lines to say for partners whose build never came.</summary>
        public List<string> Tick(IEnumerable<(byte id, string name, bool active)> others, long now)
        {
            var said = new List<string>();
            var here = new HashSet<byte>();
            foreach (var (id, name, active) in others)
            {
                here.Add(id);
                if (_heard.ContainsKey(id)) continue;
                if (!active) { _activeSince.Remove(id); continue; }
                if (!_activeSince.TryGetValue(id, out long since)) { _activeSince[id] = now; continue; }
                if (now - since < QuietAfterMs || !_said.Add(id + "|old")) continue;
                said.Add($"Co-op: {Who(name)} has an older co-op build than yours ({Short(_mine)}). Use the same build, or some things won't work.");
            }
            foreach (byte gone in _heard.Keys.Concat(_activeSince.Keys).Where(i => !here.Contains(i)).ToList())
            {
                _heard.Remove(gone);
                _activeSince.Remove(gone);
                _said.RemoveWhere(k => k.StartsWith(gone + "|"));   // back later, maybe updated: checked again
            }
            return said;
        }

        public void Clear()
        {
            _heard.Clear(); _activeSince.Clear(); _said.Clear();
            _sentMs = long.MinValue / 2;
        }

        /// <summary>The part players know a build by: "community.5-test2" from "0.9.0-beta.8.8-community.5-test2".</summary>
        public static string Short(string build)
        {
            build = Clean(build);
            int i = build.IndexOf("community.");
            return i > 0 ? build.Substring(i) : build;
        }

        static string Who(string name) => string.IsNullOrEmpty(name) ? "a partner" : name;

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var t = new System.Text.StringBuilder();
            foreach (char c in s.Trim()) if (c > ' ' && c < 127 && c != '<' && c != '>' && t.Length < MaxLength) t.Append(c);
            return t.ToString();
        }
    }
}
