// Puts a release's loader files (RDR2Coop.asi, Core, Api, the .NET runtime) in place as one set: they only work with each
// other, so a half-done update would leave the mod unable to start. Everything is written beside its target first; then
// each old file is renamed (a loaded one can't be overwritten, but can be renamed) and the new one takes its name. If
// any of it fails, every file is put back. The caller has checked the release's signature.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace RDR2Coop.Net
{
    public static class LoaderFiles
    {
        const string New = ".new", Old = ".old-";

        /// <summary>Puts the files (paths relative to the game folder) in place. Returns the ones that changed; throws with nothing changed.</summary>
        public static List<string> Swap(string game, IEnumerable<KeyValuePair<string, byte[]>> files)
        {
            string root = Path.GetFullPath(game).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, tag = Old + DateTime.UtcNow.Ticks;
            var changed = new List<string>();
            var staged = new List<string>();
            var swapped = new List<string>();
            try
            {
                foreach (var f in files)
                {
                    string to = Path.GetFullPath(Path.Combine(root, f.Key));
                    if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("a path outside the game folder: " + f.Key);
                    if (File.Exists(to) && File.ReadAllBytes(to).SequenceEqual(f.Value)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    staged.Add(to);
                    File.WriteAllBytes(to + New, f.Value);
                    changed.Add(f.Key);
                }
                // shortcut: a power cut between these renames (milliseconds) leaves a mixed set; the installer repairs it.
                foreach (string to in staged)
                {
                    if (File.Exists(to)) File.Move(to, to + tag);
                    swapped.Add(to);
                    File.Move(to + New, to);
                }
                return changed;
            }
            catch (Exception)
            {
                foreach (string to in Enumerable.Reverse(swapped))
                    try
                    {
                        if (File.Exists(to)) File.Delete(to);
                        if (File.Exists(to + tag)) File.Move(to + tag, to);
                    }
                    catch (Exception) { }
                foreach (string to in staged) try { File.Delete(to + New); } catch (Exception) { }
                throw;
            }
        }

        /// <summary>Deletes what earlier swaps renamed in the loader's folder (locked until the game restarts). Backups aren't touched.</summary>
        public static void Tidy(string folder)
        {
            foreach (string dir in new[] { folder, Path.Combine(folder, "runtime") }.Where(Directory.Exists))
                foreach (string f in Directory.GetFiles(dir, "*" + Old + "*", dir == folder ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories))
                    try { File.Delete(f); } catch (Exception) { }
        }
    }
}
