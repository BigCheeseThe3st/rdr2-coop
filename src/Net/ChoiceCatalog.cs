// What a story mission's choice prompts say, for the team vote (src/Net/TeamVote.cs). The game has no native that reads
// a prompt's text back, and the host's prompts are only on the host's screen, so the guests' vote panel takes the
// words from here. Made from the public decompiled 1491.50 mission scripts (github.com/Halen84/RDR3-Decompiled-Scripts):
// every prompt a mission registers through the shared prompt library (the table MissionProbe reads, Global_1945188)
// with a dialogue or decision control, the static it keeps the table slot in, and its English text. Prompts
// registered within a few lines of each other are one group (the options shown together).
//
// At run time the host knows the mission, each active prompt's table slot and control, and (with the loader's script
// memory) the mission's statics: a group matches when each active option has an entry with its control whose static
// holds that slot. Without the statics (or if they don't fit this build) it matches on the controls alone, which can
// be ambiguous (feud1 uses the same two statics for "Accept fishing / Decline fishing" and "Sheriff Gray? / Bounty
// hunters?"): then both texts show, or none. Groups marked skip aren't choices (marston2's Speed Up / Slow Down steer a
// ride): no vote. Unknown prompts still get a vote, shown as "Option 1", "Option 2"... with the default key.
using System;
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    public struct ChoiceLabel
    {
        public string Mission;
        public int Static;     // the mission static holding the table slot (-1: kept in a struct, not looked up)
        public int Group;      // options registered together
        public uint Control;
        public string Text;
        public bool Skip;      // not a choice: no vote
        public ChoiceLabel(string mission, int stat, int group, uint control, string text, bool skip = false)
        { Mission = mission; Static = stat; Group = group; Control = control; Text = text; Skip = skip; }
    }

    public static class ChoiceCatalog
    {
        // Controls a mission's choices use (dialogue lock-on replies, accept/decline, interrogation), with the default
        // keyboard key. Anything else (satchel, journal, the skip prompt, "kick door", "jump") never starts a vote.
        static readonly Dictionary<uint, string> Keys = new Dictionary<uint, string>
        {
            { 0xF63A17F9, "R" },            // INPUT_INTERACT_LOCKON_POS
            { 0x26A18F47, "F" },            // INPUT_INTERACT_LOCKON_NEG
            { 0x9FA5AD07, "E" },            // INPUT_INTERACT_LOCKON_ROB
            { 0x09A92B8B, "E" },            // INPUT_INTERACT_LOCKON_Y
            { 0xD10A3A36, "Space" },        // INPUT_INTERACT_LOCKON_A
            { 0xF6BB7378, "R" },            // INPUT_INTERACT_POS
            { 0x424BD2D2, "F" },            // INPUT_INTERACT_NEG
            { 0x760A9C6F, "G" },            // INPUT_INTERACT_OPTION1
            { 0x84543902, "H" },            // INPUT_INTERACT_OPTION2
            { 0xA1AA2D8D, "left click" },   // INPUT_INTERROGATE_QUESTION
            { 0x6E1E0D62, "F" },            // INPUT_INTERROGATE_BEAT
            { 0x3C22EF0E, "R" },            // INPUT_INTERROGATE_RELEASE
            { 0x81B2E311, "E" },            // INPUT_INTERROGATE_KILL
        };

        public static bool IsChoiceControl(uint control) => Keys.ContainsKey(control);
        public static string KeyName(uint control) => Keys.TryGetValue(control, out var k) ? k : "the prompt's key";

        /// <summary>Texts for the active options (null where unknown: the caller shows "Option n"). skip: a known
        /// non-choice, no vote. staticValue: a mission static's value, null when it can't be read.</summary>
        public static string[] Lookup(string mission, IList<(int slot, uint control)> options, Func<int, long?> staticValue, out bool skip)
        {
            skip = false;
            var texts = new string[options.Count];
            if (mission == null || options.Count == 0) return texts;
            var groups = All.Where(e => e.Mission == mission).GroupBy(e => e.Group).ToList();
            if (groups.Count == 0) return texts;
            var matches = Match(groups, options, staticValue, true);
            if (matches.Count == 0) matches = Match(groups, options, null, false);   // the statics didn't fit: controls only
            if (matches.Count == 0) return texts;
            int top = matches.Max(m => m.score);
            var best = matches.Where(m => m.score == top).ToList();
            skip = best.Any(m => m.skip);
            for (int i = 0; i < options.Count; i++) texts[i] = Join(best.SelectMany(m => m.texts[i]));
            return texts;
        }

        static List<(int score, List<string>[] texts, bool skip)> Match(List<IGrouping<int, ChoiceLabel>> groups, IList<(int slot, uint control)> options,
                                                                       Func<int, long?> staticValue, bool useStatics)
        {
            var found = new List<(int, List<string>[], bool)>();
            foreach (var g in groups)
            {
                int score = 0;
                bool ok = true, skip = false;
                var texts = new List<string>[options.Count];
                for (int i = 0; i < options.Count && ok; i++)
                {
                    var cands = g.Where(e => e.Control == options[i].control).ToList();
                    if (cands.Count == 0) { ok = false; break; }
                    var pick = cands;
                    if (useStatics && staticValue != null)
                    {
                        var sure = cands.Where(e => e.Static >= 0 && staticValue(e.Static) == options[i].slot).ToList();
                        if (sure.Count > 0) { pick = sure; score++; }
                        else
                        {
                            pick = cands.Where(e => e.Static < 0 || staticValue(e.Static) == null).ToList();
                            if (pick.Count == 0) { ok = false; break; }   // each one's static points at another slot
                        }
                    }
                    texts[i] = pick.Select(e => e.Text).ToList();
                    skip |= pick.Any(e => e.Skip);
                }
                if (ok) found.Add((score, texts, skip));
            }
            return found;
        }

        // One text, or two told apart by a slash; more than that says nothing useful.
        static string Join(IEnumerable<string> texts)
        {
            var d = texts.Distinct().ToList();
            return d.Count == 1 ? d[0] : d.Count == 2 ? d[0] + " / " + d[1] : null;
        }

        /// <summary>Generated from the decompiled scripts (see the top of the file); the comment is each prompt's text label.</summary>
        public static readonly ChoiceLabel[] All =
        {
            new ChoiceLabel("abigail2_1", 118, 1, 0xF63A17F9, "Greet"),   // AB21_UC_GREET
            new ChoiceLabel("bounty1", 221, 1, 0x26A18F47, "Confront"),   // BOU1_UC_GREET
            new ChoiceLabel("braithwaites2", 7486, 1, 0xF63A17F9, "Accept"),   // BRT2_OUT_Y
            new ChoiceLabel("braithwaites2", 7487, 1, 0x26A18F47, "Decline"),   // BRT2_OUT_N
            new ChoiceLabel("braithwaites2", 7486, 2, 0xF63A17F9, "Accept"),   // BRT2_OUT_Y
            new ChoiceLabel("braithwaites2", 7487, 2, 0x26A18F47, "Decline"),   // BRT2_OUT_N
            new ChoiceLabel("feud1", 778, 1, 0xF63A17F9, "Accept fishing"),   // FUD1_U_YES
            new ChoiceLabel("feud1", 779, 1, 0x26A18F47, "Decline fishing"),   // FUD1_U_NO
            new ChoiceLabel("feud1", 778, 2, 0xF63A17F9, "Talk"),   // INTERACT_TALK
            new ChoiceLabel("feud1", 778, 3, 0xF63A17F9, "Where is this spot?"),   // FUD1_U_SPOT
            new ChoiceLabel("feud1", 778, 3, 0xF63A17F9, "Funny."),   // FUD1_U_FUNNY
            new ChoiceLabel("feud1", 779, 3, 0x26A18F47, "Trelawny?"),   // FUD1_U_TRELAWNY
            new ChoiceLabel("feud1", 778, 4, 0xF63A17F9, "Sheriff Gray?"),   // FUD1_U_SHERIFF
            new ChoiceLabel("feud1", 779, 4, 0x26A18F47, "Bounty hunters?"),   // FUD1_U_BOUNTY
            new ChoiceLabel("finale1", 1625, 1, 0xF63A17F9, "All them years"),   // FIN1_RIDE_ILO
            new ChoiceLabel("finale1", 1628, 2, 0xF63A17F9, "Call Out"),   // INTERACT_CALLOUT
            new ChoiceLabel("finale2", 1152, 1, 0x26A18F47, "Threaten"),   // INTERACT_THREATEN
            new ChoiceLabel("finale2", 1155, 2, 0xF63A17F9, "Greet"),   // INTERACT_GREET
            new ChoiceLabel("finale2", 1153, 3, 0xF63A17F9, "Defuse"),   // INTERACT_DEFUSE
            new ChoiceLabel("finale2", 1154, 3, 0x26A18F47, "Threaten"),   // INTERACT_THREATEN
            new ChoiceLabel("finale2", 1156, 4, 0xF63A17F9, "Greet"),   // INTERACT_GREET
            new ChoiceLabel("grays1", 789, 1, 0xF63A17F9, "Left"),   // GRY1_UC_LEFT
            new ChoiceLabel("grays1", 790, 1, 0x26A18F47, "Right"),   // GRY1_UC_RIGHT
            new ChoiceLabel("grays1", 793, 2, 0xF63A17F9, "Accept race"),   // GRY1_UC_YES
            new ChoiceLabel("grays1", 792, 2, 0x26A18F47, "Decline race"),   // GRY1_UC_NO
            new ChoiceLabel("grays1", 883, 3, 0x26A18F47, "Send Bill"),   // GRY1_UC_ILO_WORKER4
            new ChoiceLabel("grays1", 885, 3, 0xF63A17F9, "Take the lead"),   // GRY1_UC_ILO_STAY
            new ChoiceLabel("grays1", 884, 3, 0x26A18F47, "Send Bill"),   // GRY1_UC_ILO_WORKER4
            new ChoiceLabel("grays1", 883, 4, 0x9FA5AD07, "Send Bill to tree moonshiner"),   // GRY1_UC_ILO_WORKER1
            new ChoiceLabel("grays1", 884, 4, 0x26A18F47, "Send Bill to distillery moonshiner"),   // GRY1_UC_ILO_WORKER2
            new ChoiceLabel("grays1", 885, 4, 0xF63A17F9, "Take the lead"),   // GRY1_UC_ILO_STAY
            new ChoiceLabel("grays1", 886, 4, 0xF63A17F9, "Send Bill to tree moonshiner"),   // GRY1_UC_ILO_WORKER1
            new ChoiceLabel("grays1", 887, 4, 0xF63A17F9, "Send Bill to distillery moonshiner"),   // GRY1_UC_ILO_WORKER2
            new ChoiceLabel("industry1", 1610, 1, 0x424BD2D2, "Decline"),   // IND1_USE_DECLINE
            new ChoiceLabel("industry1", 1609, 1, 0xF6BB7378, "Accept"),   // IND1_USE_ACCEPT
            new ChoiceLabel("industry1", 1610, 2, 0x424BD2D2, "Decline"),   // IND1_USE_DECLINE
            new ChoiceLabel("industry1", 1609, 2, 0xF6BB7378, "Accept"),   // IND1_USE_ACCEPT
            new ChoiceLabel("industry3", 1614, 1, 0x26A18F47, "Disarm"),   // IND3_UC_DIS
            new ChoiceLabel("marston2", 1429, 1, 0xF63A17F9, "Encourage"),   // INTERACT_ENCOURAGE
            new ChoiceLabel("marston2", 1430, 1, 0x26A18F47, "Reprimand"),   // INTERACT_REPRIMAND
            new ChoiceLabel("marston2", 1338, 2, 0xF63A17F9, "Speed Up", skip: true),   // SPEED_UP
            new ChoiceLabel("marston2", 1339, 2, 0x26A18F47, "Slow Down", skip: true),   // SPEED_DOWN
            new ChoiceLabel("mary3", 1324, 1, 0xF6BB7378, "Buy Brooch"),   // MRY3_CXT_ACC
            new ChoiceLabel("mob2", 1718, 1, 0xF63A17F9, "Nice Evening?"),   // MOB2_UC_NICE
            new ChoiceLabel("mob2", 1719, 2, 0xF63A17F9, "Good to see you"),   // MOB2_UC_GOOD
            new ChoiceLabel("mob2", 1720, 3, 0xF63A17F9, "Praise"),   // MOB2_UC_PRAISE
            new ChoiceLabel("mob2", 1721, 3, 0x26A18F47, "Scold"),   // MOB2_UC_SCOLD
            new ChoiceLabel("mob3", -1, 1, 0x9FA5AD07, "Rob"),   // INTERACT_ROB
            new ChoiceLabel("mob4", 865, 1, 0xF63A17F9, "Callout"),   // MOB4_UC_CALL
            new ChoiceLabel("mudtown5", 2868, 1, 0xF63A17F9, "Crack Safes"),   // MUD5_CODES
            new ChoiceLabel("mudtown5", 2869, 1, 0x26A18F47, "Blow up Safes"),   // MUD5_BLOW
            new ChoiceLabel("mudtown5", 2897, 2, 0xF63A17F9, "Plan"),   // MUD5_BTOPIC1
            new ChoiceLabel("mudtown5", 2897, 2, 0xF63A17F9, "Back to Valentine?"),   // MUD5_BTOPIC2
            new ChoiceLabel("mudtown5", 2897, 2, 0xF63A17F9, "Cornwall problem?"),   // MUD5_BTOPIC3
            new ChoiceLabel("mudtown5", 2897, 2, 0xF63A17F9, "Need to move fast"),   // MUD5_BTOPIC4
            new ChoiceLabel("mudtown5", 2895, 2, 0xF63A17F9, "Good to have you along"),   // MUD5_KTOPIC1
            new ChoiceLabel("mudtown5", 2895, 2, 0xF63A17F9, "Grays and Braithwaites"),   // MUD5_KTOPIC2
            new ChoiceLabel("mudtown5", 2895, 2, 0xF63A17F9, "Remember that Tuscon bank?"),   // MUD5_KTOPIC3
            new ChoiceLabel("mudtown5", 2895, 2, 0xF63A17F9, "Are you ready?"),   // MUD5_KTOPIC4
            new ChoiceLabel("mudtown5", 2896, 2, 0xF63A17F9, "How do you feel about this?"),   // MUD5_LTOPIC1
            new ChoiceLabel("mudtown5", 2896, 2, 0xF63A17F9, "Gang at Shady Belle"),   // MUD5_LTOPIC2
            new ChoiceLabel("mudtown5", 2896, 2, 0xF63A17F9, "Skip the saloon this time?"),   // MUD5_LTOPIC3
            new ChoiceLabel("mudtown5", 2896, 2, 0xF63A17F9, "What's the plan again?"),   // MUD5_LTOPIC4
            new ChoiceLabel("mudtown5", 2567, 3, 0x26A18F47, "Harlot"),   // MUD5_HARLOT
            new ChoiceLabel("mudtown5", 2568, 4, 0xF63A17F9, "Lost Girl"),   // MUD5_LOST
            new ChoiceLabel("mudtown5", 3121, 5, 0x6E1E0D62, "Beat"),   // INTERACT_BEAT
            new ChoiceLabel("mudtown5", 3129, 6, 0x6E1E0D62, "Beat"),   // INTERACT_BEAT
            new ChoiceLabel("odriscolls1", 3481, 1, 0xF63A17F9, "Take the lead"),   // DST1_CONTEXT_CHOICE_0
            new ChoiceLabel("odriscolls1", 3482, 1, 0x26A18F47, "Send the gang"),   // DST1_CONTEXT_CHOICE_1
            new ChoiceLabel("odriscolls1", 3483, 2, 0xF63A17F9, "Advance"),   // DST1_CONTEXT_ADVANCE
            new ChoiceLabel("odriscolls1", 3484, 2, 0x26A18F47, "Defend"),   // DST1_CONTEXT_DEFEND
            new ChoiceLabel("reverend1", 1806, 1, 0xF63A17F9, "Call Out"),   // INTERACT_CALLOUT
            new ChoiceLabel("reverend1", 1806, 2, 0xF63A17F9, "Call Out"),   // INTERACT_CALLOUT
            new ChoiceLabel("sadie2", -1, 1, 0xF63A17F9, "Question"),   // SAD2_QUESTION
            new ChoiceLabel("sadie2", -1, 1, 0x26A18F47, "Threaten"),   // SAD2_THREATEN
            new ChoiceLabel("sadie2", -1, 2, 0xF63A17F9, "Question"),   // SAD2_QUESTION
            new ChoiceLabel("sadie2", -1, 2, 0x26A18F47, "Threaten"),   // SAD2_THREATEN
            new ChoiceLabel("sadie2", -1, 3, 0xF63A17F9, "Question"),   // SAD2_QUESTION
            new ChoiceLabel("sadie2", -1, 3, 0x26A18F47, "Threaten"),   // SAD2_THREATEN
            new ChoiceLabel("sadie3", 1833, 1, 0xF63A17F9, "Supplies"),   // SAD3_CXT_LUMBER
            new ChoiceLabel("sadie5", 432, 1, 0x9FA5AD07, "Sneak"),   // SAD5_SNEAK
            new ChoiceLabel("sadie5", 434, 1, 0xF63A17F9, "Threaten the gang"),   // SAD5_THREATEN
            new ChoiceLabel("sadie5", 433, 1, 0x26A18F47, "Shoot the gang"),   // SAD5_SHOOT
            new ChoiceLabel("saloon1", 879, 1, 0x9FA5AD07, "Charm"),   // SAL1_CHARM
            new ChoiceLabel("saloon1", 878, 2, 0xF63A17F9, "Threaten"),   // SAL1_THREAT
            new ChoiceLabel("saloon1", -1, 3, 0xF63A17F9, "Greet"),   // INTERACT_GREET
            new ChoiceLabel("saloon1", -1, 4, 0xF63A17F9, "Greet"),   // INTERACT_GREET
            new ChoiceLabel("saloon1", -1, 5, 0xF63A17F9, "Greet"),   // INTERACT_GREET
            new ChoiceLabel("saloon1", 883, 6, 0x26A18F47, "Lenny!"),   // SAL1_UC_LEN
            new ChoiceLabel("trelawny1", 2190, 1, 0xA1AA2D8D, "Question"),   // TRE1_UC_QUESTION
            new ChoiceLabel("trelawny1", 2191, 1, 0x6E1E0D62, "Beat"),   // TRE1_UC_BEAT
            new ChoiceLabel("trelawny1", 2192, 2, 0x3C22EF0E, "Release"),   // TRE1_UC_REL
            new ChoiceLabel("trelawny1", 2191, 2, 0x6E1E0D62, "Beat"),   // TRE1_UC_BEAT
            new ChoiceLabel("trelawny1", 2193, 2, 0x81B2E311, "Choke"),   // TRE1_UC_KILL
            new ChoiceLabel("winter1", 1299, 1, 0xA1AA2D8D, "Question"),   // WNT1_UC_QUESTION
            new ChoiceLabel("winter1", 1300, 1, 0x6E1E0D62, "Beat"),   // WNT1_UC_PUNCH
            new ChoiceLabel("winter1", 1306, 2, 0x81B2E311, "Choke"),   // WNT1_UC_KILL
            new ChoiceLabel("winter1", 1307, 2, 0x3C22EF0E, "Spare"),   // WNT1_UC_RELEASE
            new ChoiceLabel("winter1", 1302, 3, 0xF63A17F9, "What about the money?"),   // WNT1_UC_BLACKWATER
            new ChoiceLabel("winter1", 1303, 3, 0x26A18F47, "Was it a trap?"),   // WNT1_UC_TRAP
            new ChoiceLabel("winter1", 1311, 4, 0xF63A17F9, "Are you sure about this?"),   // WNT1_UC_YOUSURE
            new ChoiceLabel("winter1", 1311, 4, 0xF63A17F9, "Further?"),   // WNT1_UC_FURTHER
            new ChoiceLabel("winter1", 1312, 4, 0x26A18F47, "You run into anybody else?"),   // WNT1_UC_ANYONEELSE
            new ChoiceLabel("winter1", 1310, 5, 0xF63A17F9, "Good?"),   // WNT1_UC_GOOD
            new ChoiceLabel("winter2", 968, 1, 0xF63A17F9, "Call to John"),   // WNT2_U_CALLJOHN
            new ChoiceLabel("winter2", 968, 2, 0xF63A17F9, "Sure?"),   // WNT2_U_SURE
        };
    }
}
