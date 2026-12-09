// Listening only (step 1 of sharing mission dialogue with guests): logs which conversation of a running mission
// plays and its line, so testers' logs show whether the game answers by name and how lines are timed. Changes
// nothing in play. Asks the game only while some conversation plays, a few names per tick, then follows the one
// it found. Reads no script memory (the running missions come from MissionRoles).
using System.Collections.Generic;
using RDR2Coop.Net;
using RDR2.Native;

namespace RDR2Coop.Mod
{
    sealed class DialogueListener
    {
        const int EveryMs = 100, PerTick = 40, QuietMs = 30000;
        long _lastMs, _unknownSaidMs = -QuietMs;
        string _script, _conv;   // the conversation we follow
        int _line = int.MinValue, _next;
        readonly List<(string script, string name)> _candidates = new List<(string, string)>();
        string _candidatesFor = "";
        bool _toldLoaded;

        public void Tick(long now)
        {
            if (now - _lastMs < EveryMs) return;
            _lastMs = now;
            if (_conv != null)
            {
                if (AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_conv))
                {
                    int line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(_conv);
                    if (line != _line) { _line = line; CoopScript.Log($"dialogue: {_script} {_conv} line {line}"); }
                    return;
                }
                CoopScript.Log($"dialogue: {_script} {_conv} ended");
                _conv = null;
            }
            if (!AUDIO._IS_ANY_CONVERSATION_PLAYING(false)) { _next = 0; return; }

            string key = string.Join(",", MissionRoles.Running);
            if (key != _candidatesFor)
            {
                _candidatesFor = key; _next = 0; _candidates.Clear();
                foreach (var s in MissionRoles.Running) foreach (var n in Dialogue.Names(s)) _candidates.Add((s, n));
                if (!_toldLoaded) { _toldLoaded = true; CoopScript.Log($"dialogue: listening (names for {Dialogue.Scripts} mission scripts)"); }
            }
            if (_candidates.Count == 0) { if (key.Length > 0) Unknown(now, key); return; }   // off missions: ambient chatter, nothing to say
            for (int i = 0; i < PerTick && _next < _candidates.Count; i++, _next++)
            {
                var (s, n) = _candidates[_next];
                if (!AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(n)) continue;
                _script = s; _conv = n; _line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(n);
                CoopScript.Log($"dialogue: {s} {n} started (line {_line}, found after checking {_next + 1} of {_candidates.Count} names)");
                _next = 0;
                return;
            }
            if (_next >= _candidates.Count) { _next = 0; Unknown(now, key); }
        }

        // Something talks that isn't a known conversation of the running missions (ambient speech, a script without names).
        void Unknown(long now, string running)
        {
            if (now - _unknownSaidMs < QuietMs) return;
            _unknownSaidMs = now;
            CoopScript.Log($"dialogue: a conversation plays that none of the names of [{running}] matches");
        }
    }
}
