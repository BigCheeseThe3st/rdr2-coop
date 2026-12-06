// The version manager's network side (RDR2CoopManager.exe): GitHub's release list, a release's latest.txt
// (for its protocol number) and the downloads themselves. What it fetches is kept under
// %LOCALAPPDATA%\rdr2-coop, the folder RDR2CoopSetup.exe keeps its ScriptHookRDR2 download in:
//   releases-<page>.json + .etag   the list as GitHub last sent it: what the window shows when GitHub can't be
//                                  reached or has had enough of this address (60 anonymous requests an hour).
//                                  Asking again with the ETag saves the 400 KB when nothing changed (304), but
//                                  not the request: measured 6 Dec 2026, an anonymous 304 counts too, and the
//                                  list changes with every download anyone makes (it holds download counts).
//                                  So a list fetched in the last two minutes is simply used again, which is
//                                  what makes "Restart as administrator" free.
//   protocols.txt                  "<version> <protocol>" lines, one request per version ever.
//   versions\                      the downloads, kept so going back to a version needs no second download.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using RDR2Coop.Net;

namespace RDR2Coop.Manager
{
    static class Fetch
    {
        public static readonly string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rdr2-coop");
        public static readonly string Versions = Path.Combine(Cache, "versions");
        const string Agent = "RDR2CoopManager";   // GitHub's API refuses requests without one
        const int MaxPages = 5;
        static readonly TimeSpan Fresh = TimeSpan.FromMinutes(2);
        public const long MaxZipBytes = 200L * 1024 * 1024;   // the download is ~37 MB

        static readonly Dictionary<string, int> Protocols = new Dictionary<string, int>();
        static readonly object Gate = new object();

        static Fetch()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2, as the installer: off by default on older Windows 10
            try
            {
                foreach (var line in File.ReadAllLines(Path.Combine(Cache, "protocols.txt")))
                {
                    var p = line.Split(' ');
                    if (p.Length == 2 && int.TryParse(p[1], out int n)) Protocols[p[0]] = n;
                }
            }
            catch (Exception) { }   // none kept yet
        }

        static HttpWebRequest Request(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = 30000;
            req.UserAgent = Agent;
            return req;
        }

        // The release list's pages. 'kept' says that GitHub couldn't be reached and this is the list from last time.
        // Throws when there is no list at all.
        public static string[] ReleasePages(out bool kept)
        {
            kept = false;
            Directory.CreateDirectory(Cache);
            var pages = new List<string>();
            for (int n = 1; n <= MaxPages; n++)
            {
                string file = Path.Combine(Cache, "releases-" + n + ".json"), tag = file + ".etag", text = null;
                bool have = File.Exists(file) && File.Exists(tag);
                if (have && DateTime.UtcNow - File.GetLastWriteTimeUtc(tag) < Fresh)
                {
                    text = File.ReadAllText(file);
                    pages.Add(text);
                    if (Releases.Count(text) < Releases.PerPage) break;
                    continue;
                }
                try
                {
                    var req = Request(Releases.ListUrl(n));
                    req.Accept = "application/vnd.github+json";
                    if (have) req.Headers["If-None-Match"] = File.ReadAllText(tag).Trim();
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var r = new StreamReader(resp.GetResponseStream()))
                    {
                        text = r.ReadToEnd();
                        if (Releases.Count(text) == 0 && n == 1) throw new IOException("GitHub sent no releases");
                        File.WriteAllText(file, text);
                        File.WriteAllText(tag, resp.Headers["ETag"] ?? "");
                    }
                }
                catch (Exception e)
                {
                    bool same = e is WebException w && (w.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotModified;
                    if (!have) { if (n == 1) throw; break; }   // no first page: nothing to show. No later page: show what there is
                    if (same) File.SetLastWriteTimeUtc(tag, DateTime.UtcNow); else kept = true;
                    text = File.ReadAllText(file);
                }
                pages.Add(text);
                if (Releases.Count(text) < Releases.PerPage) break;
            }
            return pages.ToArray();
        }

        // The protocol number of a version (the second line of its latest.txt), 0 if it can't be had.
        public static int Protocol(Release r)
        {
            lock (Gate) if (Protocols.TryGetValue(r.Version, out int known)) return known;
            try
            {
                string text;
                using (var resp = Request(r.LatestUrl).GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream())) text = reader.ReadToEnd();
                if (!UpdateCheck.Parse(text, out _, out int protocol, out _) || protocol <= 0) return 0;
                lock (Gate)
                {
                    Protocols[r.Version] = protocol;
                    File.WriteAllLines(Path.Combine(Cache, "protocols.txt"), Protocols.Select(p => p.Key + " " + p.Value));
                }
                return protocol;
            }
            catch (Exception) { return 0; }
        }

        // A file to disk, through <to>.part so a download that stops halfway is never taken for the file.
        // 'progress' hears the bytes so far and the total (0 if the server doesn't say).
        public static void Download(string url, string to, long max, Action<long, long> progress)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            string part = to + ".part";
            using (var resp = Request(url).GetResponse())
            using (var s = resp.GetResponseStream())
            using (var f = File.Create(part))
            {
                long total = Math.Max(0, resp.ContentLength), done = 0;
                var buf = new byte[81920];
                for (int n; (n = s.Read(buf, 0, buf.Length)) > 0;)
                {
                    f.Write(buf, 0, n);
                    if ((done += n) > max) throw new IOException("the download is larger than a version of the mod can be");
                    progress?.Invoke(done, total);
                }
            }
            File.Delete(to);
            File.Move(part, to);
        }

        // The downloads kept: how many versions and their size.
        public static void Kept(out int count, out long bytes)
        {
            count = 0; bytes = 0;
            if (!Directory.Exists(Versions)) return;
            foreach (var f in new DirectoryInfo(Versions).GetFiles("*.zip")) { count++; bytes += f.Length; }
        }

        public static void ClearKept()
        {
            if (Directory.Exists(Versions))
                foreach (var f in Directory.GetFiles(Versions)) File.Delete(f);
        }
    }
}
