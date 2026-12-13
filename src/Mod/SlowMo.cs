// Shared slow motion ([Gameplay] SharedSlowMotion, 2 Dec 2026; replaces beta 8.5's NoSlowMotion, which couldn't
// stop Dead Eye): when any player's game slows down (Dead Eye, the weapon wheel...), every player's game slows to the
// same pace. Our own slow motion is sent to everyone while it lasts; the slowest partner's pace is set here every
// frame. A pace we set for a partner is never sent on (that would keep everyone slow for ever), and a partner's
// pace lapses after SlowMoShare.ExpireMs without a refresh. Not in story cutscenes, under the pause menu or on a
// loading screen. Every start and end is logged (desync hunting). Logic: src/Net/SlowMoShare.cs.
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
        const int PauseEveryMs = 1000, PauseLapseMs = 3000;
        static volatile bool _photoSent;   // the pause we last sent was photo mode (read by the stall timer)
        static readonly System.Collections.Generic.Dictionary<byte, long> _pausedAt = new System.Collections.Generic.Dictionary<byte, long>();   // player -> their last "1"
        static long _pauseSentAt;
        static volatile bool _pauseSent; static bool _pausedByHost;   // _pauseSent: read by the stall timer too
        static string _pauseLine = "";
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

        // Everyone's or no one's (the author, 7 Dec 2026: "it should either be all players slowmo, or none (no matter which
        // player triggers it)"): the host's SharedSlowMotion rules every game, sent as "rule 1" / "rule 0" every few
        // seconds (older versions read that as a bad pace and ignore it). Our own setting rules until the host's arrives.
        const int RuleEveryMs = 3000, RuleLapseMs = 10000;
        static int _hostRule = -1;
        static long _ruleAt, _ruleSentAt;
        static bool _everyoneWas = true;
        static int _stillSlowLogged;

        public static void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if ((text ?? "").StartsWith("rule "))
            {
                if (from != link.HostId) return;
                int rule = text.EndsWith("1") ? 1 : 0;
                if (rule != _hostRule) Log($"the host's rule: slow motion is {(rule == 1 ? "everyone's" : "no one's")}");
                _hostRule = rule; _ruleAt = now;
                return;
            }
            _share.OnNotice(from, text, now);
        }

        static bool Everyone(ServerLink link, long now) => link.IAmHost || _hostRule < 0 || now - _ruleAt > RuleLapseMs ? On : _hostRule == 1;

        // No one's: the menu slow-down (weapon wheel, satchel) is switched off and the pace held at 1 (beta.8.5's way),
        // and Dead Eye is switched off (the author, 7 Dec: the pace can't stop Dead Eye's slow motion, so no one has it). It
        // comes back when the rule turns to everyone's, we leave the session or the mod stops. The log says when the game
        // still runs slow (a few times).
        static bool _deadEyeOff;

        static void DeadEye(bool off)
        {
            if (off == _deadEyeOff) return;
            _deadEyeOff = off;
            PLAYER._SPECIAL_ABILITY_SET_DISABLED(PLAYER.PLAYER_ID(), off);
            Log(off ? "Dead Eye switched off (no one's slow motion)" : "Dead Eye back");
        }

        // Dead Eye started although it's switched off: empty the meter so the game ends it. Not in story missions
        // (some make the player use Dead Eye and would wait for ever). Logged every 20th time with the meter values.
        static int _deadEyeEnded, _deadEyeLeft;

        static void EndDeadEye(int me)
        {
            if (MissionProbe.StoryMission)
            {
                if (_deadEyeLeft++ % 20 == 0) Log($"Dead Eye running in a story mission: left alone ({_deadEyeLeft}x)");
                return;
            }
            float before = PLAYER._GET_PLAYER_DEAD_EYE(me);
            PLAYER._SPECIAL_ABILITY_DRAIN_BY_AMOUNT(me, before + 100f, 0);
            if (_deadEyeEnded++ % 20 == 0)
                Log($"Dead Eye started anyway (no one's slow motion): meter {before:0} -> {PLAYER._GET_PLAYER_DEAD_EYE(me):0} to end it ({_deadEyeEnded}x)");
        }

        public static void Stop() { _stallLink = null; _stallTimer?.Dispose(); _stallTimer = null; if (_deadEyeOff) { _deadEyeOff = false; PLAYER._SPECIAL_ABILITY_SET_DISABLED(PLAYER.PLAYER_ID(), false); } }

        static void NoOne(bool quiet)
        {
            DeadEye(true);
            int me = PLAYER.PLAYER_ID();
            PLAYER._SPECIAL_ABILITY_SET_DISABLED(me, true);   // every frame: beta.15 logs show Dead Eye running minutes after a single switch-off
            if (quiet) return;
            if (Game.Player.IsInDeadEye) EndDeadEye(me);
            HUD._DISABLE_REDUCED_MENU_TIME_SCALE();
            MISC.SET_TIME_SCALE(1f);
            float real = MISC.GET_SYSTEM_TIME_STEP(), game = MISC.GET_FRAME_TIME();
            if (real > 0.0005f && real <= SlowDetector.MaxRealStep && game / real < SlowDetector.SlowBelow && _stillSlowLogged < 6)
            { _stillSlowLogged++; Log($"no one's slow motion, but ours still runs at x{game / real:0.00}{(Game.Player.IsInDeadEye ? " (Dead Eye)" : "")}"); }
        }

        // A player's "1" while their pause menu is open (every second), "0" when it closes; "1 photo" in photo mode
        // (a suggestion in #suggestions, 7 Dec 2026: "One pauses, the game should stop for everyone, good for photomode").
        static readonly System.Collections.Generic.HashSet<byte> _photo = new System.Collections.Generic.HashSet<byte>();

        public static void OnPause(byte from, string text, ServerLink link, long now)
        {
            if (!HostPause || from == link.MyId) return;
            if ((text ?? "").StartsWith("1")) { _pausedAt[from] = now; if (text.EndsWith("photo")) _photo.Add(from); else _photo.Remove(from); }
            else { _pausedAt.Remove(from); _photo.Remove(from); }
        }

        // Photo mode runs as its own script, the way the pause menu's script checks for it.
        static uint _photoScript;
        static bool InPhotoMode()
        {
            if (_photoScript == 0) _photoScript = MISC.GET_HASH_KEY("camera_photomode");   // on the game's thread, at first use
            return SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(_photoScript) > 0;
        }

        public static void Tick(ServerLink link, long now)
        {
            if (HostPause) Pause(link, now);
            if (_pausedByHost) return;   // nothing else sets the pace while the host has us paused
            bool connected = link.State == LinkState.Connected && link.Roster.Count > 1;
            bool quiet = Cutscenes.Playing || MissionProbe.InMissionScene || HUD.IS_PAUSE_MENU_ACTIVE() || DLC.GET_IS_LOADING_SCREEN_ACTIVE();
            if (connected && link.IAmHost && now - _ruleSentAt >= RuleEveryMs)
            {
                link.SendNotice(Protocol.Broadcast, NoticeKind.SlowMo, On ? "rule 1" : "rule 0");
                _ruleSentAt = now;
            }
            bool everyone = Everyone(link, now);
            if (everyone != _everyoneWas) { _everyoneWas = everyone; Log(everyone ? "everyone's from now on" : "no one's from now on"); }
            if (!everyone)
            {
                if (_sent < 1f) { link.SendNotice(Protocol.Broadcast, NoticeKind.SlowMo, SlowMoShare.Format(1f)); _sent = 1f; }
                _applied = 1f; _from = 0;
                if (connected) NoOne(quiet); else DeadEye(false);
                return;
            }
            DeadEye(false);
            if (!_said) { _said = true; CoopScript.Log("slow motion: everyone's: Dead Eye, the weapon wheel and the like slow every player's game ([Gameplay] SharedSlowMotion=No: no one's)"); }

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
                if (_sent >= 1f) Log($"ours started, x{mine:0.00} ({Cause(deadEye)}), sent to everyone");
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

        // The pause menu freezes our ticks (#114): a pause key in the last tick, then a timer thread (sockets only, no
        // natives) sends "1" every second while the ticks stay stopped; the first tick back sends "0".
        // INPUT_FRONTEND_PAUSE, INPUT_FRONTEND_PAUSE_ALTERNATE, and the other ways into the same paused menu (#114, 11 Dec:
        // a pause that reached no one): INPUT_MAP (M), INPUT_OPEN_JOURNAL (J), INPUT_FRONTEND_MAP. Hashes are joaat of the names.
        static readonly uint[] PauseKeys = { 0xD82E0BD2, 0x4A903C11, 0xE31C6A41, 0xF3830D8E, 0xBB4664E4 };
        static volatile int _pressAt, _lastTickAt;
        static volatile bool _stallSent;
        static volatile ServerLink _stallLink;
        static System.Threading.Timer _stallTimer;
        static int _stallSends;

        static void StallCheck(object _)
        {
            var link = _stallLink;
            int nowTick = System.Environment.TickCount;
            // photo mode stops our ticks too once the camera moves: keep the pause going while it was on at the last tick
            bool photoStall = _pauseSent && _photoSent && nowTick - _lastTickAt >= 1000;
            if (link == null || link.State != LinkState.Connected || !(photoStall || SlowMoShare.PauseStalled(_pressAt, _lastTickAt, nowTick))) return;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Pause, photoStall ? "1 photo" : "1");
            if (!_stallSent) { _stallSent = true; _stallSends = 0; CoopScript.Log($"pause: our pause menu opened (ticks stopped {nowTick - _lastTickAt} ms after the pause key): every player's game pauses"); }
            _stallSends++;
        }

        static void Pause(ServerLink link, long now)
        {
            bool connected = link.State == LinkState.Connected && link.Roster.Count > 1;
            _lastTickAt = System.Environment.TickCount;
            if (_stallSent)
            {
                _stallSent = false; _pressAt = 0;
                if (!HUD.IS_PAUSE_MENU_ACTIVE() && !InPhotoMode()) link.SendNotice(Protocol.Broadcast, NoticeKind.Pause, "0");   // still in photo mode: the lines below keep the pause
                CoopScript.Log($"pause: our pause menu closed ({_stallSends} pause notice(s) sent while it was open): every game runs again");
            }
            _stallLink = connected ? link : null;
            if (connected)
            {
                if (_stallTimer == null) _stallTimer = new System.Threading.Timer(StallCheck, null, 500, 500);
                foreach (var k in PauseKeys)
                    if (PAD.IS_CONTROL_JUST_PRESSED(0, k) || PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, k)) { _pressAt = _lastTickAt; if (_pressAt == 0) _pressAt = 1; }
                bool photo = InPhotoMode(), paused = HUD.IS_PAUSE_MENU_ACTIVE() || photo;
                if (paused && (!_pauseSent || now - _pauseSentAt >= PauseEveryMs))
                {
                    if (!_pauseSent) Log(photo ? "we're in photo mode: every player's game pauses" : "we paused: every player's game pauses");
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Pause, photo ? "1 photo" : "1");
                    _pauseSent = true; _pauseSentAt = now; _photoSent = photo;
                }
                else if (!paused && _pauseSent) { Log("we're back: every game runs again"); link.SendNotice(Protocol.Broadcast, NoticeKind.Pause, "0"); _pauseSent = false; }
            }
            else { _pauseSent = false; _pausedAt.Clear(); }

            foreach (var gone in System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(_pausedAt, kv => now - kv.Value > PauseLapseMs)))
            {
                _pausedAt.Remove(gone.Key);   // no word for 3 s (left, crashed): stops pausing us
                Log("no word from a pausing player for 3 s");
            }
            bool pause = connected && _pausedAt.Count > 0 && !HUD.IS_PAUSE_MENU_ACTIVE() && !InPhotoMode();
            if (pause)
            {
                if (!_pausedByHost)
                {
                    byte who = System.Linq.Enumerable.First(_pausedAt.Keys);
                    _pauseLine = (who == link.HostId ? "The host" : link.NameOf(who)) + (_photo.Contains(who) ? " is taking a photo" : " paused the game");
                    Log("a player paused the game: ours pauses too");
                }
                _pausedByHost = true;
                MISC.SET_TIME_SCALE(0f);
                Ui.Text(_pauseLine, 0.5f - _pauseLine.Length * 0.00875f * 0.55f, 0.45f, 0.55f, Color.FromArgb(255, 235, 225, 200));
            }
            else if (_pausedByHost)
            {
                Log("everyone's back: ours runs again");
                _pausedByHost = false;
                MISC.SET_TIME_SCALE(1f);
                _applied = 1f;
            }
        }

        // Why ours slowed down, for the log (9 Dec 2026: the slow motion players saw came from the weapon wheel, Tab,
        // but the log only ever named Dead Eye). Held keys are read on this frame only: a quick tap may say "other".
        static string Cause(bool deadEye)
        {
            if (deadEye) return "Dead Eye";
            if (Held(0xAC4BD4F1)) return "weapon wheel";
            if (Held(0x4CC0E2FE)) return "satchel";
            return "other: a menu, an ability or the game's own";
        }

        static bool Held(uint input) => PAD.IS_CONTROL_PRESSED(0, input) || PAD.IS_DISABLED_CONTROL_PRESSED(0, input);   // INPUT_OPEN_WHEEL_MENU, INPUT_OPEN_SATCHEL_MENU
    }
}
