// Shared slow motion ([Gameplay] SharedSlowMotion, 2 Dec 2026; replaces beta 8.5's NoSlowMotion, which couldn't
// stop Dead Eye): when any player's game slows down (Dead Eye, the weapon wheel...), every player's game slows to the
// same pace. Our own slow motion is sent to everyone while it lasts; the slowest partner's pace is set here every
// frame. A pace we set for a partner is never sent on (that would keep everyone slow for ever), and a partner's
// pace lapses after SlowMoShare.ExpireMs without a refresh. Not in story cutscenes, under the pause menu or on a
// loading screen. Every start and end is logged (desync hunting). Logic: src/Net/SlowMoShare.cs.
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SlowMo
    {
        public static bool On = true;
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

        public static void Tick(ServerLink link, long now)
        {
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
    }
}
