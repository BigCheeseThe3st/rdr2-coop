// F10 > Settings (2 Dec 2026, the author: "set settings on the fly via the F10 menu"): the everyday settings of
// scripts\RDR2Coop.ini as menu rows (no password row: hosting asks for one each time, and [Coop] Password is the
// last joined game's). Enter flips an on/off row (the menu stays open) or asks for a text; each change is
// written to the ini at once (Ini.Set, comments kept); each row says when it takes effect (now, the next join or host,
// or the mod's next start). 6 Dec 2026, the author: every setting players use belongs here, so tests/NetTests.cs (SettingsCoverIni) fails
// the build when a key in RDR2Coop.ini has no row (only Password, RunServer and ListServer stay file-only). Ones that
// touch story saves or are experimental only change outside a session.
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
            T("Coop", "Public", "List my game online", "When you host: Yes = your game shows in everyone's Games tab, for show (friends join with your join code). No = only your home network sees it.", false, true),
            T("Coop", "UPnP", "Ask my router to open the port", "When you host: asks your router for UDP 27460. Friends can join without it anyway (through your router, or a relay).", true, true),
            T("Coop", "PreferHost", "Prefer to host the story", "Your story, missions and enRage world are the shared ones whenever you're in the game.", false, true),
            T("Gameplay", "SharedSlowMotion", "Slow motion: everyone's", "On: when any player's game slows (Dead Eye, the weapon wheel...), everyone's slows. Off: nothing slows anyone's game: the weapon wheel and menus don't, and Dead Eye is switched off for everyone. The host's choice applies to all players.", true, false),
            T("Gameplay", "HostPauseForAll", "A pause pauses everyone", "When any player opens the pause menu, every player's game pauses too (players on 0.9.0 only follow the host's).", true, false),
            T("Gameplay", "Markers", "Host's mission markers on my map", "Where the host's story missions start.", true, false),
            T("Gameplay", "MissionSteps", "Call the host to a mission marker", "In a mission party, a guest at a marker can call the host over.", true, false),
            T("Gameplay", "GuestObjectives", "Host's mission objective (marker, route, text)", "Inside the host's mission: where it sends you, as yellow markers with a GPS route.", true, false),
            T("Gameplay", "MissionCard", "Host's mission name and objective", "When the host's mission starts and at each new objective: a line on screen.", true, false),
            T("Gameplay", "Cutscenes", "See the host's cutscenes", "In a mission party, guests see the host's story cutscenes (Off: a black screen while the host watches).", true, false),
            T("Gameplay", "MissionDialogue", "Mission dialogue outside cutscenes", "In a mission party, guests hear and read (in their own language) story dialogue during rides and objectives.", true, false),
            T("Gameplay", "StoryTalkAnywhere", "Story dialogue at any distance", "Guests hear the host's story conversations and see their subtitles however far they are from the speakers (an invisible speaker travels with you).", false, false),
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
            T2("Coop", "UpdateCheck", "Check for updates", "Tells you in game when a newer version is out.", true, Start),
            T2("Coop", "AppearInMissions", "Appear as: in story missions too", "Stay the character you appear as through story missions and cutscenes. Off: you're yourself again for missions.", true, ""),
            T2("Visuals", "GameFont", "Menu in the game's fonts", "Off: a plain font, if the menu's text looks wrong.", true, ""),
            T2("Gameplay", "HostWorld", "Play in the host's world", "As a guest playing the host's character: their story, camp and missions while you're in their session; your own saves are kept safe and come back when you leave.", true, "", true),
            T2("Gameplay", "StoryPull", "Join from chapter 1 or a mission", "Let a guest whose own save is in Chapter 1 or a story mission join the host's story cleanly.", true, "", true),
            T2("Gameplay", "GuestAchievements", "Guest story achievements (experimental)", "Award story achievements you finish in the host's world.", true, "", true),
            T2("Gameplay", "AchievementsDryRun", "Guest achievements: dry run", "Log which story achievements would be awarded without unlocking them yet.", true, "", true),
            T2("Gameplay", "OwnMissionsAsGuest", "My own missions as a guest", "As a guest: start your own story missions (their people appear on top of the host's).", false, "", true),
            T2("Gameplay", "Bubbles", "Split up (experimental)", "Each player's game runs the area around them, so players can be far apart.", false, "", true),
            T2("Gameplay", "CompanionPlay", "Companions (experimental)", "A guest can play as a mission companion.", false, "", true),
            T2("Gameplay", "EntityMigration", "Hand NPCs over (experimental)", "People and animals move to the game of the player nearest them.", false, "", true),
            T2("Testing", "SendLogs", "Send my logs (betas)", "On beta builds: sends your co-op logs to the developer (addresses, server names and user folders removed first).", false, Start),
            T2("Testing", "RecordMissions", "Record missions (betas, testers)", "Reads each mission's memory into the logs. Story cutscenes crash far more often with it on: leave it off unless asked.", false, Start),
        };

        // Text and number rows: (section, key, label, help + when, max characters, check: null = fine, else what's wrong).
        static readonly (string Section, string Key, string Label, string Help, int Max, Func<string, string> Check)[] Texts =
        {
            ("Coop", "Server", "Join by address: server", "The host's internet address (numbers like 86.12.34.56). The Games tab fills it in for you." + Start, 64, null),
            ("Coop", "Port", "Join by address: port", "The host's port (27460 unless they changed it)." + Start, 5, v => Number(v, 1, 65535)),
            ("Gameplay", "SaveFolder", "My story saves folder", "Only if your saves (SRDR3... files) aren't found by themselves: the folder they're in." + Out, 200, null),
            ("Net", "SendHz", "Network: updates sent a second", "5 to 60 (30)." + Start, 2, v => Number(v, 5, 60)),
            ("Net", "WorldHz", "Network: world updates a second", "2 to 30 (20)." + Start, 2, v => Number(v, 2, 30)),
            ("Net", "SmoothingMs", "Network: smoothing (ms)", "0 to 500 (70): lower = less delay, higher = smoother on a bad line." + Start, 3, v => Number(v, 0, 500)),
            ("Net", "RetaskMs", "Network: stand-in retask (ms)", "50 to 1000 (150)." + Start, 4, v => Number(v, 50, 1000)),
            ("Net", "VehicleMode", "Network: wagons and boats", "glide (exact path) or drive (an AI driver chases it)." + Start, 5, v => v.ToLowerInvariant() == "glide" || v.ToLowerInvariant() == "drive" ? null : "glide or drive"),
        };

        // Key rows: empty = none (menu only), else a key name like F7, T or NumPad5.
        static readonly (string Key, string Label, string Default)[] KeyRows =
        {
            ("ShowStatus", "Key: co-op menu and status", "F10"), ("Revive", "Key: revive a partner", "F7"), ("TeleportToPartner", "Key: watch the next partner when down", "F9"),
            ("Chat", "Key: chat", "T"), ("Nemeses", "Key: nemeses (guests)", "F11"), ("MissionParty", "Key: mission party", ""), ("RideDouble", "Key: ride double", ""),
            ("PartyList", "Key: keep the party list on screen", ""), ("Ping", "Key: ping", ""), ("EmoteMenu", "Key: emote menu", ""),
            ("Scoreboard", "Key: scoreboard", ""), ("ServerBrowser", "Key: server browser", ""),
        };

        // The AppearAs list (6 Dec 2026, the author: "a dropdown to scroll through"). Names the game doesn't have are
        // left out when the list opens, so a wrong guess here only means a missing row.
        static readonly (string Name, string Model)[] Characters =
        {
            ("Online man (your own look: \"Online character\")", "mp_male"), ("Online woman (your own look: \"Online character\")", "mp_female"),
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

        static void AppearRow()
        {
            const string help = "Your partners see you as this character, and so do you outside story missions (for missions and cutscenes you're yourself again). Takes effect now.";
            ServerBrowser.Extras.Add(new MenuExtra(() =>
            {
                string v = _ini.Get("Coop", "AppearAs", "").Trim();
                if (v.Length == 0) return "Appear as: your own character";
                foreach (var c in Characters) if (c.Model.Equals(v, StringComparison.OrdinalIgnoreCase)) return "Appear as: " + c.Name;
                return "Appear as: " + v;
            }, () =>
            {
                var rows = new List<(string, Action)> { ("Your own character", () => SaveAppear("")) };
                var seen = new HashSet<string>();
                foreach (var c in Characters)
                {
                    uint hash = RDR2.Native.MISC.GET_HASH_KEY(c.Model);
                    if (seen.Contains(c.Name) || !new RDR2.Model(hash).IsInCdImage || !RDR2.Native.STREAMING.IS_MODEL_A_PED(hash)) continue;
                    seen.Add(c.Name);
                    string model = c.Model;
                    rows.Add((c.Name, () => SaveAppear(model)));
                }
                rows.Add(("Type a model name...", () => PickList.AskFor("Appear as (a model name)", "e.g. CS_charlessmith, then Enter (Esc keeps the old one)", false, 48, v =>
                {
                    if (v == null) return;
                    v = Clean(v, 48);
                    if (v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, "^[A-Za-z0-9_]+$")) { CoopScript.Say("A model name is letters, digits and _ only. Not changed."); return; }
                    SaveAppear(v);
                })));
                CoopScript.Log($"settings: appear-as list: {rows.Count - 2} characters in this game");
                PickList.Open("Appear as", rows, null, "Up/Down to scroll, Enter to pick, Esc to keep the current one");
            }, MenuExtra.Character, () => help));
        }

        static void SaveAppear(string model)
        {
            Save("Coop", "AppearOutfit", "0");   // a new character starts in its first outfit
            if (!Save("Coop", "AppearAs", model)) return;
            CoopScript.Say("Appear as: " + (model.Length == 0 ? "your own character" : model) + ".");
            if (OnlineWardrobe.NeedsRestart)   // the Online clothes only load at game start
                PickList.Open("Restart the game", new List<(string, Action)> { ("OK, I'll restart the game", () => { }) }, null,
                    "Restart the game now to enable full customisation: the Online clothes load when the game starts. Then open F10 > Character to change your look.");
        }

        // The worn character's clothes (#131: the game's wardrobe dresses the story character, not a worn model).
        static void OutfitRow()
        {
            const string help = "When you appear as another character: which of their outfits you wear (hair and hat included). Your partners see it too.";
            ServerBrowser.Extras.Add(new MenuExtra(() =>
            {
                int count = SelfLook.OutfitCount, n = _ini.Get("Coop", "AppearOutfit", 0);
                return count > 0 ? $"Appear as: outfit {System.Math.Min(n, count - 1) + 1} of {count}" : "Appear as: outfit";
            }, () =>
            {
                int count = SelfLook.OutfitCount;
                if (count <= 0) { CoopScript.Say("Pick a character in \"Appear as\" first (outside a story mission), then choose their outfit here."); return; }
                var rows = new List<(string, Action)>();
                for (int i = 0; i < count; i++) { int k = i; rows.Add(($"Outfit {i + 1}", () => { if (Save("Coop", "AppearOutfit", k.ToString())) CoopScript.Say($"Outfit {k + 1} of {count}."); })); }
                PickList.Open("Outfit", rows, null, "Up/Down to scroll, Enter to wear it, Esc to keep the current one");
            }, MenuExtra.Character, () => help));
        }

        static string Number(string v, int min, int max) => int.TryParse(v, out int n) && n >= min && n <= max ? null : $"a number from {min} to {max}";
        static string KeyName(string v) => v.Length == 0 || (Enum.TryParse(v, true, out System.Windows.Forms.Keys k) && k != System.Windows.Forms.Keys.None) ? null : "not a key name (examples: F7, T, NumPad5)";

        const string Next = " Takes effect when you next host or join.", Start = " Takes effect when the mod next starts (Insert, or restart the game).",
                     Out = " Change it while you're not in a session.";
        static Toggle T(string s, string k, string l, string h, bool d, bool next) => new Toggle { Section = s, Key = k, Label = l, Help = h, Default = d, When = next ? Next : "" };
        static Toggle T2(string s, string k, string l, string h, bool d, string when, bool outOfSession = false) => new Toggle { Section = s, Key = k, Label = l, Help = h, Default = d, When = when, OutOfSession = outOfSession };

        static string _path;
        static Ini _ini;
        static Action<Ini> _apply;
        static Func<bool> _inSession;

        public const int NameChars = 24, RoomChars = 40;
        public static string AppearAs => _ini?.Get("Coop", "AppearAs", "").Trim() ?? "";

        /// <summary>Adds the rows. apply: re-reads the on/off settings into the mod (CoopScript's Visuals/Sync/Extras/Games.Load).</summary>
        public static void Register(string iniPath, Action<Ini> apply, Func<bool> inSession)
        {
            _path = iniPath; _apply = apply; _inSession = inSession; _ini = Ini.Load(iniPath);
            Text("Coop", "Name", "Your name", NameChars, () => "Shown to the other players. Takes effect when you next join or host.");
            Text("Coop", "RoomName", "Your game's name", RoomChars, () => "When you host: its name in the Games tab (empty = \"<your name>'s game\"). Takes effect when you next host.");
            foreach (var t in Toggles)
            {
                var row = t;
                ServerBrowser.Extras.Add(new MenuExtra(() => row.Label + ": " + (On(row) ? "On" : "Off"), () => Flip(row), MenuExtra.Settings,
                    () => row.Help + row.When + (row.OutOfSession ? Out : ""), keepOpen: true));
            }
            AppearRow();   // ("Coop", "AppearAs") for the settings test
            OutfitRow();   // ("Coop", "AppearOutfit")
            OnlineWardrobe.AddRows(Save);   // F10 > Character: one row per part of an Online character
            foreach (var t in Texts) { var r = t; Text(r.Section, r.Key, r.Label, r.Max, () => r.Help, r.Check, r.Section == "Gameplay" && r.Key == "SaveFolder"); }
            foreach (var k in KeyRows) { var r = k; Text("Keys", r.Key, r.Label + (r.Default.Length > 0 ? " (" + r.Default + ")" : ""), 16, () => "A key name like F7, T or NumPad5; empty = " + (r.Default.Length > 0 ? r.Default : "none (use the menu)") + "." + Start, KeyName, false); }
        }

        static void Text(string section, string key, string label, int max, Func<string> help) => Text(section, key, label, max, help, null, false);

        static void Text(string section, string key, string label, int max, Func<string> help, Func<string, string> check, bool outOfSession)
        {
            ServerBrowser.Extras.Add(new MenuExtra(() =>
            {
                string v = _ini.Get(section, key, "");
                return label + ": " + (v.Length == 0 ? "(none)" : v);
            }, () =>
            {
                if (outOfSession && _inSession()) { CoopScript.Say("Change this while you're not in a session."); return; }
                PickList.AskFor(label, "Type it, then Enter (Esc keeps the old one)", false, max, v =>
                {
                    if (v == null) return;
                    v = Clean(v, max);
                    string bad = check?.Invoke(v);
                    if (bad != null) { CoopScript.Say(label + ": " + bad + ". Not changed."); return; }
                    if (key == "Name" && v.Length == 0) { CoopScript.Say("A name can't be empty."); return; }
                    if (Save(section, key, v)) CoopScript.Say(label + ": " + (v.Length == 0 ? "(none)" : v) + ".");
                });
            }, MenuExtra.Settings, help));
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
            if (t.OutOfSession && _inSession()) { CoopScript.Say("Change this while you're not in a session."); return; }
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
