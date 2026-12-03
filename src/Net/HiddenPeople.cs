// The guest's own script-made people hidden while it shows the owner's world (Mod/MirrorWorld.cs): what becomes of
// each one at the next sweep. Hidden people were only ever let go when the whole session ended, so a guest riding
// across the map with the host left a trail of invisible, frozen camp and side-quest people (and the handles of ones
// long gone) behind: with three players the game ran out of room for people and new copies couldn't spawn (2 Dec logs).
namespace RDR2Coop.Net
{
    public static class HiddenPeople
    {
        /// <summary>Beyond this from us a hidden person is let go: shown and unfrozen again, so the game can clean it up
        /// like any other far-away person. The guest clear hides people within 200 m, so this leaves room between the two:
        /// nobody flickers at the edge. (One guest's log: 22 hidden, then 106 at the first failed copy, 161 three minutes on.)</summary>
        public const float ReleaseRadius = 250f;

        public enum Fate { Keep, Forget, Release }

        public static Fate Decide(bool exists, float distance) =>
            !exists ? Fate.Forget : distance > ReleaseRadius ? Fate.Release : Fate.Keep;
    }
}
