// The mod's online services (room list, joining, relay credentials, beta logs) on the mod's own domain first, and on
// the old workers.dev addresses when the domain gives no answer: some internet providers block workers.dev, and a
// new domain could be blocked somewhere too. Both names reach the same Workers, so players on either meet the same
// list. One switch per address per session; old versions keep using workers.dev, which stays on.
using System;
using System.Net;

namespace RDR2Coop.Net
{
    public static class ListAddress
    {
        public const string Primary = "https://list.rdr2coop.com", Fallback = "https://rdr2coop-rooms.beese.workers.dev";
        public const string LogsPrimary = "https://logs.rdr2coop.com", LogsFallback = "https://rdr2coop-logs.beese.workers.dev";
        static volatile bool _list, _logs;   // true: this session gave up on the domain
        public static Action<string> Log;

        /// <summary>The address to use now for a URL on the domain (unchanged for anything else).</summary>
        public static string Map(string url)
        {
            if (url == null) return null;
            if (_list && url.StartsWith(Primary, StringComparison.OrdinalIgnoreCase)) return Fallback + url.Substring(Primary.Length);
            if (_logs && url.StartsWith(LogsPrimary, StringComparison.OrdinalIgnoreCase)) return LogsFallback + url.Substring(LogsPrimary.Length);
            return url;
        }

        /// <summary>A request to url got no answer at all (blocked, timed out, name not found, TLS cut). True when
        /// that was the domain, not yet given up: from now on Map gives the workers.dev address, so try once more.</summary>
        public static bool GiveUp(string url, Exception e)
        {
            if (url == null || (e is WebException w && w.Response != null)) return false;   // it answered: not blocked
            if (!_list && url.StartsWith(Primary, StringComparison.OrdinalIgnoreCase)) { _list = true; Tell(Primary, Fallback, e); return true; }
            if (!_logs && url.StartsWith(LogsPrimary, StringComparison.OrdinalIgnoreCase)) { _logs = true; Tell(LogsPrimary, LogsFallback, e); return true; }
            return false;
        }

        static void Tell(string from, string to, Exception e) =>
            Log?.Invoke($"online services: {from} gave no answer ({e.GetBaseException().Message}), using {to} this session");

        /// <summary>Tests only: back to the domain.</summary>
        public static void Reset() { _list = _logs = false; }
    }
}
