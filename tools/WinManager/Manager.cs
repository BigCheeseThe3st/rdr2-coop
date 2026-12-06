// RDR2 Co-op version manager for Windows: double-click RDR2CoopManager.exe (it comes in the download, beside
// RDR2CoopSetup.exe). It lists the mod's versions from the GitHub releases, shows which one is in the game
// folder, and switches to any other: a newer one, an older one, or back to the one before. Installing the mod
// the first time (ScriptHookRDR2, your name, the server) and taking it out stay RDR2CoopSetup.exe's.
//
// This file is the window's behaviour. The layout is Window.xaml, the list's rules Releases.cs, the file
// swap Switcher.cs, the network Fetch.cs. A switch only happens for a download signed with the release key
// (UpdateCheck.Verify, the in-game updater's check), and never while the game runs.
//   RDR2CoopManager.exe --switch <version> --game "<folder>"   what it starts itself with when the game
//                                                               folder needs administrator rights
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using RDR2Coop.Net;

namespace RDR2Coop.Manager
{
    // A line of the list, as Window.xaml's row template reads it.
    public sealed class Row
    {
        public Release Release { get; set; }
        public string Version => Release.Version;
        public bool Installed { get; set; }
        public string When => (Release.Beta ? "beta" : "stable") + " · " + Release.Published.ToLocalTime().ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture);
    }

    static class Manager
    {
        static Window _window;
        static TextBlock _installedVersion, _installedNote, _gamePath, _previousText, _listNote, _pickedVersion, _pickedSummary, _pickedNotes, _warning, _status, _keptText;
        static Button _action, _goBack, _clearKept, _changeGame;
        static ToggleButton _showStable, _showBetas;
        static StackPanel _previousPanel;
        static ListBox _list;
        static ProgressBar _progress;

        static string _game;                       // the folder with RDR2.exe, or null
        static List<Release> _all = new List<Release>();
        static Release _installed;                 // the release in the game folder, when it is one
        static string _installedName;              // its version; from the log when no release matches
        static int _installedProtocol;
        static bool _busy, _needsAdmin;
        static string _wanted;                     // --switch: the version to go to once the list is there

        static readonly string Memory = Path.Combine(Fetch.Cache, "manager.txt");

        [STAThread]
        static int Main(string[] args)
        {
            string asked = null;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--switch") _wanted = args[i + 1];
                if (args[i] == "--game") asked = args[i + 1];
            }
            var app = new Application();
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                _window = (Window)XamlReader.Load(xaml);
            Wire();
            _game = IsGame(asked) ? asked : IsGame(Remembered("game")) ? Remembered("game") : GameFiles.FindGames().FirstOrDefault();
            ShowGame();
            ShowKept();
            _window.Loaded += (s, e) => { Refresh(); LoadList(); };
            return app.Run(_window);
        }

        static T Part<T>(string name) where T : class => (T)_window.FindName(name) ?? throw new InvalidOperationException("Window.xaml has no " + name);

        static void Wire()
        {
            _installedVersion = Part<TextBlock>("InstalledVersion"); _installedNote = Part<TextBlock>("InstalledNote");
            _gamePath = Part<TextBlock>("GamePath"); _changeGame = Part<Button>("ChangeGame");
            _showStable = Part<ToggleButton>("ShowStable"); _showBetas = Part<ToggleButton>("ShowBetas");
            _previousPanel = Part<StackPanel>("PreviousPanel"); _previousText = Part<TextBlock>("PreviousText"); _goBack = Part<Button>("GoBack");
            _list = Part<ListBox>("List"); _listNote = Part<TextBlock>("ListNote");
            _pickedVersion = Part<TextBlock>("PickedVersion"); _pickedSummary = Part<TextBlock>("PickedSummary"); _pickedNotes = Part<TextBlock>("PickedNotes");
            _warning = Part<TextBlock>("Warning"); _status = Part<TextBlock>("Status"); _progress = Part<ProgressBar>("Progress"); _action = Part<Button>("Action");
            _keptText = Part<TextBlock>("KeptText"); _clearKept = Part<Button>("ClearKept");

            Part<Button>("Minimize").Click += (s, e) => _window.WindowState = WindowState.Minimized;
            Part<Button>("Close").Click += (s, e) => _window.Close();
            _window.Closing += (s, e) => { if (_busy) e.Cancel = true; };   // a switch finishes or undoes itself first
            _changeGame.Click += (s, e) => PickGame();
            // Stable and Betas: one of the two always stays on, an empty list helps nobody.
            _showStable.Click += (s, e) => { if (_showStable.IsChecked != true && _showBetas.IsChecked != true) _showBetas.IsChecked = true; ShowList(); };
            _showBetas.Click += (s, e) => { if (_showStable.IsChecked != true && _showBetas.IsChecked != true) _showStable.IsChecked = true; ShowList(); };
            _list.SelectionChanged += (s, e) => ShowPicked();
            _action.Click += (s, e) => { if (_needsAdmin) AsAdministrator(); else if (Picked != null) Switch(Picked); };
            _goBack.Click += (s, e) => { var r = PreviousRelease(); if (r != null) { Pick(r.Version); Switch(r); } };
            _clearKept.Click += (s, e) => { try { Fetch.ClearKept(); } catch (Exception x) { Say("Couldn't clear the downloads: " + x.Message, true); } ShowKept(); };
        }

        static Release Picked => (_list.SelectedItem as Row)?.Release;

        // ------------------------------------------------------------ the game folder and what's in it
        static bool IsGame(string folder)
        {
            try { return !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "RDR2.exe")); } catch (Exception) { return false; }
        }

        static void PickGame()
        {
            if (_busy) return;
            var ask = new Microsoft.Win32.OpenFileDialog { Title = "Where is RDR2.exe?", Filter = "RDR2.exe|RDR2.exe", CheckFileExists = true };
            if (_game != null) ask.InitialDirectory = _game;
            if (ask.ShowDialog(_window) != true) return;
            _game = Path.GetDirectoryName(ask.FileName);
            Remember("game", _game);
            ShowGame();
            Refresh();
        }

        static void ShowGame()
        {
            _gamePath.Text = _game ?? "Red Dead Redemption 2 wasn't found on this PC.";
            _changeGame.Content = _game == null ? "Find RDR2.exe" : "Change";
        }

        // Which version is in the game folder: the release whose mod file it is, else what the mod's log says.
        // 'then' runs once that is known.
        static void Refresh(Action then = null)
        {
            string game = _game;
            var all = _all;
            Task.Run(() =>
            {
                Release found = null;
                string name = null;
                int protocol = 0;
                bool there = game != null && Switcher.Installed(game);
                try
                {
                    if (there)
                    {
                        string dll = Path.Combine(game, "RDR2Coop", "RDR2Coop.dll"), log = Path.Combine(game, "scripts", "RDR2Coop.log");
                        if (File.Exists(dll)) found = Releases.Installed(all, GameFiles.Sha256(dll));
                        if (found != null) { name = found.Version; protocol = Fetch.Protocol(found); }
                        else if (File.Exists(log)) Releases.InLog(ReadShared(log), out name, out protocol);
                    }
                }
                catch (Exception) { }   // a file we can't read: shown as not known
                Ui(() =>
                {
                    if (game != _game) return;   // another folder was picked meanwhile
                    _installed = found; _installedName = name; _installedProtocol = protocol;
                    _installedVersion.Text = !there ? "Not installed" : name ?? "Unknown version";
                    _installedNote.Text = !there ? (game == null ? "" : "Run RDR2CoopSetup.exe first: it sets the mod up in this game.")
                                        : found != null ? (found.Beta ? "beta" : "stable") + (protocol > 0 ? " · protocol " + protocol : "")
                                        : name != null ? "as the mod's log says (not one of the releases, or updated since)"
                                        : "not one of the releases";
                    ShowList();
                    then?.Invoke();
                });
            });
        }

        // The log may be open in the game or an editor.
        static string ReadShared(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(f)) return r.ReadToEnd();
        }

        // ------------------------------------------------------------ the list
        static void LoadList()
        {
            _listNote.Text = "Looking for versions...";
            _listNote.Visibility = Visibility.Visible;
            Task.Run(() =>
            {
                try
                {
                    var pages = Fetch.ReleasePages(out bool kept);
                    var list = Releases.Parse(pages);
                    Ui(() =>
                    {
                        _all = list;
                        if (kept) Say("GitHub can't be reached: this is the list from last time.", false);
                        // --switch: once the installed version is known, so "Before this" can name it afterwards.
                        Refresh(() =>
                        {
                            var r = _all.FirstOrDefault(x => x.Version == _wanted);
                            _wanted = null;
                            if (r != null) { Pick(r.Version); Switch(r); }
                        });
                    });
                }
                catch (Exception e)
                {
                    Ui(() => { _listNote.Text = "The list of versions couldn't be fetched from GitHub (" + e.Message + "). Check your connection and start the manager again."; });
                }
            });
        }

        static void ShowList()
        {
            string keep = Picked?.Version ?? _installedName;
            var rows = _all.Where(r => r.Beta ? _showBetas.IsChecked == true : _showStable.IsChecked == true)
                           .Select(r => new Row { Release = r, Installed = _installed != null && r.Version == _installed.Version }).ToList();
            _list.ItemsSource = rows;
            if (_all.Count > 0) _listNote.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_all.Count > 0 && rows.Count == 0) _listNote.Text = "No versions of that kind.";
            _list.SelectedItem = rows.FirstOrDefault(r => r.Version == keep) ?? rows.FirstOrDefault();
            Reveal();
            ShowPrevious();
            ShowPicked();
        }

        // The picked row scrolled into sight, once the rows are laid out: asked for earlier, the list scrolls to its end instead.
        static void Reveal()
        {
            var show = _list.SelectedItem;
            if (show != null) _window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, (Action)(() => _list.ScrollIntoView(show)));
        }

        static void Pick(string version)
        {
            var r = _all.FirstOrDefault(x => x.Version == version);
            if (r == null) return;
            if (r.Beta) _showBetas.IsChecked = true; else _showStable.IsChecked = true;
            ShowList();
            _list.SelectedItem = ((List<Row>)_list.ItemsSource).FirstOrDefault(x => x.Version == version);
            Reveal();
        }

        static void ShowPicked()
        {
            var r = Picked;
            if (_busy) return;
            _needsAdmin = false;
            _pickedVersion.Text = r?.Version ?? "";
            _pickedNotes.Text = r?.Notes ?? "";
            _warning.Visibility = Visibility.Collapsed;
            _action.Visibility = r != null && _game != null && Switcher.Installed(_game) ? Visibility.Visible : Visibility.Collapsed;
            if (r == null) { _pickedSummary.Text = ""; return; }
            _pickedSummary.Text = Releases.Summary(r, 0);
            _action.Content = Releases.ButtonText(Releases.MoveTo(_installed, r));
            Task.Run(() =>
            {
                int protocol = Fetch.Protocol(r);
                Ui(() =>
                {
                    if (Picked != r || _busy) return;
                    _pickedSummary.Text = Releases.Summary(r, protocol);
                    string warn = Releases.ProtocolWarning(_installedProtocol, protocol);
                    _warning.Text = warn ?? "";
                    _warning.Visibility = warn == null ? Visibility.Collapsed : Visibility.Visible;
                });
            });
        }

        // ------------------------------------------------------------ the version before this one
        static Release PreviousRelease()
        {
            string v = _game == null ? null : Remembered("previous " + _game);
            return v == null || v == _installedName ? null : _all.FirstOrDefault(r => r.Version == v);
        }

        static void ShowPrevious()
        {
            var r = PreviousRelease();
            _previousPanel.Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
            if (r != null) _previousText.Text = "Before this: " + r.Version;
        }

        // manager.txt: "<key>=<value>" lines ("game", and "previous <game folder>").
        static string Remembered(string key)
        {
            try
            {
                foreach (var line in File.ReadAllLines(Memory))
                    if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return line.Substring(key.Length + 1);
            }
            catch (Exception) { }
            return null;
        }

        static void Remember(string key, string value)
        {
            try
            {
                var lines = File.Exists(Memory) ? File.ReadAllLines(Memory).Where(l => !l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)).ToList() : new List<string>();
                lines.Add(key + "=" + value);
                Directory.CreateDirectory(Fetch.Cache);
                File.WriteAllLines(Memory, lines);
            }
            catch (Exception) { }   // only "Go back" and the remembered folder are lost
        }

        // ------------------------------------------------------------ the switch
        static void Switch(Release target)
        {
            if (_busy) return;
            string game = _game, from = _installedName;
            if (game == null || !Switcher.Installed(game)) { Say("The mod isn't in this game folder yet: run RDR2CoopSetup.exe first.", true); return; }
            if (Process.GetProcessesByName("RDR2").Length > 0) { Say("The game is running: close it first, its files can't be changed while it runs.", true); return; }
            Busy(true);
            Task.Run(() =>
            {
                try
                {
                    string zip = Download(target);
                    Ui(() => { _progress.IsIndeterminate = true; Say("Putting " + target.Version + " in place...", false); });
                    Switcher.Install(zip, game);
                    if (from != null && from != target.Version) Remember("previous " + game, from);
                    Ui(() => { Busy(false); Say(target.Version + " is in. Your settings and save backups are as they were: start the game as usual.", false); Refresh(); ShowKept(); });
                }
                catch (UnauthorizedAccessException)
                {
                    Ui(() =>
                    {
                        Busy(false);
                        Say("Windows doesn't let this program change the game folder. Start it again as administrator to switch to " + target.Version + ".", true);
                        _needsAdmin = true;
                        _action.Content = "Restart as administrator";
                    });
                }
                catch (Exception e)
                {
                    Ui(() => { Busy(false); Say("Not switched, your version is as it was: " + e.Message, true); ShowKept(); });
                }
            });
        }

        // The version's download, from the ones kept or from GitHub, checked against the release key either way.
        static string Download(Release r)
        {
            string zip = Path.Combine(Fetch.Versions, r.ZipName), sig = zip + ".sig";
            if (File.Exists(zip) && File.Exists(sig) && Signed(zip, sig)) return zip;
            Ui(() => Say("Downloading " + r.Version + "...", false));
            Fetch.Download(r.ZipUrl + ".sig", sig, 4096, null);   // the signature first: without one there is nothing to download for
            long last = 0;
            Fetch.Download(r.ZipUrl, zip, Fetch.MaxZipBytes, (done, total) =>
            {
                if (done - last < 262144 && done != total) return;
                last = done;
                Ui(() =>
                {
                    _progress.IsIndeterminate = total <= 0;
                    if (total > 0) _progress.Value = (double)done / total;
                    Say("Downloading " + r.Version + ": " + done / 1048576 + (total > 0 ? " of " + total / 1048576 : "") + " MB", false);
                });
            });
            Ui(() => { _progress.IsIndeterminate = true; Say("Checking the download...", false); });
            if (Signed(zip, sig)) return zip;
            File.Delete(zip);
            File.Delete(sig);
            throw new IOException("the download isn't signed with the mod's release key, so it was thrown away.");
        }

        static bool Signed(string zip, string sig) => UpdateCheck.Verify(File.ReadAllBytes(zip), File.ReadAllBytes(sig), UpdateCheck.ReleaseKey);

        // The game folder is under Program Files or otherwise not ours to write: the same switch, with the rights.
        static void AsAdministrator()
        {
            var r = Picked;
            if (r == null || _game == null) return;
            try
            {
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location)
                {
                    Arguments = "--switch \"" + r.Version + "\" --game \"" + _game.TrimEnd('\\', '/') + "\"",
                    Verb = "runas",
                    UseShellExecute = true,
                });
                _window.Close();
            }
            catch (System.ComponentModel.Win32Exception) { Say("Without administrator rights the game folder can't be changed.", true); }   // "No" at Windows' question
        }

        // ------------------------------------------------------------ small things
        static void Busy(bool busy)
        {
            _busy = busy;
            _action.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
            _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _progress.IsIndeterminate = busy;
            _progress.Value = 0;
            _list.Opacity = busy ? 0.45 : 1;
            _list.IsEnabled = _changeGame.IsEnabled = _goBack.IsEnabled = _clearKept.IsEnabled = _showStable.IsEnabled = _showBetas.IsEnabled = !busy;
            if (busy) _warning.Visibility = Visibility.Collapsed;
        }

        static void Say(string text, bool wrong)
        {
            _status.Text = text;
            _status.Foreground = (Brush)_window.FindResource(wrong ? "Danger" : "Muted");
        }

        static void ShowKept()
        {
            Fetch.Kept(out int count, out long bytes);
            _keptText.Text = count == 0 ? "No downloads kept." : "Downloads kept: " + count + (count == 1 ? " version, " : " versions, ") + (bytes + 524288) / 1048576 + " MB";
            _clearKept.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        static void Ui(Action act) => _window.Dispatcher.BeginInvoke(act);
    }
}
