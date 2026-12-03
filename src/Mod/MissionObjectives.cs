// The host's mission objectives on guests' maps ([Gameplay] GuestObjectives; from Erekle2909's fork, the notice and
// table: src/Net/Objective.cs). Host: once a second while a story mission runs (or a story rcm_* one) and someone else
// is here, reads the script statics the mission keeps its objective markers in, asks the game whether each is a marker
// and where (DOES_BLIP_EXIST / GET_BLIP_COORDS: what the mission itself asks of those same values) and sends the places
// when they change, and every 5 s. Guest with the host: a yellow "<host>'s objective" marker on our map for each place,
// and Waypoints draws our GPS route to the nearest (Objectives.Route). The markers go when the host's mission has none,
// ends, or stops telling us. Between missions the start markers are MissionAssist's (src/Net/MissionMarkers.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionObjectives
    {
        const string Style = "BLIP_STYLE_OBJECTIVE";

        /// <summary>Guest: the host's objective places we show (empty when none): Waypoints routes to the nearest.</summary>
        public static IList<Vec3> Goals => _shown;
        static readonly List<Vec3> _shown = new List<Vec3>();

        // Host
        long _lastMs = -Objectives.SendEveryMs, _sentMs;
        string _sent = "", _mission;
        List<Vec3> _sentGoals = new List<Vec3>();
        ulong[] _buf = new ulong[0];
        readonly HashSet<string> _noTable = new HashSet<string>(), _why = new HashSet<string>();
        string _raw = "";

        // Guest
        List<Vec3> _last = new List<Vec3>();
        long _lastAtMs = -Objectives.StaleMs;
        readonly List<int> _blips = new List<int>();

        /// <summary>Host side, every tick. mission: the story (or story rcm_*) mission running here, null for none.</summary>
        public void HostTick(ServerLink link, string mission, long now)
        {
            if (now - _lastMs < Objectives.SendEveryMs) return;
            _lastMs = now;
            if (_shown.Count > 0) Clear();   // we were a guest a moment ago
            var goals = new List<Vec3>();
            if (Sync.GuestObjectives && link.Roster.Count >= 2 && mission != null) goals = Read(mission);
            if (mission != _mission) { _mission = mission; if (mission != null) CoopScript.Log($"objectives: {mission} keeps its markers in {Objectives.Slots(mission).Length} slots"); }
            string text = Objectives.Encode(goals);
            if (text == _sent && (text.Length == 0 || now - _sentMs < Objectives.ResendMs)) return;
            if (Objectives.Changed(_sentGoals, goals)) CoopScript.Log(goals.Count == 0 ? "objectives: none now" : $"objectives: {mission}: {string.Join("; ", goals)}");
            _sentGoals = goals;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Objective, text);
            if (text.Length == 0) link.SendNotice(Protocol.Broadcast, NoticeKind.Objective, text);   // the last word, twice
            _sent = text; _sentMs = now;
        }

        List<Vec3> Read(string mission)
        {
            var found = new List<Vec3>();
            var slots = Objectives.Slots(mission);
            if (slots.Length == 0)
            {
                if (_noTable.Add(mission)) CoopScript.Log($"objectives: no marker slots known for {mission}: guests follow the host there");
                return found;
            }
            if (!ScriptMemory.Check(ScriptMemory.GameDir())) { Why(mission, "the script memory reader isn't ready"); return found; }
            uint hash = MISC.GET_HASH_KEY(mission);
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) { Why(mission, "its script thread wasn't found"); return found; }
            int first = slots[0].Index, last = slots[slots.Length - 1].Index, limit = sp > 0 && sp <= size ? sp : size;
            if (last >= limit) { Why(mission, $"its statics end before slot {last} (size {size}, stack at {sp}): the table doesn't fit this game"); return found; }
            int count = last - first + 1;
            if (_buf.Length < count) _buf = new ulong[count];
            for (int at = 0; at < count; at += 16384)
                if (ScriptMemory.Read(hash, first + at, _buf, at, Math.Min(16384, count - at)) <= 0) { Why(mission, "its statics couldn't be read"); return found; }
            var raw = new List<string>();
            foreach (var s in slots)
            {
                ulong v = _buf[s.Index - first];
                int b = MissionMap.Handle(v);
                bool exists = b != 0 && !Blips.Mine.Contains(b) && MAP.DOES_BLIP_EXIST(b);
                bool attached = exists && MAP._IS_BLIP_ATTACHED_TO_ANY_ENTITY(b);
                if (v != 0) raw.Add($"{s.Index}={v:X}" + (exists ? (attached ? " (on someone)" : " (a place)") : ""));
                if (!exists) continue;
                if (s.OffEntitiesOnly && attached) continue;   // an enemy's, a friend's or the wagon's marker
                found.Add(CoopScript.ToNet(MAP.GET_BLIP_COORDS(b)));
            }
            // What the slots hold, when it changes (a few times a mission): shows a slot that holds something the table
            // didn't expect, or a mission that keeps its markers elsewhere.
            string rawText = string.Join(" ", raw.Take(24)) + (raw.Count > 24 ? $" (+{raw.Count - 24})" : "");
            if (rawText != _raw) { _raw = rawText; CoopScript.Log($"objectives: {mission} slots: {(rawText.Length == 0 ? "all empty" : rawText)}, {found.Count} marker(s)"); }
            return Objectives.Pick(found, CoopScript.ToNet(Peds.Position(PLAYER.PLAYER_PED_ID())));
        }

        // Why a mission's markers weren't read: once a mission and reason.
        void Why(string mission, string why)
        {
            if (_why.Add(mission + why)) CoopScript.Log($"objectives: can't read {mission}'s markers: {why}");
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId || link.IAmHost) return;
            var goals = Objectives.Decode(text);
            if (goals == null) return;
            _last = goals; _lastAtMs = now;
        }

        /// <summary>Guest side, every tick. withHost: we go with the host into their missions (near or far).</summary>
        public void GuestTick(bool withHost, string hostName, long now)
        {
            var want = Sync.GuestObjectives && withHost && now - _lastAtMs < Objectives.StaleMs ? _last : new List<Vec3>();
            bool alive = _blips.All(b => MAP.DOES_BLIP_EXIST(b));
            if (alive && want.Count == _shown.Count && want.Zip(_shown, (a, b) => a.Equals(b)).All(x => x)) return;
            if (alive && want.Count > 0 && want.Count == _blips.Count && !Objectives.Changed(_shown, want))
            {
                for (int i = 0; i < want.Count; i++) MAP.SET_BLIP_COORDS(_blips[i], CoopScript.ToGame(want[i]));   // the same goals, moved a little
                _shown.Clear(); _shown.AddRange(want);
                return;
            }
            bool had = _shown.Count > 0;
            Clear();
            if (want.Count == 0) { if (had) CoopScript.Log("objectives: the host's are off our map"); return; }
            // Names come from strangers: no ~ < > (the game's text markup).
            string name = new string((hostName ?? "host").Where(c => c != '~' && c != '<' && c != '>').ToArray()) + "'s objective";
            foreach (var g in want)
            {
                int b = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY(Style), CoopScript.ToGame(g));
                if (b == 0) continue;
                MAP._SET_BLIP_NAME(b, name);
                Blips.Mine.Add(b);
                Blips.Note(b);
                _blips.Add(b);
                _shown.Add(g);
            }
            CoopScript.Log($"objectives: {name} on our map: {string.Join("; ", _shown)}");
        }

        /// <summary>Session over, the mod stopping, or we host now: our markers of the host's objectives go.</summary>
        public void Clear()
        {
            for (int i = 0; i < _blips.Count; i++) { int b = _blips[i]; Blips.Remove(ref b); }
            _blips.Clear();
            _shown.Clear();
        }

        /// <summary>The session is over or the mod stops: the markers go and the last host's goals are forgotten.</summary>
        public void Reset()
        {
            Clear();
            _last = new List<Vec3>();
            _lastAtMs = long.MinValue / 2;
            _sent = ""; _sentGoals = new List<Vec3>(); _mission = null;
        }
    }
}
