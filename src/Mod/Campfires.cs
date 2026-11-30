// Player campfires synced between partners (#19): scans near our player for a placed
// campfire prop and broadcasts its position via NoticeKind.Campfire; spawns a matching
// lit campfire prop (p_campfire02x) for each partner who sets up camp nearby, and
// removes it when they pack up, leave, or stop refreshing.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Campfires
    {
        const int ScanEveryMs = 1000;
        const float ScanRadius = 12f, LeaveRadius = 40f;

        sealed class RemoteCamp
        {
            public Vec3 Pos;
            public float Heading;
            public int Obj;
            public long SeenMs;
            public bool PendingSpawn;
        }

        HashSet<uint> _modelHashes;
        uint _spawnHash, _playerCampScript;
        bool _hadOurs;
        Vec3 _ourPos;
        long _lastScanMs, _lastSentMs;

        readonly Dictionary<byte, RemoteCamp> _theirs = new Dictionary<byte, RemoteCamp>();
        readonly Dictionary<byte, BlastGate> _gates = new Dictionary<byte, BlastGate>();
        readonly HashSet<int> _spawned = new HashSet<int>();

        void EnsureHashes()
        {
            if (_modelHashes != null) return;
            _spawnHash = MISC.GET_HASH_KEY(CampfireMsg.DefaultModel);
            _playerCampScript = MISC.GET_HASH_KEY("player_camp");
            _modelHashes = new HashSet<uint>(CampfireMsg.KnownModels.Select(MISC.GET_HASH_KEY));
        }

        public void OnNotice(byte from, string text, long now)
        {
            if (!Sync.Campfires) return;
            if (!CampfireMsg.Read(text, out var msg)) return;
            if (!_gates.TryGetValue(from, out var gate)) _gates[from] = gate = new BlastGate();
            if (!gate.Allow(now)) return;
            if (msg.Clear)
            {
                if (_theirs.TryGetValue(from, out var old))
                {
                    DeleteObj(old.Obj);
                    _theirs.Remove(from);
                    CoopScript.Log($"campfires: removed player {from}'s campfire");
                }
                return;
            }
            if (!_theirs.TryGetValue(from, out var c))
            {
                _theirs[from] = c = new RemoteCamp { Pos = msg.Position, Heading = msg.Heading, SeenMs = now, PendingSpawn = true };
                return;
            }
            c.SeenMs = now;
            if (Vec3.Distance(c.Pos, msg.Position) > 2f)
            {
                DeleteObj(c.Obj);
                c.Obj = 0;
                c.Pos = msg.Position;
                c.Heading = msg.Heading;
                c.PendingSpawn = true;
            }
        }

        public void OnRoster(HashSet<byte> ids)
        {
            foreach (byte id in _theirs.Keys.Where(k => !ids.Contains(k)).ToList())
            {
                DeleteObj(_theirs[id].Obj);
                _theirs.Remove(id);
                _gates.Remove(id);
                CoopScript.Log($"campfires: removed player {id}'s campfire (left session)");
            }
            if (_hadOurs) _lastSentMs = 0;   // newcomers get our campfire on the next scan
        }

        public void Tick(ServerLink link, Ped me, Func<byte, PlayerState?> stateOf, long now)
        {
            if (!Sync.Campfires) { if (_theirs.Count > 0 || _hadOurs) Clear(); return; }
            EnsureHashes();
            if (link.Roster.Count > 1 && now - _lastScanMs >= ScanEveryMs)
            {
                _lastScanMs = now;
                ScanOurs(link, me, now);
            }
            TickTheirs(link, me, stateOf, now);
        }

        int FindCampfireNear(Vector3 at, float radius)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            foreach (int obj in EntityScan.Objects(at, radius))
            {
                if (_spawned.Contains(obj) || !ENTITY.DOES_ENTITY_EXIST(obj)) continue;
                if (!_modelHashes.Contains(ENTITY.GET_ENTITY_MODEL(obj))) continue;
                float d = ENTITY.GET_ENTITY_COORDS(obj, true, true).DistanceTo(at);
                if (d < bestDist) { bestDist = d; best = obj; }
            }
            return best;
        }

        void ScanOurs(ServerLink link, Ped me, long now)
        {
            if (MissionProbe.InMissionScene || Cutscenes.Playing) return;
            bool campActive = SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(_playerCampScript) > 0;
            var pos = me.Position;
            int found = 0;
            if (campActive)
            {
                found = FindCampfireNear(pos, ScanRadius);
                if (found == 0 && _hadOurs && pos.DistanceTo(CoopScript.ToGame(_ourPos)) <= LeaveRadius)
                    found = FindCampfireNear(CoopScript.ToGame(_ourPos), 3f);
            }
            if (found != 0)
            {
                var at = CoopScript.ToNet(ENTITY.GET_ENTITY_COORDS(found, true, true));
                float heading = ENTITY.GET_ENTITY_HEADING(found);
                bool moved = !_hadOurs || Vec3.Distance(_ourPos, at) > 1.5f;
                if (moved || now - _lastSentMs >= CampfireMsg.RepeatMs)
                {
                    _hadOurs = true;
                    _ourPos = at;
                    _lastSentMs = now;
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Campfire, CampfireMsg.Write(at, heading));
                    if (moved) CoopScript.Log($"campfires: sharing our campfire at {at} (model {ENTITY.GET_ENTITY_MODEL(found):X8})");
                }
            }
            else if (_hadOurs)
            {
                bool movedAway = pos.DistanceTo(CoopScript.ToGame(_ourPos)) > LeaveRadius;
                _hadOurs = false;
                link.SendNotice(Protocol.Broadcast, NoticeKind.Campfire, CampfireMsg.ClearText);
                link.SendNotice(Protocol.Broadcast, NoticeKind.Campfire, CampfireMsg.ClearText);
                CoopScript.Log(movedAway ? "campfires: our campfire cleared (moved away)" : "campfires: our campfire cleared (packed up)");
            }
        }

        void TickTheirs(ServerLink link, Ped me, Func<byte, PlayerState?> stateOf, long now)
        {
            if (_theirs.Count == 0) return;
            var myPos = CoopScript.ToNet(me.Position);
            foreach (var kv in _theirs.ToList())
            {
                byte id = kv.Key;
                var c = kv.Value;
                if (now - c.SeenMs > CampfireMsg.StaleMs)
                {
                    DeleteObj(c.Obj);
                    _theirs.Remove(id);
                    CoopScript.Log($"campfires: {link.NameOf(id)}'s campfire expired");
                    continue;
                }
                if (c.Obj != 0 && !ENTITY.DOES_ENTITY_EXIST(c.Obj)) { _spawned.Remove(c.Obj); c.Obj = 0; c.PendingSpawn = true; }
                if (!c.PendingSpawn || MissionProbe.InMissionScene || Cutscenes.Playing) continue;
                var st = stateOf(id);
                if (st == null || !CampfireMsg.WithinRange(st.Value.Position, c.Pos)) continue;
                if (!CampfireMsg.NearEnoughToShow(myPos, c.Pos)) continue;
                var at = CoopScript.ToGame(c.Pos);
                if (FindCampfireNear(at, 3f) != 0)
                {
                    c.PendingSpawn = false;
                    CoopScript.Log($"campfires: skipped {link.NameOf(id)}'s campfire at {c.Pos} (one already exists there)");
                    continue;
                }
                if (!STREAMING.HAS_MODEL_LOADED(_spawnHash))
                {
                    STREAMING.REQUEST_MODEL(_spawnHash, false);
                    continue;
                }
                int obj = OBJECT.CREATE_OBJECT(_spawnHash, at, false, false, true, false, true);
                STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(_spawnHash);
                if (obj == 0) continue;
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(obj, true, true);
                ENTITY.SET_ENTITY_HEADING(obj, c.Heading);
                OBJECT.PLACE_OBJECT_ON_GROUND_PROPERLY(obj, true);
                ENTITY.FREEZE_ENTITY_POSITION(obj, true);
                c.Obj = obj;
                c.PendingSpawn = false;
                _spawned.Add(obj);
                CoopScript.Log($"campfires: spawned {link.NameOf(id)}'s campfire at {c.Pos} (handle {obj})");
                CoopScript.Say($"Co-op: {link.NameOf(id)} set up a campfire");
            }
        }

        unsafe void DeleteObj(int obj)
        {
            if (obj == 0) return;
            _spawned.Remove(obj);
            if (!ENTITY.DOES_ENTITY_EXIST(obj)) return;
            int h = obj;
            OBJECT.DELETE_OBJECT(&h);
        }

        public void Clear()
        {
            foreach (var c in _theirs.Values) DeleteObj(c.Obj);
            _theirs.Clear();
            _gates.Clear();
            _spawned.Clear();
            _hadOurs = false;
        }
    }
}
