// F10 > Settings (2 Dec 2026, the author: "set settings on the fly via the F10 menu"): the everyday settings of
// scripts\RDR2Coop.ini as menu rows (no password row: hosting asks for one each time, and [Coop] Password is the
// last joined game's). Enter flips an on/off row (the menu stays open) or asks for a text; each change is
// written to the ini at once (Ini.Set, comments kept) and the on/off ones take effect straight away. Name, room and
// hosting settings are read when you next join or host. Settings that touch story saves (HostWorld,
// OwnMissionsAsGuest) and the testing ones stay in the file only.
using System;
using System.Collections.Generic;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SettingsTab
    {
        sealed class Toggle
        {
            public string Section, Key, Label, Help; public bool Default, NextGame;
        }

        static readonly Toggle[] Toggles =
        {
            T("Coop", "Public", "List my game online", "When you host: Yes = your game shows in everyone's Games tab (they still need your password). No = only your home network sees it.", false, true),
            T("Coop", "UPnP", "Ask my router to open the port", "When you host: asks your router for UDP 27460. Friends can join without it anyway (through your router, or a relay).", true, true),
            T("Coop", "PreferHost", "Prefer to host the story", "Your story, missions and enRage world are the shared ones whenever you're in the game.", false, true),
            T("Gameplay", "SharedSlowMotion", "Shared slow motion", "When one player's game slows (Dead Eye, the weapon wheel...), everyone's slows with it.", true, false),
            T("Gameplay", "HostPauseForAll", "A pause pauses everyone", "When any player opens the pause menu, every player's game pauses too (players on 0.9.0 only follow the host's).", true, false),
            T("Gameplay", "Markers", "Host's mission markers on my map", "Where the host's story missions start.", true, false),
            T("Gameplay", "MissionSteps", "Call the host to a mission marker", "In a mission party, a guest at a marker can call the host over.", true, false),
            T("Gameplay", "GuestObjectives", "Host's mission objectives on my map", "Inside the host's mission: where it sends you, as yellow markers with a GPS route.", true, false),
            T("Gameplay", "MissionCard", "Host's mission name and objective", "When the host's mission starts and at each new objective: a line on screen.", true, false),
            T("Gameplay", "Cutscenes", "See the host's cutscenes", "In a mission party, guests see the host's story cutscenes (Off: a black screen while the host watches).", true, false),
            T("Gameplay", "Explosions", "Shared explosions and fire", "Dynamite and fire reach everyone's game.", true, false),
            T("Gameplay", "Brawling", "Shared fist fights", "An NPC fighting a player fights them in every game.", true, false),
            T("Gameplay", "Lasso", "Shared lasso", "A lassoed NPC shows on the rope in every game.", true, false),
            T("Gameplay", "Talk", "Shared NPC talk", "Greeting, antagonizing or defusing an NPC reaches the real one.", true, false),
            T("Gameplay", "Law", "Crimes count for who did them", "The law goes after the player who did it.", true, false),
            T("Gameplay", "Doors", "Shared doors", "Doors and broken things match.", true, false),
            T("Gameplay", "Trains", "Shared trains", "Trains players drive, and ones the mod didn't know.", true, false),
            T("Gameplay", "MiniGames", "Step back for mini-games", "Co-op stands back while you play poker, fish, bathe and the like.", true, false),
            T("Visuals", "Names", "Names over players", "Your partners' names over their heads.", true, false),
            T("Visuals", "Aiming", "Partners' aiming and shots", "They raise their gun, and you see and hear their shots.", true, false),
            T("Visuals", "Horses", "Partners' horses stay put", "Their horse stays where they leave it.", true, false),
            T("Visuals", "Stance", "Partners' stance", "Crouching, jumping, climbing, swimming, falling.", true, false),
            T("Visuals", "Carrying", "What partners carry", "Bodies, hogtied people, pelts and carcasses.", true, false),
            T("Visuals", "Wear", "Partners' wet or dirty clothes", "Wet, dirty or bloody clothes.", true, false),
            T("Visuals", "Emotes", "Partners sitting and leaning", "Benches, chairs, rails, campfires and bedrolls.", true, false),
            T("Convenience", "Chat", "Text chat", "In-game text chat.", true, false),
            T("Convenience", "Waypoint", "Partners' waypoints", "Your partners' map waypoints show on your map.", true, false),
            T("Convenience", "PartyList", "Party list", "Who's in the session, their health, who's down, how far away.", true, false),
            T("Convenience", "RideDouble", "Ride double", "Sit behind a partner on their horse.", true, false),
            T("Convenience", "Ping", "Pings", "A 'look here' marker your partners see for 12 s.", true, false),
            T("Convenience", "GiveMoney", "Give money", "Hand a partner some of your cash.", true, false),
            T("Convenience", "Scoreboard", "Scoreboard", "The session's kills, downs, wins and winnings.", true, false),
            T("Convenience", "Spectate", "Watch a partner when down", "Watch a partner while you're down or dead.", true, false),
            T("Convenience", "EmoteMenu", "Emotes (wave, tip hat...)", "The mod's emotes. Off: you don't see your partners' either.", true, false),
        };

        static Toggle T(string s, string k, string l, string h, bool d, bool next) => new Toggle { Section = s, Key = k, Label = l, Help = h, Default = d, NextGame = next };

        static string _path;
        static Ini _ini;
        static Action<Ini> _apply;

        public const int NameChars = 24, RoomChars = 40;

        /// <summary>Adds the rows. apply: re-reads the on/off settings into the mod (CoopScript's Visuals/Sync/Extras/Games.Load).</summary>
        public static void Register(string iniPath, Action<Ini> apply)
        {
            _path = iniPath; _apply = apply; _ini = Ini.Load(iniPath);
            Text("Coop", "Name", "Your name", NameChars, () => "Shown to the other players. Takes effect when you next join or host.");
            Text("Coop", "RoomName", "Your game's name", RoomChars, () => "When you host: its name in the Games tab (empty = \"<your name>'s game\"). Takes effect when you next host.");
            foreach (var t in Toggles)
            {
                var row = t;
                ServerBrowser.Extras.Add(new MenuExtra(() => row.Label + ": " + (On(row) ? "On" : "Off"), () => Flip(row), MenuExtra.Settings,
                    () => row.Help + (row.NextGame ? " Takes effect when you next host or join." : ""), keepOpen: true));
            }
        }

        static void Text(string section, string key, string label, int max, Func<string> help)
        {
            ServerBrowser.Extras.Add(new MenuExtra(() =>
            {
                string v = _ini.Get(section, key, "");
                return label + ": " + (v.Length == 0 ? "(none)" : v);
            }, () => PickList.AskFor(label, "Type it, then Enter (Esc keeps the old one)", false, max, v =>
            {
                if (v == null) return;
                v = Clean(v, max);
                if (key == "Name" && v.Length == 0) { CoopScript.Say("A name can't be empty."); return; }
                if (Save(section, key, v)) CoopScript.Say(label + ": " + (v.Length == 0 ? "(none)" : v) + ".");
            }), MenuExtra.Settings, help));
        }

        /// <summary>One line, trimmed, no ini-breaking characters, at most max characters.</summary>
        public static string Clean(string v, int max)
        {
            var s = new System.Text.StringBuilder();
            foreach (char c in v ?? "") if (c >= ' ' && c != '\u007f') s.Append(c);
            string r = s.ToString().Trim();
            return r.Length > max ? r.Substring(0, max).Trim() : r;
        }

        static bool On(Toggle t) => IsOn(_ini.Get(t.Section, t.Key, ""), t.Default);

        /// <summary>Read the way the mod reads it: empty = the default; a default-on setting is off only for "No...",
        /// a default-off one is on only for "Yes...".</summary>
        public static bool IsOn(string v, bool fallback)
        {
            v = (v ?? "").Trim();
            if (v.Length == 0) return fallback;
            return fallback ? !v.StartsWith("n", StringComparison.OrdinalIgnoreCase) : v.StartsWith("y", StringComparison.OrdinalIgnoreCase);
        }

        static void Flip(Toggle t)
        {
            bool now = !On(t);
            if (Save(t.Section, t.Key, now ? "Yes" : "No")) CoopScript.Log($"settings: {t.Section} {t.Key} = {(now ? "Yes" : "No")} (F10 > Settings)");
        }

        static bool Save(string section, string key, string value)
        {
            try
            {
                Ini.Set(_path, section, new Dictionary<string, string> { { key, value } });
                _ini = Ini.Load(_path);
                _apply?.Invoke(_ini);
                return true;
            }
            catch (Exception e)
            {
                CoopScript.Log("settings: couldn't save " + key + " (" + e.Message + ")");
                CoopScript.Say("Couldn't save the setting: " + e.Message);
                return false;
            }
        }
    }
}
