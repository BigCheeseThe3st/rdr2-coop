// How the owner's NPCs treat a partner's stand-in, the parts that need no game.
// A stand-in is in the PLAYER relationship group, so every NPC already likes, fears or hates it exactly as it
// does the owner's own player: greetings, fear, hate and the game's own reactions to shots and fists come from
// that. What the mod adds is for the places the game's scripts only ever look at the real player: a mission's
// stealth (whoever spots a guest raises the alarm), and fights (an NPC fighting the owner is pointed at a guest
// fighting beside them as well, so it can switch targets instead of shooting past them).
//
// GET_RELATIONSHIP_BETWEEN_PEDS: 0 companion, 1 respect, 2 like, 3 neutral, 4 dislike, 5 hate. Higher numbers
// (6 seen on story enemies before a fight, 2 Dec; 255 in GTA V) mean no relationship set between the groups.
// "relationship to us is 2: ignored" in the log was such a liked NPC (the gang in a mission) seeing a guest:
// right to ignore, but said every 5 s; it is now said once per NPC model.
namespace RDR2Coop.Net
{
    public static class NpcReactions
    {
        public const float SpotRange = 40f;     // stealth: further than this nobody spots a guest
        public const float AssistRange = 60f;   // fights: NPCs fighting this close to a guest's stand-in may take them on too

        // Whether an NPC that has a guest in plain sight raises the alarm (goes for them) in a story mission.
        // The mission map knows best; otherwise only those who dislike or hate us do, and mission people with no
        // relationship yet (story enemies before the fight starts). Never friends, neutrals or town folk.
        public static bool RaisesAlarm(int rel, MissionRole mapped, bool missionEntity)
        {
            if (mapped == MissionRole.Ally || mapped == MissionRole.Neutral) return false;
            if (mapped == MissionRole.Enemy) return true;
            if (rel == 4 || rel == 5) return true;
            return rel > 5 && missionEntity;
        }

        public static string RelationName(int rel)
        {
            switch (rel)
            {
                case 0: return "companion";
                case 1: return "respect";
                case 2: return "like";
                case 3: return "neutral";
                case 4: return "dislike";
                case 5: return "hate";
                default: return "none";
            }
        }

        // Whether to make an NPC aware of a guest's stand-in as a target (REGISTER_TARGET): it is hostile to us,
        // in a fight already, close to them, and not after them yet. Re-told every few seconds at most. Never a
        // lawman: crimes are each player's own (Law.cs), and the guest may have done nothing.
        public static bool ShouldAssist(bool hostile, bool inCombat, bool lawman, float distance, bool alreadyOnThem, long sinceToldMs) =>
            hostile && inCombat && !lawman && !alreadyOnThem && distance <= AssistRange && sinceToldMs >= 3000;
    }
}
