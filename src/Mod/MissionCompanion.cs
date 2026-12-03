// Companion play (0.9.0-beta.8.6, [Gameplay] CompanionPlay). While the host runs a story
// mission and party members are near, each guest takes one of the mission's companion peds
// over on the HOST's game: that ped follows the guest's own player state (riding, walking,
// aiming, shots) instead of its mission AI, so the host fights next to "Dutch" who is
// actually their partner. The mission still sees exactly its cast (the ped never leaves its
// group), and the companion leaves the world stream meanwhile: everyone else just sees the
// guest's stand-in as before. The pairing is computed on every game the same way
// (Net/Companion.cs), so the wire only carries a NoticeKind.Companion "you play <name>".
// Host side only: guests need nothing but the notice. The ped goes back to the mission when
// the guest dies, leaves, is in a cutscene, the mission cuts to a scene, or the mission ends.
// Only in fights, and never a companion in or near a vehicle (community build, from Erekle2909's fork): outside a
// fight the mission's own walking, boarding and riding need its companions where it put them.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionCompanion
    {
        sealed class Taken
        {
            public int Ped;
            public int Mount;              // the horse it sat on when taken (it rides along), 0 = it was on foot
            public uint Weapon;
            public readonly PuppetAim Aim = new PuppetAim();
            public long LastTaskMs;
            public bool Standing;
            public int HiddenPuppet, HiddenHorse;   // the guest's stand-in and its horse, hidden while the guest plays this companion
        }

        const float GuestRange = 100f;   // further from the host: their own area, not our mission
        // Only in a fight, and never a companion in or near a wagon, boat or train (from Erekle2909's fork): a companion
        // a guest played wasn't where the mission's own boarding and riding expected it, and the mission waited for it.
        const float VehicleClearance = 6f;
        readonly Dictionary<byte, Taken> _taken = new Dictionary<byte, Taken>();   // guest -> the companion they play

        // combat: we're in a fight, or one is going on near us.
        public void HostTick(ServerLink link, MissionParty party, Func<byte, PlayerState?> stateOf, Func<byte, Puppet> puppetOf, bool combat, long now)
        {
            bool on = link.IAmHost && Sync.CompanionPlay && party.IsHosting && MissionProbe.StoryMission && !MissionProbe.InMissionScene && combat;
            if (!on)
            {
                if (_taken.Count > 0) ReleaseAll(puppetOf, combat ? "the mission cut to a scene, ended, or the party is off" : "the fight is over");
                return;
            }

            // The mission's allies in our group (Dutch, Bill...), alive, on their feet, fighting (or already played), clear of vehicles.
            int group = PLAYER.GET_PLAYER_GROUP(PLAYER.PLAYER_ID());
            var mePos = Game.Player.Character.Position;
            var vehicles = EntityScan.Vehicles(new[] { mePos }, GuestRange).Where(Peds.Exists).Select(Peds.Position).ToList();
            var taken = new HashSet<int>(_taken.Values.Select(t => t.Ped));
            var comps = MissionRoles.Allies().Where(h => Peds.Exists(h) && PED.IS_PED_HUMAN(h) && !ENTITY.IS_ENTITY_DEAD(h)
                                                         && PED.IS_PED_GROUP_MEMBER(h, group, false)
                                                         && !PED.IS_PED_IN_ANY_VEHICLE(h, false)
                                                         && (taken.Contains(h) || PED.IS_PED_IN_COMBAT(h, 0))
                                                         && !vehicles.Any(v => v.DistanceTo(Peds.Position(h)) < VehicleClearance)).ToList();
            var myPos = CoopScript.ToNet(mePos);
            var guests = new List<byte>();
            foreach (byte id in party.Members)
            {
                var s = stateOf(id);
                if (!s.HasValue) continue;
                var v = s.Value;
                if (v.Dead || (v.Flags & (StateFlags.Downed | StateFlags.InCutscene)) != 0) continue;
                if (Vec3.Distance(v.Position, myPos) > GuestRange) continue;
                guests.Add(id);
            }

            var want = Companion.Assign(guests, comps);
            // Release what changed or went: a guest who left or went down, a companion the mission took back or lost.
            foreach (var kv in _taken.ToList())
            {
                var w = want.FirstOrDefault(p => p.Key == kv.Key);
                if (w.Key == 0 || w.Value != kv.Value.Ped || !Peds.Exists(kv.Value.Ped) || ENTITY.IS_ENTITY_DEAD(kv.Value.Ped))
                    Release(kv.Key, puppetOf, w.Key == 0 ? "the guest is out of the mission" : "the mission's cast changed");
            }
            foreach (var p in want)
                if (!_taken.ContainsKey(p.Key)) Take(link, p.Key, p.Value, puppetOf);
            foreach (var kv in _taken)
            {
                var s = stateOf(kv.Key);
                if (s.HasValue) Drive(kv.Value, kv.Key, s.Value, puppetOf, now);
            }
        }

        void Take(ServerLink link, byte guest, int ped, Func<byte, Puppet> puppetOf)
        {
            PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, true);   // the mission's chores no longer reach it
            PED.SET_PED_KEEP_TASK(ped, true);
            TASK.CLEAR_PED_TASKS(ped, false, false);
            var t = new Taken { Ped = ped, Mount = PED.IS_PED_ON_MOUNT(ped) ? PED.GET_MOUNT(ped) : 0 };
            _taken[guest] = t;
            // Out of the world stream: its copy on the guests' screens would double the guest's own stand-in.
            OwnedWorld.CompanionSkip.Add(ped);
            if (t.Mount != 0) OwnedWorld.CompanionSkip.Add(t.Mount);
            string name = MissionRoles.NameOf(ped) ?? "a companion";
            link.SendNotice(guest, NoticeKind.Companion, name);
            Say($"Co-op: {link.NameOf(guest)} plays {name}");
            CoopScript.Log($"companion play: {link.NameOf(guest)} plays {name} ({ped})");
            Hide(t, puppetOf(guest));
        }

        void Release(byte guest, Func<byte, Puppet> puppetOf, string why)
        {
            if (!_taken.TryGetValue(guest, out var t)) return;
            _taken.Remove(guest);
            Unhide(t, puppetOf(guest));
            OwnedWorld.CompanionSkip.Remove(t.Ped);
            if (t.Mount != 0) OwnedWorld.CompanionSkip.Remove(t.Mount);
            if (Peds.Exists(t.Ped))
            {
                TASK.CLEAR_PED_TASKS(t.Ped, false, false);   // the mission's script tasks it again from here
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(t.Ped, false);
                PED.SET_PED_KEEP_TASK(t.Ped, false);
            }
            CoopScript.Log($"companion play: {(MissionRoles.NameOf(t.Ped) ?? "companion")} ({t.Ped}) is the mission's again: {why}");
        }

        void ReleaseAll(Func<byte, Puppet> puppetOf, string why)
        {
            foreach (byte guest in _taken.Keys.ToList()) Release(guest, puppetOf, why);
        }

        // Session over: the puppets go with it, so only the game side is handed back.
        public void Clear()
        {
            foreach (var t in _taken.Values)
            {
                OwnedWorld.CompanionSkip.Remove(t.Ped);
                if (t.Mount != 0) OwnedWorld.CompanionSkip.Remove(t.Mount);
                if (!Peds.Exists(t.Ped)) continue;
                TASK.CLEAR_PED_TASKS(t.Ped, false, false);
                PED.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(t.Ped, false);
                PED.SET_PED_KEEP_TASK(t.Ped, false);
            }
            _taken.Clear();
        }

        // The companion does what the guest does: rides (its own horse follows the guest's), walks,
        // aims, fires (the flash and sound; the damage still comes from the guest's hits on copies).
        void Drive(Taken t, byte guest, PlayerState s, Func<byte, Puppet> puppetOf, long now)
        {
            if (!Peds.Exists(t.Ped)) return;
            Hide(t, puppetOf(guest));   // every tick: a stand-in rebuilt meanwhile comes back visible
            if (s.Mounted && Peds.Exists(t.Mount))
            {
                if (!PED.IS_PED_ON_MOUNT(t.Ped)) PED.SET_PED_ONTO_MOUNT(t.Ped, t.Mount, -1, true);
                t.LastTaskMs = Peds.Steer(t.Mount, s.MountPosition, s.Velocity, s.MountHeading, true, t.LastTaskMs, ref t.Standing, now);
            }
            else if (!t.Aim.OnFoot(t.Ped, s, now, ref t.LastTaskMs))
                t.LastTaskMs = Peds.Steer(t.Ped, s.Position, s.Velocity, s.Heading, false, t.LastTaskMs, ref t.Standing, now);
            if (s.Weapon != 0 && s.Weapon != t.Weapon && WEAPON.IS_WEAPON_VALID(s.Weapon))
            {
                WEAPON.GIVE_WEAPON_TO_PED(t.Ped, s.Weapon, 100, true, false, 0, false, 0.5f, 1f, 0, true, 0f, false);
                WEAPON.SET_PED_INFINITE_AMMO(t.Ped, true, s.Weapon);
                WEAPON.SET_CURRENT_PED_WEAPON(t.Ped, s.Weapon, true, 0, false, false);
                t.Weapon = s.Weapon;
            }
            t.Aim.ShowShots(t.Ped, s, now);
        }

        // The guest's stand-in doubles the companion on our screen while they play it: hidden
        // (it is still steered, so it reappears right where they are when the mission takes over).
        static void Hide(Taken t, Puppet p)
        {
            if (p == null) return;
            if (p.Exists)
            {
                ENTITY.SET_ENTITY_VISIBLE(p.Handle, false);
                ENTITY.SET_ENTITY_COLLISION(p.Handle, false, false);
                t.HiddenPuppet = p.Handle;
            }
            if (Peds.Exists(p.HorseHandle))
            {
                ENTITY.SET_ENTITY_VISIBLE(p.HorseHandle, false);
                ENTITY.SET_ENTITY_COLLISION(p.HorseHandle, false, false);
                t.HiddenHorse = p.HorseHandle;
            }
        }

        static void Unhide(Taken t, Puppet p)
        {
            int puppet = p != null && p.Exists ? p.Handle : t.HiddenPuppet;
            if (Peds.Exists(puppet))
            {
                ENTITY.SET_ENTITY_COLLISION(puppet, true, true);
                ENTITY.SET_ENTITY_VISIBLE(puppet, true);
            }
            int horse = p != null && Peds.Exists(p.HorseHandle) ? p.HorseHandle : t.HiddenHorse;
            if (Peds.Exists(horse))
            {
                ENTITY.SET_ENTITY_COLLISION(horse, true, true);
                ENTITY.SET_ENTITY_VISIBLE(horse, true);
            }
        }

        static void Say(string text) { if (!TableGames.Hold(text)) RDR2.UI.Screen.DisplaySubtitle(text); }
    }
}
