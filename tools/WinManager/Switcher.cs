// Puts another version of the mod into the game folder (RDR2CoopManager.exe, tools/WinManager), from that
// version's download RDR2-Coop-<version>.zip. Only the mod's own files change: RDR2Coop.asi and the RDR2Coop
// folder, as the in-game updater's Unpack does (src/Mod/Updater.cs). The settings (scripts\RDR2Coop.ini), the
// logs, ScriptHookRDR2 and enRage are left alone, and RDR2Coop\backup (the player's save backups) moves into
// the new folder.
//
// The new files are unpacked next to the old ones first (RDR2Coop.new, RDR2Coop.asi.new) and swapped in by
// renaming, so a zip that turns out broken, a full disk or a file in use never leaves half a mod: every
// rename that was done is undone and the old version stays. No window in here; the tests run it on temp folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace RDR2Coop.Manager
{
    public static class Switcher
    {
        const string Top = "RDR2-Coop/";              // every download unpacks into this one folder
        const string Mod = Top + "RDR2Coop/";
        const string Asi = "RDR2Coop.asi";

        // Whether the mod with its own loader is in this game folder (what a switch replaces). The older
        // ScriptHookRDR2DotNet copy (scripts\RDR2Coop.dll alone) is RDR2CoopSetup.exe's to move over.
        public static bool Installed(string game) => File.Exists(Path.Combine(game, Asi)) && Directory.Exists(Path.Combine(game, "RDR2Coop"));

        // Finishes or undoes a switch that was cut off (the PC went off, the manager was closed): the old folder
        // comes back if the new one never got its name, else the save backups follow the new one. Then the
        // leftovers go. Safe to call at any time.
        public static void Recover(string game)
        {
            string folder = Path.Combine(game, "RDR2Coop"), fresh = folder + ".new", old = folder + ".old", asi = Path.Combine(game, Asi);
            if (Directory.Exists(old))
            {
                if (!Directory.Exists(folder)) Directory.Move(old, folder);
                else
                {
                    string kept = Path.Combine(old, "backup"), to = Path.Combine(folder, "backup");
                    if (Directory.Exists(kept) && !Directory.Exists(to)) Directory.Move(kept, to);
                    if (!Directory.Exists(kept)) Directory.Delete(old, true);   // else both hold save backups: neither is deleted
                }
            }
            if (File.Exists(asi + ".old")) { if (File.Exists(asi)) File.Delete(asi + ".old"); else File.Move(asi + ".old", asi); }
            if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            if (File.Exists(asi + ".new")) File.Delete(asi + ".new");
        }

        // The switch. 'step' hears each stage by name before it starts ("unpack", then "swap: ..." ones, "done"),
        // for the window's progress line; the tests break a stage through it.
        public static void Install(string zipPath, string game, Action<string> step = null)
        {
            if (step == null) step = s => { };
            string folder = Path.Combine(game, "RDR2Coop"), fresh = folder + ".new", old = folder + ".old", asi = Path.Combine(game, Asi);
            Recover(game);
            try
            {
                step("unpack");
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var loader = zip.GetEntry(Top + Asi);
                    if (loader == null || zip.GetEntry(Mod + "RDR2Coop.dll") == null) throw new IOException("that file isn't an RDR2 Co-op download (no RDR2Coop.asi and RDR2Coop folder in it)");
                    string root = Path.GetFullPath(fresh).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                    Directory.CreateDirectory(fresh);
                    foreach (var e in zip.Entries)
                    {
                        if (!e.FullName.StartsWith(Mod, StringComparison.Ordinal) || e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        string rel = e.FullName.Substring(Mod.Length);
                        if (rel.StartsWith("backup/", StringComparison.OrdinalIgnoreCase)) continue;   // that name is the player's
                        string to = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
                        if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("a path outside the mod's folder in the download: " + e.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        e.ExtractToFile(to, true);
                    }
                    loader.ExtractToFile(asi + ".new", true);
                }

                var undo = new Stack<Action>();
                try
                {
                    step("swap: old folder aside");
                    if (Directory.Exists(folder)) { Directory.Move(folder, old); undo.Push(() => Directory.Move(old, folder)); }
                    step("swap: new folder in");
                    Directory.Move(fresh, folder); undo.Push(() => Directory.Move(folder, fresh));
                    step("swap: save backups");
                    string kept = Path.Combine(old, "backup"), to = Path.Combine(folder, "backup");
                    if (Directory.Exists(kept)) { Directory.Move(kept, to); undo.Push(() => Directory.Move(to, kept)); }
                    step("swap: loader");
                    if (File.Exists(asi)) { File.Move(asi, asi + ".old"); undo.Push(() => File.Move(asi + ".old", asi)); }
                    File.Move(asi + ".new", asi);
                }
                catch (Exception)
                {
                    while (undo.Count > 0) undo.Pop()();   // one that fails too leaves RDR2Coop.old: Recover picks it up
                    throw;
                }
            }
            catch (Exception)
            {
                try { Recover(game); } catch (Exception) { }   // the first error is the one to report
                throw;
            }
            // The new version is in. What's left of the old one is only disk space: the next switch clears it if this can't.
            try { Recover(game); } catch (Exception) { }
            step("done");
        }
    }
}
