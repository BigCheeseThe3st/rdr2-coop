// The update notice and one-press update (the author, 24 Oct: "notice plus one-press
// update"). A background check reads the newest release's latest.txt from GitHub at the
// start and every 30 minutes after (27 Oct: "notify about updates without restarting
// the game or pressing Insert"); when it names a newer version the player is told once, and the co-op menu (F10 twice)
// offers "Update to x". Updating downloads that release's RDR2Coop.dll and its
// signature, checks the signature (UpdateCheck.Verify: only the release key passes)
// and swaps the file: ScriptHookRDR2DotNet runs a copy of it, so the file isn't
// locked, and Insert (or the next start) loads the new one. Settings are untouched.
// A beta also follows the beta channel: the release tagged beta-channel, whose
// latest.txt names the newest beta (GitHub's "latest" skips pre-releases).
// The .NET 9 build brings the release's loader along (RDR2Coop.asi and the RDR2Coop folder, from the signed zip), all of it
// or none (LoaderFiles): a change to the loader reaches players through the same one press. It loads at the next game start.
// The ScriptHookRDR2DotNet build moves itself onto the new loader at its first start (MoveToLoader).
// [Coop] UpdateCheck=No turns the check off.
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Updater
    {
        const string Releases = "https://github.com/BigCheeseThe3st/rdr2-coop/releases";
#if NET48
        const string Asset = "RDR2Coop.dll";        // the SHDN build: the name every installed mod already downloads
#else
        const string Asset = "RDR2Coop.net9.dll";   // the build for our own .NET 9 loader; installed as RDR2Coop\RDR2Coop.dll
#endif
        const int MaxBytes = 20 << 20;   // the mod is well under 1 MB; anything this big isn't it
        const int MaxZipBytes = 120 << 20;   // the loader zip with its .NET runtime is about 40 MB
        public const int CheckEveryMs = 30 * 60_000;
        bool _quiet;   // "x is the newest" is logged on the first check only
        readonly ManualResetEvent _stop = new ManualResetEvent(false);   // the mod stops: the check loop ends (a sleeping thread kept the old copy in memory after Insert)
        readonly string _dll;
        volatile string _available, _note;
        volatile string _other;   // the other channel's version (stable on a beta, the beta on stable), for the menu's switch
        volatile bool _busy, _done;
        volatile string _installed;   // what the last download put in place (an update or a switch)
        volatile bool _restart = false;   // ...and its loader changed too: Insert isn't enough
        string HowToLoad => _restart ? "restart the game to load it" : "press Insert to load it";
        // Three tracks: stable, the beta (0.9.0-beta.x, the big new things) and the fixes beta (x.y.z-rc.n, the next
        // stable's small fixes early; the author, 30 Oct: "a 2nd beta that is just a beta for the small fixes"). An rc
        // follows the rc channel and goes on to the stable it leads to; it's never moved onto the beta.
        static bool IsRc => BuildInfo.Version.Contains("-rc");
        static bool IsBeta => BuildInfo.Version.Contains("-") && !IsRc;
        const string RcChannel = "/download/rc-channel/latest.txt";
        volatile string _rc;   // on stable: the fixes beta to try; on an rc: the stable to go back to

        public Updater(string dllPath, bool check)
        {
            _dll = dllPath;
            try { File.Delete(_dll + ".new"); } catch (Exception) { }   // left by an update that stopped half way
#if !NET48
            try { LoaderFiles.Tidy(Path.GetDirectoryName(Path.GetFullPath(_dll))); } catch (Exception) { }
#endif
            if (check) new Thread(CheckLoop) { IsBackground = true, Name = "RDR2Coop.UpdateCheck" }.Start();
        }

        /// <summary>The mod stops: no more checks.</summary>
        public void Stop() => _stop.Set();

        // The newer version on offer, or null (none, or already installed).
        public string Available => _done ? null : _available;

        // The co-op menu's row, or null when there's nothing to offer.
        public string MenuLabel => _available == null ? null
            : _done ? (_installed == _available ? $"Updated to {_available}: {HowToLoad}" : null)
            : _busy ? $"Updating to {_available}..." : $"Update to {_available} (Enter)";

        // The More tab's switch between stable and the beta (the author, 29 Oct: "easier to switch between stable and beta
        // from the in game F10 menu instead of having to swap out files manually"). The mod file only, like an update;
        // settings stay. null when there's nothing to switch to.
        public string SwitchLabel => _other == null ? null
            : _done ? (_installed == _other ? $"Switched to {_other}: {HowToLoad}" : null)
            : _busy ? $"Switching to {_other}..." : IsBeta ? $"Switch to stable {_other} (Enter)" : $"Try the beta {_other} (Enter)";

        public string SwitchHelp => IsBeta
            ? "Return to the signed stable version. Settings stay. Press Insert to load it."
            : "Try the signed beta. Some features need the full beta download. Press Insert to load it.";

        // A line for the screen, once.
        public string TakeNote() { var n = _note; _note = null; return n; }

        volatile bool _moved;
        /// <summary>True once, after the move to the new loader: the game has to restart.</summary>
        public bool TakeMoved() { bool m = _moved; _moved = false; return m; }
        bool _loaderOnly = false;   // set by the .NET 9 build only
        /// <summary>The restart prompt is for a refreshed loader, not the first move onto it.</summary>
        public bool LoaderOnly => _loaderOnly;

        void CheckLoop()
        {
#if NET48
            if (MoveToLoader()) return;   // the next start is the loader's, with its own update check
#else
            // A loader older than this mod (updated in game before 0.9.3): fetch this version's, once, then a restart.
            if (LoaderOutdated() && RefreshLoader(BuildInfo.Version) == true) { _moved = true; _loaderOnly = true; }
#endif
            for (;;)
            {
                Check();
                _quiet = true;
                if (_done || _stop.WaitOne(CheckEveryMs)) return;   // updated (the next start checks again), or the mod stopped
            }
        }

        // The version picker (players asked to choose any version, e.g. go back to one that worked better). Fetched once.
        volatile System.Collections.Generic.List<string> _versions;
        public System.Collections.Generic.IList<string> Versions => _versions;
        public bool Busy => _busy;
        public void InstallVersion(string v) => Install(v, "switch");

        void Check()
        {
            if (_versions == null)
                try { _versions = UpdateCheck.Versions(Encoding.UTF8.GetString(Get("https://api.github.com/repos/BigCheeseThe3st/rdr2-coop/releases?per_page=100", 8 << 20)), Asset); CoopScript.Log($"version picker: {_versions.Count} versions"); }
                catch (Exception e) { CoopScript.Log("version picker: " + e.Message); }
            string v = Offered("/latest/download/latest.txt");
            if (v == null && IsBeta) v = Offered("/download/beta-channel/latest.txt");
            if (v == null && IsRc) v = Offered(RcChannel);
            _rc = IsRc ? Back() : TryRc();   // every track offers the other two (the author, 30 Oct: switch to rc versions the same way)
            _other = Other(IsBeta ? "/latest/download/latest.txt" : "/download/beta-channel/latest.txt");
            if (v == null || v == _available || _busy) return;   // nothing new since the last check (already said)
            _available = v;
            _note = $"Co-op {v} is out (you have {BuildInfo.Version}): F10 twice > Update";
            CoopScript.Log($"update check: {v} is out; this is {BuildInfo.Version}");
        }

        // The version that latest.txt names when it's newer than this one, else null.
        string Offered(string path)
        {
            try
            {
                string text = Encoding.UTF8.GetString(Get(Releases + path));
                if (!UpdateCheck.Parse(text, out string v, out _, out _)) { CoopScript.Log($"update check: {path} not understood"); return null; }
                if (!UpdateCheck.Newer(v, BuildInfo.Version)) { if (!_quiet) CoopScript.Log($"update check: {v} is the newest ({path}); this is {BuildInfo.Version}"); return null; }
                return v;
            }
            catch (Exception e) { CoopScript.Log($"update check ({path}): " + e.Message); }
            return null;
        }

        // The other channel's version, else null.
        string Other(string path)
        {
            try
            {
                string text = Encoding.UTF8.GetString(Get(Releases + path));
                if (!UpdateCheck.Parse(text, out string v, out _, out _) || v == BuildInfo.Version) return null;
                if (IsBeta == v.Contains("-")) return null;   // the same channel: that's an update, not a switch
                return v;
            }
            catch (Exception e) { CoopScript.Log($"switch check ({path}): " + e.Message); return null; }
        }

        // On stable: the fixes beta when it leads to a newer stable than this one (an rc of a released stable isn't offered).
        // On the beta: the fixes beta whenever there is one (its numbers are below the beta's).
        string TryRc()
        {
            try
            {
                string text = Encoding.UTF8.GetString(Get(Releases + RcChannel));
                if (!UpdateCheck.Parse(text, out string v, out _, out _) || !v.Contains("-rc")) return null;
                return IsBeta || UpdateCheck.Newer(v.Split('-')[0], BuildInfo.Version) ? v : null;
            }
            catch (Exception) { return null; }   // no rc channel yet: nothing to offer
        }

        // On an rc: the stable to switch back to.
        string Back()
        {
            try
            {
                string text = Encoding.UTF8.GetString(Get(Releases + "/latest/download/latest.txt"));
                return UpdateCheck.Parse(text, out string v, out _, out _) && !v.Contains("-") ? v : null;
            }
            catch (Exception e) { CoopScript.Log("switch check (stable): " + e.Message); return null; }
        }

        public string RcLabel => _rc == null ? null
            : _done ? (_installed == _rc ? $"Switched to {_rc}: {HowToLoad}" : null)
            : _busy ? $"Switching to {_rc}..." : IsRc ? $"Switch to stable {_rc} (Enter)" : IsBeta ? $"Switch to the fixes beta {_rc} (Enter)" : $"Try the fixes beta {_rc} (Enter)";

        public string RcHelp => IsRc
            ? "Return to the signed stable version. Settings stay. Press Insert to load it."
            : "Try upcoming fixes before the next stable release. Press Insert to load it.";

        /// <summary>The menu's switch between stable and the fixes beta.</summary>
        public void SwitchRc() => Install(_rc, "switch");

        // The menu's Update: download, check the signature, swap the file (all off the game's thread).
        public void Begin() => Install(_available, "update");

        /// <summary>The menu's switch to the other channel.</summary>
        public void Switch() => Install(_other, "switch");

        void Install(string v, string what)
        {
            if (v == null || _busy || _done) return;
            _busy = true;
            new Thread(() =>
            {
                try
                {
                    byte[] dll = Get($"{Releases}/download/v{v}/{Asset}"), sig = Get($"{Releases}/download/v{v}/{Asset}.sig");
                    if (!UpdateCheck.Verify(dll, sig, UpdateCheck.ReleaseKey))
                    {
                        _note = "Co-op update refused: the download isn't signed with the mod's release key";
                        CoopScript.Log($"update: {v} refused, signature doesn't match the release key");
                        return;
                    }
#if !NET48
                    var api = ApiOf(dll);
                    if (api == null)   // both builds are signed with the same key; Core would silently skip the SHDN one
                    {
                        _note = "Co-op update refused: the download isn't the build for this loader";
                        CoopScript.Log($"update: {v} refused, {Asset} doesn't reference RDR2Coop.Api (the ScriptHookRDR2DotNet build uploaded under the wrong name?)");
                        return;
                    }
#endif
#if !NET48
                    // The loader first: a mod built against a newer Api can't load beside the old one.
                    bool? loader = RefreshLoader(v);
                    var have = typeof(RDR2.Script).Assembly.GetName().Version;
                    if (loader == null && api > have)
                    {
                        _note = $"Co-op {what} failed: {v} comes with a new loader that couldn't be put in place. Download RDR2-Coop-{v}.zip from the mod's GitHub releases and run RDR2CoopSetup.exe";
                        CoopScript.Log($"{what} failed: {v} needs RDR2Coop.Api {api}, this is {have}, and its loader isn't in place");
                        return;
                    }
                    _restart = loader == true;
#endif
                    try
                    {
                        File.WriteAllBytes(_dll + ".new", dll);
                        File.Copy(_dll + ".new", _dll, true);
                        File.Delete(_dll + ".new");
                    }
                    catch (UnauthorizedAccessException e)   // the game under Program Files: only an administrator may write there (2 installs, 5-6 Dec)
                    {
                        CoopScript.Log($"{what}: no write access to the game folder ({e.Message}); asking Windows for administrator rights to copy it in");
                        if (!CopyAsAdmin(dll, _dll, out string why))
                        {
                            _note = $"Co-op {what} failed: {why}";
                            CoopScript.Log($"{what} failed: {why}");
                            return;
                        }
                    }
                    _installed = v;
                    _done = true;
                    _note = _restart ? $"Co-op {(what == "switch" ? "switched" : "updated")} to {v}: restart the game to load it (its loader changed too)"
                                    : $"Co-op {(what == "switch" ? "switched" : "updated")} to {v}: press Insert to load it (or restart the game)";
                    CoopScript.Log($"{what}: installed {v} ({dll.Length} bytes, signature good)");
                }
                catch (UnauthorizedAccessException e)   // the game under Program Files: only an administrator may write there (2 installs, 5-6 Dec)
                {
                    _note = $"Co-op {what} failed: Windows won't let the game change files in its folder. Download RDR2-Coop-{v}.zip from the mod's GitHub releases and run RDR2CoopSetup.exe (it asks for administrator rights)";
                    CoopScript.Log($"{what} failed, no write access to the game folder (Program Files?): " + e);
                }
                catch (Exception e) { _note = $"Co-op {what} failed: " + e.Message; CoopScript.Log($"{what} failed: " + e); }
                finally { _busy = false; }
            }) { IsBackground = true, Name = "RDR2Coop.Update" }.Start();
        }

        // Copies the verified bytes over `to` with Windows' administrator prompt (cmd's copy, run elevated). The bytes are
        // staged in the player's own temp folder and the result is checked against them, so nothing else can be slipped in.
        static bool CopyAsAdmin(byte[] bytes, string to, out string why)
        {
            string staged = Path.Combine(Path.GetTempPath(), "RDR2Coop-update-" + Guid.NewGuid().ToString("N") + ".dll");
            try
            {
                File.WriteAllBytes(staged, bytes);
                var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c copy /y \"{staged}\" \"{Path.GetFullPath(to)}\"")
                    { Verb = "runas", UseShellExecute = true, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden };
                using (var proc = System.Diagnostics.Process.Start(psi))
                    if (proc == null || !proc.WaitForExit(120000)) { why = "the administrator copy didn't finish"; return false; }
                byte[] now = File.ReadAllBytes(to);
                if (!System.Linq.Enumerable.SequenceEqual(now, bytes)) { why = "the copy didn't take: run RDR2CoopSetup.exe from the release zip instead"; return false; }
                why = null;
                return true;
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)   // the prompt was answered No
            {
                why = "Windows' administrator prompt was declined (the game's folder needs it). Try again, or run RDR2CoopSetup.exe from the release zip";
                return false;
            }
            catch (Exception e) { why = "couldn't copy it in as administrator: " + e.Message; return false; }
            finally { try { File.Delete(staged); } catch (Exception) { } }
        }

#if NET48
        // The new loader for every version (the author, 31 Oct: "it should be default now that the new loader is used for all
        // versions"): this version's loader comes from the release's own zip, signed like the dll, unpacked as the zip lays
        // it out (RDR2Coop.asi + the RDR2Coop folder; the player's scripts\RDR2Coop.ini stays). This dll goes to
        // RDR2Coop\backup: the loader won't start while scripts\RDR2Coop.dll and ScriptHookRDRDotNet.asi are both there.
        // ScriptHookRDRDotNet.asi is switched off too (renamed .off; the author, 31 Oct: "I don't care about other mod support
        // yet. Make it so it moves it out the way"): the loader runs what's in scripts\ itself then, enRage with its co-op
        // link. The asi only loads when the game starts: true = restart the game.

        bool MoveToLoader()
        {
            try
            {
                if (!File.Exists(_dll)) return false;
                string scripts = Path.GetDirectoryName(Path.GetFullPath(_dll)), game = Path.GetDirectoryName(scripts);
                string asi = Path.Combine(game, "RDR2Coop.asi"), folder = Path.Combine(game, "RDR2Coop");
                if (!File.Exists(asi) || !File.Exists(Path.Combine(folder, "RDR2Coop.dll")))   // else a loader is there already, refusing to start beside us
                {
                    string v = BuildInfo.Version, url = $"{Releases}/download/v{v}/RDR2-Coop-{v}.zip";
                    byte[] sig = Get(url + ".sig"), zip = Get(url, MaxZipBytes);   // the signature first: older releases have none
                    if (!UpdateCheck.Verify(zip, sig, UpdateCheck.ReleaseKey)) { CoopScript.Log($"new loader: {v}'s zip refused, signature doesn't match the release key"); return false; }
                    Unpack(zip, game);
                }
                string backup = Path.Combine(folder, "backup"), old = Path.Combine(backup, "RDR2Coop.dll.scripthookdotnet-" + BuildInfo.Version);
                Directory.CreateDirectory(backup);
                File.Delete(old);
                File.Move(_dll, old);
                string shdn = Path.Combine(game, "ScriptHookRDRDotNet.asi"), shdnSaid = "no ScriptHookRDRDotNet.asi";
                if (File.Exists(shdn))
                    try { File.Delete(shdn + ".off"); File.Move(shdn, shdn + ".off"); shdnSaid = "ScriptHookRDRDotNet.asi switched off (.off)"; }
                    catch (Exception e) { shdnSaid = "ScriptHookRDRDotNet.asi couldn't be switched off (" + e.Message + ")"; }
                CoopScript.Log($"new loader: {BuildInfo.Version} in place (RDR2Coop.asi + RDR2Coop folder), this ScriptHookRDR2DotNet copy moved to {old}; {shdnSaid}; restart the game");
                _moved = true;
                return true;
            }
            catch (Exception e) { CoopScript.Log("new loader: not moved yet (" + e.Message + "); the next start tries again"); return false; }
        }

        // The zip's RDR2-Coop/RDR2Coop/... and RDR2-Coop/RDR2Coop.asi into the game folder; the asi last, so the loader never
        // starts beside a half-written folder.
        static void Unpack(byte[] zip, string game)
        {
            const string Top = "RDR2-Coop/";
            string root = Path.GetFullPath(game).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            using (var z = new System.IO.Compression.ZipArchive(new MemoryStream(zip)))
            {
                var asi = z.GetEntry(Top + "RDR2Coop.asi") ?? throw new IOException("no RDR2Coop.asi in the zip");
                foreach (var e in z.Entries)
                    if (e.FullName.StartsWith(Top + "RDR2Coop/", StringComparison.Ordinal) && !e.FullName.EndsWith("/")) Extract(e, root, e.FullName.Substring(Top.Length));
                // The game loaded an older RDR2Coop.asi at start (it refused to run beside this copy): a loaded file can't be
                // overwritten but can be renamed (a tester's game, 31 Oct). Nothing loads a .asi.old-*.
                string loaded = Path.Combine(root, "RDR2Coop.asi");
                if (File.Exists(loaded)) File.Move(loaded, loaded + ".old-" + DateTime.UtcNow.Ticks);
                Extract(asi, root, "RDR2Coop.asi");
                // A copy of the installer beside the game, so players can always uninstall; extras never fail the update.
                foreach (var (from, to) in new[] { ("RDR2CoopSetup.exe", "RDR2Coop Uninstall.exe"), ("RDR2CoopSetup.exe.config", "RDR2Coop Uninstall.exe.config") })
                    try { var e = z.GetEntry(Top + from); if (e != null) Extract(e, root, to); } catch (Exception) { }
            }
        }

        static void Extract(System.IO.Compression.ZipArchiveEntry e, string root, string rel)
        {
            string to = Path.GetFullPath(Path.Combine(root, rel));
            if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("a path outside the game folder in the zip: " + e.FullName);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            using (var s = e.Open())
            using (var f = File.Create(to + ".new")) s.CopyTo(f);
            File.Copy(to + ".new", to, true);
            File.Delete(to + ".new");
        }
#endif

#if !NET48
        // The one-press update swapped only the dll, so loader features (the model fake, the Online clothing unlock) never
        // reached players who updated in game (13 Dec logs: "the loader is older than this mod"). The release zip's
        // loader files replace ours, all or none (LoaderFiles). True = something changed: restart. null = it couldn't be done.
        static bool LoaderOutdated()
        {
            try
            {
                string asi = Path.Combine(ScriptMemory.GameDir(), "RDR2Coop.asi");
                return File.Exists(asi) && !System.Runtime.InteropServices.NativeLibrary.TryGetExport(
                    System.Runtime.InteropServices.NativeLibrary.Load(asi), "RDR2Coop_modelFake", out _);
            }
            catch (Exception) { return false; }
        }

        bool? RefreshLoader(string v)
        {
            try
            {
                const string Top = "RDR2-Coop/";
                string game = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(_dll)));   // <game>\RDR2Coop\RDR2Coop.dll
                if (!File.Exists(Path.Combine(game, "RDR2Coop.asi"))) return false;
                string url = $"{Releases}/download/v{v}/RDR2-Coop-{v}.zip";
                byte[] sig = Get(url + ".sig"), zip = Get(url, MaxZipBytes);
                if (!UpdateCheck.Verify(zip, sig, UpdateCheck.ReleaseKey)) { CoopScript.Log($"loader: {v}'s zip refused, signature doesn't match the release key"); return null; }
                using (var z = new System.IO.Compression.ZipArchive(new MemoryStream(zip)))
                {
                    if (z.GetEntry(Top + "RDR2Coop.asi") == null) { CoopScript.Log($"loader: no RDR2Coop.asi in {v}'s zip"); return null; }
                    var entries = System.Linq.Enumerable.Where(z.Entries, e => e.FullName == Top + "RDR2Coop.asi" || e.FullName.StartsWith(Top + "RDR2Coop/", StringComparison.Ordinal) && !e.FullName.EndsWith("/"));
                    var changed = LoaderFiles.Swap(game, System.Linq.Enumerable.Select(entries, e =>
                    {
                        using (var s = e.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); return new System.Collections.Generic.KeyValuePair<string, byte[]>(e.FullName.Substring(Top.Length), m.ToArray()); }
                    }));
                    CoopScript.Log($"loader: {v}'s files in place, {changed.Count} changed{(changed.Count > 0 ? ": " + string.Join(", ", System.Linq.Enumerable.Take(changed, 12)) : "")}; they load at the next game start");
                    return changed.Exists(f => f != "RDR2Coop/RDR2Coop.dll");   // the mod itself: Insert is enough
                }
            }
            catch (Exception e) { CoopScript.Log($"loader: not updated, every file as it was ({e.GetType().Name}: {e.Message}); run RDR2CoopSetup.exe from the {v} zip to get it"); return null; }
        }

        // The RDR2Coop.Api version the assembly references, null for none (read from its metadata, nothing is loaded): the same test Core applies before loading a mod.
        static Version ApiOf(byte[] dll)
        {
            using (var pe = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(dll)))
            {
                var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                foreach (var h in md.AssemblyReferences)
                {
                    var a = md.GetAssemblyReference(h);
                    if (md.GetString(a.Name) == "RDR2Coop.Api") return a.Version;
                }
            }
            return null;
        }
#endif

        static byte[] Get(string url, int max = MaxBytes)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = req.ReadWriteTimeout = 30000;
            req.UserAgent = "RDR2Coop/" + BuildInfo.Version;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                var buf = new byte[65536];
                for (int n; (n = s.Read(buf, 0, buf.Length)) > 0;)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > max) throw new IOException("download too large");
                }
                return ms.ToArray();
            }
        }
    }
}
