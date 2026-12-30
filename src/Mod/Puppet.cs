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
        long _lastTaskMs;
        bool _standing, _horseStanding;
        // Our player sitting behind this stand-in (ride double): the game threw them off within a second or two when
        // the horse itself was given orders (29 Oct, both ways round). [Testing] RideDoubleSteer picks how the horse
        // is moved then: "rider" orders the stand-in in the saddle (as the game does with a gang member and a passenger),
        // "horse" the old way, "none" not at all. RideDoubleGroup=Yes also puts the stand-in in our group meanwhile.
        public static string CarrySteer = "rider";
        public static bool CarryGroup;
        bool _carrying;
        int _horseFails, _horseSpawns, _remounts;   // per stand-in, for rate-limited log lines
        bool _wasMounted;
        bool _catchHits;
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
            // #103: running into a partner knocked their stand-in down in our game only; their real falls still come
            // over the wire (Stance, SET_PED_TO_RAGDOLL), which this doesn't block.
            PED.SET_PED_CAN_RAGDOLL_FROM_PLAYER_IMPACT(ped, false);
            PED.SET_PED_RELATIONSHIP_GROUP_HASH(ped, MISC.GET_HASH_KEY("PLAYER"));

            int blip = MAP.BLIP_ADD_FOR_ENTITY(MISC.GET_HASH_KEY("BLIP_STYLE_FRIENDLY"), ped);
            if (blip != 0) MAP._SET_BLIP_NAME(blip, name);
            Blips.Note(blip);

            return new Puppet { PedModel = requested, _ped = ped, _blip = blip };
        }

        // The weapon in their hand (0 or unarmed: empty hands). Given with no ammo:
        // it's for show, and the stand-in ignores threats anyway (Peds.Spawn).
        // False while the weapon's model is still loading.
        public bool ShowWeapon(uint weapon)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            if (weapon == 0 || weapon == unarmed || !WEAPON.IS_WEAPON_VALID(weapon))
            {
                if (_clearedFor != unarmed) { WEAPON.REMOVE_ALL_PED_WEAPONS(_ped, true, true); _clearedFor = unarmed; }   // empty hands: no default revolver to fall back on (#97)
                WEAPON.SET_CURRENT_PED_WEAPON(_ped, unarmed, true, 0, false, false);
                return true;
            }
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon)) { WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false); return false; }
            // Checked, not assumed: the stand-in often stayed empty-handed (a partner's Cattleman, M1899 and lasso, 30 Oct:
            // "can't see his friend's weapons"); given with ammo, and after a few misses taken away and given afresh.
            // #97: the stand-in kept the game's default sidearm for its model (Cattleman 169F59F7 / DC566A38) and flipped back
            // to it. It drops everything first, so the partner's gun is the only one it has (once per weapon change, and
            // again after misses).
            if (weapon != _clearedFor || (_equipMisses > 0 && _equipMisses % 3 == 0))
            {
                WEAPON.REMOVE_ALL_PED_WEAPONS(_ped, true, true);
                _clearedFor = weapon;
                if (!_clearLogged) { _clearLogged = true; CoopScript.Log($"stand-in weapons: everything taken away before showing {weapon:X8} (#97)"); }
            }
            // bIgnoreUnlocks: a gun OUR story hasn't unlocked yet (Double-Action, LeMat...) was refused, so the stand-in
            // kept the default revolver (logs 5 Dec: those failed 50-85%, the starting Cattleman/carbine/lasso 2-6%).
            if (!WEAPON.HAS_PED_GOT_WEAPON(_ped, weapon, 0, false) || _equipMisses > 0)
                WEAPON.GIVE_WEAPON_TO_PED(_ped, weapon, 100, true, false, 0, false, 0.5f, 1f, 0, true, 0f, false);
            WEAPON.SET_CURRENT_PED_WEAPON(_ped, weapon, true, 0, false, false);
            if (Peds.CurrentWeapon(_ped) == weapon)
            {
                if (_equipMisses > 0) CoopScript.Log($"stand-in weapons: {weapon:X8} in hand after {_equipMisses} miss(es)");
                _equipMisses = 0; return true;
            }
            if (++_equipMisses >= 3 && weapon != _missLoggedFor)
            {
                _missLoggedFor = weapon;   // once per weapon: refused by the game (has it False) or given but not put in hand
                CoopScript.Log($"stand-in weapons: {weapon:X8} not in hand after {_equipMisses} tries (has it {WEAPON.HAS_PED_GOT_WEAPON(_ped, weapon, 0, false)}, holds {Peds.CurrentWeapon(_ped):X8}, group {WEAPON.GET_WEAPONTYPE_GROUP(weapon):X8})");
            }
            // 5C54EFD4 (no weapon group; held while playing a scenario) never goes in a stand-in's hand: tried every 300 ms, for
            // minutes, while it played that scenario (#97, logs 28-29 Dec). Empty hands until they hold something else.
            if (_equipMisses >= 3 && WEAPON.GET_WEAPONTYPE_GROUP(weapon) == 0)
            {
                CoopScript.Log($"stand-in weapons: {weapon:X8} has no weapon group: empty hands until they change weapon");
                _equipMisses = 0;
                return ShowWeapon(0);
            }
            if (_equipMisses % 3 == 0) WEAPON.REMOVE_WEAPON_FROM_PED(_ped, weapon, true, 0);
            return false;
        }
        // The gun in their left hand (attach point 1) when they dual wield; 0 empties the left hand. False: not there yet.
        public bool ShowOffHand(uint weapon)
        {
            uint unarmed = MISC.GET_HASH_KEY("WEAPON_UNARMED");
            if (weapon == 0 || !WEAPON.IS_WEAPON_VALID(weapon)) { WEAPON.SET_CURRENT_PED_WEAPON(_ped, unarmed, true, 1, false, false); _offMisses = 0; return true; }
            if (!WEAPON._HAS_WEAPON_ASSET_LOADED(weapon)) { WEAPON._REQUEST_WEAPON_ASSET(weapon, 31, false); return false; }
            WEAPON._SET_ALLOW_DUAL_WIELD(_ped, true);
            // a second copy: twin Cattlemen are the same weapon twice (bAllowMultipleCopies)
            WEAPON.GIVE_WEAPON_TO_PED(_ped, weapon, 100, true, false, 1, true, 0.5f, 1f, 0, true, 0f, false);
            WEAPON.SET_CURRENT_PED_WEAPON(_ped, weapon, true, 1, false, false);
            if (OffHand() == weapon) { _offMisses = 0; return true; }
            if (++_offMisses == 5) CoopScript.Log($"stand-in weapons: {weapon:X8} not in the left hand after 5 tries (left hand holds {OffHand():X8})");
            return _offMisses >= 10;   // give up quietly after 10: the right hand still shows
        }
        unsafe uint OffHand() { uint h = 0; return WEAPON.GET_CURRENT_PED_WEAPON(_ped, &h, false, 1, false) ? h : 0; }
        int _offMisses;

        int _equipMisses;
        uint _clearedFor, _missLoggedFor;
        static bool _clearLogged;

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
        public void ShowShots(PlayerState s, long now) { if (Exists) _aim.ShowShots(_ped, s, now); }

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
            _aim.ShowShots(_ped, s, now);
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
                Peds.SitIn(_ped, vehicle, s.Seat, now);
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

        // Damage our NPCs did to the puppet since the last call (our own shots
        // don't count), for that player to take.
        public int TakeHits(int myPed, out int bone, ICollection<int> ignoreAlso = null)
        {
            bone = 0;
            return _catchHits && Exists ? Peds.TakeTrapped(_ped, 0, myPed, out bone, ignoreAlso) : 0;
        }

        void FollowMounted(PlayerState s, long now)
        {
            bool fresh = false;   // a horse made just now: the stand-in isn't on it yet, which isn't being thrown off
            if (!Peds.Exists(_horse) || _horseModel != s.MountModel || !WaitingHorses.CanCarry(_horse, s.MountPosition))
            {
                // Which of the three: a horse that vanishes or is swapped again and again is a desync the partner sees as "his horse sank / threw him".
                string why = _horse == 0 ? "none yet" : !Peds.Exists(_horse) ? "ours vanished" : _horseModel != s.MountModel ? $"they ride {s.MountModel:X8}, ours was {_horseModel:X8}" : $"ours is {Peds.Position(_horse).DistanceTo(CoopScript.ToGame(s.MountPosition)):F0} m from theirs";
                DeleteHorse();
                _horse = Peds.Spawn(s.MountModel, CoopScript.ToGame(s.MountPosition), s.MountHeading);
                if (_horse == 0)
                {
                    if (_horseFails++ % 50 == 0) CoopScript.Log($"stand-in {_ped}: horse {s.MountModel:X8} couldn't be made ({_horseFails}x; {why}): they ride on foot here meanwhile");
                    return;
                }
                if (_horseFails > 0) { CoopScript.Log($"stand-in {_ped}: horse {s.MountModel:X8} made after {_horseFails} failed tries"); _horseFails = 0; }
                if (++_horseSpawns <= 3 || _horseSpawns % 20 == 0) CoopScript.Log($"stand-in {_ped}: new horse {_horse} ({s.MountModel:X8}, #{_horseSpawns} for them; {why})");
                _horseModel = s.MountModel;   // without it the next tick takes this horse for another breed and makes it again (beta.9)
                fresh = true;
                ENTITY.SET_ENTITY_INVINCIBLE(_horse, true);
                ENTITY.SET_ENTITY_CAN_BE_DAMAGED(_horse, false);
                _lastTaskMs = 0;
            }

            if (!_wasMounted || !PED.IS_PED_ON_MOUNT(_ped))
            {
                // Mounted on their side but our game had thrown the stand-in off: count it (each time it's put back).
                if (_wasMounted && !fresh && (++_remounts <= 3 || _remounts % 20 == 0))
                    CoopScript.Log($"stand-in {_ped}: off its horse {_horse} while they ride ({_remounts}x; {Position.DistanceTo(Peds.Position(_horse)):F1} m from it, ragdoll {PED.IS_PED_RAGDOLL(_ped)}): put back on");
                if (WaitingHorses.Take(_horse, "they got back on it")) _lastTaskMs = 0;   // back on the horse that waited: steer it afresh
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
            WaitingHorses.Take(_horse, "it goes (ten minutes up, another horse, too far, or their stand-in went)");
            RideDouble.LetGo(_horse);   // never with our player still sitting on it
            Peds.Delete(_horse);
            _horse = 0;
            _horseModel = 0;
        }

        public unsafe void Delete()
        {
            Carried.Delete();
            if (_blip != 0 && MAP.DOES_BLIP_EXIST(_blip))
            {
                int blip = _blip;
                MAP.REMOVE_BLIP(&blip);
            }
            DeleteHorse();
            Peds.Delete(_ped);
            _ped = 0;
            _blip = 0;
        }
    }
}
