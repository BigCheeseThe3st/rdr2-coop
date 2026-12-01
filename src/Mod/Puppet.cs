// Another player as seen in our world: a ped we spawn and steer, plus a horse
// when they ride. While our game runs the area they are in, it also catches
// hits from our NPCs so their own character can take them.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Puppet
    {
        public uint PedModel { get; private set; }
        public int Handle => _ped;
        public int HorseHandle => _horse;
        public bool HasWaitingHorse => !_wasMounted && Peds.Exists(_horse);   // their horse stands where they got off
        public uint HorseModel => _horseModel;
        int _ped;
        int _horse;
        uint _horseModel;
        int _blip;
        int _threatBlip;
        string _name;
        static uint _pvpGroup;
        long _lastTaskMs;
        bool _standing, _horseStanding;
        // Our player sitting behind this stand-in (ride double): the game threw them off within a second or two when
        // the horse itself was given orders (29 Oct, both ways round). [Testing] RideDoubleSteer picks how the horse
        // is moved then: "rider" orders the stand-in in the saddle (as the game does with a gang member and a passenger),
        // "horse" the old way, "none" not at all. RideDoubleGroup=Yes also puts the stand-in in our group meanwhile.
        public static string CarrySteer = "rider";
        public static bool CarryGroup;
        bool _carrying;
        bool _wasMounted;
        bool _catchHits;
        bool _friendlyFire;
        readonly PuppetAim _aim = new PuppetAim();   // their aim and shots (AimShots.cs)
        public readonly Carrying Carried = new Carrying();   // what they carry (Carrying.cs)

        public bool Exists => Peds.Exists(_ped);
        public Vector3 Position => Peds.Position(_ped);

        public static Puppet Spawn(uint model, uint fallbackModel, Vector3 at, float heading, string name)
        {
            uint requested = model;   // compared next tick: the fallback must not look like a change
            int ped = Peds.Spawn(model, at, heading);
            if (ped == 0 && model != fallbackModel)
            {
                CoopScript.Log($"model {model:X8} not available, using {fallbackModel:X8}");
                model = fallbackModel;
                ped = Peds.Spawn(model, at, heading);
            }
            if (ped == 0) return null;

            ENTITY.SET_ENTITY_INVINCIBLE(ped, true);
            PED.SET_PED_CAN_BE_KNOCKED_OFF_VEHICLE(ped, 1);   // never: on or off a horse is their game's call (it threw riders off at speed)
            ENTITY.SET_ENTITY_CAN_BE_DAMAGED(ped, false);
            PED.SET_PED_CAN_BE_TARGETTED(ped, false);
            PED.SET_PED_CONFIG_FLAG(ped, 249, true);   // PCF_BlockWeaponSwitching: taking a hit must not disarm the stand-in
            WEAPON.SET_PED_DROPS_WEAPONS_WHEN_DEAD(ped, false);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, MISC.GET_HASH_KEY("PLAYER"));

            int blip = MAP.BLIP_ADD_FOR_ENTITY(MISC.GET_HASH_KEY("BLIP_STYLE_FRIENDLY"), ped);
            if (blip != 0) MAP._SET_BLIP_NAME(blip, name);
            Blips.Note(blip);

            return new Puppet { PedModel = requested, _ped = ped, _blip = blip, _name = name };
        }

        // The weapon in their hand (0 or unarmed: empty hands). Given with no ammo:
        // it's for show, and the stand-in ignores threats anyway (Peds.Spawn).
        // False while the weapon's model is still loading.
        public bool ShowWeapon(uint weapon)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            if (weapon == 0 || weapon == unarmed || !WEAPON.IS_WEAPON_VALID(weapon))
            {
                WEAPON.SET_CURRENT_PED_WEAPON(_ped, unarmed, true, 0, false, false);
                return true;
            }
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon)) { WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false); return false; }
            // Checked, not assumed: the stand-in often stayed empty-handed (a partner's Cattleman, M1899 and lasso, 30 Oct:
            // "can't see his friend's weapons"); given with ammo, and after a few misses taken away and given afresh.
            if (!WEAPON.HAS_PED_GOT_WEAPON(_ped, weapon, 0, false) || _equipMisses > 0)
                WEAPON.GIVE_WEAPON_TO_PED(_ped, weapon, 100, true, false, 0, false, 0.5f, 1f, 0, false, 0f, false);
            WEAPON.SET_CURRENT_PED_WEAPON(_ped, weapon, true, 0, false, false);
            if (Peds.CurrentWeapon(_ped) == weapon) { _equipMisses = 0; return true; }
            if (++_equipMisses % 3 == 0) WEAPON.REMOVE_WEAPON_FROM_PED(_ped, weapon, true, 0);
            return false;
        }
        int _equipMisses;

        // On while our game runs the area this player is in: our NPCs' hits on
        // the puppet are caught and sent to them. Off: invincible stand-in.
        public void SetCatchHits(bool on)
        {
            if (on == _catchHits || !Exists) return;
            _catchHits = on;
            if (on) Peds.ArmTrap(_ped);
            else
            {
                ENTITY.SET_ENTITY_INVINCIBLE(_ped, true);
                ENTITY.SET_ENTITY_CAN_BE_DAMAGED(_ped, false);
            }
        }

        long _lastRagdollMs;
        readonly Stance _stance = new Stance();   // their crouch, jumps, climbs and falls ([Visuals] Stance)
        readonly Emotes.Act _act = new Emotes.Act();   // the scenario it plays for its player

        // Seated behind a rider (ride double): no orders, only the flash and bang of their shots.
        public void ShowShots(PlayerState s, long now)
        {
            if (!Exists) return;
            if (_aim.ShowShots(_ped, s, now) && _friendlyFire) MaybeFlashThreat(s);
        }

        void MaybeFlashThreat(PlayerState s)
        {
            int me = PLAYER.PLAYER_PED_ID();
            if (!Peds.Exists(me)) return;
            var mePos = Peds.Position(me);
            bool aimedNear = (s.Pose & PoseFlags.Aiming) != 0 && Vec3.Distance(s.AimAt, CoopScript.ToNet(mePos)) < 5f;
            bool closeHip = (s.Pose & PoseFlags.Aiming) == 0 && Position.DistanceTo(mePos) < 40f;
            if (aimedNear || closeHip) FlashThreat(mePos);
        }

        // Flashes RDR2's red directional threat arc on the minimap edge pointing toward this stand-in.
        // BLIP_STYLE_ENEMY_PASSIVE_THREAT has BLIP_NULL sprite (no dot) and fades out over 3 s; placed at
        // 80 m along the attacker's direction so the rim activates even when they are inside radar range.
        public void FlashThreat(Vector3 mePos)
        {
            if (!Exists) return;
            var dir = Position - mePos;
            dir.Z = 0f;
            float len = dir.Length();
            if (len < 0.1f) return;
            Blips.Remove(ref _threatBlip);
            var edge = mePos + dir * (80f / len);
            _threatBlip = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_ENEMY_PASSIVE_THREAT"), edge);
            if (_threatBlip != 0) Blips.Mine.Add(_threatBlip);
        }

        // Their emote (EmoteMenu.cs; the animation is loaded), as a secondary upper-body task: following, walking and
        // riding carry on under it, so Follow needn't know. Not while it lies down or sits in a vehicle, and never on an
        // animal stand-in ([Coop] AppearAs= can be any ped model): the gestures are for a human skeleton.
        public void PlayEmote(string dict, string clip, int ms)
        {
            if (!Exists || !PED.IS_PED_HUMAN(_ped) || PED.IS_PED_RAGDOLL(_ped) || PED.IS_PED_IN_ANY_VEHICLE(_ped, false)) return;
            TASK.TASK_PLAY_ANIM(_ped, dict, clip, 8f, -8f, ms, EmoteList.Flags, 0f, false, 0, false, "", false);
        }

        // vehicle: the local vehicle (real or copy) they sit in, 0 = none.
        public void Follow(PlayerState s, long now, int vehicle)
        {
            if (!Exists || Cutscenes.Scripted.Contains(_ped)) return;   // playing the host in a cutscene here
            if (WaitingHorses.TimeUp(_horse)) DeleteHorse();   // their horse waited ten minutes unridden
            ShowShots(s, now);
            if ((s.Flags & StateFlags.Downed) != 0)
            {
                // Down in their game: lie where they are.
                if (Position.DistanceTo(CoopScript.ToGame(s.Position)) > 3f)
                    ENTITY.SET_ENTITY_COORDS(_ped, CoopScript.ToGame(s.Position), false, false, false, false);
                if (now - _lastRagdollMs > 1500)
                {
                    _lastRagdollMs = now;
                    PED.SET_PED_TO_RAGDOLL(_ped, 2000, 2000, 0, false, false, null);
                }
                return;
            }
            if (vehicle != 0)
            {
                if (_wasMounted) Dismount();
                Peds.SitIn(_ped, vehicle, s.Seat);
                return;
            }
            if (PED.IS_PED_IN_ANY_VEHICLE(_ped, false))
            {
                TASK.CLEAR_PED_TASKS_IMMEDIATELY(_ped, false, true);
                _lastTaskMs = 0;
            }
            if (s.Mounted) { FollowMounted(s, now); return; }
            if (_wasMounted) Dismount();
            // One order at a time on foot: their scenario (they stand still by it), else a move that has
            // started, else their aim, else plain following. Skipping stance and aim meanwhile is safe: both reset after a pause.
            if (Visuals.Emotes && Emotes.Play(_ped, s, now, _act)) { _lastTaskMs = 0; return; }   // sitting, leaning...: not steered meanwhile
            if (_stance.Show(_ped, s, now)) { _lastTaskMs = now; _standing = false; }   // a move plays: Steer only snaps it if it falls far behind
            else if (_aim.OnFoot(_ped, s, now, ref _lastTaskMs)) return;   // aiming: its order walks it (a move that started plays out first)
            _lastTaskMs = Peds.Steer(_ped, s.Position, s.Velocity, s.Heading, false, _lastTaskMs, ref _standing, now);
        }

        static unsafe uint PvpGroup()
        {
            if (_pvpGroup != 0) return _pvpGroup;
            uint g = 0;
            PED.ADD_RELATIONSHIP_GROUP("COOP_PVP", &g);
            uint player = MISC.GET_HASH_KEY("PLAYER");
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(6, g, player);   // Hate both ways: red reticle, enemy threat and hit direction
            PED.SET_RELATIONSHIP_BETWEEN_GROUPS(6, player, g);
            return _pvpGroup = g;
        }

        public void SetFriendlyFire(bool on)
        {
            if (on == _friendlyFire || !Exists) return;
            _friendlyFire = on;
            _aim.AtPlayer = on;
            PED.SET_PED_CAN_BE_TARGETTED(_ped, on);
            PED.SET_PED_CONFIG_FLAG(_ped, 233, on);   // PCF_PedIsEnemyToPlayer
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(_ped, on ? PvpGroup() : MISC.GET_HASH_KEY("PLAYER"));
            if (!on) Blips.Remove(ref _threatBlip);
            Blips.Remove(ref _blip);
            _blip = MAP.BLIP_ADD_FOR_ENTITY(MISC.GET_HASH_KEY(on ? "BLIP_STYLE_ENEMY" : "BLIP_STYLE_FRIENDLY"), _ped);
            if (_blip != 0) { if (!string.IsNullOrEmpty(_name)) MAP._SET_BLIP_NAME(_blip, _name); Blips.Note(_blip); }
        }

        // Damage our NPCs did to the puppet since the last call (our own shots
        // don't count), for that player to take.
        public int TakeHits(int myPed, out int bone, ICollection<int> ignoreAlso = null)
        {
            bone = 0;
            return _catchHits && Exists ? Peds.TakeTrapped(_ped, 0, myPed, out bone, ignoreAlso) : 0;
        }

        public void TakeHitsSplit(int myPed, out int npcDamage, out int myDamage, out int bone, ICollection<int> ignoreAlso = null)
        {
            npcDamage = 0; myDamage = 0; bone = 0;
            if (_catchHits && Exists) Peds.TakeTrappedSplit(_ped, myPed, out npcDamage, out myDamage, out bone, ignoreAlso);
        }

        void FollowMounted(PlayerState s, long now)
        {
            if (!Peds.Exists(_horse) || _horseModel != s.MountModel || !WaitingHorses.CanCarry(_horse, s.MountPosition))
            {
                DeleteHorse();
                _horse = Peds.Spawn(s.MountModel, CoopScript.ToGame(s.MountPosition), s.MountHeading);
                if (_horse == 0) return;
                _horseModel = s.MountModel;
                ENTITY.SET_ENTITY_INVINCIBLE(_horse, true);
                ENTITY.SET_ENTITY_CAN_BE_DAMAGED(_horse, false);
                _lastTaskMs = 0;
            }

            if (!_wasMounted || !PED.IS_PED_ON_MOUNT(_ped))
            {
                if (WaitingHorses.Take(_horse)) _lastTaskMs = 0;   // back on the horse that waited: steer it afresh
                PED.SET_PED_ONTO_MOUNT(_ped, _horse, -1, true);
                _wasMounted = true;
            }
            int me = PLAYER.PLAYER_PED_ID();
            bool carrying = PED.IS_PED_ON_MOUNT(me) && PED.GET_MOUNT(me) == _horse;
            if (carrying != _carrying)
            {
                _carrying = carrying;
                _lastTaskMs = 0;
                if (CarryGroup)
                {
                    if (carrying) PED.SET_PED_AS_GROUP_MEMBER(_ped, PLAYER.GET_PLAYER_GROUP(PLAYER.PLAYER_ID()));
                    else PED.REMOVE_PED_FROM_GROUP(_ped);
                }
                CoopScript.Log($"ride double: our player {(carrying ? "sits behind" : "left")} a partner's stand-in (steer {CarrySteer}{(CarryGroup ? ", in our group" : "")})");
            }
            if (carrying && CarrySteer == "none") return;
            if (carrying && CarrySteer == "rider") { _lastTaskMs = Peds.SteerRider(_ped, s.MountPosition, s.Velocity, s.MountHeading, _lastTaskMs, ref _horseStanding, now); return; }
            _lastTaskMs = Peds.Steer(_horse, s.MountPosition, s.Velocity, s.MountHeading, true, _lastTaskMs, ref _horseStanding, now);
        }

        void Dismount()
        {
            _wasMounted = false;
            bool waits = Visuals.Horses && Peds.Exists(_horse);   // their horse stays where they left it
            if (waits) WaitingHorses.Leave(_ped, _horse);
            TASK.CLEAR_PED_TASKS_IMMEDIATELY(_ped, false, true);
            if (!waits) DeleteHorse();
            _lastTaskMs = 0;
        }

        void DeleteHorse()
        {
            WaitingHorses.Take(_horse);
            RideDouble.LetGo(_horse);   // never with our player still sitting on it
            Peds.Delete(_horse);
            _horse = 0;
            _horseModel = 0;
        }

        public void Delete()
        {
            Carried.Delete();
            Blips.Remove(ref _threatBlip);
            Blips.Remove(ref _blip);
            DeleteHorse();
            Peds.Delete(_ped);
            _ped = 0;
        }
    }
}
