// Shared slow motion ([Gameplay] SharedSlowMotion, 2 Dec 2026; replaces beta 8.5's NoSlowMotion, which couldn't
// stop Dead Eye): when any player's game slows down (Dead Eye, the weapon wheel...), every player's game slows to the
// same pace. Our own slow motion is sent to everyone while it lasts; the slowest partner's pace is set here every
// frame. A pace we set for a partner is never sent on (that would keep everyone slow for ever), and a partner's
// pace lapses after SlowMoShare.ExpireMs without a refresh. Not in story cutscenes, under the pause menu or on a
// loading screen. Every start and end is logged (desync hunting). Logic: src/Net/SlowMoShare.cs.
// The pause's extras ([Gameplay] PauseExtras; who we wait for: src/Net/PauseWait.cs): our pause is still said while
// the pause menu stops our tick (ServerLink.StallNotice); one pause holds the others PauseLimitMinutes at most; a
// player who leaves while paused lets everyone play at once; the co-op menu has "Play on" and "Pause / Resume
// everyone"; while held, a downed player's timers wait and a paused player's area stays theirs (CoopScript).
using System.Drawing;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SlowMo
    {
        public static bool On = true;
        public static bool HostPause = true;   // [Gameplay] HostPauseForAll (Takeo's idea, 2 Dec 2026; any player's since 0.9.1-beta.1): a pause menu pauses every game
        public static bool Extras = true;       // [Gameplay] PauseExtras (from the community build's group pause)
        public static int LimitMinutes = 5;     // [Gameplay] PauseLimitMinutes: the longest one pause holds the others
        public static bool MenuOpen;            // the co-op menu is up: the pause line would sit on it
        public static string MenuKeys = "F10 twice";   // how the co-op menu opens, for the pause line
        const int PauseEveryMs = 1000;
        static readonly PauseWait _wait = new PauseWait();   // who pauses us ("1" every second, lapses after 3 s)
        static readonly System.Collections.Generic.Dictionary<byte, string> _pauserNames = new System.Collections.Generic.Dictionary<byte, string>();   // said after they've left
        static readonly byte[] _pausedPacket = Protocol.NoticePacket(new NoticeMsg { Kind = NoticeKind.Pause, Text = "1" }, Protocol.Broadcast);
        static long _pauseSentAt, _lastPauseTick = -1;
        static bool _pauseSent, _pausedByHost;
        static string _pauseLine = "";

        // How long our game was held still this tick (extras: a downed player's bleed-out waits that long too).
        public static long HeldMs { get; private set; }
        // Our game is held still by someone's pause (extras: the down get-up timer waits meanwhile).
        public static bool Holds => Extras && _pausedByHost;
        // We wait for this player's pause (extras: their silence isn't "away", so their area stays theirs).
        public static bool Waits(byte id) => Extras && HostPause && _wait.Holds(id);
        const float DeadEyeScale = 0.35f;   // shortcut: Dead Eye's pace when our frame times can't show it; tune from logs
        const int MaxLogged = 400;
        static readonly SlowMoShare _share = new SlowMoShare();
        static readonly SlowDetector _detect = new SlowDetector();
        static float _sent = 1f, _applied = 1f;
        static long _sentAt;
        static byte _from;
        static int _logged;
        static bool _said;

        static void Log(string s) { if (_logged++ < MaxLogged) CoopScript.Log("slow motion: " + s); }

        public static void OnNotice(byte from, string text, long now) { if (On) _share.OnNotice(from, text, now); }

        // A player's "1" while their pause menu is open (every second), "0" when it closes.
        public static void OnPause(byte from, string text, ServerLink link, long now)
        {
            if (!HostPause || from == link.MyId) return;
            bool paused = (text ?? "").StartsWith("1");
            if (paused) _pauserNames[from] = from == link.HostId ? "The host" : link.NameOf(from);
            _wait.OnPause(from, paused, now);
        }

        // The co-op menu's row (extras): play on without a paused player, or pause / resume everyone ourselves.
        public static string MenuLabel(ServerLink link)
        {
            if (!Extras || !HostPause || link == null || link.State != LinkState.Connected || link.Roster.Count < 2) return null;
            var ids = _wait.Pausers;
            if (ids.Count > 0) return "Play on (don't wait for " + Names(ids, true) + ")";
            return _wait.Holding ? "Resume everyone" : "Pause everyone";
        }

        public static void MenuAct(ServerLink link, long now)
        {
            if (MenuLabel(link) == null) return;
            if (_wait.Pausers.Count > 0) { _wait.PlayOn(); return; }   // told next tick
            if (_wait.Holding) { _wait.StopHold(); Log("we resumed everyone (co-op menu)"); }
            else { _wait.StartHold(now); Log("we paused everyone (co-op menu)"); }
        }

        public static string MenuHelp => _wait.Pausers.Count > 0
            ? "Stop waiting for the paused player: your game runs again. Their next pause holds you again."
            : $"Pauses every player's game (yours too) without the pause menu, until you pick Resume everyone ({LimitMinutes} min at most).";

        public static void Tick(ServerLink link, long now)
        {
            if (HostPause) Pause(link, now);
            else
            {
                link.StallNotice = null;
                if (_pausedByHost) { _pausedByHost = false; _wait.Clear(); MISC.SET_TIME_SCALE(1f); _applied = 1f; Log("pause for all switched off: ours runs again"); }   // switched off while held
            }
            if (_pausedByHost) return;   // nothing else sets the pace while the host has us paused
            if (!On) return;
            if (!_said) { _said = true; CoopScript.Log("slow motion: shared: Dead Eye, the weapon wheel and the like slow every player's game ([Gameplay] SharedSlowMotion=No turns it off)"); }
            bool connected = link.State == LinkState.Connected && link.Roster.Count > 1;
            bool quiet = Cutscenes.Playing || MissionProbe.InMissionScene || HUD.IS_PAUSE_MENU_ACTIVE() || DLC.GET_IS_LOADING_SCREEN_ACTIVE();

            // Ours: measured only while we don't run at a partner's pace.
            float mine = 1f;
            bool deadEye = false;
            if (connected && !quiet)
            {
                deadEye = Game.Player.IsInDeadEye;
                if (_applied < 1f) _detect.Reset();
                else mine = _detect.Frame(MISC.GET_SYSTEM_TIME_STEP(), MISC.GET_FRAME_TIME());
                if (deadEye && mine >= 1f) mine = DeadEyeScale;
            }
            else _detect.Reset();
            if (mine < 1f && (_sent >= 1f || now - _sentAt >= SlowMoShare.ResendMs || System.Math.Abs(mine - _sent) > 0.05f))
            {
                if (_sent >= 1f) Log($"ours started, x{mine:0.00}{(deadEye ? " (Dead Eye)" : "")}, sent to everyone");
                link.SendNotice(Protocol.Broadcast, NoticeKind.SlowMo, SlowMoShare.Format(mine));
                _sent = mine; _sentAt = now;
            }
            else if (mine >= 1f && _sent < 1f)
            {
                Log("ours ended");
                link.SendNotice(Protocol.Broadcast, NoticeKind.SlowMo, SlowMoShare.Format(1f));
                _sent = 1f;
            }

            // Theirs: the slowest partner's pace, unless we're slow ourselves.
            byte who = 0;
            float target = connected && !quiet && mine >= 1f ? _share.Target(now, out who) : 1f;
            if (target < 1f)
            {
                if (_applied >= 1f || who != _from) Log($"{link.NameOf(who)}'s game is slow, ours follows at x{target:0.00}");
                MISC.SET_TIME_SCALE(target);
                _applied = target; _from = who;
            }
            else if (_applied < 1f)
            {
                Log($"{link.NameOf(_from)}'s slow motion over, ours back to normal");
                MISC.SET_TIME_SCALE(1f);
                _applied = 1f; _from = 0;
            }
        }

        static void Pause(ServerLink link, long now)
        {
            long dt = _lastPauseTick < 0 ? 0 : System.Math.Max(0, System.Math.Min(now - _lastPauseTick, 1000));
            _lastPauseTick = now;
            HeldMs = 0;
            _wait.LimitMs = Extras ? LimitMinutes * 60000 : int.MaxValue;
            if (!Extras) _wait.StopHold();
            bool connected = link.State == LinkState.Connected && link.Roster.Count > 1;
            bool menu = HUD.IS_PAUSE_MENU_ACTIVE();
            if (connected)
            {
                // Extras: if our tick stops after this one (the pause menu, the map, alt-tab), the receiver says "1" for
                // us; not over a loading screen or a fade (a load isn't a pause). Back, we say "0" (or "1" again).
                link.StallNotice = Extras && !(DLC.GET_IS_LOADING_SCREEN_ACTIVE() || CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT() || HostWorld.Swapping) ? _pausedPacket : null;
                if (link.TakeStallSaid())
                {
                    if (!_pauseSent) Log("our game stopped (pause menu, map or alt-tab): every player's game paused meanwhile");
                    _pauseSent = true;
                    _pauseSentAt = now - PauseEveryMs;   // still paused: say so again at once
                }
                bool paused = menu || _wait.Holding;
                if (paused && (!_pauseSent || now - _pauseSentAt >= PauseEveryMs))
                {
                    if (!_pauseSent) Log("we paused: every player's game pauses");
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Pause, "1");
                    _pauseSent = true; _pauseSentAt = now;
                }
                else if (!paused && _pauseSent) { Log("we're back: every game runs again"); link.SendNotice(Protocol.Broadcast, NoticeKind.Pause, "0"); _pauseSent = false; }
            }
            else { _pauseSent = false; _wait.Clear(); link.StallNotice = null; }

            System.Collections.Generic.ICollection<byte> here = null;
            if (connected && Extras) { here = new System.Collections.Generic.HashSet<byte>(); foreach (var p in link.Roster) if (p.Id != link.MyId) here.Add(p.Id); }
            _wait.Tick(here, now);   // no word for 3 s (left, crashed): stops pausing us
            foreach (var ev in _wait.TakeNotes()) Tell(ev);
            var ids = _wait.Pausers;
            bool pause = connected && (ids.Count > 0 || _wait.Holding) && !menu;
            if (pause)
            {
                if (!_pausedByHost) Log(ids.Count > 0 ? "a player paused the game: ours pauses too" : "we paused everyone (co-op menu): ours holds too");
                _pauseLine = ids.Count > 0 ? Names(ids) + " paused the game" : "You paused the game for everyone";
                _pausedByHost = true;
                if (Extras) HeldMs = dt;
                MISC.SET_TIME_SCALE(0f);
                if (!(Extras && MenuOpen))
                {
                    Ui.Text(_pauseLine, 0.5f - _pauseLine.Length * 0.00875f * 0.55f, 0.45f, 0.55f, Color.FromArgb(255, 235, 225, 200));
                    if (Extras)
                    {
                        long left = _wait.LeftMs(now);
                        string more = (ids.Count > 0 ? "Play on: co-op menu (" + MenuKeys + ")" : "Resume everyone: co-op menu (" + MenuKeys + ")")
                                      + $". By itself in {left / 60000}:{left / 1000 % 60:00}.";
                        Ui.Text(more, 0.5f - more.Length * 0.00875f * 0.4f, 0.49f, 0.4f, Color.FromArgb(220, 200, 190, 170));
                    }
                }
            }
            else if (_pausedByHost)
            {
                Log("everyone's back: ours runs again");
                _pausedByHost = false;
                MISC.SET_TIME_SCALE(1f);
                _applied = 1f;
            }
        }

        // A pause the extras changed, told to the player (a quiet lapse only in the log, as before).
        static void Tell(PauseEvent ev)
        {
            string who = _pauserNames.TryGetValue(ev.Id, out var n) ? n : "A player";
            string line;
            switch (ev.Note)
            {
                case PauseNote.Lapsed: Log("no word from a pausing player for 3 s"); return;
                case PauseNote.Left: line = $"{who} left while paused: play goes on"; break;
                case PauseNote.TimedOut: line = $"{who} has been paused for {LimitMinutes} min: play goes on without them"; break;
                case PauseNote.PlayOn: line = $"playing on without waiting for {Mid(who)}"; break;
                default: line = $"your pause for everyone ran out after {LimitMinutes} min: play goes on"; break;
            }
            Log(line);
            CoopScript.Say("Co-op: " + line);
        }

        static string Mid(string name) => name == "The host" ? "the host" : name == "A player" ? "a player" : name;   // within a sentence

        static string Names(System.Collections.Generic.List<byte> ids, bool mid = false)
        {
            var names = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(ids, (id, i) => _pauserNames.TryGetValue(id, out var n) ? (mid || i > 0 ? Mid(n) : n) : (mid || i > 0 ? "a player" : "A player")));
            return names.Count == 1 ? names[0] : string.Join(", ", System.Linq.Enumerable.Take(names, names.Count - 1)) + " and " + names[names.Count - 1];
        }
    }
}
