// Where the mod keeps a guest's save backups, their own story and mission ratings: RDR2Coop\ in the game folder, or the
// player's own AppData when Windows won't let the game write there (Program Files; players' logs, Dec 2026).
using System;
using System.IO;

namespace RDR2Coop.Net
{
    public static class ModFolder
    {
        public const string Ratings = "achievements-ratings.tsv";

        /// <summary>The folder to use. One holding a join that never ended wins, or the guest's own saves wouldn't be put back.</summary>
        public static string Pick(string game, string own) =>
            Unfinished(own) ? own : Unfinished(game) || Writable(game) || !Writable(own) ? game : own;

        static bool Unfinished(string dir) =>
            File.Exists(Path.Combine(dir, "backup", SaveGuard.Marker)) || File.Exists(Path.Combine(dir, Ratings));

        static bool Writable(string dir)
        {
            try
            {
                foreach (var d in new[] { dir, Path.Combine(dir, "backup") })
                {
                    Directory.CreateDirectory(d);
                    string probe = Path.Combine(d, "write-test-" + Guid.NewGuid().ToString("N"));
                    File.WriteAllText(probe, "");
                    File.Delete(probe);
                }
                return true;
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException) { return false; }
        }
    }
}
