// What players see of each other's stand-ins (0.8.0), each part with its own switch in
// RDR2Coop.ini [Visuals], so a tester can turn off one that gives trouble and keep the rest.
using System;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class Visuals
    {
        public static bool Aiming = true;     // they raise their gun, and their shots show (no bullets)
        public static bool Horses = true;     // their horse stays where they leave it
        public static bool Stance = true;     // crouching, jumping, climbing, swimming, falling
        public static bool Carrying = true;   // bodies, hogtied people, pelts and carcasses they carry
        public static bool Names = true;      // their name over their head
        public static bool NpcNames = true;   // the host's enRage: names over nemeses and people they've met
        public static bool Wear = true;       // wet, dirty or bloody clothes
        public static bool Emotes = true;     // emotes, sitting and other actions
        public static bool GameFont = true;   // the co-op menu in the game's own fonts (No: the plain font; a translation mod can blank them)

        public static void Load(Ini ini)
        {
            Aiming = On(ini, "Aiming"); Horses = On(ini, "Horses"); Stance = On(ini, "Stance");
            Carrying = On(ini, "Carrying"); Names = On(ini, "Names"); NpcNames = On(ini, "NpcNames"); Wear = On(ini, "Wear"); Emotes = On(ini, "Emotes");
            // True/False like enRage's own GameFont (players copy that line); No and 0 count as False too.
            var font = ini.Get("Visuals", "GameFont", "True").Trim().ToLowerInvariant();
            GameFont = !(font.StartsWith("f") || font.StartsWith("n") || font == "0");
        }

        static bool On(Ini ini, string key) => !ini.Get("Visuals", key, "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase);
    }

    // Shared-world gameplay (0.8.0), each part with its own switch in RDR2Coop.ini [Gameplay].
    static class Sync
    {
        public static bool Markers = true;      // the host's mission markers on guests' maps
        public static bool MissionSteps = true; // a guest at one of those markers can call the host over (Y)
        public static bool GuestObjectives = false;   // in-mission objective markers and GPS route for guests
        public static bool OwnMissionsAsGuest = false;   // a guest's own story missions still start (normally blocked: MissionBlock)
        public static bool Explosions = true;   // dynamite and fire reach the game that owns the area
        public static bool Law = true;          // crimes count for the player who did them
        public static bool Doors = true;        // doors and broken things match
        public static bool Trains = true;       // trains players drive, and ones the mod didn't know
        public static bool MiniGames = true;    // co-op stands back while you play poker, blackjack, dominoes...
        public static bool Bubbles = false;     // every game runs its own world; nearby players' worlds show alongside (src/Net/Bubbles.cs)
        public static bool CompanionPlay = false;   // in the host's story missions each guest plays a companion (Dutch, Bill...) on the host's screen
        public static bool EntityMigration = false;   // bubbles: a guest a brawl is with simulates that NPC (Mod/MirrorWorld.cs, Mod/OwnedWorld.cs)
        public static bool Brawling = true;      // an NPC brawling with a player brawls with them in every game (0.9.0-beta.8.7)
        public static bool Lasso = true;         // lassoed NPCs show on the rope, and a guest's lasso catches the real NPC (0.9.0-beta.8.7)
        public static bool Talk = true;          // greet / antagonize / defuse reach the owner's real NPC (0.9.0-beta.8.7)
        public static bool MissionDialogue = true;   // outside cutscenes: host mission dialogue + subtitles synced to guests

        public static void Load(Ini ini)
        {
            Markers = On(ini, "Markers"); MissionSteps = On(ini, "MissionSteps");
            GuestObjectives = ini.Get("Gameplay", "GuestObjectives", "Yes").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);   // on unless set to No
            MissionCards.Show = ini.Get("Gameplay", "MissionCard", "Yes").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase) ? MissionCards.Style.Box : MissionCards.Style.Off;   // on unless set to No
            OwnMissionsAsGuest = ini.Get("Gameplay", "OwnMissionsAsGuest", "No").Trim().Equals("Yes", System.StringComparison.OrdinalIgnoreCase); Explosions = On(ini, "Explosions");
            Law = On(ini, "Law"); Doors = On(ini, "Doors"); Trains = On(ini, "Trains"); MiniGames = On(ini, "MiniGames");
            Cutscenes.On = On(ini, "Cutscenes");
            MissionDialogue = On(ini, "MissionDialogue");
            Mod.MissionDialogue.TalkAnywhere = ini.Get("Gameplay", "StoryTalkAnywhere", "No").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);   // off unless asked for
            HostWorld.On = On(ini, "HostWorld");
            HostWorld.Pull = On(ini, "StoryPull");
            HostWorld.SaveFolderSetting = ini.Get("Gameplay", "SaveFolder", "").Trim().Trim('"');
            Achievements.On = ini.Get("Gameplay", "GuestAchievements", "Yes").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);
            Achievements.DryRun = On(ini, "AchievementsDryRun");
            SlowMo.On = On(ini, "SharedSlowMotion");
            SlowMo.HostPause = On(ini, "HostPauseForAll");
            Bubbles = ini.Get("Gameplay", "Bubbles", "No").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);   // beta: off unless asked for
            CompanionPlay = ini.Get("Gameplay", "CompanionPlay", "No").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);   // off unless asked for (8.8)
            EntityMigration = ini.Get("Gameplay", "EntityMigration", "No").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);   // beta: off unless asked for
            Brawling = On(ini, "Brawling"); Lasso = On(ini, "Lasso"); Talk = On(ini, "Talk");
            ServerLink.ForceRelay = ini.Get("Testing", "JoinVia", "").Trim().Equals("relay", StringComparison.OrdinalIgnoreCase);
            Puppet.CarrySteer = ini.Get("Testing", "RideDoubleSteer", "rider").Trim().ToLowerInvariant();   // a stand-in's horse with our player behind: rider | horse | none
            Puppet.CarryGroup = ini.Get("Testing", "RideDoubleGroup", "No").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);
            BubbleCrowd.Volumes = ini.Get("Testing", "BubbleVolumes", "No").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase);   // spawn blocks round players instead of whole-map suppression
        }

        static bool On(Ini ini, string key) => !ini.Get("Gameplay", key, "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase);
    }

    // Convenience (0.8.0), each part with its own switch in RDR2Coop.ini [Convenience].
    static class Extras
    {
        public static bool Chat = true;        // in-game text chat
        public static bool Waypoint = true;    // partners' map waypoints shown on your map
        public static bool PartyList = true;   // who's in the session, their health, who's down, how far
        public static bool RideDouble = true;  // sit behind a partner on their horse
        public static bool Ping = true;        // a 'look here' marker for your partners
        public static bool GiveMoney = true;   // hand a partner some of your cash
        public static bool Scoreboard = true;  // the session's kills, wins and winnings
        public static bool Spectate = true;    // watch a partner while you're down or dead
        public static bool EmoteMenu = true;   // the mod's emote menu (wave, point, laugh...), seen by partners

        public static void Load(Ini ini)
        {
            Chat = On(ini, "Chat"); Waypoint = On(ini, "Waypoint"); PartyList = On(ini, "PartyList"); RideDouble = On(ini, "RideDouble");
            Ping = On(ini, "Ping"); GiveMoney = On(ini, "GiveMoney"); Scoreboard = On(ini, "Scoreboard"); Spectate = On(ini, "Spectate"); EmoteMenu = On(ini, "EmoteMenu");
        }

        static bool On(Ini ini, string key) => !ini.Get("Convenience", key, "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase);
    }

    // Playing together (0.9.0): the mod's own table games and contests, each with its own switch in RDR2Coop.ini [Games].
    static class Games
    {
        public static bool Poker = true;      // Texas hold 'em against each other
        public static bool Blackjack = true;  // one dealer, everyone's hands
        public static bool Dominoes = true;   // all fives
        public static bool Dice = true;       // liar's dice
        public static bool Race = true;       // a horse race to the host's waypoint
        public static bool Duel = true;       // a quick-draw duel
        public static bool Shooting = true;   // a shooting contest: bottles, on the clock
        public static bool Hunting = true;    // a hunting contest: most points in the time

        public static void Load(Ini ini)
        {
            Poker = On(ini, "Poker"); Blackjack = On(ini, "Blackjack"); Dominoes = On(ini, "Dominoes"); Dice = On(ini, "Dice");
            Race = On(ini, "Race"); Duel = On(ini, "Duel"); Shooting = On(ini, "Shooting"); Hunting = On(ini, "Hunting");
        }

        static bool On(Ini ini, string key) => !ini.Get("Games", key, "Yes").StartsWith("n", StringComparison.OrdinalIgnoreCase);
    }
}
