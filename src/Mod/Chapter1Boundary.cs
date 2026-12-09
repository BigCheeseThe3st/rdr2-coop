// Temporarily relocates long_update.c's Chapter 1 boundary volume to the host's position for a Joined guest.
// In 1491.50 scripts (long_update.c:978-980, 4962-5033, grizzlies_abandon.c:1-420), when no own mission is
// running on the guest, long_update checks DOES_VOLUME_EXIST(Global_1897952.f_38 / .f_39). Outside those 165 m
// Colter cylinders, it sets Global_1897952.f_40 = 1 and launches grizzlies_abandon ("DONT_LEAVE_CAMP"), which kills
// a guest fighting with the host at Adler Ranch (-565, 2690, 319) or winter4.
// Replacing those two volume handles with host-centered cylinders keeps long_update from recreating the Colter box
// while Joined, and deleting them on leave lets long_update recreate the vanilla Colter boundary automatically.
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Chapter1Boundary
    {
        const int IntroVolumeGlobal = 1897952 + 38;       // Global_1897990: main boundary cylinder checked by long_update
        const int IntroWarnVolumeGlobal = 1897952 + 39;   // Global_1897991: warning cylinder checked by long_update
        const int IntroAbandonFlagGlobal = 1897952 + 40;  // Global_1897992: triggers BLIZZARD & grizzlies_abandon
        const float ScaleXY = 700f, WarnScaleXY = 680f, ScaleZ = 600f;
        const float RecenterDistSq = 120f * 120f;
        const int UpdateEveryMs = 1000;

        int _volMain, _volWarn;
        Vec3 _center;
        long _lastUpdateMs = -UpdateEveryMs;
        bool _active;

        public unsafe void EnsureAt(Vec3 center, long now, bool force = false)
        {
            if (!MissionProbe.GlobalsOk) return;

            bool needCreate = !_active
                || force
                || _volMain == 0 || _volWarn == 0
                || !VOLUME.DOES_VOLUME_EXIST(_volMain)
                || !VOLUME.DOES_VOLUME_EXIST(_volWarn)
                || MissionProbe.GInt(IntroVolumeGlobal) != _volMain
                || MissionProbe.GInt(IntroWarnVolumeGlobal) != _volWarn;

            if (needCreate)
            {
                DeleteForeignGlobalVolume(IntroVolumeGlobal, _volMain);
                DeleteForeignGlobalVolume(IntroWarnVolumeGlobal, _volWarn);
                DeleteIfExists(ref _volMain);
                DeleteIfExists(ref _volWarn);

                _volMain = VOLUME.CREATE_VOLUME_CYLINDER(center.X, center.Y, center.Z, 0f, 0f, 0f, ScaleXY, ScaleXY, ScaleZ);
                _volWarn = VOLUME.CREATE_VOLUME_CYLINDER(center.X, center.Y, center.Z, 0f, 0f, 0f, WarnScaleXY, WarnScaleXY, ScaleZ);
                WriteGlobal(IntroVolumeGlobal, _volMain);
                WriteGlobal(IntroWarnVolumeGlobal, _volWarn);
                _center = center;
                _lastUpdateMs = now;
                if (!_active)
                {
                    _active = true;
                    CoopScript.Log($"host world: chapter 1 boundary moved to host ({center.X:0.0}, {center.Y:0.0}, {center.Z:0.0})");
                }
            }
            else if (now - _lastUpdateMs >= UpdateEveryMs)
            {
                _lastUpdateMs = now;
                float dx = center.X - _center.X, dy = center.Y - _center.Y;
                if (dx * dx + dy * dy > RecenterDistSq)
                {
                    VOLUME.SET_VOLUME_COORDS(_volMain, center.X, center.Y, center.Z);
                    VOLUME.SET_VOLUME_COORDS(_volWarn, center.X, center.Y, center.Z);
                    _center = center;
                }
            }

            StopAbandonScriptIfRunning();
        }

        public unsafe void Restore()
        {
            if (!_active && _volMain == 0 && _volWarn == 0) return;
            if (MissionProbe.GlobalsOk)
            {
                if (_volMain != 0 && MissionProbe.GInt(IntroVolumeGlobal) == _volMain) WriteGlobal(IntroVolumeGlobal, 0);
                if (_volWarn != 0 && MissionProbe.GInt(IntroWarnVolumeGlobal) == _volWarn) WriteGlobal(IntroWarnVolumeGlobal, 0);
            }
            DeleteIfExists(ref _volMain);
            DeleteIfExists(ref _volWarn);
            if (_active)
            {
                _active = false;
                CoopScript.Log("host world: chapter 1 boundary restored to stock Colter volume");
            }
        }

        internal static unsafe void StopAbandonScriptIfRunning(bool clearFlagAlways = false)
        {
            if (clearFlagAlways && MissionProbe.GlobalsOk && MissionProbe.GInt(IntroAbandonFlagGlobal) != 0)
                WriteGlobal(IntroAbandonFlagGlobal, 0);
            uint abandonHash = MISC.GET_HASH_KEY("grizzlies_abandon");
            if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(abandonHash) <= 0) return;
            WriteGlobal(IntroAbandonFlagGlobal, 0);
#if !NET48
            SCRIPTS.SCRIPT_THREAD_ITERATOR_RESET();
            while (true)
            {
                int tid = SCRIPTS.SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID();
                if (tid == 0) break;
                if (SCRIPTS._GET_HASH_OF_THREAD(tid) == abandonHash)
                    PLAYER.FORCE_CLEANUP_FOR_THREAD_WITH_THIS_ID(tid, 1);   // grizzlies_abandon.c:89 accepts cleanup 523 (includes bit 1)
            }
#endif
            CoopScript.Log("host world: stopped grizzlies_abandon");
        }

        static void DeleteForeignGlobalVolume(int global, int ours)
        {
            int v = MissionProbe.GInt(global);
            if (v != 0 && v != ours && VOLUME.DOES_VOLUME_EXIST(v))
                VOLUME.DELETE_VOLUME(v);
        }

        static void DeleteIfExists(ref int vol)
        {
            if (vol != 0 && VOLUME.DOES_VOLUME_EXIST(vol))
                VOLUME.DELETE_VOLUME(vol);
            vol = 0;
        }

        static unsafe void WriteGlobal(int global, int value)
        {
            long* p = (long*)Game.GetGlobalPtr(global).MemoryAddress;
            if (p != null) *(int*)p = value;
        }
    }
}
