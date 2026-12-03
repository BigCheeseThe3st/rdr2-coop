// How long co-op keeps a player waiting (from the IceMunkz community build): every black screen of ours (the host's
// cutscene or loading, taking the host's story in) is timed into the log, and a summary goes in when the session ends,
// so the waits can be shortened from real numbers instead of guesses. Blips under MinMs (a cover fading in and out)
// aren't counted. Nothing on screen. Pure: tested.
namespace RDR2Coop.Net
{
    public sealed class WaitLog
    {
        public const int MinMs = 500;

        string _kind;
        long _since = -1;
        int _count;
        long _total, _longest;
        string _longestKind;

        /// <summary>Every tick: what we're waiting on now (null: nothing). A log line when a wait ends or changes.</summary>
        public string Sample(string kind, long now)
        {
            if (kind == _kind) return null;
            string line = null;
            if (_kind != null && _since >= 0)
            {
                long ms = now - _since;
                if (ms >= MinMs)
                {
                    _count++; _total += ms;
                    if (ms > _longest) { _longest = ms; _longestKind = _kind; }
                    line = $"wait: {_kind} took {ms / 1000.0:0.0} s";
                }
            }
            _kind = kind;
            _since = kind != null ? now : -1;
            return line;
        }

        /// <summary>The session's waits in one line (null: none), and a fresh count after it.</summary>
        public string Summary(long now)
        {
            string ending = Sample(null, now);   // a wait still running when the session ends counts too
            string s = _count == 0 ? null
                : $"waits this session: {_count} black screen(s), {_total / 1000.0:0.0} s in all, longest {_longest / 1000.0:0.0} s ({_longestKind})";
            _count = 0; _total = 0; _longest = 0; _longestKind = null;
            return ending == null ? s : s == null ? ending : ending + "; " + s;
        }
    }
}
