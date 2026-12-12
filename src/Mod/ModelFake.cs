// While the player wears another body ("Appear as"), the game's own scripts are told the player's model is the story
// character's (the loader's RDR2Coop_modelFake, host/RDR2Coop.cpp). Story missions check it before they start and the
// game puts the player back otherwise; with this the player can stay an Online character through missions (11 Dec 2026).
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace RDR2Coop.Mod
{
    static class ModelFake
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int FakeFn(int ped, uint worn, uint story, out int answers);
        static FakeFn _fake = null;   // set in Bind (the .NET 9 build)
        static int _state;   // 0 not bound yet, 1 bound, -1 not available (old loader or this game build)
        static int _lastAnswers;

        public static bool Enabled = true;   // [Coop] AppearInMissions
        public static bool Available => _state >= 0;

        /// <summary>Turns it on for ped (wearing `worn`, the story expecting `story`), or off with ped 0. True when it's on.</summary>
        public static bool Set(int ped, uint worn, uint story)
        {
            if (_state == 0) Bind();
            if (_state < 0) return false;
            if (!Enabled) ped = 0;
            int changed;
            try { changed = _fake(ped, worn, story, out int answers); if (answers != _lastAnswers && ped != 0) _lastAnswers = answers; }
            catch (Exception e) { _state = -1; CoopScript.Log("model fake: " + e.Message + ": off"); return false; }
            if (changed < 0) { _state = -1; CoopScript.Log("model fake: not available in this game build (scripts/RDR2Coop.Host.log says why): story missions show you as yourself"); return false; }
            if (changed > 0) CoopScript.Log(ped != 0 ? $"model fake: the game's scripts see {story:X8} for us while we wear {worn:X8} ({changed} script lists, {_lastAnswers} answers so far)"
                                                     : $"model fake: off, {changed} script lists back to the real model");
            return ped != 0;
        }

        static void Bind()
        {
#if NET48
            _state = -1; CoopScript.Log("model fake: needs the mod's own loader (the .NET 9 build)");
#else
            _state = -1;
            try
            {
                IntPtr lib = NativeLibrary.Load(Path.Combine(ScriptMemory.GameDir(), "RDR2Coop.asi"));
                if (!NativeLibrary.TryGetExport(lib, "RDR2Coop_modelFake", out IntPtr f)) { CoopScript.Log("model fake: the loader is older than this mod: off"); return; }
                _fake = Marshal.GetDelegateForFunctionPointer<FakeFn>(f);
                _state = 1;
            }
            catch (Exception e) { CoopScript.Log("model fake: couldn't bind the loader (" + e.Message + "): off"); }
#endif
        }
    }
}
