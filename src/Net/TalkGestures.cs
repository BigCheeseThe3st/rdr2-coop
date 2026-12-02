// NPCs talking (community build, [Gameplay] TalkGestures): while one of the owner's NPCs speaks (a story mission's
// dialogue, town chatter), its copies in partners' games move their mouth and hands instead of standing like statues.
// Copies use the game's own talking face (men only: women's faces have no talking mood) and, every few seconds, a
// neutral speaker's gesture on the upper body, so walking and riding carry on under it. The words themselves don't
// travel: the dialogue belongs to the owner's mission script.
// On the wire: an EntityState with Action None and Scenario = Marker. Every build so far reads Scenario only when
// Action is Scenario, so older games simply ignore it (no protocol change).
// The animation names are from the game's own animation list (gen_male and gen_female both have every clip here).
// Pure: no game calls.
using System;

namespace RDR2Coop.Net
{
    public static class TalkGestures
    {
        public const uint Marker = 0x4B4C4154;   // "TALK": Action None never carries a real scenario hash
        public const int HoldMs = 1500;          // the pauses between lines don't count as falling silent

        public const string FaceDictMale = "face_human@gen_male@base", FaceClip = "mood_talking_normal";
        public const string DictMale = "ai_gestures@gen_male@standing@speaker", DictFemale = "ai_gestures@gen_female@standing@speaker";

        public static readonly string[] Clips =
        {
            "neutral_punctuate_fl_001", "neutral_punctuate_fl_002", "neutral_punctuate_fl_003",
            "neutral_punctuate_fr_001", "neutral_punctuate_fr_002", "neutral_punctuate_fr_003",
            "neutral_nod_f_001", "positive_nod_f_001", "neutral_shrug_f_001",
            "neutral_appease_l_001", "neutral_appease_r_001",
        };

        public static bool IsTalking(EntityState e) => !e.Dead && e.Action == EntityAction.None && e.Scenario == Marker;

        /// <summary>Marks an NPC as talking, unless it's busy with something copies act out already.</summary>
        public static void Mark(ref EntityState e)
        {
            if (!e.Dead && e.Action == EntityAction.None) e.Scenario = Marker;
        }

        /// <summary>Owner side: still talking at <paramref name="now"/>, given when its speech was last heard.</summary>
        public static bool Still(long lastHeardMs, long now) => lastHeardMs > 0 && now - lastHeardMs < HoldMs;

        /// <summary>The next gesture: never the same one twice running.</summary>
        public static int Pick(Random rng, int last)
        {
            if (last < 0 || last >= Clips.Length) return rng.Next(Clips.Length);
            int i = rng.Next(Clips.Length - 1);
            return i >= last ? i + 1 : i;
        }

        /// <summary>The wait before the gesture after this one, in ms (2.2 to 4.2 s).</summary>
        public static int GapMs(Random rng) => 2200 + rng.Next(2000);
    }
}
