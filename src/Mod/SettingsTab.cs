// F10 settings share the normal ini reader and live apply path. SettingsCoverIni checks the row keys.
using System;
using System.Collections.Generic;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SettingsTab
    {
        sealed class Toggle
        {
            public string Section, Key, Label, Help, When; public bool Default, OutOfSession;
        }

        static readonly Toggle[] Toggles =
        {
            T("Coop", "Public", "List my game online", "Show your game online. Friends still need a join code.", false, true),
            T("Coop", "UPnP", "Ask my router to open the port", "Request a port from your router. A relay can also connect friends.", true, true),
            T("Coop", "PreferHost", "Prefer to host the story", "Use your story and world when you play together.", false, true),
            T("Gameplay", "SharedSlowMotion", "Shared slow motion", "The host decides whether slow motion affects everyone. Off also disables Dead Eye.", true, false),
            T("Gameplay", "HostPauseForAll", "Pause for everyone", "Pause everyone's game when any player opens the pause menu.", true, false),
            T("Gameplay", "Markers", "Host's mission markers on my map", "Where the host's story missions start.", true, false),
            T("Gameplay", "MissionSteps", "Call the host to a mission marker", "In a mission party, a guest at a marker can call the host over.", true, false),
            T("Gameplay", "GuestObjectives", "Host's mission objective (marker, route, text)", "Show the host's objectives with yellow markers and a GPS route.", true, false),
            T("Gameplay", "MissionCard", "Host's mission name and objective", "Show a line when the host starts a mission or gets a new objective.", true, false),
            T("Gameplay", "Cutscenes", "See the host's cutscenes", "Watch the host's story scenes. Off shows a black screen during scenes.", true, false),
            T("Gameplay", "MissionDialogue", "Mission dialogue outside cutscenes", "Hear and read story dialogue in your language during rides and objectives.", true, false),
            T("Gameplay", "StoryTalkAnywhere", "Story dialogue at any distance", "Hear the host's conversations and see subtitles even when you are far away.", false, false),
            T("Gameplay", "Explosions", "Shared explosions and fire", "Dynamite and fire reach everyone's game.", true, false),
            T("Gameplay", "Brawling", "Shared fist fights", "An NPC fighting a player fights them in every game.", true, false),
            T("Gameplay", "Lasso", "Shared lasso", "A lassoed NPC shows on the rope in every game.", true, false),
            T("Gameplay", "Talk", "Shared NPC talk", "Greeting, antagonizing or defusing an NPC reaches the real one.", true, false),
            T("Gameplay", "Law", "Crimes count for who did them", "The law goes after the player who did it.", true, false),
            T("Gameplay", "Doors", "Shared doors", "Doors and broken things match.", true, false),
            T("Gameplay", "Trains", "Shared trains", "Trains players drive, and ones the mod didn't know.", true, false),
            T("Gameplay", "MiniGames", "Step back for mini-games", "Co-op stands back while you play poker, fish, bathe and the like.", true, false),
            T("Visuals", "Names", "Names over players", "Your partners' names over their heads.", true, false),
            T("Visuals", "NpcNames", "Names over enRage's people", "As a guest: names of the host's nemeses and people they've met.", true, false),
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
            T("Convenience", "EmoteMenu", "Emotes (wave, tip hat...)", "Turn off to hide your partners' emotes too.", true, false),
            T2("Coop", "UpdateCheck", "Check for updates", "Tells you in game when a newer version is out.", true, Start),
            T2("Coop", "AppearInMissions", "Keep appearance in missions", "Keep your chosen character in missions and cutscenes.", true, ""),
            T2("Visuals", "GameFont", "Menu in the game's fonts", "Turn off to use a plain font if text looks wrong.", true, ""),
            T2("Gameplay", "HostWorld", "Play in the host's world", "Use the host's story and camp. Your saves return when you leave.", true, "", true),
            T2("Gameplay", "StoryPull", "Join from chapter 1 or a mission", "Let guests join from Chapter 1 or from their own mission.", true, "", true),
            T2("Gameplay", "GuestAchievements", "Guest story achievements (experimental)", "Award story achievements you finish in the host's world.", true, "", true),
            T2("Gameplay", "AchievementsDryRun", "Guest achievements: dry run", "Log which story achievements would be awarded without unlocking them yet.", true, "", true),
            T2("Gameplay", "OwnMissionsAsGuest", "My own missions as a guest", "Your mission characters may overlap with the host's.", false, "", true),
            T2("Gameplay", "Bubbles", "Split up (experimental)", "Each player's game runs the area around them, so players can be far apart.", false, "", true),
            T2("Gameplay", "CompanionPlay", "Companions (experimental)", "A guest can play as a mission companion.", false, "", true),
            T2("Gameplay", "EntityMigration", "Hand NPCs over (experimental)", "People and animals move to the game of the player nearest them.", false, "", true),
            T2("Testing", "SendLogs", "Send my logs", "Share logs with the developer. Addresses and folders are removed first.", false, ""),
            T2("Testing", "RecordMissions", "Record missions (betas, testers)", "Can crash story scenes. Leave off unless testing.", false, Start),
        };

        // The AppearAs list (6 Dec 2026, the author: "a dropdown to scroll through"). Names the game doesn't have are
        // left out when the list opens, so a wrong guess here only means a missing row.
        static readonly (string Name, string Model)[] Characters =
        {
            ("Online man", "mp_male"), ("Online woman", "mp_female"),
            ("Arthur Morgan", "PLAYER_ZERO"), ("John Marston", "PLAYER_THREE"), ("Dutch van der Linde", "CS_dutch"), ("Hosea Matthews", "CS_hoseamatthews"),
            ("Sadie Adler", "CS_mrsadler"), ("Charles Smith", "CS_charlessmith"), ("Javier Escuella", "CS_javierescuella"), ("Bill Williamson", "CS_billwilliamson"),
            ("Micah Bell", "CS_micahbell"), ("Lenny Summers", "CS_lenny"), ("Sean MacGuire", "CS_sean"), ("Sean MacGuire", "CS_seanmacguire"),
            ("Uncle", "CS_uncle"), ("Kieran Duffy", "CS_kieran"), ("Kieran Duffy", "CS_kieranduffy"), ("Simon Pearson", "CS_mrpearson"),
            ("Leopold Strauss", "CS_leostrauss"), ("Josiah Trelawny", "CS_josiahtrelawny"), ("Reverend Swanson", "CS_revswanson"),
            ("Reverend Swanson", "CS_reverendswanson"), ("Abigail Roberts", "CS_abigailroberts"), ("Jack Marston", "CS_jackmarston"),
            ("Molly O'Shea", "CS_mollyoshea"), ("Karen Jones", "CS_karen"), ("Mary-Beth Gaskill", "CS_marybeth"), ("Tilly Jackson", "CS_tilly"),
            ("Tilly Jackson", "CS_tillyjackson"), ("Susan Grimshaw", "CS_susangrimshaw"), ("Eagle Flies", "CS_eagleflies"), ("Rains Fall", "CS_rainsfall"),
            ("Agent Milton", "CS_andrewmilton"), ("Edgar Ross", "CS_edgarross"), ("Leviticus Cornwall", "CS_leviticuscornwall"), ("Colm O'Driscoll", "CS_colmodriscoll"),
        };

        static string CharacterName()
        {
            string model = AppearAs;
            if (model.Length == 0) return "Your own character";
            foreach (var c in Characters) if (c.Model.Equals(model, StringComparison.OrdinalIgnoreCase)) return c.Name;
            return model;
        }

        static void AppearRow()
        {
            var choices = new List<(string Name, string Model)>();
            void Choose(int step)
            {
                if (choices.Count == 0)
                {
                    choices.Add(("Your own character", ""));
                    var seen = new HashSet<string>();
                    foreach (var c in Characters)
                    {
                        uint hash = RDR2.Native.MISC.GET_HASH_KEY(c.Model);
                        if (seen.Contains(c.Name) || !new RDR2.Model(hash).IsInCdImage || !RDR2.Native.STREAMING.IS_MODEL_A_PED(hash)) continue;
                        seen.Add(c.Name);
                        choices.Add(c);
                    }
                }
                string name = CharacterName();
                int current = choices.FindIndex(c => c.Name == name);
                if (step != 0)
                {
                    int next = MenuValue.Cycle(Math.Max(0, current), step, choices.Count);
                    SaveAppear(choices[next].Model, false);
                    return;
                }
                var rows = new List<(string, Action)>();
                foreach (var c in choices) rows.Add((c.Name, () => SaveAppear(c.Model, true)));
                rows.Add(("Type a model name...", () => PickList.AskFor("Appear as", "Enter a model name. Esc keeps your current choice.", false, 48, v =>
                {
                    if (v == null) return;
                    v = Clean(v, 48);
                    if (v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, "^[A-Za-z0-9_]+$")) { CoopScript.Say("Use letters, digits and underscores only."); return; }
                    SaveAppear(v, true);
                })));
                PickList.Open("Appear as", rows, start: current < 0 ? rows.Count - 1 : current);
            }
            ServerBrowser.Extras.Add(new MenuExtra(() => "Appear as", () => Choose(0), MenuExtra.Character,
                () => OnlineWardrobe.NeedsRestart ? "Restart the game to load Online clothing." : "Choose a character or open the list to type a model name.",
                group: "Appearance", value: CharacterName, change: Choose));
        }

        static void SaveAppear(string model, bool showNotice)
        {
            if (!model.Equals(AppearAs, StringComparison.OrdinalIgnoreCase) && !Save("Coop", "AppearAs", model)) return;
            if (showNotice && OnlineWardrobe.NeedsRestart)
                PickList.Open("Restart the game", new List<(string, Action)> { ("OK", null) }, null,
                    "Restart the game to load Online clothes, then return to Character.");
        }

        static void OutfitRow()
        {
            int Count() => OnlineWardrobe.EditingOnline ? 0 : SelfLook.OutfitCount;
            int Current(int count) => MenuValue.Adjust(_ini.Get("Coop", "AppearOutfit", 0), 0, 0, count - 1);
            void Choose(int step)
            {
                int count = Count();
                if (count <= 0) { CoopScript.Say(Help()); return; }
                int current = Current(count);
                if (step != 0) { Save("Coop", "AppearOutfit", MenuValue.Cycle(current, step, count).ToString()); return; }
                var rows = new List<(string, Action)>();
                for (int i = 0; i < count; i++)
                {
                    int k = i;
                    rows.Add(($"Outfit {i + 1}", () => Save("Coop", "AppearOutfit", k.ToString())));
                }
                PickList.Open("Outfit", rows, start: current);
            }
            string Value()
            {
                int count = Count();
                return count > 0 ? $"{Current(count) + 1} of {count}" : "Unavailable";
            }
            string Help() => OnlineWardrobe.EditingOnline ? "Choose individual pieces under Online character."
                : Count() > 0 ? "Change clothes, hair and hat together." : "Choose a character with outfits first.";
            ServerBrowser.Extras.Add(new MenuExtra(() => "Outfit", () => Choose(0), MenuExtra.Character, Help,
                group: "Appearance", value: Value, change: Choose));
        }

        static string KeyName(string v) => v.Length == 0 || (Enum.TryParse(v, true, out System.Windows.Forms.Keys k) && k != System.Windows.Forms.Keys.None) ? null : "a key name like F7, T or NumPad5";

        const string Next = " Applies next time you host or join.", Start = " Press Insert or restart the game to apply.",
                     Out = " Change outside a session.";
        static Toggle T(string s, string k, string l, string h, bool d, bool next) => new Toggle { Section = s, Key = k, Label = l, Help = h, Default = d, When = next ? Next : "" };
        static Toggle T2(string s, string k, string l, string h, bool d, string when, bool outOfSession = false) => new Toggle { Section = s, Key = k, Label = l, Help = h, Default = d, When = when, OutOfSession = outOfSession };

        static string _path;
        static Ini _ini;
        static Action<Ini> _apply;
        static Func<bool> _inSession;

        public const int NameChars = 24, RoomChars = 40;
        public static string AppearAs => _ini?.Get("Coop", "AppearAs", "").Trim() ?? "";

        /// <summary>Adds the rows. apply: re-reads the on/off settings into the mod (CoopScript's Visuals/Sync/Extras/Games.Load).</summary>
        public static void Register(string iniPath, Action<Ini> apply, Func<bool> inSession, Func<LogSender> logs)
        {
            _path = iniPath; _apply = apply; _inSession = inSession; _ini = Ini.Load(iniPath);
            AppearRow();
            OutfitRow();
            OnlineWardrobe.AddRows(Save);

            Text("Coop", "Name", "Your name", NameChars, "Shown to other players." + Next);
            Text("Coop", "RoomName", "Your game's name", RoomChars, "Leave blank to use your name. Applies next time you host.");
            foreach (string section in new[] { "Coop", "Visuals", "Gameplay", "Convenience", "Testing" })
            {
                foreach (var t in Toggles)
                {
                    if (t.Section != section) continue;
                    if (t.Key == "SendLogs")
                    {
                        ServerBrowser.Extras.Add(new MenuExtra(() => t.Label, () => logs().Toggle(), MenuExtra.Settings,
                            () => t.Help, group: section, isOn: () => logs().Sharing));
                        continue;
                    }
                    ServerBrowser.Extras.Add(new MenuExtra(() => t.Label, () => Flip(t), MenuExtra.Settings,
                        () => t.Help + t.When + (t.OutOfSession ? Out : ""), group: section, isOn: () => On(t)));
                }
                if (section == "Gameplay")
                    Text("Gameplay", "SaveFolder", "My story saves folder", 200, "Set this only if the mod cannot find your saves." + Out, outOfSession: true);
            }

            Text("Coop", "Server", "Join by address", 64, "Enter the host's address." + Start, group: "Network");
            Number("Coop", "Port", "Port", 1, 65535, ServerLink.DefaultPort, "The host's port, usually 27460." + Start);
            Number("Net", "SendHz", "Player updates per second", 5, 60, 30, "Send 5 to 60 player updates per second. Default 30.");
            Number("Net", "WorldHz", "World updates per second", 2, 30, 20, "Send 2 to 30 world updates per second. Default 20.");
            Number("Net", "SmoothingMs", "Smoothing (ms)", 0, 500, 70, "0 to 500 ms. Higher values smooth movement but add delay. Default 70.");
            Number("Net", "RetaskMs", "Stand-in retask interval (ms)", 50, 1000, 150, "Refresh movement every 50 to 1000 ms. Default 150.");
            string Mode() => _ini.Get("Net", "VehicleMode", "glide").ToLowerInvariant();
            Text("Net", "VehicleMode", "Wagons and boats", 5, "Glide follows the exact path. Drive lets a driver follow it.",
                v => v.ToLowerInvariant() == "glide" || v.ToLowerInvariant() == "drive" ? null : "glide or drive",
                group: "Network", value: Mode, change: _ => Save("Net", "VehicleMode", Mode() == "glide" ? "drive" : "glide"));

            Key("ShowStatus", "Co-op menu and status", "F10");
            Key("Revive", "Revive a partner", "F7");
            Key("TeleportToPartner", "Watch the next partner when down", "F9");
            Key("Chat", "Chat", "T");
            Key("Nemeses", "Nemeses (guests)", "F11");
            Key("MissionParty", "Mission party");
            Key("RideDouble", "Ride double");
            Key("PartyList", "Keep the party list on screen");
            Key("Ping", "Ping");
            Key("EmoteMenu", "Emote menu");
            Key("Scoreboard", "Scoreboard");
            Key("ServerBrowser", "Server browser");
        }

        static void Key(string key, string label, string fallback = "Unassigned")
        {
            Text("Keys", key, label, 16, $"Enter a key like F7 or NumPad5. Blank means {fallback}." + Start,
                KeyName, value: () => _ini.Get("Keys", key, fallback));
        }

        static void Number(string section, string key, string label, int min, int max, int fallback, string help)
        {
            int Current() => MenuValue.Adjust(_ini.Get(section, key, fallback), 0, min, max);
            void Change(int step)
            {
                int n = Current(), next = MenuValue.Adjust(n, step, min, max);
                if (next != n) Save(section, key, next.ToString());
            }
            Text(section, key, label, max.ToString().Length, help,
                v => int.TryParse(v, out int n) && n >= min && n <= max ? null : $"a number from {min} to {max}",
                group: "Network", value: () => Current().ToString(), change: Change, numeric: true);
        }

        static void Text(string section, string key, string label, int max, string help, Func<string, string> check = null,
                         bool outOfSession = false, string group = null, Func<string> value = null, Action<int> change = null, bool numeric = false)
        {
            ServerBrowser.Extras.Add(new MenuExtra(() => label, () =>
            {
                if (outOfSession && _inSession()) { CoopScript.Say(Out.Trim()); return; }
                PickList.AskFor(label, "Enter to save, Esc to cancel", numeric, max, v =>
                {
                    if (v == null) return;
                    v = Clean(v, max);
                    string bad = check?.Invoke(v);
                    if (bad != null) { CoopScript.Say(label + " needs " + bad + ". Not changed."); return; }
                    if (key == "Name" && v.Length == 0) { CoopScript.Say("A name can't be empty."); return; }
                    Save(section, key, v);
                });
            }, MenuExtra.Settings, () => help, keepOpen: true, group: group ?? section,
                value: value ?? (() => _ini.Get(section, key, "(none)")), change: change));
        }

        /// <summary>One line, trimmed, no ini-breaking characters, at most max characters.</summary>
        public static string Clean(string v, int max)
        {
            var s = new System.Text.StringBuilder();
            foreach (char c in v ?? "") if (c >= ' ' && c != '\u007f') s.Append(c);
            string r = s.ToString().Trim();
            return r.Length > max ? r.Substring(0, max).Trim() : r;
        }

        static bool On(Toggle t) => t.Key == "GameFont" ? Visuals.GameFont : IsOn(_ini.Get(t.Section, t.Key, ""), t.Default);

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
            if (t.OutOfSession && _inSession()) { CoopScript.Say("Change this while you're not in a session."); return; }
            bool now = !On(t);
            if (Save(t.Section, t.Key, now ? "Yes" : "No")) CoopScript.Log($"settings: {t.Section} {t.Key} = {(now ? "Yes" : "No")} (F10 > Settings)");
        }

        static bool Save(string section, string key, string value)
        {
            try
            {
                var updates = new Dictionary<string, string> { { key, value } };
                if (key == "AppearAs") updates["AppearOutfit"] = "0";
                Ini.Set(_path, section, updates);
                _ini = Ini.Load(_path);
                _apply?.Invoke(_ini);
                return true;
            }
            catch (Exception e)
            {
                CoopScript.Log("settings: couldn't save " + key + " (" + e.Message + ")");
                CoopScript.Say(e is UnauthorizedAccessException
                    ? "Couldn't save the setting: Windows won't let the game change scripts\\RDR2Coop.ini. Close the game, right-click that file > Properties, untick Read-only; or edit it in Notepad run as administrator"
                    : "Couldn't save the setting: " + e.Message);
                return false;
            }
        }
    }
}
