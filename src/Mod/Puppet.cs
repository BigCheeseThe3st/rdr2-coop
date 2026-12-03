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
        // is moved then: "rider" (the default) orders the stand-in in the saddle along the way the rider went
        // (RideTrail; as the game does with a gang member and a passenger), "horse" the old way (orders and snaps
        // for the horse itself), "none" not at all (it stands while they ride off). RideDoubleGroup=Yes also puts
        // the stand-in in our group meanwhile (off by default: a group member's own following fights the steering).
        public static string CarrySteer = "rider";
        public static bool CarryGroup;
        bool _carrying;
        readonly RideTrail _trail = new RideTrail();
        readonly RideCatchUp _catchUp = new RideCatchUp();
        long _offSaddleSince = -1;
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
        public void ShowShots(PlayerState s, long now) { if (Exists) _aim.ShowShots(_ped, s, now); }
        // ... and their aim from that seat ([Gameplay] MountedAim; AimShots.cs PuppetAim.Rear).
        public void RearAim(PlayerState s, long now) { if (Exists) _aim.Rear(_ped, s, now); }
        public void RearUnseated(long now) => _aim.RearUnseated(now);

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
            SetCarrying(_horse != 0 && RideDouble.Horse == _horse);   // our player rides behind it (also while briefly off, going back on)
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
                Peds.SitIn(_ped, vehicle, s.Seat);
                return;
            }
            if (PED.IS_PED_IN_ANY_VEHICLE(_ped, false))
            {
                TASK.CLEAR_PED_TASKS_IMMEDIATELY(_ped, false, true);
                _lastTaskMs = 0;
            }
            if (s.Mounted) { _offSaddleSince = -1; FollowMounted(s, now); return; }
            // Out of the saddle in their game with our player behind: a state or two of that (a stumble, a late packet)
            // is ridden through; if it lasts, our player's seat (RideDouble) takes them off first.
            if (_carrying && _wasMounted)
            {
                if (_offSaddleSince < 0) _offSaddleSince = now;
                if (Riding.HoldSeat(now - _offSaddleSince)) return;
            }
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
            _trail.Add(s.MountPosition);
            if (_carrying && CarrySteer == "none") return;
            if (_carrying && CarrySteer == "rider") { _aim.StopMounted(_ped); RideWithUs(s, now); return; }
            _lastTaskMs = Peds.Steer(_horse, s.MountPosition, s.Velocity, s.MountHeading, true, _lastTaskMs, ref _horseStanding, now);
            _aim.Mounted(_ped, s, now);
        }

        // Our player sits behind this stand-in: its horse rides along the way they went (RideTrail), a little faster
        // or slower to keep up, never straight across what the real horse went round. It's moved up to them only when
        // riding can't do it (RideCatchUp: far behind, or stuck), with us on it; it's on our screen, so that shows.
        void RideWithUs(PlayerState s, long now)
        {
            var plan = _trail.Plan(CoopScript.ToNet(Peds.Position(_horse)), s.Velocity);
            if (_catchUp.Snap(plan.Behind, plan.Gap, ENTITY.GET_ENTITY_SPEED(_horse), now) && RideDouble.Seated(_horse))
            {
                CoopScript.Log($"ride double: the horse we sit on was {plan.Behind:0} m behind its rider's way ({plan.Gap:0} m from them): moved up to them with us on it");
                ENTITY._SET_ENTITY_COORDS_AND_HEADING(_horse, CoopScript.ToGame(s.MountPosition), s.MountHeading, false, false, false);
                _trail.Clear();
                _trail.Add(s.MountPosition);
                _lastTaskMs = 0;
                return;
            }
            PED.SET_PED_MOVE_RATE_OVERRIDE(_horse, plan.Rate);
            if (_aim.Riding(_ped, s, CoopScript.ToGame(plan.Target), plan.Gait, ref _lastTaskMs, now)) return;   // they aim: the aim order rides it there ([Gameplay] MountedAim)
            _lastTaskMs = Peds.SteerRider(_ped, CoopScript.ToGame(plan.Target), s.MountHeading, plan.Gait, _lastTaskMs, ref _horseStanding, now);
        }

        // Our player sits behind this stand-in (ride double), or no longer does.
        void SetCarrying(bool on)
        {
            if (on == _carrying) return;
            _carrying = on;
            _lastTaskMs = 0;
            _catchUp.Reset();
            GuardHorse(on);
            PED.SET_PED_CAN_RAGDOLL(_ped, !on);   // no fall from the saddle here that their game didn't have
            if (CarryGroup)
            {
                if (on) PED.SET_PED_AS_GROUP_MEMBER(_ped, PLAYER.GET_PLAYER_GROUP(PLAYER.PLAYER_ID()));
                else PED.REMOVE_PED_FROM_GROUP(_ped);
            }
            CoopScript.Log($"ride double: our player {(on ? "sits behind" : "left")} a partner's stand-in (steer {CarrySteer}{(CarryGroup ? ", in our group" : "")})");
        }

        // The horse under it while our player sits behind: no stumbles or falls of its own here (one threw the
        // passenger), never bucks or refuses a rider it doesn't know, never kicks; its own pace back afterwards.
        void GuardHorse(bool on)
        {
            if (!Peds.Exists(_horse)) return;
            PED.SET_PED_CAN_RAGDOLL(_horse, !on);
            PED.SET_PED_MOVE_RATE_OVERRIDE(_horse, 1f);
            if (!on) return;
            PED._SET_MOUNT_SECURITY_ENABLED(_horse, false);
            PLAYER.SET_MIN_TIME_BEFORE_HORSE_BUCKING(_horse, 10 * 60 * 1000);
            PED.SET_PED_CONFIG_FLAG(_horse, 471, true);   // never kicks (as WaitingHorses)
        }

        void Dismount()
        {
            _wasMounted = false;
            _offSaddleSince = -1;
            _aim.StopMounted(_ped);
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
            _trail.Clear();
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
