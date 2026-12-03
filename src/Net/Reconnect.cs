// A dropped guest's view while the link tries again (community build). ServerLink already rejoins by itself after a
// drop (it keeps saying Hello every second until the host's server answers); this is only what the player sees
// meanwhile: a line that counts up ("reconnecting to Ann... (12 s)"), a calmer one after a minute (their game may have
// closed), and "back with Ann" when the link is in again, instead of the plain "connected" of a first join.
// A refusal (wrong password, full game, another version) isn't retried, so it shows nothing here. Pure: tested.
namespace RDR2Coop.Net
{
    public sealed class ReconnectWatch
    {
        public const int LongMs = 60_000;

        long _since = -1;
        string _host = "";

        public bool Waiting => _since >= 0;

        /// <summary>The link dropped. reason: as ServerLink says it; host: who we were with ("" or null: not known).</summary>
        public void Lost(string reason, string host, long now)
        {
            if (reason != null && reason.StartsWith("refused")) { _since = -1; return; }
            if (_since >= 0) return;   // already waiting: the first drop's clock and host stay
            _since = now;
            _host = Clean(host);
        }

        /// <summary>The line to keep on screen while waiting (null: not waiting).</summary>
        public string Line(long now)
        {
            if (_since < 0) return null;
            long ms = now - _since;
            if (ms < 0) ms = 0;
            string who = _host.Length > 0 ? _host : "the host";
            if (ms < LongMs) return $"Co-op: reconnecting to {who}... ({ms / 1000} s)";
            return $"Co-op: still trying to reach {who} ({ms / 60_000} min). Their game may have closed; it keeps trying while yours runs.";
        }

        /// <summary>The link is in again: what to say (null: this was a first join, not a reconnect).</summary>
        public string Back()
        {
            if (_since < 0) return null;
            _since = -1;
            return _host.Length > 0 ? $"Co-op: back with {_host}" : "Co-op: reconnected";
        }

        public void Cancel() => _since = -1;

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var t = new System.Text.StringBuilder();
            foreach (char c in s) if (!char.IsControl(c) && t.Length < 32) t.Append(c);
            return t.ToString().Trim();
        }
    }
}
