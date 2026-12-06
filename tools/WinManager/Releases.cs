// The version manager's list of versions (RDR2CoopManager.exe, tools/WinManager), the parts the tests can
// check: GitHub's release list read into the versions a player can switch to, which of them is installed,
// and the words the window shows. No window and no network in here (Fetch.cs asks GitHub, Manager.cs draws).
//
// What a release must carry to be listed is the contract BUILDING.md names: tag v<version>, the download
// RDR2-Coop-<version>.zip and its signature RDR2-Coop-<version>.zip.sig (tools/make-release.sh makes both).
// The moving releases the in-game updater reads (beta-channel, rc-channel) hold no download and drop out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using RDR2Coop.Net;

namespace RDR2Coop.Manager
{
    // One version a player can switch to.
    public sealed class Release
    {
        public string Version;       // "0.9.1-beta.11"
        public bool Beta;            // GitHub's pre-release flag
        public DateTime Published;   // UTC
        public string Notes;         // the release's text, markdown taken out
        public long ZipBytes;
        public string ModSha256;     // of the release's RDR2Coop.net9.dll (the installed RDR2Coop\RDR2Coop.dll), or null

        public string ZipName => "RDR2-Coop-" + Version + ".zip";
        public string ZipUrl => Releases.Downloads + "/v" + Version + "/" + ZipName;
        public string LatestUrl => Releases.Downloads + "/v" + Version + "/latest.txt";
    }

    // Where a switch takes the player, seen from the version they have.
    public enum Move { Update, GoBack, Reinstall, Switch }

    public static class Releases
    {
        public const string Repo = "BigCheeseThe3st/rdr2-coop";
        public const string Downloads = "https://github.com/" + Repo + "/releases/download";
        public const int PerPage = 100;
        public static string ListUrl(int page) => "https://api.github.com/repos/" + Repo + "/releases?per_page=" + PerPage + "&page=" + page;

        [DataContract]
        sealed class GhRelease
        {
            [DataMember(Name = "tag_name")] public string Tag = null;
            [DataMember(Name = "draft")] public bool Draft = false;
            [DataMember(Name = "prerelease")] public bool Pre = false;
            [DataMember(Name = "published_at")] public string Published = null;
            [DataMember(Name = "body")] public string Body = null;
            [DataMember(Name = "assets")] public List<GhAsset> Assets = null;
        }

        [DataContract]
        sealed class GhAsset
        {
            [DataMember(Name = "name")] public string Name = null;
            [DataMember(Name = "size")] public long Size = 0;
            [DataMember(Name = "digest")] public string Digest = null;
        }

        // How many releases a page of GitHub's list holds, listed or not: a full page means there is another.
        public static int Count(string json) => Read(json).Count;

        // GitHub's release list (one page or several) as the versions that can be installed, newest first.
        // Text that isn't a release list gives none.
        public static List<Release> Parse(params string[] pages)
        {
            var found = new List<Release>();
            foreach (var page in pages)
                foreach (var r in Read(page))
                {
                    if (r == null || r.Draft || r.Tag == null || !r.Tag.StartsWith("v", StringComparison.Ordinal)) continue;
                    string v = r.Tag.Substring(1);
                    // The version goes into a download address and a file name: UpdateCheck's rule for latest.txt.
                    if (!UpdateCheck.Parse(v, out _, out _, out _) || found.Any(f => f.Version == v)) continue;
                    var assets = r.Assets ?? new List<GhAsset>();
                    var zip = assets.FirstOrDefault(a => a != null && a.Name == "RDR2-Coop-" + v + ".zip");
                    if (zip == null || !assets.Any(a => a != null && a.Name == "RDR2-Coop-" + v + ".zip.sig")) continue;   // unsigned: never installed
                    var mod = assets.FirstOrDefault(a => a != null && a.Name == "RDR2Coop.net9.dll");
                    DateTime.TryParse(r.Published, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime when);
                    found.Add(new Release { Version = v, Beta = r.Pre, Published = when, Notes = PlainNotes(r.Body), ZipBytes = zip.Size, ModSha256 = Sha(mod?.Digest) });
                }
            // By date, not by number: the stable and the beta line ran side by side (0.8.2 came out after 0.9.0-beta.8.8),
            // and UpdateCheck.Newer never calls a beta newer than a release. OrderBy keeps GitHub's order for equal dates.
            return found.OrderByDescending(f => f.Published).ToList();
        }

        static List<GhRelease> Read(string json)
        {
            try
            {
                using (var s = new MemoryStream(Encoding.UTF8.GetBytes(json ?? "")))
                    return (List<GhRelease>)new DataContractJsonSerializer(typeof(List<GhRelease>)).ReadObject(s) ?? new List<GhRelease>();
            }
            catch (Exception) { return new List<GhRelease>(); }   // an error page, a rate-limit object, half a download
        }

        // GitHub's "sha256:<hex>" as the bare lower-case hex, or null for anything else.
        static string Sha(string digest)
        {
            const string Prefix = "sha256:";
            return digest != null && digest.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? digest.Substring(Prefix.Length).ToLowerInvariant() : null;
        }

        // The release whose mod file is the one in the game folder (its SHA-256), or null: a build of one's own,
        // a release that was built twice under one number, or a list read before GitHub gave digests.
        public static Release Installed(IEnumerable<Release> list, string modSha256) => modSha256 == null ? null : list.FirstOrDefault(r => r.ModSha256 == modSha256);

        // The version and protocol the mod last wrote at the top of a run in scripts\RDR2Coop.log
        // ("RDR2 Co-op 0.9.1-beta.10 (protocol 14), ..."): what to show when no release matches the file.
        public static bool InLog(string log, out string version, out int protocol)
        {
            version = null; protocol = 0;
            var all = Regex.Matches(log ?? "", @"RDR2 Co-op (\S+) \(protocol (\d+)\)");
            if (all.Count == 0) return false;
            var last = all[all.Count - 1];
            version = last.Groups[1].Value;
            return int.TryParse(last.Groups[2].Value, out protocol) && UpdateCheck.Parse(version, out _, out _, out _);
        }

        // Forward, back, or the same again. 'installed' null (not one of the releases): just a switch.
        public static Move MoveTo(Release installed, Release target)
        {
            if (installed == null) return Move.Switch;
            if (installed.Version == target.Version) return Move.Reinstall;
            return target.Published > installed.Published ? Move.Update : Move.GoBack;
        }

        public static string ButtonText(Move move)
        {
            switch (move)
            {
                case Move.Update: return "Update to this version";
                case Move.GoBack: return "Go back to this version";
                case Move.Reinstall: return "Reinstall this version";
                default: return "Switch to this version";
            }
        }

        // The line under a version's name: "Beta · 6 Dec 2026 · 37 MB · protocol 14" (no protocol while it isn't known: 0).
        public static string Summary(Release r, int protocol)
        {
            string s = (r.Beta ? "Beta" : "Stable") + " · " + Day(r.Published) + " · " + Math.Max(1, (r.ZipBytes + 524288) / 1048576) + " MB";
            return protocol > 0 ? s + " · protocol " + protocol : s;
        }

        public static string Day(DateTime when) => when.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

        // What to say before a switch between two protocols (players and server must match), or null: the same
        // protocol, or one of them unknown.
        public static string ProtocolWarning(int installed, int target)
        {
            if (installed <= 0 || target <= 0 || installed == target) return null;
            return "This version speaks protocol " + target + ", yours " + installed
                 + ": your friends and the server need a version with the same protocol to play together.";
        }

        // A release's text for a plain text box: GitHub's markdown marks taken out, links as their words.
        public static string PlainNotes(string body)
        {
            string s = (body ?? "").Replace("\r", "");
            s = Regex.Replace(s, @"!?\[([^\]]*)\]\([^)]*\)", "$1");        // [words](address)
            s = Regex.Replace(s, @"^\s*>\s?", "", RegexOptions.Multiline);   // quoted lines
            s = Regex.Replace(s, @"^#+\s*", "", RegexOptions.Multiline);     // headings
            s = s.Replace("**", "").Replace("`", "");
            s = Regex.Replace(s, @"\n{3,}", "\n\n");
            return s.Trim();
        }
    }
}
