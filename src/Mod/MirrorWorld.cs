// Showing an area another game runs: our own game stops spawning people, and
// the owner's NPCs are drawn as copies ("mirrors") that follow its snapshots.
// Hits on mirrors go to the owner, which decides who dies.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MirrorWorld
    {
        sealed class Mirror
        {
            public int Ped;
            public uint Model;
            public uint Weapon;
            public long LastTaskMs;
            public int Group = -1;   // -1 not set yet, 0 neutral copies, 1 hostile
            public uint Outfit;
            public long BornMs;          // when this copy was made: checked once it should be drawn (#144)
            public int RenderFix;        // 0 not checked, 1 outfit put on again, 2 random outfit, 3 done
            public int LastShots = -1;
            public long KillSentMs;      // we killed this copy (fists, a finishing move, anything): when the owner was told
            public bool KillPending;     // ... and the hit loop still has to tell them
            public bool KnockoutLogged;
            public bool Standing;
            public int Blip;
            public bool HogtieSent;
            public uint LookSig;
            public bool? Guarded;        // can't be hurt here (the owner's horse, a mission ally); null: not set yet
            public EntityAction Action;
            public uint Scenario;
            public bool Bound;           // migration: our own real ped, driven after the stream's copy — never deleted here
            public int OldMaxHealth;     // ... its real health pool, back on it when the loan ends
            public readonly Gunfire Fire = new Gunfire();   // its shots as real 0-damage bullets
            public int Baseline = Peds.TrapHealth;          // the health its trap last knew: local hits show against it
            public byte HealthPct = 100;                    // the owner's last word on its health
            public int LassoHolder;                         // the ped we had lasso it (a puppet), for letting go
            public bool LassoSent;                          // we roped it ourselves and the owner was told
            public long KillSetMs;                          // the owner's NPC died: when we set this copy's health to 0 (once per death); -1 died here
            public bool SeenDead;                           // the owner said it's dead
            public int AliveReadings;                       // ... and "alive" this many readings in a row since
            public long TalkSentMs;                         // our last greeting or taunt to it went out then
        }

        sealed class MirrorVehicle
        {
            public int Veh;
            public uint Model;
            public int StandIn;        // invisible local driver when the owner's has none
            public long LastDriveMs;
            public long DriverlessSinceMs = -1;
            public long LastSpeedMs;
            public long LastSnapLogMs, LastSnapMs;
            public long FarSinceMs = -1;   // first moment of the current spell more than VehicleBlockedGap off
            public int Blip;
        }

        // How copy vehicles follow the owner's: "drive" (an AI driver chases
        // the real position) or "glide" (the body follows it exactly by
        // velocity; the horses are only told how fast to pull).
        public static string VehicleMode = "glide";

        // Measurements, logged every 10 s while copies exist.
        double _gapSum; int _gapCount; float _gapMax; int _snaps; long _lastStatsMs;

        sealed class MirrorTrain
        {
            public int Train;
            public uint Config;
            public long LastFixMs;
            public List<int> Cars = new List<int>();   // its carriages, removed with it even when the engine went first
            public long BornMs;
            public bool CarsLogged;
        }

        const float TrainFixDistance = 40f;
        readonly Dictionary<ushort, MirrorTrain> _trains = new Dictionary<ushort, MirrorTrain>();
        readonly List<int> _oldTrains = new List<int>();   // copies DELETE_MISSION_TRAIN didn't remove at once (one just made): tried again
        bool _trainsOff;
        readonly HashSet<int> _stuckTrains = new HashSet<int>();   // our own trains that stay (a script's, or the game wouldn't remove them): not tried again
        readonly Dictionary<int, int> _goingTrains = new Dictionary<int, int>();   // our own trains being removed: how often we asked (once a second)
        const int TrainTries = 5;

        const float ClearRadius = 200f;
        const float VehicleSnapDistance = 15f;
        // Glide holds a copy within ~1 m; one more than this off for a second is blocked (rock, fence, its own team).
        const float VehicleBlockedGap = 5f;
        readonly Dictionary<ushort, MirrorVehicle> _vehicles = new Dictionary<ushort, MirrorVehicle>();
        readonly WorldBuffer _buffer;
        readonly Dictionary<ushort, Mirror> _mirrors = new Dictionary<ushort, Mirror>();
        long _hitLogMs, _deadLogMs;   // diagnostics (0.9.0): one line a second at most
        const int KillWaitMs = 3000;  // a copy we killed stays down this long for the owner's game to catch up
        readonly HashSet<uint> _missingModels = new HashSet<uint>();   // not in this game's files: never tried again
        readonly RetryBook _retry = new RetryBook();                     // refused or slow for now: tried again after a wait
        readonly Dictionary<uint, long> _loadingSince = new Dictionary<uint, long>();
        long _lastClearMs;
        readonly HashSet<int> _hidden = new HashSet<int>();

        // People we deal with ourselves (a suggestion in #suggestions, 7 Dec 2026, and 4 more players: shopkeepers, barbers and
        // the townsfolk you meet were invisible to guests but could be heard): their scripts' people stay ours, visible
        // and usable, and the owner's copy of the same person (same model, close by) isn't spawned on top of them. Logs
        // 6-7 Dec: av_barber_shaving's u_m_m_valbarber_01, shop_pearson's cs_mrpearson, spd_thomasdowne1's cs_thomasdown...
        static readonly string[] ServiceScripts =
        {
            "shop_bait", "shop_barber", "shop_butcher", "shop_doctor", "shop_dynamic", "shop_fence",
            "shop_general", "shop_gunsmith", "shop_horse_shop", "shop_horse_shop_sp", "shop_hotel", "shop_market",
            "shop_newspaper_boy", "shop_pearson", "shop_photo_studio", "shop_post_office", "shop_tailor", "shop_train_station",
            "shop_trapper", "spd_agnesdowd1", "spd_andershelgerson", "spd_armadillotowncrier", "spd_blandpreacher", "spd_blindmancassidy1",
            "spd_blindmancassidy_horse_buck", "spd_bummicky1", "spd_bummicky2", "spd_bummicky3", "spd_bummicky4", "spd_bummicky5",
            "spd_bummicky6", "spd_bummicky7", "spd_chelonianmaster1", "spd_civilwarcommando", "spd_crackpotrobot", "spd_dorotheawicklow1",
            "spd_dorotheawicklow2", "spd_endlessstrainer1", "spd_eugenicsproponent", "spd_gavin1", "spd_gavin2", "spd_giant",
            "spd_giant_birds", "spd_grizzledjon1", "spd_joebutler1", "spd_joebutler2", "spd_joebutler3", "spd_joebutler4",
            "spd_johnmadman", "spd_lillianpowell1", "spd_lillianpowell2", "spd_lillianpowell3", "spd_lillianpowell4", "spd_madscientist",
            "spd_mayorofstrawberry1", "spd_philosopher1", "spd_poorjoe1", "spd_sheriffoftumbleweed", "spd_soothsayer1", "spd_sunworshipper1",
            "spd_swampweirdo1", "spd_thomasdowne1", "spd_timothydonahue1", "spd_timothydonahue2", "spd_tinyhermit1", "spd_vampire",
            "town_secrets_er_daughter", "town_secrets_sd_trelawny", "town_secrets_strawberry", "town_secrets_val_moira", "av_barber_shaving", "av_shopkeeper_restock",
            "saloon_dining", "saloon_conversations", "bathing", "scarletthorseshop", "vanhorntradingpost", "bigvalleytrapper",
            "dakotarivertrapper", "roanoketrapper", "talltreestrapper", "generic_shop_ui_events",
        };
        static HashSet<uint> _serviceHashes;
        readonly Dictionary<int, uint> _service = new Dictionary<int, uint>();   // our kept ped -> its model
        readonly HashSet<uint> _serviceLogged = new HashSet<uint>();
        const float ServiceSame = 15f;

        static unsafe bool IsService(int h)
        {
            if (_serviceHashes == null) _serviceHashes = new HashSet<uint>(ServiceScripts.Select(n => MISC.GET_HASH_KEY(n)));
            ulong* arg = stackalloc ulong[4];
            return _serviceHashes.Contains(ENTITY._GET_ENTITY_SCRIPT(h, arg));
        }

        // The owner's copy would stand on our own shopkeeper / stranger: not spawned (true), and removed if it was.
        bool ServiceHere(EntityState e)
        {
            if (_service.Count == 0) return false;
            var at = CoopScript.ToGame(e.Position);
            foreach (var kv in _service)
                if (kv.Value == e.Model && Peds.Exists(kv.Key) && Peds.Position(kv.Key).DistanceTo(at) < ServiceSame)
                {
                    if (_serviceLogged.Add(e.Model)) CoopScript.Log($"service people: the owner's {e.Model:X8} is ours here too (ped {kv.Key}): no copy, ours stays to deal with");
                    return true;
                }
            return false;
        }
        readonly HashSet<ushort> _taken = new HashSet<ushort>();   // copy horses we got on: ours now, never copied again
        // Migration (bubbles, [Gameplay] EntityMigration): _bound = our own real peds a follower simulates
        // (driven after the follower's stream id); _sim = their peds granted to us (our game simulates them);
        // _released = stream entries of a handback, ignored until they stop coming (never a fresh copy of our own ped).
        readonly Dictionary<ushort, (int handle, int maxHealth)> _bound = new Dictionary<ushort, (int, int)>();
        readonly Dictionary<ushort, int> _sim = new Dictionary<ushort, int>();
        readonly HashSet<ushort> _released = new HashSet<ushort>();
        // Copies that wouldn't die when the owner's NPC did: removed, not spawned again until the owner says alive or it
        // leaves the stream. Health 0 every frame on a copy that wouldn't die crashed guests inside the native (#116).
        readonly HashSet<ushort> _wontDie = new HashSet<ushort>();
        const int CopyDieWaitMs = 3000;
        readonly HashSet<int> _horseLogged = new HashSet<int>();   // breeds already logged by the guest clear   // our own script-made people (camp, side quests), hidden while we show the owner's world
        static uint _neutralGroup, _hostileGroup;   // the joaat of fixed names: the same for every instance; made on first use, owner or follower
        byte _myId;

        public void SetSmoothing(int delayMs) => _buffer.DelayMs = delayMs;
        public MirrorWorld(int smoothingMs) { _buffer = new WorldBuffer(smoothingMs); }

        public void Push(WorldSnapshot w, long at) => _buffer.Push(w, at);
        public long NewestMs => _buffer.NewestMs;

        // owner: the game whose area we show; puppets: every other player here.
        ServerLink _link;
        byte _ownerId;

        /// <summary>Bubbles ([Gameplay] Bubbles, src/Net/Bubbles.cs): one of these per linked player, next to our own
        /// world; nothing of ours is suppressed, cleared or hidden here then (the crowd rule in CoopScript decides).</summary>
        public static bool Bubbles;

        /// <summary>Everything this mirror made (copies, their vehicles, stand-in drivers, trains): our own world never
        /// sends these on (bubbles).</summary>
        public IEnumerable<int> MadeHandles() =>
            _mirrors.Values.Select(m => m.Ped).Concat(_vehicles.Values.SelectMany(v => new[] { v.Veh, v.StandIn })).Concat(_trains.Values.Select(t => t.Train)).Where(h => h != 0);

        public void Tick(ServerLink link, byte owner, IDictionary<byte, Puppet> puppets, long now)
        {
            _link = link;
            _ownerId = owner;
            if (!Bubbles) SuppressAmbient();
            // Sampled first: the clear keeps an ambient person one of these states is about to adopt (below).
            var states = _buffer.Sample(now);
            _lastStates = states;
            if (!Bubbles && now - _lastClearMs > 1000)
            {
                _lastClearMs = now;
                ClearLocalPeds(puppets.Values, states);
            }
            _myId = link.MyId;

            // Vehicles before people, so passengers have somewhere to sit.
            var drivenByCopy = new HashSet<ushort>(states.Where(e => e.VehicleId != 0 && e.Seat == -1 && !e.Dead).Select(e => e.VehicleId));
            var vseen = new HashSet<ushort>();
            foreach (var v in _buffer.SampleVehicles(now))
            {
                vseen.Add(v.Id);
                UpdateVehicle(v, drivenByCopy.Contains(v.Id), now);
            }
            foreach (var id in _vehicles.Keys.Where(id => !vseen.Contains(id)).ToList()) RemoveVehicle(id);
            LogStats(now);

            // Trains: none of our own while we show someone else's area.
            if (!_trainsOff && !Bubbles) { VEHICLE.SET_RANDOM_TRAINS(false); VEHICLE.DELETE_ALL_TRAINS(); _trainsOff = true; }
            foreach (int old in _oldTrains.ToList()) { int h = old; if (Peds.Exists(h)) DeleteTrain(ref h); if (!Peds.Exists(old)) _oldTrains.Remove(old); }
            var tseen = new HashSet<ushort>();
            foreach (var t in _buffer.LatestTrains())
            {
                tseen.Add(t.Id);
                UpdateTrain(t, now);
            }
            foreach (var id in _trains.Keys.Where(id => !tseen.Contains(id)).ToList()) RemoveTrain(id);

            // A copy horse we sit on is ours from now on (the owner's game keeps its own): steered after the
            // owner's, it would throw us straight off (guests couldn't ride a horse they took, 29 Oct).
            int myPed = PLAYER.PLAYER_PED_ID();
            int myMount = PED.IS_PED_ON_MOUNT(myPed) ? PED.GET_MOUNT(myPed) : 0;
            if (myMount != 0) foreach (var kv in _mirrors.Where(kv => kv.Value.Ped == myMount).ToList()) Take(kv.Key, kv.Value);

            var seen = new HashSet<ushort>();
            // Horses first, so their riders can be put on them in the same tick.
            foreach (var e in states.OrderBy(s => s.MountId == 0 ? 0 : 1))
            {
                seen.Add(e.Id);
                Update(e, puppets, now);
            }
            foreach (var id in _mirrors.Keys.Where(id => !seen.Contains(id)).ToList()) Remove(id);
            _released.RemoveWhere(id => !seen.Contains(id));   // the handback's stream entries stopped coming
            _wontDie.RemoveWhere(id => !seen.Contains(id));
            SimTick(now);
            TalkScan(now);

            int me = PLAYER.PLAYER_PED_ID();
            foreach (var kv in _mirrors)
            {
                if (!Peds.Exists(kv.Value.Ped)) continue;
                // We killed our copy outright (a punch, a finishing move): the owner's NPC dies too (bug #9: it got back up).
                if (kv.Value.KillPending)
                {
                    kv.Value.KillPending = false;
                    int b = 0;
                    unsafe { PED.GET_PED_LAST_DAMAGE_BONE(kv.Value.Ped, &b); }
                    uint how = PED.GET_PED_CAUSE_OF_DEATH(kv.Value.Ped);
                    link.SendHit(owner, kv.Key, Hit.Kill, b, how);
                    CoopScript.Log($"copy {kv.Key} ({kv.Value.Model:X8}) killed in our game by us (cause {how:X8}): told {owner}'s game to kill it");
                    continue;
                }
                // Dying because the owner's NPC died: its trap health set back to 1+ here undid that health 0 every
                // frame, so the copy never died and got health 0 again each tick until the native crashed (#116).
                if (ENTITY.IS_ENTITY_DEAD(kv.Value.Ped) || kv.Value.Guarded == true || kv.Value.KillSetMs != 0) continue;
                if (PED.IS_PED_INCAPACITATED(kv.Value.Ped))
                {
                    // We knocked this copy out (fists, a choke-out): the owner's game knocks out the real NPC
                    // (v14: before, the owner's NPC just stood there while its copy lay limp here).
                    if (!kv.Value.KnockoutLogged)
                    {
                        kv.Value.KnockoutLogged = true;   // once per knockout episode; reset below when it's up again
                        link.SendAction(owner, ActionKind.Knockout, kv.Key);
                        CoopScript.Log($"copy {kv.Key} ({kv.Value.Model:X8}) knocked out in our game: told {owner}'s game");
                    }
                }
                else kv.Value.KnockoutLogged = false;
                int damage = TakeDamage(kv.Value, me, out int bone);
                if (damage > 0)
                {
                    link.SendHit(owner, kv.Key, (short)Math.Min(damage, Hit.MaxDamage), bone, Peds.CurrentWeapon(me));   // more is dropped as a bad packet
                    if (now - _hitLogMs > 1000) { _hitLogMs = now; CoopScript.Log($"hit sent to {owner}'s game: copy {kv.Key}, damage {damage}"); }
                }
                // The owner's word on its health, applied to the trap: local hits measure against
                // the baseline, then the baseline follows the owner, so a copy limps and weakens
                // with the real one instead of standing fresh until it drops dead (v15).
                int want = Math.Max(1, kv.Value.HealthPct * (Peds.TrapHealth / 100));
                kv.Value.Baseline = want;
                if (ENTITY.GET_ENTITY_HEALTH(kv.Value.Ped) != want) ENTITY.SET_ENTITY_HEALTH(kv.Value.Ped, want, 0);
            }
        }

        // A copy's health drop against its baseline, if our player caused it (damage from anything
        // else is the owner's to tell us about). Reads like Peds.TakeTrapped, but the baseline moves
        // with the owner's HealthPct instead of snapping back to full.
        static unsafe int TakeDamage(Mirror m, int byPed, out int bone)
        {
            bone = 0;
            int health = ENTITY.GET_ENTITY_HEALTH(m.Ped);
            int damage = m.Baseline - health;
            if (damage <= 0) return 0;
            bool byUs = ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(m.Ped, byPed, true, true);
            int b = 0;
            if (PED.GET_PED_LAST_DAMAGE_BONE(m.Ped, &b)) bone = b;
            ENTITY.CLEAR_ENTITY_LAST_DAMAGE_ENTITY(m.Ped);
            PED.CLEAR_PED_LAST_DAMAGE_BONE(m.Ped);
            return byUs ? damage : 0;
        }

        // The owner's game says this copy's NPC lives, and it decides: up again where it fell. Removing it made it
        // vanish ("they fall off the map") and pop up again. Its trap and tasks are set again on the next update.
        const int CorpseAliveReadings = 2;

        // Beta evidence (3 Dec: copies dying on guests only, in random events, killer unknown): what killed it and where.
        static unsafe string DeathDetail(Mirror m, EntityState e)
        {
            ulong* arg = stackalloc ulong[4];
            var me = Game.Player.Character;
            return $" [model {e.Model:X8}, cause {PED.GET_PED_CAUSE_OF_DEATH(m.Ped):X8}, script {ENTITY._GET_ENTITY_SCRIPT(m.Ped, arg):X8}, " +
                   $"on fire {FIRE.IS_ENTITY_ON_FIRE(m.Ped)}, in vehicle {PED.IS_PED_IN_ANY_VEHICLE(m.Ped, false)}, owner action {e.Action}, " +
                   $"hostile {(e.Flags & EntityFlags.Hostile) != 0}, {Peds.Position(m.Ped).DistanceTo(me.Position):0} m from us]";
        }

        static bool Revive(Mirror m)
        {
            PED.RESURRECT_PED(m.Ped);
            PED.REVIVE_INJURED_PED(m.Ped);
            if (ENTITY.IS_ENTITY_DEAD(m.Ped)) return false;
            TASK.CLEAR_PED_TASKS_IMMEDIATELY(m.Ped, false, true);
            m.KillSentMs = 0; m.KillPending = false; m.LastTaskMs = 0; m.Guarded = null; m.KnockoutLogged = false;
            return true;
        }

        // Whether we caused this copy's death: the game names us as its source, or we damaged it.
        static bool KilledByUs(int ped)
        {
            int me = PLAYER.PLAYER_PED_ID();
            // Dead, we kill nobody: while players lay dead every copy that came near died "by us" (cause 0) and the
            // host's NPCs were killed with it, hundreds a minute (several testers, 31 Oct).
            if (ENTITY.IS_ENTITY_DEAD(me)) return false;
            return PED.GET_PED_SOURCE_OF_DEATH(ped) == me || ENTITY.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY(ped, me, true, true);
        }

        void Update(EntityState e, IDictionary<byte, Puppet> puppets, long now)
        {
            // The owner's own horse while they're on foot: their stand-in's horse already
            // waits where they got off (0.8.0), so a copy would be a second horse.
            if ((e.Flags & EntityFlags.PlayerHorse) != 0 && puppets.TryGetValue(_ownerId, out var op) && op.HasWaitingHorse)
            {
                if (_mirrors.ContainsKey(e.Id)) Remove(e.Id);
                return;
            }
            if (_taken.Contains(e.Id) || _released.Contains(e.Id) || _sim.ContainsKey(e.Id)) return;
            if (ServiceHere(e)) { if (_mirrors.ContainsKey(e.Id)) Remove(e.Id); return; }
            if (!e.Dead) _wontDie.Remove(e.Id);
            else if (_wontDie.Contains(e.Id)) return;   // dead in the owner's game and wouldn't die here: no new copy
            if (!_mirrors.TryGetValue(e.Id, out var m) || m.Model != e.Model || !Peds.Exists(m.Ped))
            {
                if (m != null) Remove(e.Id);
                int ped, oldMax = 0;
                // Migration: this stream entry is our own real ped (a follower simulates it): bound, not spawned.
                bool bound = _bound.TryGetValue(e.Id, out var b) && Peds.Exists(b.handle);
                if (bound) { ped = b.handle; oldMax = b.maxHealth; }
                else
                {
                    CoopScript.Trace($"mirror {e.Id}: adopt");
                    ped = Adopt(e);   // a matching ambient ped of ours: bound, not deleted + spawned
                    if (ped == 0)
                    {
                        if (now < _noRoomUntil || WaitsForRoom(e.Id, now) || !ModelReady(e.Model, now)) return;
                        CoopScript.Trace($"mirror {e.Id}: spawn {e.Model:X8}");
                        ped = Peds.Spawn(e.Model, CoopScript.ToGame(e.Position), e.Heading);
                        if (ped == 0)
                        {
                            if (MakeRoom(puppets, now)) return;
                            _noRoomUntil = now + 5000;   // no room for anyone: every copy waits, not one retry per model (JayBird, 13 Dec)
                            if (_retry.Failed(e.Model, now, 5000))
                                // What fills the game when it refuses: the pool list alone said 0 most of the time (it fails), so count around us too.
                                CoopScript.Log($"cannot spawn model {e.Model:X8} right now (the game holds {World.GetAllPeds().Length} people (0: its list failed), " +
                                               $"{EntityScan.PedsNear(Game.Player.Character.Position, 200f).Count} within 200 m, {_mirrors.Count} copies, " +
                                               $"{_hidden.Count} of ours hidden ({_hidden.Count(Peds.Exists)} still there), {Peds.Ours.Count(Peds.Exists)} made by the mod): trying again in 5 s");
                            return;
                        }
                    }
                }
                m = new Mirror { Ped = ped, Model = e.Model, Bound = bound, OldMaxHealth = oldMax, BornMs = now, RenderFix = bound ? 3 : 0 };
                _mirrors[e.Id] = m;
            }
            if (Cutscenes.Scripted.Contains(m.Ped)) return;   // playing the host's cutscene here

            // The owner's horse and a story mission's allies: shown, never hurt here, since the owner's game ignores
            // our hits on them (a copy we could kill only dropped and came back). Anyone else is damage-trapped.
            bool guarded = !e.Dead && (e.Flags & (EntityFlags.PlayerHorse | EntityFlags.Protected)) != 0;   // dead in the owner's game: dies here too
            if (m.Guarded != guarded)
            {
                Peds.ArmTrap(m.Ped);   // full trap health either way, so the hit loop never reads a guarded copy's health as damage
                if (guarded) { ENTITY.SET_ENTITY_INVINCIBLE(m.Ped, true); ENTITY.SET_ENTITY_CAN_BE_DAMAGED(m.Ped, false); }
                m.Guarded = guarded;
            }

            // The same named outfit as in the owner's game (not a random one).
            if (e.Outfit != 0 && e.Outfit != m.Outfit)
            {
                CoopScript.Trace($"mirror {e.Id}: outfit");
                Looks.EquipOutfit(m.Ped, e.Outfit);
                m.Outfit = e.Outfit;
                m.LookSig = 0;   // the full look goes on top of the outfit again
            }
            if (_looks.TryGetValue(e.Id, out var look) && look.Model == e.Model && m.LookSig != look.Signature())
            {
                CoopScript.Trace($"mirror {e.Id}: look");
                Looks.Apply(m.Ped, look);
                m.LookSig = look.Signature();
            }
            RenderCheck(m, e, now);

            // A spawned ped starts in its model's default group; for Arthur's
            // or gang members' models that is the player's own group, which
            // the game won't let us aim at. Copies always use our own groups.
            int group = (e.Flags & EntityFlags.Hostile) != 0 ? 1 : 0;
            if (group != m.Group)
            {
                EnsureGroups();
                PED.SET_PED_RELATIONSHIP_GROUP_HASH(m.Ped, group == 1 ? _hostileGroup : _neutralGroup);
                m.Group = group;
            }

            bool hostile = (e.Flags & EntityFlags.Hostile) != 0;
            Blips.Sync(ref m.Blip, m.Ped, (e.Flags & EntityFlags.Blipped) != 0 && !e.Dead,
                       hostile ? "BLIP_STYLE_ENEMY" : "BLIP_STYLE_COMPANION");

            bool deadHere = ENTITY.IS_ENTITY_DEAD(m.Ped);
            if (e.Dead)
            {
                m.SeenDead = true; m.AliveReadings = 0;
                if (deadHere)
                {
                    if (m.KillSetMs > 0) { long took = now - m.KillSetMs; _deaths++; _deathMsSum += took; _deathMsMax = Math.Max(_deathMsMax, took); m.KillSetMs = -1; _deathIds += $" {e.Id}"; }
                    return;
                }
                if (m.KillSetMs == 0)
                {
                    CoopScript.Trace($"mirror {e.Id}: kill");
                    ENTITY.SET_ENTITY_HEALTH(m.Ped, 0, 0);
                    m.KillSetMs = Math.Max(1, now);
                }
                else if (now - m.KillSetMs > CopyDieWaitMs && ENTITY.GET_ENTITY_HEALTH(m.Ped) > 0)
                {
                    CoopScript.Log($"copy {e.Id} ({e.Model:X8}) is dead in the owner's game but still alive here {CopyDieWaitMs / 1000} s after health 0 " +
                                   $"(health {ENTITY.GET_ENTITY_HEALTH(m.Ped)}, ragdoll {PED.IS_PED_RAGDOLL(m.Ped)}, on mount {PED.IS_PED_ON_MOUNT(m.Ped)}, " +
                                   $"in vehicle {PED.IS_PED_IN_ANY_VEHICLE(m.Ped, false)}, guarded {m.Guarded}): removed, no new copy while it stays dead");
                    Remove(e.Id);
                    _wontDie.Add(e.Id);
                }
                return;
            }
            m.KillSetMs = 0;
            if (deadHere && m.SeenDead && ++m.AliveReadings < CorpseAliveReadings) return;   // the owner's dead flag flickered: wait for a second reading
            bool ownerRevived = deadHere && m.SeenDead;   // the owner said dead, now says alive: not a death of ours
            m.SeenDead = false;
            if (deadHere)
            {
                if (m.KillSentMs == 0 && KilledByUs(m.Ped)) { m.KillSentMs = now; m.KillPending = true; return; }   // the hit loop tells the owner; the body stays meanwhile
                if (m.KillSentMs > 0 && now - m.KillSentMs < KillWaitMs) return;
                if (now - _deadLogMs > 1000)
                {
                    _deadLogMs = now;
                    string what = ownerRevived ? $"copy {e.Id} is alive again in the owner's game after it said dead"
                                : m.KillSentMs > 0 ? $"copy {e.Id} we killed is still alive in the owner's game after {KillWaitMs / 1000} s"
                                                   : $"copy {e.Id} died in our game but not in the owner's, and not by us (source {PED.GET_PED_SOURCE_OF_DEATH(m.Ped)})";
                    what += DeathDetail(m, e);
                    bool back = Revive(m);
                    CoopScript.Log(what + (back ? ": back on its feet where it fell" : ": the game won't revive it: removed, respawns"));
                    if (back) return;
                }
                else if (Revive(m)) return;
                Remove(e.Id); return;   // died here but not in the owner's game, and won't get up: respawn next tick
            }

            // We hogtied this copy: the owner's game ties up the real one; the
            // copy stays tied up here meanwhile.
            if (PED.IS_PED_HOGTIED(m.Ped))
            {
                if (e.Action != EntityAction.Hogtied && !m.HogtieSent)
                {
                    _link?.SendAction(_ownerId, ActionKind.Hogtie, e.Id);
                    m.HogtieSent = true;
                    CoopScript.Log($"hogtied copy {e.Id}: told the owner");
                }
                return;
            }
            m.HogtieSent = false;

            // We roped this copy ourselves: the owner's stand-in of us lassoes the real one.
            bool ropedByUs = PED.IS_PED_LASSOED(m.Ped) && PED._GET_LASSOER_OF_PED(m.Ped) == PLAYER.PLAYER_PED_ID();
            if (ropedByUs != m.LassoSent)
            {
                m.LassoSent = ropedByUs;
                _link?.SendAction(_ownerId, ropedByUs ? ActionKind.Lasso : ActionKind.Unlasso, e.Id);
                CoopScript.Log(ropedByUs ? $"lassoed copy {e.Id}: told the owner" : $"let go of copy {e.Id}: told the owner");
            }

            // The weapon and its shots go on before the mount and seat checks, so a rider
            // or passenger shows them too (before v15 only foot soldiers were ever armed).
            if (e.Weapon != 0 && e.Weapon != m.Weapon && WEAPON.IS_WEAPON_VALID(e.Weapon))
            {
                CoopScript.Trace($"mirror {e.Id}: weapon {e.Weapon:X8}");
                WEAPON.GIVE_WEAPON_TO_PED(m.Ped, e.Weapon, 100, true, false, 0, false, 0.5f, 1f, 0, true, 0f, false);
                WEAPON.SET_PED_INFINITE_AMMO(m.Ped, true, e.Weapon);
                WEAPON.SET_CURRENT_PED_WEAPON(m.Ped, e.Weapon, true, 0, false, false);
                m.Weapon = e.Weapon;
            }
            m.HealthPct = e.HealthPct;

            int newShots = Shots.NewShots(m.LastShots, e.Shots);
            m.LastShots = e.Shots;
            if (newShots > 0 && m.Weapon != 0 && (WEAPON.IS_WEAPON_A_GUN(m.Weapon) || WEAPON.IS_WEAPON_BOW(m.Weapon)))
                m.Fire.Add(newShots);
            m.Fire.Tick(m.Ped, m.Weapon, TargetOf(e, puppets), 0.25f, now);   // real 0-damage bullets; the damage comes from the owner

            if (e.MountId != 0 && _mirrors.TryGetValue(e.MountId, out var horse) && Peds.Exists(horse.Ped))
            {
                if (!PED.IS_PED_ON_MOUNT(m.Ped)) { PED.SET_PED_ONTO_MOUNT(m.Ped, horse.Ped, -1, true); m.LastTaskMs = 0; return; }
                m.LastTaskMs = Peds.SteerRider(m.Ped, e.Position, e.Velocity, e.Heading, m.LastTaskMs, ref m.Standing, now);   // the rider rides the horse there
                return;
            }
            if (e.MountId == 0 && PED.IS_PED_ON_MOUNT(m.Ped)) { PED._REMOVE_PED_FROM_MOUNT(m.Ped, true, false); m.LastTaskMs = 0; return; }   // got off in the owner's game (#126)

            // In a vehicle: sit in the copy's seat; the vehicle's steering moves them.
            bool seated = false;
            int inside = VehicleHandle(e.VehicleId);   // a copy wagon, or a copy train's engine
            if (inside != 0)
            {
                // The owner's driver is here: our invisible stand-in gives up the reins (#143: it kept the seat, the real
                // driver sat in the next one, and the copies after it fought over the seats thousands of times).
                if (e.Seat == -1 && _vehicles.TryGetValue(e.VehicleId, out var held) && held.StandIn != 0 && held.StandIn != m.Ped)
                {
                    CoopScript.Log($"boarding: the stand-in driver of {ENTITY.GET_ENTITY_MODEL(inside):X8} makes way for the owner's driver");
                    Peds.Delete(held.StandIn); held.StandIn = 0; held.DriverlessSinceMs = now + 10000;   // no new stand-in while they climb in
                }
                seated = Peds.SitIn(m.Ped, inside, e.Seat, now);
            }
            else if (PED.IS_PED_IN_ANY_VEHICLE(m.Ped, false))
                TASK.CLEAR_PED_TASKS_IMMEDIATELY(m.Ped, false, true);   // got out in the owner's game

            if (seated) return;
            if (ActOut(m, e, puppets, now)) return;

            // Between shots: aim at whoever the owner says they fight.
            if ((e.Flags & EntityFlags.Shooting) != 0 && e.Aim != 0 && e.Velocity.Length < 1f)
            {
                if (now - m.LastTaskMs < Peds.RetaskEveryMs) return;
                m.LastTaskMs = now;
                m.Standing = false;
                TASK.TASK_AIM_GUN_AT_COORD(m.Ped, TargetOf(e, puppets), 600, false, false);
                return;
            }

            // A riderless horse right next to us: we may be getting on it; held still till we're on (then Take).
            if ((e.Flags & EntityFlags.Animal) != 0 && PED._IS_THIS_MODEL_A_HORSE(m.Model) && PED._IS_MOUNT_SEAT_FREE(m.Ped, -1)
                && Peds.Position(m.Ped).DistanceTo(Game.Player.Character.Position) < 3f) return;
            int rider = (e.Flags & EntityFlags.Animal) != 0 ? PED._GET_RIDER_OF_MOUNT(m.Ped, true) : 0;
            m.LastTaskMs = Peds.Steer(m.Ped, e.Position, e.Velocity, e.Heading,
                (e.Flags & EntityFlags.Animal) != 0, m.LastTaskMs, ref m.Standing, now, rider != 0 && rider != PLAYER.PLAYER_PED_ID());
        }

        // A copy made but never drawn: the host's outfit wasn't loaded here, so it had no clothes or body to draw
        // (#144: most random-encounter people and animals invisible to guests, their red markers on the map).
        // 2 s after it's made: its outfit put on again; 4 s: a random outfit of its model, which is always there.
        int _renderFixed, _renderRandom; long _renderLogMs;
        void RenderCheck(Mirror m, EntityState e, long now)
        {
            if (m.RenderFix >= 3 || now - m.BornMs < 2000 * (m.RenderFix + 1)) return;
            if (PED.IS_PED_READY_TO_RENDER(m.Ped) && ENTITY.IS_ENTITY_VISIBLE(m.Ped)) { m.RenderFix = 3; return; }
            if (Peds.Position(m.Ped).DistanceTo(Game.Player.Character.Position) > 150f) return;   // drawn only when near anyway
            ENTITY.SET_ENTITY_VISIBLE(m.Ped, true);
            if (m.RenderFix == 0 && m.Outfit != 0) { Looks.EquipOutfit(m.Ped, m.Outfit); m.LookSig = 0; _renderFixed++; m.RenderFix = 1; }
            else { PED._SET_RANDOM_OUTFIT_VARIATION(m.Ped, true); PED._UPDATE_PED_VARIATION(m.Ped, false, true, true, true, false); _renderRandom++; m.RenderFix = 3; }
            if (now - _renderLogMs > 60000)
            {
                _renderLogMs = now;
                CoopScript.Log($"copies not drawn 2 s after being made: outfit put on again {_renderFixed}x, given a random outfit {_renderRandom}x (last model {e.Model:X8}, outfit {m.Outfit:X8})");
            }
        }

        // Busy towns stream dozens of models in at once, often slower than a
        // few frames: keep asking on later ticks and only give up after 15 s.
        long _noRoomUntil;
        const int GameFull = 140;   // of the game's 150 or so people
        long _roomMadeMs = -5000, _roomLogMs = -10000;
        int _roomMade;
        readonly HashSet<ushort> _roomFor = new HashSet<ushort>();                      // the missing copies the room is for
        readonly Dictionary<ushort, long> _madeWay = new Dictionary<ushort, long>();   // removed for a nearer one: not made again before this

        // Made way for a nearer copy a moment ago, or the room just made is for others.
        bool WaitsForRoom(ushort id, long now)
        {
            if (_madeWay.TryGetValue(id, out long until))
            {
                if (now < until) return true;
                _madeWay.Remove(id);
            }
            return _roomFor.Count > 0 && now - _roomMadeMs < 3000 && !_roomFor.Contains(id);
        }

        // The game refused a copy: when that's because it's full, the farthest copies go so missing ones nearby can come.
        bool MakeRoom(IDictionary<byte, Puppet> puppets, long now)
        {
            if (now - _roomMadeMs < 5000) return false;
            var me = Game.Player.Character.Position;
            int people = World.GetAllPeds().Length;
            if (people < GameFull)
            {
                // The list often fails (0), and a count around us misses the copies farther off: everyone we know of, once.
                var known = new HashSet<int>(EntityScan.PedsNear(me, 200f));
                known.UnionWith(_mirrors.Values.Select(m => m.Ped).Concat(_hidden).Concat(Peds.Ours).Where(Peds.Exists));
                people = Math.Max(people, known.Count);
            }
            if (people < GameFull) return false;
            var ridden = new HashSet<ushort>(_lastStates.Where(s => s.MountId != 0).Select(s => s.MountId));
            var shown = new List<CopyRoom.Copy>(); var missing = new List<CopyRoom.Copy>();
            // Their horse waits as the stand-in's own (see Update): no copy is ever made, so none is missing. Counted as
            // missing, it cost a far copy every 5 s for as long as they were on foot (beta.11 and 12 logs).
            bool horseWaits = puppets.TryGetValue(_ownerId, out var op) && op.HasWaitingHorse;
            foreach (var s in _lastStates)
            {
                if (horseWaits && (s.Flags & EntityFlags.PlayerHorse) != 0) continue;
                const EntityFlags key = EntityFlags.Hostile | EntityFlags.Blipped | EntityFlags.Protected | EntityFlags.PlayerHorse;
                var c = new CopyRoom.Copy { Id = s.Id, Distance = CoopScript.ToGame(s.Position).DistanceTo(me), Key = (s.Flags & key) != 0 };
                if (_mirrors.TryGetValue(s.Id, out var m))
                {
                    // Riders, their horses and people in wagons stay whole; lent peds and cutscene parts aren't ours to remove.
                    if (m.Bound || s.MountId != 0 || s.VehicleId != 0 || ridden.Contains(s.Id) || Cutscenes.Scripted.Contains(m.Ped)) continue;
                    c.Unseen = !ENTITY.IS_ENTITY_ON_SCREEN(m.Ped);
                    shown.Add(c);
                }
                else if (!s.Dead && !_taken.Contains(s.Id) && !_released.Contains(s.Id) && !_sim.ContainsKey(s.Id) && !_madeWay.ContainsKey(s.Id)
                         && !_missingModels.Contains(s.Model) && _retry.CanTry(s.Model, now) && !ServiceHere(s)) missing.Add(c);
            }
            CopyRoom.Plan(shown, missing, out var make, out var remove);
            _roomMadeMs = now;
            _roomFor.Clear();
            foreach (var c in remove) { Remove(c.Id); _madeWay[c.Id] = now + 30000; }
            foreach (var c in make) _roomFor.Add(c.Id);
            _roomMade += remove.Count;
            if (now - _roomLogMs >= 10000)
            {
                _roomLogMs = now;
                string nearest = missing.Count == 0 ? "none" : $"{missing.Min(c => c.Distance):0} m";
                CoopScript.Log($"the game is full ({people} people): {missing.Count} copies missing (nearest {nearest}), {shown.Count} could go; " + (remove.Count == 0 ? "none far enough to swap"
                    : $"removed {remove.Count} at {remove.Min(c => c.Distance):0}-{remove.Max(c => c.Distance):0} m ({remove.Count(c => c.Unseen)} off screen) for {string.Join(",", make.Select(c => $"{c.Id}{(c.Key ? "!" : "")} at {c.Distance:0} m"))}") + $"; {_roomMade} swapped so far");
            }
            if (remove.Count == 0) return false;
            _noRoomUntil = now + 250;   // the game frees their places over the next frames
            return true;
        }

        bool ModelReady(uint model, long now)
        {
            if (_missingModels.Contains(model) || !_retry.CanTry(model, now)) return false;
            if (STREAMING.HAS_MODEL_LOADED(model)) { _loadingSince.Remove(model); return true; }
            if (!new Model(model).IsInCdImage) { _missingModels.Add(model); CoopScript.Log($"model {model:X8} isn't in the game files"); return false; }
            STREAMING.REQUEST_MODEL(model, false);
            if (!_loadingSince.TryGetValue(model, out long since)) _loadingSince[model] = now;
            else if (now - since > 15000)
            {
                _loadingSince.Remove(model);
                if (_retry.Failed(model, now, 60000)) CoopScript.Log($"model {model:X8} didn't load in 15 s: copies with it are invisible for now, tried again in a minute");
            }
            return false;
        }

        void UpdateVehicle(VehicleState v, bool copyDrives, long now)
        {
            if (!_vehicles.TryGetValue(v.Id, out var mv) || mv.Model != v.Model || !Peds.Exists(mv.Veh))
            {
                if (mv != null) RemoveVehicle(v.Id);
                if (!STREAMING.IS_MODEL_A_VEHICLE(v.Model)) { _missingModels.Add(v.Model); return; }
                if (!ModelReady(v.Model, now)) return;
                var at = CoopScript.ToGame(v.Position);
                if ((v.Flags & VehicleFlags.Boat) == 0) at = OnGround(at);   // our ground, not the owner's height (a wagon appeared 42 m up, 30 Oct)
                int veh = VEHICLE.CREATE_VEHICLE(v.Model, at, v.Rotation.Z, false, false, false, false);
                STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(v.Model);
                if (veh == 0)
                {
                    if (_retry.Failed(v.Model, now, 5000)) CoopScript.Log($"cannot spawn vehicle model {v.Model:X8} right now: trying again in 5 s");
                    return;
                }
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(veh, true, true);
                ENTITY.SET_ENTITY_INVINCIBLE(veh, true);   // the owner's game decides what breaks
                ENTITY.SET_ENTITY_LOAD_COLLISION_FLAG(veh, true);
                if ((v.Flags & VehicleFlags.Draft) != 0)
                {
                    VEHICLE._SET_DRAFT_VEHICLE_ANIMALS_CAN_DETACH(veh, false);
                    VEHICLE._SET_DRAFT_VEHICLE_YOKE_CAN_BREAK(veh, false);
                }
                mv = new MirrorVehicle { Veh = veh, Model = v.Model };
                _vehicles[v.Id] = mv;
            }
            if (Cutscenes.Scripted.Contains(mv.Veh)) return;   // in the host's cutscene here
            Blips.Sync(ref mv.Blip, mv.Veh, (v.Flags & VehicleFlags.Blipped) != 0, "BLIP_STYLE_OBJECTIVE");

            // We drive the copy ourselves: leave it to us (the owner's wagon won't follow yet).
            if (VEHICLE.GET_PED_IN_VEHICLE_SEAT(mv.Veh, -1) == PLAYER.PLAYER_PED_ID()) return;

            var target = CoopScript.ToGame(v.Position);
            var current = Peds.Position(mv.Veh);
            // A boat sits on OUR water: the two games can disagree about the water level (a host's rowboat on the river
            // by Saint Denis at 49.8 while our water there was at 40.5, 30 Oct: it floated 9 m up). Small differences
            // (waves) stay the owner's.
            if ((v.Flags & VehicleFlags.Boat) != 0 && WaterAt(target, out float water) && Math.Abs(target.Z - water) > BoatOffWater)
            {
                if (now - mv.LastSnapLogMs > 30000) { mv.LastSnapLogMs = now; CoopScript.Log($"boat {v.Id} model {v.Model:X8}: the owner's height {target.Z:0.0}, our water {water:0.0}: on our water"); }
                target = new Vector3(target.X, target.Y, water);
            }
            // Wheels follow our own ground: heights differ a little between the
            // two games. Boats keep the owner's height (water is level).
            bool onGround = (v.Flags & VehicleFlags.Boat) == 0;
            float gap = onGround ? current.DistanceTo2D(target) : current.DistanceTo(target);
            // Too far off, flipped, or thrown into the air: put it back on its
            // wheels at the right spot, facing the right way.
            // (Not right after a snap: the ground there may still be streaming
            // in, and "56 m above ground" then just means "no ground yet".)
            bool upset = onGround && now - mv.LastSnapMs > 2000
                && (ENTITY.IS_ENTITY_UPSIDEDOWN(mv.Veh) || ENTITY.GET_ENTITY_HEIGHT_ABOVE_GROUND(mv.Veh) > 3f);
            // Glide pulls hard, so a copy more than 5 m off for a second is stuck on something: snap it (in view too:
            // a wagon fell 51 m behind on screen at 6 m/s before the old 60 m rule snapped it, 30 Oct).
            if (gap <= VehicleBlockedGap) mv.FarSinceMs = -1;
            else if (mv.FarSinceMs < 0) mv.FarSinceMs = now;
            // At most one snap a second: a copy where our ground hasn't loaded fell and snapped every frame (122 in 10 s, 30 Oct).
            bool snap = now - mv.LastSnapMs > 1000 && (gap > VehicleSnapDistance || (mv.FarSinceMs >= 0 && now - mv.FarSinceMs > 1000));
            if (snap || upset)
            {
                if (onGround) target = OnGround(target);
                ENTITY.SET_ENTITY_COORDS_NO_OFFSET(mv.Veh, target, false, false, false);
                if (onGround) ENTITY.SET_ENTITY_ROTATION(mv.Veh, 0f, 0f, v.Rotation.Z, 2, true);
                else ENTITY.SET_ENTITY_ROTATION(mv.Veh, v.Rotation.X, v.Rotation.Y, v.Rotation.Z, 2, true);
                ENTITY.SET_ENTITY_VELOCITY(mv.Veh, CoopScript.ToGame(v.Velocity));
                mv.LastDriveMs = 0;
                mv.LastSnapMs = now;
                mv.FarSinceMs = -1;
                _snaps++;
                if (now - mv.LastSnapLogMs > 5000)
                {
                    mv.LastSnapLogMs = now;
                    CoopScript.Log($"snapped vehicle {v.Id} model {v.Model:X8}: gap {gap:0.0} m, upside down {ENTITY.IS_ENTITY_UPSIDEDOWN(mv.Veh)}, " +
                                   $"above ground {ENTITY.GET_ENTITY_HEIGHT_ABOVE_GROUND(mv.Veh):0.0} m, owner speed {v.Velocity.Length:0.0}");
                }
                return;
            }
            _gapSum += gap; _gapCount++; if (gap > _gapMax) _gapMax = gap;

            if (VehicleMode == "glide") { Glide(mv, v, target, current, onGround, copyDrives, now); return; }

            // Someone has to hold the reins so the horses pull (or the engine of
            // a boat runs): the copy of the owner's driver, else a hidden stand-in.
            int driver = DriverFor(mv, copyDrives, now);
            if (driver == 0) return;

            // Drive like the game does: towards where the real one is heading at
            // its speed, a little faster when behind, slower when ahead.
            if (now - mv.LastDriveMs >= Peds.RetaskEveryMs * 2)
            {
                mv.LastDriveMs = now;
                var vel = CoopScript.ToGame(v.Velocity);
                float speed = new Vector3(vel.X, vel.Y, 0f).Length();
                if (speed < 0.5f && gap < 2f)
                {
                    TASK.TASK_VEHICLE_DRIVE_TO_COORD(driver, mv.Veh, current, 0f, 0UL, v.Model, DriveMode, 3f, 0f);
                }
                else
                {
                    var toTarget = target - current;
                    float ahead = speed > 0.1f ? Vector3.Dot(toTarget, vel / speed) : 0f;   // + = we're behind
                    float command = Math.Max(1f, speed + Math.Max(-2f, Math.Min(3f, ahead * 0.5f)));
                    TASK.TASK_VEHICLE_DRIVE_TO_COORD(driver, mv.Veh, target + vel * 1.5f, command, 0UL, v.Model, DriveMode, 1f, 0f);
                }
            }

            // Drifted: steer the velocity back towards the line. Built from the
            // owner's velocity (never from our current one, which would pile up
            // frame after frame) and capped, so it can't run away.
            if (gap > 4f)
            {
                var cur = ENTITY.GET_ENTITY_VELOCITY(mv.Veh, 0);
                var owner = CoopScript.ToGame(v.Velocity);
                var pull = (target - current) * 0.5f;
                var want = new Vector3(owner.X + pull.X, owner.Y + pull.Y, 0f);
                float max = new Vector3(owner.X, owner.Y, 0f).Length() + 4f;
                if (want.Length() > max) want = want.Normalized * max;
                ENTITY.SET_ENTITY_VELOCITY(mv.Veh, new Vector3(want.X, want.Y, onGround ? cur.Z : owner.Z + pull.Z));
            }
        }

        const float BoatOffWater = 1.5f;

        // The water surface below a point, probed from 50 m above it (GET_WATER_HEIGHT found none there on the river).
        internal static unsafe bool WaterAt(Vector3 at, out float height)
        {
            float h = 0f;
            bool ok = WATER.TEST_VERTICAL_PROBE_AGAINST_ALL_WATER(at.X, at.Y, at.Z + 50f, 0, &h) != 0;
            height = h;
            return ok;
        }

        void Glide(MirrorVehicle mv, VehicleState v, Vector3 target, Vector3 current, bool onGround, bool copyDrives, long now)
        {
            bool draft = (v.Flags & VehicleFlags.Draft) != 0;
            int driver = draft && now - mv.LastSpeedMs >= VehicleSteer.DriveEveryMs ? DriverFor(mv, copyDrives, now) : 0;
            VehicleSteer.Glide(mv.Veh, v.Model, target, current, CoopScript.ToGame(v.Velocity), v.Rotation.Z, onGround, draft, driver, ref mv.LastSpeedMs, now);
        }

        void LogStats(long now)
        {
            if (now - _lastStatsMs < 10000) return;
            _lastStatsMs = now;
            if (_gapCount > 0 || _snaps > 0)
                CoopScript.Log($"vehicles ({VehicleMode}): {_vehicles.Count} copies, gap avg {_gapSum / Math.Max(1, _gapCount):0.0} m, max {_gapMax:0.0} m, snaps {_snaps}");
            _gapSum = 0; _gapCount = 0; _gapMax = 0; _snaps = 0;
            if (_deaths > 0)
                CoopScript.Log($"copy deaths: {_deaths} copies died here after the owner's NPC, {_deathMsSum / _deaths} ms avg, max {_deathMsMax} ms after health 0; their ids:{_deathIds}");
            _deaths = 0; _deathMsSum = 0; _deathMsMax = 0; _deathIds = "";
        }
        int _deaths; long _deathMsSum, _deathMsMax;
        string _deathIds = "";   // the owner's log names the same ids ("our NPC N died")

        // Driving style for the copies' drivers (GTA-family "normal").
        public static int DriveMode = 786603;

        int DriverFor(MirrorVehicle mv, bool copyDrives, long now)
        {
            int seated = VEHICLE.GET_PED_IN_VEHICLE_SEAT(mv.Veh, -1);
            if (copyDrives)
            {
                // The copied driver sits down in the people pass; make room for it.
                if (mv.StandIn != 0) { Peds.Delete(mv.StandIn); mv.StandIn = 0; }
                return seated != mv.StandIn ? seated : 0;
            }
            if (Peds.Exists(mv.StandIn)) return mv.StandIn;
            if (seated != 0) { mv.DriverlessSinceMs = -1; return seated; }   // e.g. a player's puppet
            // Give a player's puppet a second to take the reins before a stand-in does.
            if (mv.DriverlessSinceMs < 0) mv.DriverlessSinceMs = now;
            if (now - mv.DriverlessSinceMs < 1000) return 0;
            int ped = Peds.Spawn(ENTITY.GET_ENTITY_MODEL(PLAYER.PLAYER_PED_ID()), Peds.Position(mv.Veh), 0f);
            if (ped == 0) return 0;
            ENTITY.SET_ENTITY_VISIBLE(ped, false);
            ENTITY.SET_ENTITY_INVINCIBLE(ped, true);
            PED.SET_PED_CAN_BE_TARGETTED(ped, false);
            PED.SET_PED_INTO_VEHICLE(ped, mv.Veh, -1);
            mv.StandIn = ped;
            return ped;
        }

        // Plays a scenario (sitting, leaning, a piano) where the owner's ped plays it. Played in place, one on a seat
        // or a prop sat in mid-air wherever that prop isn't here at that height (another camp, a prop not streamed,
        // the riverboat's piano with the boat elsewhere: 30 Oct, seated NPCs and a partner at a piano floating). Up
        // off the ground: our own seat or prop of any kind right there if there is one, else standing on the ground.
        internal static void PlayScenario(int ped, uint scenario, Vector3 at, float heading)
        {
            var ground = OnGround(at);
            if (at.Z - ground.Z > 0.4f)
            {
                if (TASK.DOES_SCENARIO_EXIST_IN_AREA(at, 1.0f, true, 0, false))
                {
                    TASK.TASK_USE_NEAREST_SCENARIO_TO_COORD_WARP(ped, at, 1.0f, -1, true, false, false, false);
                    return;
                }
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, ground, heading, false, false, false);
                return;
            }
            ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, at, heading, false, false, false);
            TASK.TASK_START_SCENARIO_IN_PLACE_HASH(ped, scenario, -1, true, 0, heading, false);
        }

        // The ground under a point (searching from a little above it), else the point.
        static unsafe Vector3 OnGround(Vector3 p)
        {
            float z = 0f;
            return MISC.GET_GROUND_Z_FOR_3D_COORD(p.X, p.Y, p.Z + 5f, &z, false) ? new Vector3(p.X, p.Y, z) : p;
        }

        void UpdateTrain(TrainState t, long now)
        {
            if (!_trains.TryGetValue(t.Id, out var mt) || mt.Config != t.Config || !Peds.Exists(mt.Train))
            {
                if (mt != null) RemoveTrain(t.Id);
                if (_missingModels.Contains(t.Config)) return;
                ClearOwnTrains(CoopScript.ToGame(t.Position), "a partner's train comes here");   // never one on top of the other
                CoopScript.Trace($"train {t.Id}: create {t.Config:X8}");
                int train = TrainConfigs.Create(t.Config, CoopScript.ToGame(t.Position), t.Direction, false);
                if (train == 0)
                {
                    _missingModels.Add(t.Config);
                    CoopScript.Log($"cannot create train config {t.Config:X8}");
                    return;
                }
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(train, true, true);
                ENTITY.SET_ENTITY_INVINCIBLE(train, true);
                VEHICLE._SET_TRAIN_STOPS_FOR_STATIONS(train, false);   // it stops when the owner's stops
                mt = new MirrorTrain { Train = train, Config = t.Config, BornMs = now, Cars = TrainDrive.Cars(train) };
                // A fresh copy keeps the config's default locks, while the owner's mission opened its cabins
                // (12 Dec: train robbery cabins closed for everyone but the host). Guests can always get in.
                VEHICLE.SET_VEHICLE_DOORS_LOCKED(train, 1);
                foreach (int c in mt.Cars) VEHICLE.SET_VEHICLE_DOORS_LOCKED(c, 1);
                _trains[t.Id] = mt;
                float away = Peds.Position(train).DistanceTo(Peds.Position(PLAYER.PLAYER_PED_ID()));
                CoopScript.Log($"train {t.Id}: created config {t.Config:X8} with {t.Cars} cars ({mt.Cars.Count} here at once), {away:0} m from us");
            }
            // We drive this copy ourselves: the owner's train follows ours (TrainDrive).
            if (Sync.Trains && VEHICLE.GET_PED_IN_VEHICLE_SEAT(mt.Train, -1) == PLAYER.PLAYER_PED_ID()) return;

            var target = CoopScript.ToGame(t.Position);
            var current = Peds.Position(mt.Train);
            if (current.DistanceTo(target) > TrainFixDistance && now - mt.LastFixMs > 2000)
            {
                VEHICLE.SET_MISSION_TRAIN_COORDS(mt.Train, target);   // back onto the right spot of the track
                mt.LastFixMs = now;
                CoopScript.Log($"train {t.Id}: moved {current.DistanceTo(target):0} m to catch up");
            }
            // Same speed as the owner's, a little more or less to close a gap
            // along the track.
            TrainDrive.Follow(mt.Train, target, t.Speed);
        }

        unsafe void RemoveTrain(ushort id)
        {
            if (_trains.TryGetValue(id, out var mt) && Peds.Exists(mt.Train))
            {
                int h = mt.Train;
                if (Sync.Trains) TrainDrive.EmptySeats(h);   // stand-ins and copies sit in it now
                DeleteTrain(ref h);
                if (Peds.Exists(mt.Train)) { _oldTrains.Add(mt.Train); CoopScript.Log($"train {id}: the old copy is still there: removing it again"); }
            }
            // Its carriages too: an engine the game removed (out of range, say) left them standing on the track, and a
            // new copy came on top (the author in a tester's game 30 Oct, still several trains after the copies were rebuilt).
            if (mt != null)
            {
                int left = 0;
                foreach (int c in mt.Cars)
                    if (Peds.Exists(c)) { left++; Peds.Delete(c); }
                if (left > 0) CoopScript.Log($"train {id}: {left} carriages of the old copy removed");
            }
            _trains.Remove(id);
        }

        static unsafe void DeleteTrain(ref int h)
        {
            int t = h;
            VEHICLE.DELETE_MISSION_TRAIN(&t);
            h = t;
        }

        void RemoveVehicle(ushort id)
        {
            if (_vehicles.TryGetValue(id, out var mv)) { Blips.Remove(ref mv.Blip); Peds.Delete(mv.StandIn); Peds.Delete(mv.Veh); }
            _vehicles.Remove(id);
        }

        // For the state we broadcast (which copy we sit in) and for seating
        // other players' puppets in the copies.
        public int HandleOf(ushort id) => _mirrors.TryGetValue(id, out var m) && Peds.Exists(m.Ped) && !ENTITY.IS_ENTITY_DEAD(m.Ped) ? m.Ped : 0;

        public IEnumerable<(uint model, Vector3 pos)> CopyModels() => _mirrors.Values.Where(m => Peds.Exists(m.Ped)).Select(m => (m.Model, Peds.Position(m.Ped)));
        public IEnumerable<int> CopyHandles() => _mirrors.Values.Select(m => m.Ped).Where(Peds.Exists);

        public int VehicleHandle(ushort id) => id != 0 && _vehicles.TryGetValue(id, out var mv) && Peds.Exists(mv.Veh) ? mv.Veh
            : Sync.Trains && id != 0 && _trains.TryGetValue(id, out var mt) && Peds.Exists(mt.Train) ? mt.Train : 0;   // a train: its engine

        public ushort IdOfVehicle(int handle)
        {
            foreach (var kv in _vehicles) if (kv.Value.Veh == handle) return kv.Key;
            if (Sync.Trains) foreach (var kv in _trains) if (kv.Value.Train == handle) return kv.Key;
            return 0;
        }

        // Does what the NPC is busy with in the owner's game (sitting, leaning,
        // hands up, cowering, lying limp, brawling, on a rope). True while it is: no steering then.
        bool ActOut(Mirror m, EntityState e, IDictionary<byte, Puppet> puppets, long now)
        {
            var action = e.Action;
            if (action == EntityAction.Fighting && !Sync.Brawling) action = EntityAction.None;
            if (action == EntityAction.Lassoed && !Sync.Lasso) action = EntityAction.None;
            // Some scenarios walk about (carrying, patrolling): just follow those.
            if (action == EntityAction.Scenario && e.Velocity.Length > 0.6f) action = EntityAction.None;
            uint scenario = action == EntityAction.Scenario ? e.Scenario : 0;
            bool changed = action != m.Action || scenario != m.Scenario;
            if (changed)
            {
                if (m.Action != EntityAction.None)
                {
                    if ((e.Flags & (EntityFlags.Fleeing | EntityFlags.Animal)) != 0) TASK.CLEAR_PED_TASKS_IMMEDIATELY(m.Ped, false, true);   // run now (#126)
                    else TASK.CLEAR_PED_TASKS(m.Ped, false, false);   // stand up, hands down
                }
                if (m.Action == EntityAction.Lassoed && m.LassoHolder != 0 && Peds.Exists(m.LassoHolder)
                    && m.LassoHolder != PLAYER.PLAYER_PED_ID())   // never cut a rope our own character holds
                    TASK.CLEAR_PED_TASKS(m.LassoHolder, false, false);   // off the rope (the puppet is re-tasked next tick)
                m.LassoHolder = 0;
                m.Action = action;
                m.Scenario = scenario;
                m.LastTaskMs = 0;
            }
            if (action == EntityAction.None) return false;

            var at = CoopScript.ToGame(e.Position);
            switch (action)
            {
                case EntityAction.Scenario:
                    if (!changed)
                    {
                        bool playing = PED.IS_PED_USING_ANY_SCENARIO(m.Ped);
                        Peds.NoteScenario(playing);
                        // Started once and then interrupted (bumped, reacted, or it didn't start): about 4 in 10 busy copies
                        // stood about in beta.6 logs. Tried again every 3 s while it isn't doing it.
                        if (playing || now - m.LastTaskMs < 3000) break;
                    }
                    PlayScenario(m.Ped, scenario, at, e.Heading);
                    m.LastTaskMs = now;
                    break;
                case EntityAction.HandsUp:
                    if (changed) TASK.TASK_HANDS_UP(m.Ped, -1, 0, -1, false);
                    break;
                case EntityAction.Cower:
                    if (changed) TASK.TASK_COWER(m.Ped, -1, 0, null);
                    break;
                case EntityAction.Fighting:
                    {
                        // Brawling with a player in the owner's game: brawl with the same player here. Its
                        // fists can't actually hurt anyone (Melee.cs zeroes what reaches us; puppets' traps
                        // skip copies): the damage comes from the owner's game, like with bullets.
                        int enemy = FightTarget(e, puppets);
                        if (enemy == 0) return false;   // nobody here to fight: follow instead
                        if (Peds.Position(m.Ped).DistanceTo(Peds.Position(enemy)) > 25f) return false;   // too far: follow first
                        if (now - m.LastTaskMs < 800) break;
                        m.LastTaskMs = now;
                        m.Standing = false;
                        TASK.TASK_COMBAT_PED(m.Ped, enemy, 0, 16);
                        break;
                    }
                case EntityAction.Lassoed:
                    {
                        // On a player's rope in the owner's game: that player's stand-in (or we) ropes the
                        // copy here, so the rope, the struggle and the dragging are the game's own. An NPC
                        // holds it (255): no rope here, just the ragdoll of being dragged, as before.
                        int holder = LassoHolder(e, puppets);
                        if (holder == PLAYER.PLAYER_PED_ID()) break;   // ours: our own rope is on it already
                        if (holder == 0) goto default;   // an NPC holds it, or the holder isn't here: just the ragdoll of being dragged
                        if (!PED.IS_PED_LASSOED(m.Ped) && Peds.Position(m.Ped).DistanceTo(Peds.Position(holder)) < 10f)
                        {
                            TASK.TASK_LASSO_PED(holder, m.Ped);
                            m.LassoHolder = holder;
                            CoopScript.Log($"copy {e.Id} roped by {_link?.NameOf(e.Lassoer) ?? "a partner"}'s stand-in");
                        }
                        if (now - m.LastTaskMs < 800) break;
                        m.LastTaskMs = now;
                        if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                            ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                        break;
                    }
                default:   // knocked over or hogtied: limp, where the owner's lies
                    if (now - m.LastTaskMs < 800) break;
                    m.LastTaskMs = now;
                    if (Peds.Position(m.Ped).DistanceTo(at) > 2f)
                        ENTITY._SET_ENTITY_COORDS_AND_HEADING(m.Ped, at, e.Heading, false, false, false);
                    PED.SET_PED_TO_RAGDOLL(m.Ped, 1500, 1500, 0, false, false, null);
                    break;
            }
            return true;
        }

        // Greetings and taunts we give a copy (v15, [Gameplay] Talk): the game answers them here
        // (a copy is a real ped, just an obedient one), and the owner is told so the real NPC
        // answers there too. A copy facing us is the visible answer while the owner's word travels.
        long _talkScanMs;
        void TalkScan(long now)
        {
            if (!Sync.Talk || Bubbles || now - _talkScanMs < 250) return;
            _talkScanMs = now;
            int me = PLAYER.PLAYER_ID();
            var mePos = Game.Player.Character.Position;
            foreach (var kv in _mirrors)
            {
                var m = kv.Value;
                if (!Peds.Exists(m.Ped) || ENTITY.IS_ENTITY_DEAD(m.Ped) || !PED.IS_PED_HUMAN(m.Ped)) continue;
                if (Peds.Position(m.Ped).DistanceTo(mePos) > 5f) continue;
                ActionKind kind;
                if (PED.GET_IS_PED_RESPONDING_TO_NEGATIVE_INTERACTION(m.Ped, me)) kind = ActionKind.Antagonize;
                else if (PED.GET_IS_PED_RESPONDING_TO_POSITIVE_INTERACTION(m.Ped, me))
                    kind = PED._IS_PED_COWERING(m.Ped) || PED.IS_PED_FLEEING(m.Ped) ? ActionKind.Defuse : ActionKind.Greet;
                else continue;
                if (now - m.TalkSentMs < 4000) continue;
                m.TalkSentMs = now;
                _link?.SendAction(_ownerId, kind, kv.Key);
                if (m.Action == EntityAction.None) TASK.TASK_TURN_PED_TO_FACE_ENTITY(m.Ped, PLAYER.PLAYER_PED_ID(), 2500, 0f, 0f, 0f);
                CoopScript.Log($"talk: a {kind.ToString().ToLowerInvariant()} for copy {kv.Key} ({m.Model:X8}): told the owner");
            }
        }

        // Who a brawling copy goes for: us, or the stand-in of the player it fights.
        int FightTarget(EntityState e, IDictionary<byte, Puppet> puppets)
        {
            if (e.Aim == _myId) { var me = Game.Player.Character; return me != null && me.Exists() ? me.Handle : 0; }
            return e.Aim != 0 && puppets.TryGetValue(e.Aim, out var p) && p.Exists ? p.Handle : 0;
        }

        // Who holds the rope here: the stand-in of the player who holds it in the owner's
        // game (0: an NPC holds it, or that player isn't here).
        int LassoHolder(EntityState e, IDictionary<byte, Puppet> puppets)
        {
            if (e.Lassoer == _myId) return PLAYER.PLAYER_PED_ID();
            return e.Lassoer != 0 && e.Lassoer != 255 && puppets.TryGetValue(e.Lassoer, out var p) && p.Exists ? p.Handle : 0;
        }

        Vector3 TargetOf(EntityState e, IDictionary<byte, Puppet> puppets)
        {
            if (e.Aim == _myId) return Game.Player.Character.Position;
            if (e.Aim != 0 && puppets.TryGetValue(e.Aim, out var p) && p.Exists) return p.Position;
            // Firing at something we don't copy (another NPC): straight ahead.
            double r = e.Heading * Math.PI / 180.0;
            return CoopScript.ToGame(e.Position) + new Vector3((float)-Math.Sin(r) * 20f, (float)Math.Cos(r) * 20f, 1f);
        }

        static unsafe void EnsureGroups()
        {
            if (_neutralGroup != 0) return;
            uint n = 0, h = 0;
            PED.ADD_RELATIONSHIP_GROUP("COOP_COPIES", &n);
            PED.ADD_RELATIONSHIP_GROUP("COOP_HOSTILE", &h);
            uint player = MISC.GET_HASH_KEY("PLAYER");
            // 3 = neutral, 5 = hate; set both ways.
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(3, n, player);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(3, player, n);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(5, h, player);
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(5, player, h);
            _neutralGroup = n;
            _hostileGroup = h;
            CoopScript.Log($"relationship groups: copies {n:X8}, hostile {h:X8}");
        }

        // A ped in one of our copy groups is a copy, whoever lost track of it (a delete
        // that didn't take while it was mounted or carried, an earlier owner change, an
        // earlier script instance): never a real NPC of this game.
        internal static bool IsCopyGroup(int ped)
        {
            if (_neutralGroup == 0) EnsureGroups();   // an owner that was never a follower (a reloaded script, say) sweeps the last instance's copies too
            uint g = PED.GET_PED_RELATIONSHIP_GROUP_HASH(ped);
            return g == _neutralGroup || g == _hostileGroup;
        }

        internal static void SuppressAmbient()
        {
            PED._SET_AMBIENT_PED_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            PED.SET_SCENARIO_PED_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            PED._SET_AMBIENT_ANIMAL_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            VEHICLE.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            VEHICLE.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME(0f);
            VEHICLE.SET_PARKED_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME(0f);
        }

        // People our own game spawned before suppression kicked in. Card tables' players and our own peds are
        // kept. People our own scripts made (mission entities: the camp's gang, a side quest's stranger) are hidden
        // rather than deleted, since their scripts expect them, and come back when we stop showing the owner's world
        // (Clear): the owner's game sends its own copies of them, so keeping ours doubled everyone (bug #4: "when he
        // joins at the camp he sees double NPCs"). [Gameplay] OwnMissionsAsGuest=Yes keeps them as before.
        void ClearLocalPeds(IEnumerable<Puppet> puppets, List<EntityState> states)
        {
            var me = Game.Player.Character;
            var keep = new HashSet<int>(_mirrors.Values.Select(m => m.Ped)) { me.Handle };
            keep.UnionWith(MissionDialogue.Proxies);   // StoryTalkAnywhere's invisible speakers
            foreach (var p in puppets) { keep.Add(p.Handle); keep.Add(p.HorseHandle); }
            if (me.IsOnMount && me.CurrentMount != null) keep.Add(me.CurrentMount.Handle);
            var horse = Game.Player.ActiveHorse;
            if (horse != null) keep.Add(horse.Handle);
            // Our horse by every name the game has for it (the saddle horse alone missed some players' horses: 29 Oct,
            // guests who couldn't call or ride theirs), and any horse we stand at (getting on it).
            keep.Add(PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID()));
            keep.Add(PED._GET_LAST_MOUNT(me.Handle));

            foreach (int gone in _service.Keys.Where(k => !Peds.Exists(k)).ToList()) _service.Remove(gone);
            var mePos = me.Position;
            int orphans = 0, hid = 0, removedHostile = 0;
            foreach (int h in EntityScan.Peds(new[] { mePos }, ClearRadius))
            {
                if (keep.Contains(h) || !Peds.Exists(h) || PED.IS_PED_A_PLAYER(h)) continue;
                if (IsCopyGroup(h)) orphans++;   // a copy we lost track of: a mission entity, but ours to delete
                else
                {
                    uint model = ENTITY.GET_ENTITY_MODEL(h);
                    if (PED._IS_THIS_MODEL_A_HORSE(model))
                    {
                        if (Peds.Position(h).DistanceTo(mePos) < 3f) continue;   // we may be getting on it
                        // A wagon's team: a copied wagon's horses came with it (not copies of their own), and hiding them
                        // left a horseless wagon driving along (the author in a tester's game 30 Oct). Our own wagons go with
                        // their horses below.
                        if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                        // Hidden, never removed: a removed camp horse was put straight back by the camp script, once a
                        // second (guests in the host's story stand in the same camp, 29 Oct); hidden ones come back
                        // when our game runs the area again. Logged once per breed.
                        if (Hide(h) && _horseLogged.Add((int)model)) CoopScript.Log($"guest clear: horses of breed {model:X8} hidden while showing the owner's world (ours kept: saddle {horse?.Handle ?? 0}, active {PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID())}, last {PED._GET_LAST_MOUNT(me.Handle)})");
                        continue;
                    }
                    if (TableGames.CardPlayer(h)) continue;
                    if (PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;   // goes with its wagon below
                    if (Peds.Position(h).DistanceTo(mePos) > ClearRadius) continue;
                    if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h))
                    {
                        if (Sync.OwnMissionsAsGuest || Peds.Ours.Contains(h)) continue;   // never the mod's own peds (wagon drivers, carried bodies, partners' horses)
                        if (IsService(h))
                        {
                            if (!_service.ContainsKey(h))
                            {
                                _service[h] = model;
                                LogOwner(h);
                                if (_hidden.Remove(h)) { ENTITY.SET_ENTITY_VISIBLE(h, true); ENTITY.SET_ENTITY_COLLISION(h, true, true); ENTITY.FREEZE_ENTITY_POSITION(h, false); }
                                CoopScript.Log($"service people: kept ours {model:X8} (ped {h}) visible for us to deal with ({_service.Count} kept)");
                            }
                            continue;
                        }
                        // Removed, not hidden: one of ours that fights us or dislikes/hates us (hidden people still shoot and
                        // grab: a hideout's Del Lobos pinned a guest, robbers and ambushers (dislike, 4) the author, invisible,
                        // 31 Oct). The rest stay hidden: removing a horse race's 12 riders made its script put them straight back
                        // every 2 s, fresh and visible, and one of the horses killed the author. The host's copies never get here
                        // (IsCopyGroup above).
                        LogOwner(h);
                        int rel = PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, me.Handle);
                        if (rel == 4 || rel == 5 || PED.IS_PED_IN_COMBAT(h, me.Handle))
                        {
                            _hidden.Remove(h);
                            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);   // ours to delete (it's the hideout script's)
                            Peds.Delete(h);
                            removedHostile++;
                        }
                        else if (Hide(h)) hid++;
                        continue;
                    }
                    // The owner's snapshot has this very person here (same model, right spot, no copy yet):
                    // kept for Update to bind as the mirror (v14: the old delete + spawn was the visible pop).
                    if (WantedForAdoption(h, states)) continue;
                }
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);   // ambient peds can only be deleted as mission entities
                Peds.Delete(h);
            }
            if (orphans > 0) CoopScript.Log($"swept {orphans} orphan copies");
            if (removedHostile > 0) CoopScript.Log($"guest clear: removed {removedHostile} of our own script-made people who fight, dislike or hate us");
            if (hid > 0) CoopScript.Log($"hid {hid} of our own script-made people (camp, side quests) while showing the owner's world ({_hidden.Count} hidden)" +
                                        (_reshown > 0 ? $", {_reshown} of them again (their script had shown them)" : ""));
            _reshown = 0;

            var keepVehicles = new HashSet<int>(_vehicles.Values.Select(v => v.Veh)) { Peds.VehicleOf(me.Handle) };
            KeepTrains(keepVehicles);
            bool ownTrain = false;
            foreach (int h in EntityScan.Vehicles(new[] { mePos }, ClearRadius))
            {
                if (keepVehicles.Contains(h) || !Peds.Exists(h) || ENTITY.IS_ENTITY_A_MISSION_ENTITY(h)) continue;
                if (Peds.Position(h).DistanceTo(mePos) > ClearRadius) continue;
                if (TrainDrive.IsTrain(h)) { ownTrain |= !_stuckTrains.Contains(h); continue; }
                ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);
                Peds.Delete(h);
            }
            // Over 30 of the game's scripts (missions, a roadside event, fishing) switch its own trains back on when they end.
            if (_trainsOff) VEHICLE.SET_RANDOM_TRAINS(false);
            FinishOwnTrains();
            if (ownTrain) ClearOwnTrains(mePos, "near us");
        }

        // A train can still be there in the frame we delete it (27 of 27 in beta.17's logs), so it's looked at again a second
        // later. One that stays is handed back to the game: kept as ours, it would stand there for good.
        unsafe void FinishOwnTrains()
        {
            foreach (var kv in _goingTrains.ToList())
            {
                int h = kv.Key;
                if (!Peds.Exists(h)) CoopScript.Log($"our own train {kv.Key} is gone (asked {kv.Value}x)");
                else if (kv.Value < TrainTries)
                {
                    ENTITY.SET_ENTITY_AS_MISSION_ENTITY(h, true, true);
                    DeleteTrain(ref h);
                    _goingTrains[kv.Key]++;
                    continue;
                }
                else
                {
                    VEHICLE.SET_MISSION_TRAIN_AS_NO_LONGER_NEEDED(&h, true);
                    _stuckTrains.Add(kv.Key);
                    CoopScript.Log($"our own train {kv.Key}: still there after we asked {kv.Value}x, handed back to the game");
                }
                _goingTrains.Remove(kv.Key);
            }
        }

        // The partner's trains we show, engine and carriages as the game has them now (more can come after it was made).
        void KeepTrains(HashSet<int> keep)
        {
            foreach (var kv in _trains)
            {
                var t = kv.Value;
                if (!Peds.Exists(t.Train)) continue;
                var cars = TrainDrive.Cars(t.Train);
                keep.Add(t.Train);
                keep.UnionWith(cars);
                keep.UnionWith(t.Cars);
                if (t.CarsLogged || _lastClearMs - t.BornMs < 2000) continue;
                t.CarsLogged = true;
                // Before 0.9.3-beta.17 the clear removed every carriage that isn't a mission entity, one by one.
                CoopScript.Log($"train {kv.Key}: {cars.Count} carriages after 2 s ({t.Cars.Count} at once), {cars.Count(c => !ENTITY.IS_ENTITY_A_MISSION_ENTITY(c))} of them not mission entities: all kept");
            }
        }

        // Our own trains while a partner's world shows, each as a whole: this clear used to delete them (and, it seems,
        // the carriages of the copies) car by car; players' games often ended within seconds of a new train (31 Dec logs).
        void ClearOwnTrains(Vector3 at, string why)
        {
            if (Bubbles) return;   // our own world is the real one there (BubbleCrowd decides)
            var keep = new HashSet<int> { Peds.VehicleOf(PLAYER.PLAYER_PED_ID()) };
            KeepTrains(keep);
            var cars = EntityScan.Vehicles(new[] { at }, 600f).Where(v => Peds.Exists(v) && TrainDrive.IsTrain(v)).ToDictionary(v => v, TrainDrive.Cars);
            _stuckTrains.RemoveWhere(t => !Peds.Exists(t));
            // The game's own trains mostly ignore DELETE_MISSION_TRAIN (15 of 18 stayed in beta.18's logs). Its scripts clear them
            // with DELETE_ALL_TRAINS, which may take every train: only with no copy, no script's train near and nobody of us aboard.
            int ours = Peds.VehicleOf(PLAYER.PLAYER_PED_ID());
            bool all = !_trains.Values.Any(t => Peds.Exists(t.Train)) && !cars.Keys.Any(v => ENTITY.IS_ENTITY_A_MISSION_ENTITY(v))
                       && (ours == 0 || !TrainDrive.IsTrain(ours));
            bool askedAll = false;
            foreach (int v in TrainMatch.Removable(cars, keep))
            {
                if (_stuckTrains.Contains(v) || _goingTrains.ContainsKey(v) || _oldTrains.Contains(v)) continue;
                uint model = ENTITY.GET_ENTITY_MODEL(v);
                float far = Peds.Position(v).DistanceTo(at);
                // A script's own train (a story mission's) stays, as before: its script expects it.
                bool script = ENTITY.IS_ENTITY_A_MISSION_ENTITY(v);
                int h = v;
                if (!script)
                {
                    CoopScript.Trace($"train: remove our own {v}{(all ? " (all trains)" : "")}");
                    if (!all) { ENTITY.SET_ENTITY_AS_MISSION_ENTITY(v, true, true); DeleteTrain(ref h); }
                    else if (!askedAll) { VEHICLE.DELETE_ALL_TRAINS(); askedAll = true; }
                    _goingTrains[v] = 1;
                }
                else { _stuckTrains.Add(v); _stuckTrains.UnionWith(cars[v]); }
                CoopScript.Log($"our own train {v} (model {model:X8}, {cars[v].Count} carriages, {far:0} m away; {why}): " +
                               (script ? "a script's, left as it is" : all ? "asked the game to remove all its trains" : $"asked the game to remove it as a whole ({_trains.Count} copies here)"));
            }
        }

        // An ambient person the owner's latest snapshot has right here (same model, no copy yet): kept so
        // Update can bind it as the mirror instead of this clear deleting it and a copy spawning on top.
        bool WantedForAdoption(int h, List<EntityState> states)
        {
            if (states.Count == 0 || ENTITY.IS_ENTITY_DEAD(h)) return false;
            uint model = ENTITY.GET_ENTITY_MODEL(h);
            var at = Peds.Position(h);
            foreach (var s in states)
                if (!s.Dead && s.Model == model && !_mirrors.ContainsKey(s.Id)
                    && (s.Flags & (EntityFlags.Protected | EntityFlags.PlayerHorse)) == 0
                    && at.DistanceTo(CoopScript.ToGame(s.Position)) <= Adoption.MaxDistance)
                    return true;
            return false;
        }

        // A matching ambient ped of ours right where the owner's NPC is, bound as the mirror (v14: the old
        // delete + spawn popped in towns). Guests only: in bubbles our own people are the real world here.
        int Adopt(EntityState e)
        {
            if (Bubbles || e.Dead || (e.Flags & (EntityFlags.Protected | EntityFlags.PlayerHorse)) != 0) return 0;
            var at = CoopScript.ToGame(e.Position);
            var me = Game.Player.Character;
            var cands = new List<AdoptCandidate>();
            foreach (int h in EntityScan.PedsNear(at, Adoption.MaxDistance))
            {
                if (!Peds.Exists(h) || PED.IS_PED_A_PLAYER(h) || ENTITY.IS_ENTITY_DEAD(h)) continue;
                if (Peds.Ours.Contains(h) || IsCopyGroup(h) || _hidden.Contains(h)) continue;
                if (ENTITY.IS_ENTITY_A_MISSION_ENTITY(h)) continue;   // a game script's ped: its script expects it
                if (TableGames.CardPlayer(h) || PED._GET_VEHICLE_DRAFT_HORSE_IS_ATTACHED_TO(h) != 0) continue;
                uint model = ENTITY.GET_ENTITY_MODEL(h);
                if (model != e.Model) continue;
                if (PED._IS_THIS_MODEL_A_HORSE(model)
                    && (Peds.Position(h).DistanceTo(me.Position) < 3f   // we may be getting on it
                        || h == PLAYER._GET_ACTIVE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID())
                        || h == PED._GET_LAST_MOUNT(me.Handle))) continue;
                cands.Add(new AdoptCandidate { Handle = h, Model = model, Position = CoopScript.ToNet(Peds.Position(h)) });
            }
            int ped = Adoption.Pick(cands, e.Model, e.Position);
            if (ped == 0) return 0;
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, true, true);   // ours to steer and remove now
            Peds.Ours.Add(ped);   // never hidden or cleared as a stray while it's a mirror
            CoopScript.Log($"adopted our own {e.Model:X8} as the copy of {e.Id}: no delete + spawn");
            return ped;
        }

        // Migration, owner side: this stream id of the follower's world is our own real ped
        // (they simulate it now): Update binds it instead of spawning a copy.
        public void Bind(ushort id, int handle, int oldMaxHealth)
        {
            _bound[id] = (handle, oldMaxHealth);
            CoopScript.Log($"migration: our {handle} answers to {id} in the holder's stream");
        }

        // The holder let go: our real ped is ours again. Its stream entry can still come for a
        // round or two (their snapshot was already on the wire): ignored until it stops (_released).
        public void Unbind(ushort id)
        {
            if (!_bound.TryGetValue(id, out var b)) return;
            _bound.Remove(id);
            _released.Add(id);
            if (_mirrors.TryGetValue(id, out var m) && m.Bound)
            {
                Blips.Remove(ref m.Blip);
                _mirrors.Remove(id);
                if (Peds.Exists(m.Ped)) HandBack(id, m.Ped, m.OldMaxHealth);
            }
        }

        // Migration, follower side: the owner granted us this copy's real one: the copy IS the real
        // one for us from now on — trap and copy group off, our OwnWorld streams it as ours.
        // Returns the ped for the caller's Taken answer (0: no live copy of it, the grant lapses).
        public int OnGrant(ushort id, long now)
        {
            if (!_mirrors.TryGetValue(id, out var m) || m.Bound || !Peds.Exists(m.Ped) || ENTITY.IS_ENTITY_DEAD(m.Ped)) return 0;
            int ped = m.Ped;
            _mirrors.Remove(id);
            Blips.Remove(ref m.Blip);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(ped));   // our OwnWorld deletes copy-grouped strays
            ENTITY.SET_ENTITY_INVINCIBLE(ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, true);
            PED.SET_PED_MAX_HEALTH(ped, 300);   // the trap's pool comes off; the stream's health fraction carries over
            ENTITY.SET_ENTITY_HEALTH(ped, Math.Max(1, 300 * LastHealthPct(id) / 100), 0);
            _sim[id] = ped;
            CoopScript.Log($"migration: {id} ({m.Model:X8}) granted to us: our game simulates it now");
            return ped;
        }

        // Migrations we hold: the brawl is over when it died or we walked off. Alive, it just becomes
        // ambient here again — the owner's resumed stream adopts it as its copy (Adopt), no pop.
        void SimTick(long now)
        {
            if (_sim.Count == 0) return;
            var me = Game.Player.Character.Position;
            foreach (var kv in _sim.ToList())
            {
                bool dead = !Peds.Exists(kv.Value) || ENTITY.IS_ENTITY_DEAD(kv.Value);
                bool far = !dead && Peds.Position(kv.Value).DistanceTo(me) > 25f;
                if (!dead && !far) continue;
                _sim.Remove(kv.Key);
                _link?.SendAction(_ownerId, ActionKind.Return, kv.Key);
                CoopScript.Log($"migration: {kv.Key} handed back to the owner ({(dead ? "it died" : "we walked off")})");
            }
        }

        // A migrated real ped the follower's stream dropped: ours again, as it was (health by the
        // stream's last word). Dead in their game: dead here too.
        void HandBack(ushort id, int ped, int oldMaxHealth)
        {
            TASK.CLEAR_PED_TASKS(ped, false, false);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(ped));
            ENTITY.SET_ENTITY_AS_MISSION_ENTITY(ped, false, true);
            if (ENTITY.IS_ENTITY_DEAD(ped)) { CoopScript.Log($"migration: {id} died out on loan"); return; }
            PED.SET_PED_MAX_HEALTH(ped, Math.Max(1, oldMaxHealth));
            ENTITY.SET_ENTITY_HEALTH(ped, Math.Max(1, oldMaxHealth * LastHealthPct(id) / 100), 0);
            ENTITY.SET_ENTITY_INVINCIBLE(ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, true);
            CoopScript.Log($"migration: {id} is ours again");
        }

        int LastHealthPct(ushort id)
        {
            foreach (var s in _lastStates) if (s.Id == id) return Math.Max(1, (int)s.HealthPct);
            return 100;
        }

        void Remove(ushort id)
        {
            if (_mirrors.TryGetValue(id, out var m))
            {
                Blips.Remove(ref m.Blip);
                if (m.Bound)   // our own real ped out on loan: handed back, never deleted
                {
                    _bound.Remove(id);
                    _released.Add(id);
                    if (Peds.Exists(m.Ped)) HandBack(id, m.Ped, m.OldMaxHealth);
                }
                else Peds.Delete(m.Ped);
            }
            _mirrors.Remove(id);
        }

        // The owner's NPCs' full looks, by snapshot id (kept while the owner stays).
        readonly Dictionary<ushort, Appearance> _looks = new Dictionary<ushort, Appearance>();

        public void OnLook(ushort id, Appearance a)
        {
            if (_looks.Count > 400) _looks.Clear();
            _looks[id] = a;
        }


        static Dictionary<uint, string> _scriptNames;
        static readonly HashSet<uint> _ownersLogged = new HashSet<uint>();

        static unsafe void LogOwner(int h)
        {
            if (_scriptNames == null)
            {
                _scriptNames = new Dictionary<uint, string>();
                foreach (var n in MissionMap.Scripts()) _scriptNames[MISC.GET_HASH_KEY(n)] = n;
            }
            ulong* arg = stackalloc ulong[4];
            uint owner = ENTITY._GET_ENTITY_SCRIPT(h, arg);
            // Which scripts own the people we hide or remove, once each: the evidence for this rule (31 Oct).
            if (_ownersLogged.Add(owner))
                CoopScript.Log($"guest clear: people of script {owner:X8} ({(_scriptNames.TryGetValue(owner, out var name) ? name : "not in the mission map")}), " +
                               $"model {ENTITY.GET_ENTITY_MODEL(h):X8}, relationship to us {PED.GET_RELATIONSHIP_BETWEEN_PEDS(h, Game.Player.Character.Handle)}, " +
                               $"in combat with us {PED.IS_PED_IN_COMBAT(h, Game.Player.Character.Handle)}");
        }

        // One of our own script-made people out of sight: invisible, no collision, still. True if newly hidden.
        int _reshown;   // hidden people their scripts showed again, hidden again this sweep (logged with it)

        bool Hide(int h)
        {
            // Hidden before, but its script showed it again (a camp's people start their next chore visible and moving:
            // the author in a host's camp 30 Oct, "camp members, each doing their own stuff", twice over): hidden again.
            if (!_hidden.Add(h))
            {
                if (!ENTITY.IS_ENTITY_VISIBLE(h)) return false;
                _reshown++;
            }
            ENTITY.SET_ENTITY_VISIBLE(h, false);
            ENTITY.SET_ENTITY_COLLISION(h, false, false);
            ENTITY.FREEZE_ENTITY_POSITION(h, true);
            return true;
        }

        void ShowHidden()
        {
            if (_hidden.Count == 0) return;
            int back = 0;
            foreach (int h in _hidden)
            {
                if (!Peds.Exists(h)) continue;
                ENTITY.FREEZE_ENTITY_POSITION(h, false);
                ENTITY.SET_ENTITY_COLLISION(h, true, true);
                ENTITY.SET_ENTITY_VISIBLE(h, true);
                back++;
            }
            CoopScript.Log($"our own script-made people back: {back} of {_hidden.Count} (the rest are gone)");
            _hidden.Clear();
        }

        // A copy horse we got on: no longer a copy (no group, no trap, no blip, not steered), and that id isn't copied again.
        void Take(ushort id, Mirror m)
        {
            _mirrors.Remove(id);
            _taken.Add(id);
            Blips.Remove(ref m.Blip);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(m.Ped, PED.GET_PED_RELATIONSHIP_GROUP_DEFAULT_HASH(m.Ped));
            ENTITY.SET_ENTITY_INVINCIBLE(m.Ped, false);
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(m.Ped, true);
            // shortcut: it keeps the copy's big health pool (Peds.TrapHealth), so it's hard to kill; set a real horse's health if players notice
            Peds.Ours.Add(m.Ped);   // never hidden or cleared as one of our own script-made people
            CoopScript.Log($"copy horse {id} ({m.Model:X8}) taken: we rode off on it, it's ours now");
        }

        public unsafe void Clear()
        {
            _service.Clear();
            ShowHidden();
            _taken.Clear(); _madeWay.Clear(); _roomFor.Clear();
            _looks.Clear();
            foreach (var kv in _sim) _link?.SendAction(_ownerId, ActionKind.Return, kv.Key);   // else the owner streams it never again
            _sim.Clear();   // the peds themselves become plain ambient here; the owner's stream re-adopts them
            _released.Clear();
            _bound.Clear();   // bound peds are handed back by the Remove loop below (Bound, never deleted)
            foreach (var id in _mirrors.Keys.ToList()) Remove(id);
            foreach (var id in _vehicles.Keys.ToList()) RemoveVehicle(id);
            foreach (var id in _trains.Keys.ToList()) RemoveTrain(id);
            foreach (int old in _oldTrains) { int h = old; if (Peds.Exists(h)) DeleteTrain(ref h); }
            _oldTrains.Clear();
            foreach (int own in _goingTrains.Keys) { int h = own; if (Peds.Exists(h)) VEHICLE.SET_MISSION_TRAIN_AS_NO_LONGER_NEEDED(&h, true); }
            _goingTrains.Clear();
            _lastStates = new List<EntityState>();
            if (_trainsOff) { VEHICLE.SET_RANDOM_TRAINS(true); _trainsOff = false; }
            _buffer.Clear();
        }

        public int Count => _mirrors.Count;
        public bool Empty => _mirrors.Count == 0 && _vehicles.Count == 0 && _trains.Count == 0 && _hidden.Count == 0;

        // After a tick gap (pause menu, alt-tab, loading): a model asked for just before
        // it hasn't really been loading all that time; give it its 15 s again.
        public void AfterGap() => _loadingSince.Clear();

        List<EntityState> _lastStates = new List<EntityState>();

        // An enemy near `p` that fights (shoots or targets a player) right now.
        public bool CombatNear(Vector3 p, float radius) => _lastStates.Any(e =>
            !e.Dead && (e.Flags & EntityFlags.Hostile) != 0 && ((e.Flags & EntityFlags.Shooting) != 0 || e.Aim != 0)
            && CoopScript.ToGame(e.Position).DistanceTo(p) < radius);
    }
}
