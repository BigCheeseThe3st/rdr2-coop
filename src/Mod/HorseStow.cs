// Pelts, carcasses, and NPCs put onto a partner's stand-in horse (#15): watches partners'
// stand-in horses for anything our player stows on them, sends NoticeKind.HorseStow directly
// to that horse's owner, and applies incoming stow notices to our own horse. Once on the
// owner's real horse, Carrying broadcasts it back to everyone as usual.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;
using Vector3 = RDR2.Math.Vector3;

namespace RDR2Coop.Mod
{
    sealed class HorseStow
    {
        const int ScanEveryMs = 250, TakeMs = 4000, LoadMs = 10000, MaxPending = 4;

        sealed class SentEntity
        {
            public int Horse;
            public uint Model;
        }

        sealed class PendingStow
        {
            public string Name;
            public int Horse;
            public uint Hash;
            public HorseStowKind Kind;
            public int Entity;
            public int AskedSlot;
            public bool Requested;
            public long SinceMs, AskedMs;
        }

        static readonly Dictionary<int, SentEntity> _sentEntities = new Dictionary<int, SentEntity>();
        static readonly Dictionary<int, HashSet<uint>> _sentPelts = new Dictionary<int, HashSet<uint>>();

        uint _seq;
        long _lastScanMs;
        readonly Dictionary<byte, BlastGate> _gates = new Dictionary<byte, BlastGate>();
        readonly HashSet<ulong> _seenSeqs = new HashSet<ulong>();
        readonly List<PendingStow> _pending = new List<PendingStow>();

        // Entities we stowed on a partner's stand-in horse: kept out of OwnedWorld while waiting
        // for the partner's own horse state to echo back.
        public static void Skip(HashSet<int> skip) => skip.UnionWith(_sentEntities.Keys);

        // Carrying.Make calls these when the partner's own horse state echoes back our stow,
        // preventing a duplicate pelt or duplicate entity on their stand-in horse.
        public static bool ConsumeSentPelt(int horse, uint pelt)
        {
            if (!_sentPelts.TryGetValue(horse, out var set) || !set.Remove(pelt)) return false;
            if (set.Count == 0) _sentPelts.Remove(horse);
            return true;
        }

        public static unsafe void ConsumeSentEntity(int horse, uint model)
        {
            foreach (var kv in _sentEntities.ToList())
            {
                if (kv.Value.Horse != horse || kv.Value.Model != model) continue;
                int e = kv.Key;
                _sentEntities.Remove(e);
                if (ENTITY.DOES_ENTITY_EXIST(e))
                {
                    int h = e;
                    ENTITY._DELETE_CARRIABLE(&h);
                    Peds.Delete(e);
                }
                return;
            }
        }

        public void OnNotice(byte from, string text, ServerLink link, PlayerState? senderState, int me, int myMount, long now)
        {
            if (!Visuals.Carrying) return;
            if (!HorseStowMsg.Read(text, out var msg)) return;
            if (!_gates.TryGetValue(from, out var gate)) _gates[from] = gate = new BlastGate();
            if (!gate.Allow(now)) return;
            ulong key = ((ulong)from << 32) | msg.Seq;
            if (_seenSeqs.Count >= 256) _seenSeqs.Clear();
            if (!_seenSeqs.Add(key)) return;

            int horse = ResolveMyHorse(me, myMount);
            if (horse == 0)
            {
                CoopScript.Log($"horse stow: ignored {msg.Kind} {msg.Hash:X8} from {link.NameOf(from)} (no horse)");
                return;
            }
            if (senderState == null || !HorseStowMsg.WithinRange(senderState.Value.Position, CoopScript.ToNet(Peds.Position(horse))))
            {
                CoopScript.Log($"horse stow: ignored {msg.Kind} {msg.Hash:X8} from {link.NameOf(from)} (too far from our horse)");
                return;
            }
            if (_pending.Count >= MaxPending) return;
            _pending.Add(new PendingStow
            {
                Name = link.NameOf(from),
                Horse = horse,
                Hash = msg.Hash,
                Kind = msg.Kind,
                SinceMs = now,
            });
        }

        public void OnRoster(HashSet<byte> ids)
        {
            foreach (byte id in _gates.Keys.Where(k => !ids.Contains(k)).ToList())
                _gates.Remove(id);
        }

        public void Tick(ServerLink link, Dictionary<byte, Puppet> puppets, long now)
        {
            if (!Visuals.Carrying) { if (_pending.Count > 0 || _sentEntities.Count > 0 || _sentPelts.Count > 0) Clear(); return; }
            if (now - _lastScanMs >= ScanEveryMs)
            {
                _lastScanMs = now;
                if (link.Roster.Count > 1 && !MissionProbe.InMissionScene && !Cutscenes.Playing)
                    ScanPartnerHorses(link, puppets);
                TickPending(now);
            }
        }

        void ScanPartnerHorses(ServerLink link, Dictionary<byte, Puppet> puppets)
        {
            PruneSent();
            foreach (var kv in puppets)
            {
                byte partnerId = kv.Key;
                var puppet = kv.Value;
                int horse = puppet.HorseHandle;
                if (horse == 0 || !Peds.Exists(horse)) continue;

                // 1. Entities (carcasses, bodies, hogtied NPCs, large pelts) stowed on the partner's horse.
                if (PED.IS_PED_CARRYING_SOMETHING(horse))
                {
                    int set = ITEMSET.CREATE_ITEMSET(true);
                    try
                    {
                        PED.FIND_ALL_ATTACHED_CARRIABLE_ENTITIES(horse, set);
                        int n = Math.Min(ITEMSET.GET_ITEMSET_SIZE(set), 8);
                        for (int i = 0; i < n; i++)
                        {
                            int e = MISC._GET_ENTITY_FROM_ITEM(ITEMSET.GET_INDEXED_ITEM_IN_ITEMSET(i, set));
                            if (e == 0 || !ENTITY.DOES_ENTITY_EXIST(e) || Carrying.Copies.Contains(e) || _sentEntities.ContainsKey(e)) continue;
                            uint model = ENTITY.GET_ENTITY_MODEL(e);
                            if (model == 0) continue;
                            HorseStowKind kind = ENTITY.IS_ENTITY_A_PED(e)
                                ? (!ENTITY.IS_ENTITY_DEAD(e) && PED.IS_PED_HOGTIED(e) ? HorseStowKind.Hogtied : HorseStowKind.Dead)
                                : HorseStowKind.Object;
                            Send(link, partnerId, model, kind);
                            _sentEntities[e] = new SentEntity { Horse = horse, Model = model };
                            CoopScript.Log($"horse stow: sent {kind} {model:X8} put on {link.NameOf(partnerId)}'s horse");
                        }
                    }
                    finally { if (ITEMSET.IS_ITEMSET_VALID(set)) ITEMSET.DESTROY_ITEMSET(set); }
                }

                // 2. Small and medium pelts stowed on the partner's horse (item hashes, up to 3 slots).
                for (int i = 0; i < 3; i++)
                {
                    uint pelt = (uint)PED._GET_PELT_FROM_HORSE(horse, i);
                    if (pelt == 0 || pelt == puppet.Carried.ShownPelt) continue;
                    if (_sentPelts.TryGetValue(horse, out var seen) && seen.Contains(pelt)) continue;
                    if (seen == null) _sentPelts[horse] = seen = new HashSet<uint>();
                    seen.Add(pelt);
                    Send(link, partnerId, pelt, HorseStowKind.Pelt);
                    CoopScript.Log($"horse stow: sent pelt {pelt:X8} put on {link.NameOf(partnerId)}'s horse");
                }
            }
        }

        void Send(ServerLink link, byte to, uint hash, HorseStowKind kind)
        {
            string line = HorseStowMsg.Write(++_seq, hash, kind);
            link.SendNotice(to, NoticeKind.HorseStow, line);
            link.SendNotice(to, NoticeKind.HorseStow, line);
        }

        void TickPending(long now)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var item = _pending[i];
                if (!Peds.Exists(item.Horse))
                {
                    AbortPending(item);
                    _pending.RemoveAt(i);
                    continue;
                }
                if (item.Kind == HorseStowKind.Pelt)
                {
                    bool valid = ITEMDATABASE._ITEMDATABASE_IS_KEY_VALID(item.Hash, 0);
                    bool isPelt = valid && INVENTORY._INVENTORY_GET_INVENTORY_ITEM_IS_ANIMAL_PELT(item.Hash);
                    if (isPelt)
                    {
                        PED._SET_PELT_FOR_HORSE(item.Horse, (int)item.Hash);
                        CoopScript.Log($"horse stow: {item.Name} put pelt {item.Hash:X8} on our horse");
                        CoopScript.Say($"Co-op: {item.Name} stowed a pelt on your horse");
                    }
                    else CoopScript.Log($"horse stow: ignored invalid pelt {item.Hash:X8} from {item.Name} (valid={valid}, isPelt={isPelt})");
                    _pending.RemoveAt(i);
                    continue;
                }

                if (item.Entity == 0)
                {
                    if (!TrySpawnPending(item, now))
                    {
                        if (item.Entity == 0 && !item.Requested) _pending.RemoveAt(i);
                    }
                    continue;
                }

                if (!ENTITY.DOES_ENTITY_EXIST(item.Entity)) { _pending.RemoveAt(i); continue; }
                if (ENTITY.IS_ENTITY_ATTACHED_TO_ENTITY(item.Entity, item.Horse) || PED._GET_CARRIER_AS_PED(item.Entity) == item.Horse)
                {
                    ENTITY.SET_ENTITY_VISIBLE(item.Entity, true);
                    CoopScript.Log($"horse stow: {item.Name} put {item.Kind} {item.Hash:X8} on our horse");
                    CoopScript.Say($"Co-op: {item.Name} put something on your horse");
                    _pending.RemoveAt(i);
                    continue;
                }
                int state = ENTITY.GET_CARRIABLE_ENTITY_STATE(item.Entity);
                uint config = ENTITY._GET_OPTIMAL_CARRY_CONFIG(item.Entity, 0);
                if (config == 0) config = ENTITY._GET_ENTITY_CARRY_CONFIG(item.Entity);
                if (item.AskedSlot == 0)
                {
                    // Wait until a dead/hogtied ped finishes transitioning into the carriable state before asking the horse to take it.
                    if (config != 0 && (item.Kind == HorseStowKind.Object || state >= 3 || now - item.SinceMs >= 1500))
                    {
                        item.AskedSlot = 1;
                        item.AskedMs = now;
                        TASK.TASK_CARRIABLE(item.Entity, config, item.Horse, 0, 0);
                        continue;
                    }
                    if (now - item.SinceMs < TakeMs) continue;
                }
                else if (item.AskedSlot == 1 && now - item.AskedMs >= 750)
                {
                    item.AskedSlot = 2;
                    item.AskedMs = now;
                    if (config != 0) TASK.TASK_CARRIABLE(item.Entity, config, item.Horse, 7, 0);
                    continue;
                }
                else if (now - item.SinceMs < TakeMs) continue;

                PinOnHorse(item.Entity, item.Horse);
                CoopScript.Log($"horse stow: {item.Name} put {item.Kind} {item.Hash:X8} on our horse (pinned; state={state}, cfg={config:X8})");
                CoopScript.Say($"Co-op: {item.Name} put something on your horse");
                _pending.RemoveAt(i);
            }
        }

        bool TrySpawnPending(PendingStow item, long now)
        {
            uint m = item.Hash;
            if (!new Model(m).IsInCdImage)
            {
                CoopScript.Log($"horse stow: {m:X8} is not a valid model; ignored");
                return false;
            }
            bool ped = STREAMING.IS_MODEL_A_PED(m);
            if (!ped && STREAMING.IS_MODEL_A_VEHICLE(m))
            {
                CoopScript.Log($"horse stow: {m:X8} is a vehicle; ignored");
                return false;
            }
            if (!STREAMING.HAS_MODEL_LOADED(m))
            {
                STREAMING.REQUEST_MODEL(m, false);
                item.Requested = true;
                if (now - item.SinceMs > LoadMs)
                {
                    STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(m);
                    item.Requested = false;
                    CoopScript.Log($"horse stow: model {m:X8} didn't load in 10 s");
                }
                return false;
            }
            if (!ped)
            {
                if (!ENTITY._IS_CARRIABLE_MODEL(m))
                {
                    STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(m);
                    item.Requested = false;
                    CoopScript.Log($"horse stow: {m:X8} is not a carriable model; ignored");
                    return false;
                }
                var x = Carrying.ExtentOf(m);
                if (Math.Max(x.X, Math.Max(x.Y, x.Z)) > 4f)
                {
                    STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(m);
                    item.Requested = false;
                    CoopScript.Log($"horse stow: {m:X8} is too big; ignored");
                    return false;
                }
            }
            var at = Peds.Position(item.Horse);
            int e = ped ? Peds.Spawn(m, at, 0f) : OBJECT.CREATE_OBJECT(m, at, false, false, true, false, true);
            if (!ped) STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(m);
            item.Requested = false;
            if (e == 0) { CoopScript.Log($"horse stow: couldn't spawn {m:X8}"); return false; }
            ENTITY.SET_ENTITY_VISIBLE(e, false);
            if (ped)
            {
                if (item.Kind == HorseStowKind.Hogtied)
                    TASK.TASK_KNOCKED_OUT_AND_HOGTIED(e, 0f, 1);
                else
                {
                    AUDIO.DISABLE_PED_PAIN_AUDIO(e, true);
                    ENTITY.SET_ENTITY_HEALTH(e, 0, 0);
                }
            }
            else
            {
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(e, true, true);
                TASK._MAKE_OBJECT_CARRIABLE(e);
            }
            ENTITY.SET_ENTITY_NO_COLLISION_ENTITY(e, item.Horse, false);
            item.Entity = e;
            item.SinceMs = now;
            return true;
        }

        static void PinOnHorse(int entity, int horse)
        {
            bool ped = ENTITY.IS_ENTITY_A_PED(entity), human = ped && PED.IS_PED_HUMAN(entity);
            float roll = human ? 90f : 0f, yaw = ped && !human ? 90f : 0f;
            ENTITY.ATTACH_ENTITY_TO_ENTITY(entity, horse, 0, 0f, -0.55f, 0.85f, 0f, roll, yaw, false, false, false, ped, 2, true, false, false);
            ENTITY.SET_ENTITY_COLLISION(entity, false, false);
            ENTITY.SET_ENTITY_VISIBLE(entity, true);
        }

        static int ResolveMyHorse(int me, int myMount)
        {
            if (myMount != 0 && Peds.Exists(myMount)) return myMount;
            int last = PED._GET_LAST_MOUNT(me);
            if (last != 0 && Peds.Exists(last)) return last;
            int owned = PLAYER.GET_MOUNT_OWNED_BY_PLAYER(PLAYER.PLAYER_ID());
            return owned != 0 && Peds.Exists(owned) ? owned : 0;
        }

        static void PruneSent()
        {
            foreach (var kv in _sentEntities.ToList())
                if (!ENTITY.DOES_ENTITY_EXIST(kv.Key) || !Peds.Exists(kv.Value.Horse))
                    _sentEntities.Remove(kv.Key);
            foreach (int h in _sentPelts.Keys.ToList())
                if (!Peds.Exists(h)) _sentPelts.Remove(h);
        }

        static void AbortPending(PendingStow item)
        {
            if (item.Requested) STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(item.Hash);
            if (item.Entity != 0 && ENTITY.DOES_ENTITY_EXIST(item.Entity)) Peds.Delete(item.Entity);
        }

        public void Clear()
        {
            foreach (var item in _pending) AbortPending(item);
            _pending.Clear();
            _sentEntities.Clear();
            _sentPelts.Clear();
            _gates.Clear();
            _seenSeqs.Clear();
        }
    }
}
