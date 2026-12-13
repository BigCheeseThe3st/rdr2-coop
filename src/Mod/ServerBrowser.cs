// The in-game server browser (the status key twice, F10 F10, by default): co-op servers on this network
// and rooms listed online, picked with the arrow keys; Enter asks for the
// room's password with the game's own keyboard. Searching runs on a
// background thread; drawing and the keyboard run from the game's tick. F narrows the list to
// names containing what you type (the author: "let's add a search box for the server browser").
// Features add their own rows (0.9.0): ServerBrowser.Extras, one MenuExtra each, registered in CoopScript.Start;
// a row whose label comes back null is hidden for now (e.g. "Join the poker table" when there is none).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    // A null label hides a row. Switches and values with a change action can be edited in place.
    sealed class MenuExtra
    {
        public const string PlayTogether = "Play together", More = "More", Settings = "Settings", Character = "Character";
        public readonly Func<string> Label, Help, Value;
        public readonly Func<bool> IsOn;
        public readonly Action Act;
        public readonly Action<int> Change;
        public readonly string Section, Group;
        public readonly bool KeepOpen;

        public MenuExtra(Func<string> label, Action act, string section = PlayTogether, Func<string> help = null,
                         bool keepOpen = false, string group = null, Func<string> value = null,
                         Action<int> change = null, Func<bool> isOn = null)
        {
            Label = label; Act = act; Section = section; Help = help; Group = group; Value = value; IsOn = isOn;
            Change = isOn == null ? change : new Action<int>(_ => act());
            KeepOpen = keepOpen || Change != null;
        }
    }

    sealed class ServerBrowser
    {
        public static readonly List<MenuExtra> Extras = new List<MenuExtra>();
        public static Func<string> Status;   // one line under the title: connected or not, who's here, whose world this is
        const string Session = "Session", Games = "Games";

        enum Mode { Closed, List, Password, Search, Address }
        const int Rows = 10;
        const int KeyboardPassword = 2;   // KTEXTTYPE_PASSWORD
        const int KeyboardText = 0;       // KTEXTTYPE_DEFAULT
        const int SearchChars = 30;

        readonly string _listServer;          // empty: online list off
        readonly Func<Room, bool> _isOwn;     // our own built-in server, left out
        readonly Func<bool> _canHost;         // not running our own server: offer to
        readonly Func<string> _hostPassword;  // our own room's password, offered again
        readonly Func<string> _updateLabel;   // the update row's text, null when there is none
        readonly Action _update;
        readonly Action _stopHost;
        Mode _mode;
        // A lookup writes to its own result so a late reply cannot replace newer rows.
        sealed class Search
        {
            public volatile List<Room> Rooms = new List<Room>();
            public volatile string Note = "Searching for games...";
        }
        Search _search;
        volatile string _message;
        int _tab;
        readonly MenuCursor[] _positions = Tabs.Select(t => new MenuCursor()).ToArray();
        MenuCursor Cursor => _positions[_tab];
        string Tab => Tabs[_tab];
        readonly List<Room> _actions = new List<Room>();
        bool _returning;
        string _filter = "";
        Room _picked;
        long _keyboardSince;

        public ServerBrowser(string listServer, Func<Room, bool> isOwn, Func<bool> canHost, Func<string> hostPassword,
                             Func<string> updateLabel, Action update, Action stopHost)
        {
            _stopHost = stopHost;
            _updateLabel = updateLabel;
            _update = update;
            _listServer = listServer ?? "";
            _isOwn = isOwn;
            _canHost = canHost;
            _hostPassword = hostPassword;
        }

        public bool IsOpen => _mode != Mode.Closed;

        public void Toggle()
        {
            if (IsOpen) { Close(); return; }
            _mode = Mode.List;
            _search = null;
            Refresh();
        }

        void Close()
        {
            if (_mode == Mode.Password || _mode == Mode.Search || _mode == Mode.Address) MISC.CANCEL_ONSCREEN_KEYBOARD();
            _mode = Mode.Closed;
        }

        void Refresh()
        {
            _message = null;
            _returning = false;
            _actions.Clear();
            if (Tab == Games) { if (_search == null) LookUp(); return; }
            if (Tab == Session)
            {
                if (_updateLabel() != null) _actions.Add(new Room { Name = "Update", Update = true });
                _actions.Add(new Room { Name = "Server browser", Browse = true });
                _actions.Add(new Room { Name = "Direct join", Direct = true });
                _actions.Add(new Room { Name = "Join with copied code", Paste = true });
                _actions.Add(_canHost() ? new Room { Name = "Host a game", HostHere = true, Version = Protocol.Version, Max = 4 }
                                        : new Room { Name = "Stop hosting", StopHost = true });
            }
            if (Tab == MenuExtra.Character) OnlineWardrobe.RefreshModel();
            for (int i = 0; i < Extras.Count; i++)
            {
                var extra = Extras[i];
                if (extra.Section != (Tab == Session ? MenuExtra.PlayTogether : Tab)) continue;
                try
                {
                    string label = extra.Label();
                    if (label != null) _actions.Add(new Room { Name = label, Extra = i });
                }
                catch (Exception e) { CoopScript.Log("menu row: " + e.Message); }
            }
        }

        void LookUp()
        {
            _message = null;
            var result = _search = new Search();
            new Thread(() =>
            {
                var rooms = new List<Room>();
                string note = null;
                try { rooms.AddRange(RoomList.QueryLan(ServerLink.DefaultPort)); } catch (Exception e) { CoopScript.Log("browser LAN: " + e.Message); }
                if (_listServer.Length > 0)
                {
                    try { rooms.AddRange(RoomList.FetchOnline(_listServer).Where(r => r != null)); }
                    catch (Exception e) { note = "Online list unavailable: " + RoomList.Why(e); CoopScript.Log("browser online: " + RoomList.Why(e) + " [" + e.GetBaseException().GetType().Name + "]"); }
                }
                else note = "Online list is off (ListServer= in RDR2Coop.ini).";
                rooms = rooms.Where(r => !_isOwn(r)).ToList();
                result.Note = note ?? (rooms.Count == 0 ? "No games found. Refresh to look again." : null);
                result.Rooms = rooms;
            }) { IsBackground = true, Name = "RDR2Coop.Browser" }.Start();
        }

        // True when the key was for the browser (the game shouldn't act on it).
        public bool OnKey(Keys key)
        {
            if (_mode != Mode.List) return _mode == Mode.Password || _mode == Mode.Search || _mode == Mode.Address;
            var rows = Shown();
            if (key == Keys.Up || key == Keys.Down)
            {
                Cursor.Select(rows, Rows, key == Keys.Up ? -1 : 1);
                _message = null;
                return true;
            }
            var room = Cursor.Select(rows, Rows);
            var extra = Extra(room);
            switch (key)
            {
                case Keys.Left: case Keys.Right:
                    int step = key == Keys.Left ? -1 : 1;
                    if (extra?.Change == null) SwitchTab(step);
                    else try { extra.Change(step); } catch (Exception e) { CoopScript.Log("menu change: " + e.Message); }
                    return true;
                case Keys.Q: SwitchTab(-1); return true;
                case Keys.E: case Keys.Tab: SwitchTab(1); return true;
                case Keys.R: if (Tab == Games) LookUp(); else Refresh(); return true;
                case Keys.F:
                    _mode = Mode.Search;
                    _keyboardSince = Environment.TickCount;
                    MISC.DISPLAY_ONSCREEN_KEYBOARD(KeyboardText, "", "", "", "", "", "", SearchChars + 1);   // + 1 like ScriptHookRDR2DotNet's GetUserInput
                    return true;
                case Keys.Escape: Close(); return true;
                case Keys.Enter:
                    if (room == null) return true;
                    if (room.Browse) { OpenGames(); return true; }
                    if (room.StopHost) { Close(); _stopHost(); return true; }
                    if (room.Paste) { JoinText(CoopScript.ReadText(), true); return true; }
                    if (room.Direct)
                    {
                        _mode = Mode.Address;
                        _keyboardSince = Environment.TickCount;
                        MISC.DISPLAY_ONSCREEN_KEYBOARD(KeyboardText, "", "", "", "", "", "", 81);
                        return true;
                    }
                    if (extra != null)
                    {
                        if (!extra.KeepOpen) Close();
                        try
                        {
                            extra.Act();
                            _returning = PickList.IsOpen;
                            if (extra.KeepOpen && !_returning) room.Name = extra.Label() ?? room.Name;
                        }
                        catch (Exception e) { CoopScript.Log("menu row: " + e.Message); }
                        return true;
                    }
                    if (room.Update) { _update(); return true; }
                    if (!room.HostHere && room.Version != Protocol.Version) { _message = $"'{room.Name}' runs another co-op version (protocol {room.Version}, yours {Protocol.Version})."; return true; }
                    if (!room.HostHere && room.Players >= room.Max) { _message = $"'{room.Name}' is full."; return true; }
                    // The online list is for show (beta.38): games are joined with the host's join code.
                    if (!room.HostHere && !room.Lan) { _message = $"'{room.Name}': {JoinByCode}"; return true; }
                    _picked = room;
                    _mode = Mode.Password;
                    _keyboardSince = Environment.TickCount;
                    // Empty, never prefilled: a hidden prefilled password got typed in a second time.
                    MISC.DISPLAY_ONSCREEN_KEYBOARD(KeyboardPassword, "", "", "", "", "", "", 64);
                    return true;
            }
            return false;
        }

        const string JoinByCode = "To join, ask the host for their join code, then Direct join on the Session tab.";

        // Every tick while open. A room to join (and its password) once picked, else null.
        public Room Tick(string fallbackPassword, out string password)
        {
            password = null;
            if (_mode == Mode.List && Interlocked.Exchange(ref _codeRoom, null) is Room byCode)
            {
                if (Interlocked.Exchange(ref _codePassword, null) is string codePw) { password = codePw; _mode = Mode.Closed; return byCode; }   // the code carries it
                _picked = byCode;
                _mode = Mode.Password;
                _keyboardSince = Environment.TickCount;
                MISC.DISPLAY_ONSCREEN_KEYBOARD(KeyboardPassword, "", "", "", "", "", "", 64);
                return null;
            }
            if (_mode == Mode.List)
            {
                PAD.DISABLE_ALL_CONTROL_ACTIONS(0);
                if (Ui.MenuKey(Tab == Games) is Keys key) OnKey(key);
                if (_mode == Mode.List && !PickList.IsOpen) Draw();
                return null;
            }
            if (_mode == Mode.Search) { TickSearch(); return null; }
            if (_mode == Mode.Address) { TickAddress(); return null; }
            if (_mode != Mode.Password) return null;
            // The game's keyboard only shows built-in text as its title: ours goes above it.
            DrawLines(new List<(string, Color)>
            {
                _picked.HostHere ? ("Password for your game", Color.FromArgb(255, 200, 40, 40))
                                 : ($"Room password for '{_picked.Name}'", Color.FromArgb(255, 200, 40, 40)),
                (_picked.HostHere ? (string.IsNullOrEmpty(_hostPassword()) ? "Type one (tell your friends), then Enter (Esc goes back)"
                                                                           : "Enter keeps your saved one, or type a new one (Esc goes back)")
                                  : "Type it, then Enter to join (Esc goes back to the list)", Color.White),
            });
            int status = MISC.UPDATE_ONSCREEN_KEYBOARD();
            if (status == 1)
            {
                password = MISC.GET_ONSCREEN_KEYBOARD_RESULT() ?? "";
                _mode = Mode.Closed;
                return _picked;
            }
            if (status == 2) { _mode = Mode.List; return null; }   // cancelled
            if (status == 3 && Environment.TickCount - _keyboardSince > 1000)
            {
                // The game's keyboard didn't open: use the password from the settings file.
                CoopScript.Log("browser: on-screen keyboard unavailable, using the ini password");
                password = fallbackPassword;
                _mode = Mode.Closed;
                return _picked;
            }
            return null;
        }

        // Direct join: an address (and port) typed, then the room's password as for any game.
        void TickAddress()
        {
            DrawLines(new List<(string, Color)>
            {
                ("Direct join", Color.FromArgb(255, 200, 40, 40)),
                ("Type the host's join code (their F10 shows it, e.g. K7QX-2MRT-9PLA-B3CD) or address (86.12.34.56), then Enter (Esc goes back)", Color.White),
            });
            int status = MISC.UPDATE_ONSCREEN_KEYBOARD();
            if (status == 1)
            {
                JoinText(MISC.GET_ONSCREEN_KEYBOARD_RESULT(), false);
            }
            else if (status == 2) _mode = Mode.List;
            else if (status == 3 && Environment.TickCount - _keyboardSince > 1000) { _message = "The game's keyboard didn't open: put the address in F10 > Settings > Join by address."; _mode = Mode.List; }
        }

        // A join code or an address, typed or from the clipboard: look the code up, or ask the address's password.
        void JoinText(string typed, bool pasted)
        {
                _mode = Mode.List;
                if (RoomList.AsJoinCode(typed) is string code && _listServer.Length > 0) { LookUpCode(code); return; }
                var a = pasted ? null : RoomList.ParseAddress(typed, ServerLink.DefaultPort);   // a pasted word is not a server name
                if (a == null)
                {
                    _message = pasted ? "No join code on your clipboard: copy the host's code (e.g. K7QX-2MRT-9PLA-B3CD) first, then try again."
                                      : "That isn't an address: numbers like 86.12.34.56, or a name, optionally :port.";
                    return;
                }
                _picked = new Room { Name = a.Value.Host + (a.Value.Port == ServerLink.DefaultPort ? "" : ":" + a.Value.Port), Address = a.Value.Host,
                                     Port = a.Value.Port, Version = Protocol.Version, Max = 4 };
                _mode = Mode.Password;
                _keyboardSince = Environment.TickCount;
                MISC.DISPLAY_ONSCREEN_KEYBOARD(KeyboardPassword, "", "", "", "", "", "", 64);
        }

        // A join code to the host's address, off the game thread; Tick asks for the room's password once it's known.
        volatile Room _codeRoom;
        volatile string _codePassword;   // from the room list with the code (null: an older host, so ask for it)
        void LookUpCode(string code)
        {
            _mode = Mode.List;
            _message = $"Looking up join code {RoomList.ShowCode(code)}...";
            new Thread(() =>
            {
                try
                {
                    var (host, port, pw) = RoomList.LookUpCode(_listServer, code);
                    CoopScript.Log($"browser: join code {code} is a game on port {port}" + (pw == null ? " (no password with it: asking)" : ""));
                    _message = null;
                    _codePassword = pw;
                    _codeRoom = new Room { Name = "join code " + RoomList.ShowCode(code), Address = host, Port = port, Version = Protocol.Version, Max = 4 };
                }
                catch (Exception e) { _message = $"Join code {code}: " + RoomList.Why(e); CoopScript.Log("browser: join code " + code + ": " + RoomList.Why(e)); }
            }) { IsBackground = true, Name = "RDR2Coop.Code" }.Start();
        }

        // The search keyboard: what's typed becomes the filter (empty shows everything again).
        void TickSearch()
        {
            DrawLines(new List<(string, Color)>
            {
                ("Find a game by name", Color.FromArgb(255, 200, 40, 40)),
                ("Type part of its name, then Enter (empty shows all; Esc goes back)", Color.White),
            });
            int status = MISC.UPDATE_ONSCREEN_KEYBOARD();
            if (status == 1)
            {
                _filter = RoomList.CleanSearch(MISC.GET_ONSCREEN_KEYBOARD_RESULT(), SearchChars);
                OpenGames();
                _mode = Mode.List;
            }
            else if (status == 2) _mode = Mode.List;   // cancelled: the filter stays as it was
            else if (status == 3 && Environment.TickCount - _keyboardSince > 1000) { _message = "The game's keyboard didn't open."; _mode = Mode.List; }
        }

        static readonly string[] Tabs = { Session, MenuExtra.Character, Games, MenuExtra.Settings, MenuExtra.More };
        static MenuExtra Extra(Room r) => r != null && r.Extra >= 0 && r.Extra < Extras.Count ? Extras[r.Extra] : null;

        List<Room> Shown()
        {
            // Model changes land on a later tick. Rebuild the visible categories once they do.
            if (_returning || (Tab == MenuExtra.Character && OnlineWardrobe.RefreshModel())) Refresh();
            return Tab == Games ? RoomList.Filter(_search.Rooms, _filter) : _actions;
        }

        void OpenGames() { _tab = Array.IndexOf(Tabs, Games); Refresh(); }
        void SwitchTab(int by) { _tab = MenuValue.Cycle(_tab, by, Tabs.Length); Refresh(); }

        // Leave the centre of the screen clear for the live character preview.
        const float X0 = 110f, Y0 = 56f, W = 1060f, H = 608f, Pad = 30f, RowH = 32f;
        static readonly Color Cream = Color.FromArgb(255, 237, 233, 223), Text = Color.FromArgb(255, 220, 216, 206),
                              Dim = Color.FromArgb(255, 176, 170, 159), Red = Color.FromArgb(255, 186, 34, 31),
                              Back = Color.FromArgb(238, 10, 9, 8), Ink = Color.FromArgb(248, 8, 7, 6),
                              Glass = Color.FromArgb(155, 10, 9, 8), Chosen = Color.FromArgb(220, 58, 55, 50),
                              RuleC = Color.FromArgb(255, 95, 90, 83);
        const string InkDict = "pausemenu_textures", InkTexture = "menu_ink_large1";

        // Approximate widths on the game's 1280x720 grid, as for the tab strip.
        static float Width(string text, float scale) => text.Length * scale * (Visuals.GameFont ? 22f : 25f);

        static void Right(string text, float x, float y, float scale, Color color) =>
            Ui.TextAt(text, x - Width(text, scale), y, scale, color, Ui.BodyFont);

        static void Panel(float x, float width, float height)
        {
            bool ink = Ui.Sprite(InkDict, InkTexture, x - 24f, Y0 - 16f, width + 48f, height + 32f, Ink);
            Ui.Box(x, Y0, width, height, ink ? Glass : Back);
        }

        void Draw()
        {
            Ui.Centered(true);
            try { DrawList(); } finally { Ui.Centered(false); }
        }

        void DrawList()
        {
            var rows = Shown();
            Room selected = Cursor.Select(rows, Rows);
            bool preview = Tab == MenuExtra.Character;
            if (preview) CharacterCam.Want(selected?.Name);
            float x = preview ? 58f : X0 + Pad, w = preview ? 504f : W - 2 * Pad;
            float height = preview ? Math.Min(H, 252f + rows.Count * RowH) : H;
            Panel(x - Pad, w + 2 * Pad, height);
            bool pad = !PAD.IS_USING_KEYBOARD_AND_MOUSE(0);
            if (!preview)
            {
                Ui.TextAt("RDR2 Co-op", x, Y0 + 12f, 0.76f, Cream, Ui.TitleFont);
                string status = null;
                try { status = Status?.Invoke(); } catch (Exception e) { CoopScript.Log("menu status: " + e.Message); }
                Ui.TextAt(MenuValue.Fit(status, 122), x, Y0 + 60f, 0.29f, Dim, Ui.BodyFont);
            }
            float tx = preview ? x : x + w - 550f, ty = Y0 + 22f;
            float slot = (x + w - tx) / Tabs.Length;
            for (int i = 0; i < Tabs.Length; i++, tx += slot)
            {
                Ui.TextAt(Tabs[i], tx, ty, 0.38f, i == _tab ? Cream : Dim, Ui.TitleFont);
                if (i == _tab) Ui.Box(tx, ty + 30f, Width(Tabs[i], 0.38f), 3f, Red);
            }
            float top = Y0 + (preview ? 66f : 92f);
            Ui.Box(x, top, w, 1f, RuleC);
            float y = top + 12f;
            if (Tab == Games && _filter.Length > 0)
            {
                Ui.TextAt($"Filter   {_filter}    ({(pad ? "X" : "F")} to change or clear)", x + 12f, y, 0.3f, Cream, Ui.BodyFont);
                y += RowH;
            }
            string note = _message ?? (Tab == Games ? _search.Note : null);
            if (rows.Count == 0 && note == null) note = _filter.Length > 0 && Tab == Games ? "No games match this filter." : "Nothing here yet.";
            if (note != null)
            {
                Ui.TextAt(MenuValue.Fit(note, 115), x + 12f, y, 0.30f, Dim, Ui.BodyFont);
                y += RowH;
            }
            string group = null;
            int first = Cursor.First, last = Math.Min(rows.Count, first + Rows);
            for (int i = first; i < last; i++)
            {
                var row = rows[i];
                string heading = Extra(row)?.Group;
                if (heading != null && heading != group)
                {
                    group = heading;
                    Ui.TextAt(group == "Coop" ? "CO-OP" : group.ToUpperInvariant(), x + 12f, y - 3f, 0.28f, Dim, Ui.TitleFont);
                    y += 25f;
                }
                Row(row, i == Cursor.Index, x, y, w);
                y += RowH;
            }
            if (rows.Count > Rows)
            {
                Ui.Box(x + w + 8f, top + 12f, 3f, 380f, RuleC);
                Ui.Box(x + w + 8f, top + 12f + 380f * first / rows.Count, 3f, 380f * Rows / rows.Count, Cream);
            }

            float fy = Y0 + height - 46f;
            Ui.Box(x, fy - 57f, w, 1f, RuleC);
            if (selected != null)
            {
                string help = Details(selected);
                Ui.TextAt(help, x, fy - 47f, 0.30f, Text, Ui.BodyFont);
            }
            Ui.Box(x, fy - 14f, w, 1f, RuleC);
            // Key caps pair each binding with its action. Only editable rows offer Change.
            float pen = x;
            void Hint(string key, string action)
            {
                float scale = preview ? 0.25f : 0.30f;
                float cap = Math.Max(24f, Width(key, scale) + 12f);
                Ui.Box(pen, fy, cap, 24f, Cream);
                Ui.TextAt(key, pen + 6f, fy + 2f, scale, Back, Ui.TitleFont);
                pen += cap + 6f;
                Ui.TextAt(action, pen, fy + 1f, scale, Text, Ui.BodyFont);
                pen += Width(action, scale) + (preview ? 11f : 22f);
            }
            Hint("Up/Down", "Move");
            if (Extra(selected)?.Change != null) Hint("Left/Right", "Change");
            Hint(pad ? "A" : "Enter", "Select");
            Hint(pad ? "LB/RB" : "Q/E", "Tabs");
            if (Tab == Games) { Hint(pad ? "X" : "F", "Find"); Hint(pad ? "Y" : "R", "Refresh"); }
            Hint(pad ? "B" : "Esc", "Back");
            if (!preview) Right(BuildInfo.Version, x + w, fy + 2f, 0.28f, Dim);
        }

        static string Details(Room r)
        {
            if (r.Update) return "Install the signed update and keep your settings. Press Insert to load it.";
            if (r.HostHere) return "Start a game in your world. Share the join code with friends.";
            if (r.Browse) return "See games on your home network and online. Press F to search by name.";
            if (r.Direct) return "Enter the host's join code or address. Joining by address also needs the password.";
            if (r.Paste) return "Use the host's join code from your clipboard.";
            if (r.StopHost) return "Disconnect everyone and play solo. Hosting resumes the next time the game starts.";
            if (r.Extra >= 0)
            {
                try { return Extra(r).Help?.Invoke(); } catch (Exception e) { CoopScript.Log("menu help: " + e.Message); return null; }
            }
            if (r.Version != Protocol.Version) return $"Different co-op versions. This game uses protocol {r.Version} and yours uses {Protocol.Version}.";
            if (r.Players >= r.Max) return "This game is full.";
            return r.Lan ? "Join this local game with the host's password." : JoinByCode;
        }

        void Row(Room r, bool chosen, float x, float y, float w)
        {
            if (chosen) { Ui.Box(x, y - 4f, w, RowH - 2f, Chosen); Ui.Box(x, y - 4f, 4f, RowH - 2f, Red); }
            var extra = Extra(r);
            var color = chosen ? Cream : Text;
            string label = r.Update ? _updateLabel() ?? "Updated. Press Insert to load." : r.Name;
            float right = x + w - 16f;
            if (Tab == Games)
            {
                string state = r.Version != Protocol.Version ? "Other version" : r.Players >= r.Max ? "Full" : r.Lan ? "Local" : "Online";
                Right($"{r.Players}/{r.Max}", right - 150f, y, 0.32f, color);
                Right(state, right, y, 0.32f, Dim);
                if (!chosen && (r.Version != Protocol.Version || r.Players >= r.Max)) color = Dim;
                label = MenuValue.Fit(label, 65);
            }
            else if (extra?.IsOn != null)
            {
                bool on = extra.IsOn();
                Right(on ? "On" : "Off", right - 56f, y, 0.33f, on || chosen ? Cream : Dim);
                Ui.Box(right - 44f, y + 1f, 44f, 20f, on ? Red : RuleC);
                Ui.Box(right - (on ? 19f : 41f), y + 4f, 16f, 14f, Cream);
            }
            else if (extra?.Value != null)
            {
                string value = MenuValue.Fit(extra.Value(), Tab == MenuExtra.Character ? 29 : 48);
                Right(value, right, y, 0.33f, chosen ? Cream : Dim);
            }
            Ui.TextAt(label, x + 14f, y, 0.34f, color, Ui.BodyFont);
        }

        // The password and search screens: the same frame, a title and a line or two.
        void DrawLines(List<(string text, Color color)> lines)
        {
            Ui.Centered(true);
            try
            {
                float h = 120f + lines.Count * 30f;
                Panel(X0, W, h);
                Ui.TextAt("RDR2 Co-op", X0 + Pad, Y0 + 14f, 0.80f, Cream, Ui.TitleFont);
                for (int i = 0; i < lines.Count; i++)
                    Ui.TextAt(lines[i].text, X0 + Pad, Y0 + 70f + i * 32f, i == 0 ? 0.44f : 0.32f, i == 0 ? Cream : Text, i == 0 ? Ui.TitleFont : Ui.BodyFont);
            }
            finally { Ui.Centered(false); }
        }
    }
}
