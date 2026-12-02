// Copies that brawl (0.9.0-beta.8.7, [Gameplay] Brawling). A copy of an NPC that fights a player
// in the owner's game fights that player (or their stand-in) in every game. So the same punch
// doesn't land twice — once from the copy here, once as a hit packet from the owner's game —
// our own character's melee defence drops to 0 while we show someone else's area: the copy's
// swings connect and look right, but only the owner's word hurts us. In our own area our NPCs'
// fists are real, so the defence stays whole; in bubbles both kinds are around us at once, and a
// brawl with a copy there is exactly what entity migration hands to our game.
using RDR2.Native;

namespace RDR2Coop.Mod
{
    static class Melee
    {
        static bool _lowered;

        // foreignArea: we show another game's area (not bubbles, not our own).
        public static void Tick(bool foreignArea)
        {
            if (foreignArea == _lowered) return;
            _lowered = foreignArea;
            PLAYER._SET_PLAYER_DEFENSE_MODIFIER(PLAYER.PLAYER_ID(), 1f, foreignArea ? 0f : 1f);
            CoopScript.Log(foreignArea ? "brawling: copies' fists land for show; the hurt comes from the owner's game"
                                       : "brawling: our own area, our NPCs' fists are real again");
        }

        public static void Clear() => Tick(false);
    }
}
