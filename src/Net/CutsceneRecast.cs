// Guest: when the host's playback list changes after our scene has started (an intro cutscene: the host finds its
// real list a second in). 11 Dec 2026: MUD3_INT started here with "NormalStart" and 1 part (ARTHUR) 252 ms after the
// notice; a second later the host sent "2-IfMUD2NotComplete" with 6 parts, and we only switched the list, so Uncle,
// the ladies and the wagon were never given to the scene and their copies were steered meanwhile.
namespace RDR2Coop.Net
{
    public static class CutsceneRecast
    {
        /// <summary>Remake only this early: later the cast is long settled and a remake would restart it.</summary>
        public const float WithinS = 30f;

        /// <summary>Stop and make the scene again (with every part) rather than switch its list.</summary>
        public static bool Remake(bool started, int partsMadeWith, int partsNow, float hostTimeS) =>
            started && partsNow > partsMadeWith && hostTimeS < WithinS;
    }
}
