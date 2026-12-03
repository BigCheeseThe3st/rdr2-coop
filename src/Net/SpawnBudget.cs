// New copies of the owner's people per frame (MirrorWorld). Since 0.9.1-beta.1 a guest gets up to 192 of them:
// riding into a busy town (Valentine, Rhodes) the guest's game was asked to create every missing one, and to load
// every model they wear, in the same frame. Guests' games froze or closed with "Unknown error: FFFFF" entering
// towns (#43, #51; not confirmed as the cause). Now a few a frame, nearest first, with a few models loading at once:
// a town still fills in about a second. Pure: the counting; MirrorWorld logs what was put off.
namespace RDR2Coop.Net
{
    public sealed class SpawnBudget
    {
        /// <summary>New copies made in one frame at most.</summary>
        public const int PerFrame = 4;
        /// <summary>Models asked for and not yet loaded, at most.</summary>
        public const int ModelsLoading = 12;

        int _left = PerFrame, _thisFrame;

        /// <summary>Put off to a later frame since the last Report, and the most in one frame.</summary>
        public int Deferred { get; private set; }
        public int MostInOneFrame { get; private set; }

        public void NewFrame()
        {
            _left = PerFrame;
            _thisFrame = 0;
        }

        /// <summary>True: make this copy now. False: next frame (counted).</summary>
        public bool Take()
        {
            if (_left > 0) { _left--; return true; }
            Deferred++;
            if (++_thisFrame > MostInOneFrame) MostInOneFrame = _thisFrame;
            return false;
        }

        /// <summary>Whether another model may be asked for while this many are loading.</summary>
        public static bool MayLoad(int loading) => loading < ModelsLoading;

        public void Report()
        {
            Deferred = 0;
            MostInOneFrame = 0;
        }
    }
}
