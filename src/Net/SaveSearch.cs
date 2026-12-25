using System;
using System.Collections.Generic;
using System.IO;

namespace RDR2Coop.Net
{
    // Folders holding RDR2 story saves (SRDR3... files) under some roots, for a game whose saves aren't in
    // Documents\Rockstar Games (moved Documents, OneDrive, a save folder set elsewhere). Breadth first, capped:
    // on a slow disk it takes up to a minute, so never on the game's thread (the loader stops a mod after 5 s).
    public static class SaveSearch
    {
        public const string Pattern = "SRDR3*";
        public const int MaxDepth = 5, MaxFolders = 6000;

        public static List<string> Find(IEnumerable<string> roots, int maxDepth = MaxDepth, int maxFolders = MaxFolders, Func<bool> stop = null)
        {
            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int visited = 0;
            foreach (var root in roots)
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
                var queue = new Queue<(string dir, int depth)>();
                queue.Enqueue((root, 0));
                while (queue.Count > 0 && visited < maxFolders && !(stop?.Invoke() ?? false))
                {
                    var (dir, depth) = queue.Dequeue();
                    string full;
                    try { full = Path.GetFullPath(dir).TrimEnd('\\', '/'); } catch (Exception) { continue; }
                    if (!seen.Add(full)) continue;
                    visited++;
                    try
                    {
                        if (Directory.GetFiles(dir, Pattern).Length > 0) found.Add(dir);
                        if (depth >= maxDepth) continue;
                        foreach (var sub in Directory.GetDirectories(dir))
                            if ((new DirectoryInfo(sub).Attributes & FileAttributes.ReparsePoint) == 0) queue.Enqueue((sub, depth + 1));
                    }
                    catch (Exception) { }   // no access: skip that folder
                }
            }
            return found;
        }
    }
}
