// Partners' honor on their name tags ([Visuals] HonorOnTags, src/Net/Honor.cs): our honor goes to
// everyone every 10 s and at once when its step on the meter changes or someone joins; theirs is
// kept here for NameTags. Off: we neither send nor show it.
using System.Collections.Generic;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class HonorShare
    {
        const int HonorGlobal = 11170;   // g_savedGlobals.f_11095.f_35 (Global_40 + 11095 + 35), as SoftsaveProbe reads it

        readonly Dictionary<byte, int> _theirs = new Dictionary<byte, int>();
        long _sentMs = -Honor.SendEveryMs;
        int _sentRank = -1, _roster;
        bool _said;

        // Our honor's raw value, or null when the game's globals aren't the ones we know (another build).
        public static int? Mine() => MissionProbe.GlobalsOk ? MissionProbe.GInt(HonorGlobal) : (int?)null;

        public void Tick(ServerLink link, long now)
        {
            if (!Visuals.HonorOnTags || link.State != LinkState.Connected || link.Roster.Count < 2) { _roster = 0; return; }
            var raw = Mine();
            if (raw == null) return;
            int rank = Honor.Rank(raw.Value);
            bool joined = link.Roster.Count > _roster;
            _roster = link.Roster.Count;
            if (!joined && rank == _sentRank && now - _sentMs < Honor.SendEveryMs) return;
            _sentMs = now;
            _sentRank = rank;
            link.SendNotice(Protocol.Broadcast, NoticeKind.PlayerInfo, Honor.Wire(raw.Value));
            if (!_said) { _said = true; CoopScript.Log($"honor: ours is {raw.Value} (step {rank} of 16, {Honor.Label(rank)}), sent to partners every {Honor.SendEveryMs / 1000} s"); }
        }

        public void OnNotice(byte from, string text)
        {
            if (Honor.TryParse(text, out int raw)) _theirs[from] = raw;
        }

        // Words for a partner's tag, or null (not known yet, an older build, or HonorOnTags off).
        public string Of(byte id) => Visuals.HonorOnTags && _theirs.TryGetValue(id, out int raw) ? Honor.Label(Honor.Rank(raw)) : null;

        public void Forget(byte id) => _theirs.Remove(id);

        public void Clear()
        {
            _theirs.Clear();
            _sentRank = -1;
            _roster = 0;
        }
    }
}
