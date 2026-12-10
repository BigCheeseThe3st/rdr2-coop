// The host's mission objectives on guests' maps ([Gameplay] GuestObjectives; from IceMunkz PR #80 / Erekle2909's fork,
// notice & table: src/Net/Objective.cs). Host: while a story mission runs (or a story rcm_*) and someone else is
// here, reads the mission's proven blip statics (ObjectiveData.cs, including framework slot BASE+5303 verified across
// 75 story missions with 0 non-blip writes), extracts lower-half blip handles via MissionMap.Handle, checks
// DOES_BLIP_EXIST / GET_BLIP_COORDS, and broadcasts updates on change (and every 5 s for late joiners).
// Guest (in host's mission party): draws yellow "<host>'s objective" markers (plus optional radius area) and lets
// Waypoints draw the GPS route to the nearest (Objectives.Route). Everything clears when the mission or session ends.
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
        const string AreaStyle = "BLIP_STYLE_AREA";

        /// <summary>Guest: the host's objective places we show (empty when none): Waypoints routes to the nearest.</summary>
        public static IList<ObjectiveGoal> Goals => _shown;
        static readonly List<ObjectiveGoal> _shown = new List<ObjectiveGoal>();

        // Host
        long _lastMs = -Objectives.SendEveryMs, _sentMs;
        string _sent = "", _mission, _raw = "";
        List<ObjectiveGoal> _sentGoals = new List<ObjectiveGoal>();
        ulong[] _buf = new ulong[0];
        readonly HashSet<string> _noTable = new HashSet<string>(), _why = new HashSet<string>();
        bool _disabled;

        // Guest
        List<ObjectiveGoal> _last = new List<ObjectiveGoal>();
        long _lastAtMs = -Objectives.StaleMs;
        readonly GuestObjectiveHold _hold = new GuestObjectiveHold();
        bool _wasHolding;
        readonly List<int> _blips = new List<int>();
        readonly List<int> _areaBlips = new List<int>();

        /// <summary>Host side, every tick. mission: the story (or story rcm_*) mission running here, null for none.</summary>
        public void HostTick(ServerLink link, string mission, long now)
        {
            if (now - _lastMs < Objectives.SendEveryMs) return;
            _lastMs = now;
            if (_shown.Count > 0) Clear();   // we were a guest a moment ago
            var goals = new List<ObjectiveGoal>();
            if (Sync.GuestObjectives && !_disabled && link.Roster.Count >= 2 && mission != null) goals = Read(mission);
            if (mission != _mission)
            {
                _mission = mission;
                if (mission != null) CoopScript.Log($"objectives: {mission} keeps its markers in {Objectives.Slots(mission).Length} slots");
            }
            string text = Objectives.Encode(goals);
            if (text == _sent && (text.Length == 0 || now - _sentMs < Objectives.ResendMs)) return;
            if (Objectives.Changed(_sentGoals, goals))
                CoopScript.Log(goals.Count == 0 ? "objectives: none now" : $"objectives: {mission}: {string.Join("; ", goals)}");
            _sentGoals = goals;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Objective, text);
            if (text.Length == 0) link.SendNotice(Protocol.Broadcast, NoticeKind.Objective, text);   // the last word, twice
            _sent = text;
            _sentMs = now;
        }

        List<ObjectiveGoal> Read(string mission)
        {
            var found = new List<ObjectiveCandidate>();
            try
            {
                var slots = Objectives.Slots(mission);
                if (slots.Length == 0)
                {
                    if (_noTable.Add(mission)) CoopScript.Log($"objectives: no marker slots known for {mission}: guests follow the host there");
                    return new List<ObjectiveGoal>();
                }
                if (!ScriptMemory.Check(ScriptMemory.GameDir())) { Why(mission, "the script memory reader isn't ready"); return new List<ObjectiveGoal>(); }
                uint hash = MISC.GET_HASH_KEY(mission);
                if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) { Why(mission, "its script thread wasn't found"); return new List<ObjectiveGoal>(); }
                int first = slots[0].Index, last = slots[slots.Length - 1].Index, limit = sp > 0 && sp <= size ? sp : size;
                if (last >= limit) { Why(mission, $"its statics end before slot {last} (size {size}, stack at {sp}): the table doesn't fit this game"); return new List<ObjectiveGoal>(); }
                int count = last - first + 1;
                if (_buf.Length < count) _buf = new ulong[count];
                for (int at = 0; at < count; at += 16384)
                    if (ScriptMemory.Read(hash, first + at, _buf, at, Math.Min(16384, count - at)) <= 0) { Why(mission, "its statics couldn't be read"); return new List<ObjectiveGoal>(); }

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
                    found.Add(new ObjectiveCandidate(CoopScript.ToNet(MAP.GET_BLIP_COORDS(b)), 0f, attached));
                }
                string rawText = string.Join(" ", raw.Take(24)) + (raw.Count > 24 ? $" (+{raw.Count - 24})" : "");
                if (rawText != _raw) { _raw = rawText; CoopScript.Log($"objectives: {mission} slots: {(rawText.Length == 0 ? "all empty" : rawText)}, {found.Count} marker(s)"); }
                return Objectives.Pick(found, CoopScript.ToNet(Peds.Position(PLAYER.PLAYER_PED_ID())));
            }
            catch (Exception e)
            {
                _disabled = true;
                CoopScript.Log("objectives: disabled for this session: " + e.Message);
                return new List<ObjectiveGoal>();
            }
        }

        // Why a mission's markers weren't read: once per mission and reason.
        void Why(string mission, string why)
        {
            if (_why.Add(mission + why)) CoopScript.Log($"objectives: can't read {mission}'s markers: {why}");
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId || link.IAmHost) return;
            var goals = Objectives.Decode(text);
            if (goals == null) return;
            _last = goals;
            _lastAtMs = now;
        }

        /// <summary>Guest side, every tick. withHost: we are in the host's mission party and not paused in a cutscene.</summary>
        public void GuestTick(bool withHost, string hostName, long now)
        {
            bool active = Sync.GuestObjectives && withHost;
            bool fresh = now - _lastAtMs < Objectives.StaleMs;
            var myPos = CoopScript.ToNet(Peds.Position(PLAYER.PLAYER_PED_ID()));
            var want = _hold.Update(active, _last, fresh, myPos, now);
            bool holding = _hold.IsHolding;
            if (holding && !_wasHolding)
                CoopScript.Log($"objectives: keeping {want.Count} marker(s) for guest until < {GuestObjectiveHold.ReachedDistance:0} m, next objective, or {GuestObjectiveHold.HoldMaxMs / 1000} s");
            _wasHolding = holding;
            bool alive = _blips.All(b => MAP.DOES_BLIP_EXIST(b)) && _areaBlips.All(b => b == 0 || MAP.DOES_BLIP_EXIST(b));
            if (alive && want.Count == _shown.Count && want.Zip(_shown, (a, b) => a.Equals(b)).All(x => x)) return;
            if (alive && want.Count > 0 && want.Count == _blips.Count && !Objectives.Changed(_shown, want))
            {
                for (int i = 0; i < want.Count; i++)
                {
                    var gc = CoopScript.ToGame(want[i].Position);
                    MAP.SET_BLIP_COORDS(_blips[i], gc);   // the same goal, moved a little
                    if (_areaBlips[i] != 0) MAP.SET_BLIP_COORDS(_areaBlips[i], gc);
                }
                _shown.Clear();
                _shown.AddRange(want);
                return;
            }
            bool had = _shown.Count > 0;
            Clear();
            if (want.Count == 0) { if (had) CoopScript.Log("objectives: cleared from our map"); return; }
            string name = new string((hostName ?? "host").Where(c => c != '~' && c != '<' && c != '>').ToArray()) + "'s objective";
            foreach (var g in want)
            {
                var gc = CoopScript.ToGame(g.Position);
                int b = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY(Style), gc);
                if (b == 0) continue;
                MAP._SET_BLIP_NAME(b, name);
                Blips.Mine.Add(b);
                Blips.Note(b);
                int area = 0;
                if (g.Radius > 0f)
                {
                    area = MAP.BLIP_ADD_FOR_RADIUS(MISC.GET_HASH_KEY(AreaStyle), gc, g.Radius);
                    if (area != 0)
                    {
                        Blips.Mine.Add(area);
                        Blips.Note(area);
                    }
                }
                _blips.Add(b);
                _areaBlips.Add(area);
                _shown.Add(g);
            }
            CoopScript.Log($"objectives: {name} on our map: {string.Join("; ", _shown)}");
        }

        /// <summary>Session over, the mod stopping, or we host now: our markers of the host's objectives go.</summary>
        public void Clear()
        {
            for (int i = 0; i < _blips.Count; i++) { int b = _blips[i]; Blips.Remove(ref b); }
            for (int i = 0; i < _areaBlips.Count; i++) { int b = _areaBlips[i]; if (b != 0) Blips.Remove(ref b); }
            _blips.Clear();
            _areaBlips.Clear();
            _shown.Clear();
        }

        /// <summary>The session is over or the mod stops: the markers go and the last host's goals are forgotten.</summary>
        public void Reset()
        {
            Clear();
            _hold.Clear();
            _wasHolding = false;
            _last = new List<ObjectiveGoal>();
            _lastAtMs = long.MinValue / 2;
            _sent = ""; _sentGoals = new List<ObjectiveGoal>(); _mission = null; _raw = "";
            _disabled = false;
        }
    }
}
