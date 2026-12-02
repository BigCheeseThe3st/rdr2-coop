// Mission party: on by default (the author, 25 Oct: "you are in one by default"). The host's
// game starts it as soon as a second player is on the server, and everyone who joins is in;
// the host can switch it off and on from the co-op menu (F10 twice). Members
// are kept with the host: their screen goes black while the host is in a cutscene or a faded
// transition (drawn by the mod with a line saying why, bug #23: the game's own fade hid any text), and they are put next to the host when it ends or whenever the host ends up far
// away (fast travel, mission skips). A member who is far from the host when that would happen
// is asked first (FollowPrompt: 30 s, N stays put for 5 minutes, Y goes now); one close by is
// in the host's world already and just follows. The mission itself only runs in the host's
// game; members take part through the copied NPCs and vehicles.
// Transitions (community build): the black screen fades in and out with the host's (CoverInMs, CoverOutMs) instead of
// snapping, says what the host's mission is doing (the host's Transition notice: src/Net/Transition.cs), and a member is
// put next to the host while it's still black, without stalling the tick (the old move waited up to 80 frames inside it
// with nothing drawn, so the world flashed). When the host dies in their mission, a member is covered until the restart
// and put back with them; a member who was down with the host gets up then (DownState) instead of dying in their own game.
using System;
using System.Collections.Generic;
using System.Drawing;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionParty
    {
        enum Mode { None, Hosting, Member }

        const float FarDistance = Authority.LeaveRadius;   // past this we're out of the host's world anyway
        const int MaxRewardCents = 50000;   // one payment: no story mission pays more than $500 at once

        Mode _mode;
        uint _partyId;
        byte _host;
        readonly HashSet<byte> _members = new HashSet<byte>();
        long _lastSay;
        bool _hostOff;         // the host switched the party off: don't start it again until they switch it on
        readonly FollowPrompt _prompt = new FollowPrompt();
        bool _hidden;          // our screen is faded and we are frozen for the host's cutscene
        int _lastCash = -1;
        readonly Random _rng = new Random();

        // Our black screen (drawn by the mod: the game's fade covered any text, bug #23), faded in step with the host's.
        const int CoverInMs = 400, CoverOutMs = 700;
        const float JoinDistance = 20f;     // further than this from the host when a transition ends: put next to them
        const int ArriveMaxMs = 3000;       // waiting for the ground under us after a move, at most
        const int HostDeadMs = 6000;        // dead this long in their mission: failing (DownState may bring a host back before)
        float _alpha;
        long _alphaMs;
        bool _coverWanted;
        string _line1, _line2;
        enum Arrive { None, Waiting, Placed }
        Arrive _arrive;
        long _arriveMs;
        Vector3 _arriveAt;
        string _arriveSay;
        bool _down;            // we're down (DownState): a move or the end of a cutscene doesn't hand our controls back
        long _hostMissionMs = -1, _hostDeadSince = -1, _transitionMs;
        bool _upAfter;         // the host's mission failed while we were held: DownState gets us up once we're with them
        TransitionMsg _transition;
        readonly TransitionTracker _transitions = new TransitionTracker();

        public bool IsMember => _mode == Mode.Member;
        public bool Near { get; private set; }   // a member within reach of the host (not asked to come over first)
        /// <summary>Member, this tick: the host is down or dead in their story mission, so our own death waits (DownState).</summary>
        public bool HoldOwnDeath { get; private set; }
        /// <summary>Member, one tick: we're back with the host after their mission failed and restarted (DownState gets us up).</summary>
        public bool UpWithHost { get; private set; }
        /// <summary>Member: the host's state said they were in a story mission within ms.</summary>
        public bool HostMissionWithin(long now, int ms) => _mode == Mode.Member && _hostMissionMs >= 0 && now - _hostMissionMs < ms;
        public bool IsHosting => _mode == Mode.Hosting;
        /// <summary>Who's in (host side): companion play assigns each of them a mission ped.</summary>
        public IReadOnlyCollection<byte> Members => _members;
        public string Status => _mode == Mode.Hosting ? $"mission party on ({_members.Count} with you)"
                              : _mode == Mode.Member ? (_prompt.Asking ? "asked to go to the host (Y/N)" : "in the host's mission party")
                              : _hostOff ? "mission party off" : "no mission party";

        // Host (co-op menu, F10 twice): switches the party off (nobody follows you) or back on.
        public void Toggle(ServerLink link)
        {
            if (!link.IAmHost) { Say("Co-op: only the host starts missions"); return; }
            if (_mode == Mode.Hosting) { _hostOff = true; End(link, "mission party off: nobody follows you now"); }
            else { _hostOff = false; Start(link, false); }
        }

        void Start(ServerLink link, bool auto)
        {
            _mode = Mode.Hosting;
            _lastCash = MONEY._MONEY_GET_CASH_BALANCE();
            Money.Given = 0;   // what the mod paid before the party is in _lastCash already
            _partyId = (uint)_rng.Next(1, int.MaxValue);
            _members.Clear();
            link.SendParty(new PartyMsg { Kind = PartyKind.Invite, PartyId = _partyId });
            Say(auto ? "Co-op: mission party on - everyone follows you into missions (switch it off from the co-op menu, F10 twice)"
                     : "Co-op: mission party on - everyone follows you into missions");
            CoopScript.Log($"party {_partyId}: on{(auto ? " (a second player is here)" : "")}");
        }

        void End(ServerLink link, string why)
        {
            if (_mode == Mode.Hosting) link.SendParty(new PartyMsg { Kind = PartyKind.End, PartyId = _partyId });
            Leave();
            _mode = Mode.None;
            Say("Co-op: " + why);
        }

        // Y/N while "going to the host in N s" is on screen.
        public void OnKey(System.Windows.Forms.Keys key, ServerLink link)
        {
            if (_mode != Mode.Member) return;
            if (key == System.Windows.Forms.Keys.N && _prompt.Decline(Environment.TickCount))
            {
                link.SendParty(new PartyMsg { Kind = PartyKind.Decline, PartyId = _partyId });
                Say($"Co-op: staying here; you're asked again in {FollowPrompt.StayMs / 60000} minutes (or when {link.NameOf(_host)} is far again)");
            }
            else if (key == System.Windows.Forms.Keys.Y && _prompt.Accept()) _goNow = true;
        }
        bool _goNow;

        // Host: someone joined the server while a party runs: ask them too.
        public void OnRoster(ServerLink link)
        {
            if (_mode == Mode.Hosting) link.SendParty(new PartyMsg { Kind = PartyKind.Invite, PartyId = _partyId });
        }

        public void OnMessage(byte from, PartyMsg m, ServerLink link)
        {
            switch (m.Kind)
            {
                case PartyKind.Invite when from == link.HostId:
                    CoopScript.Log($"party {m.PartyId}: invited by {link.NameOf(from)}");
                    if (_mode == Mode.Member && m.PartyId == _partyId) break;   // already in
                    _mode = Mode.Member;   // in by default: the prompt asks before any move while far away
                    _partyId = m.PartyId;
                    _host = from;
                    _prompt.Reset();
                    link.SendParty(new PartyMsg { Kind = PartyKind.Accept, PartyId = _partyId });
                    Say($"Co-op: you're in {link.NameOf(from)}'s mission party (you're asked before being moved to them from far away)");
                    break;
                case PartyKind.Accept when _mode == Mode.Hosting && m.PartyId == _partyId:
                    _members.Add(from);
                    link.SendParty(new PartyMsg { Kind = PartyKind.Members, PartyId = _partyId, Members = new List<byte>(_members) });
                    Say($"Co-op: {link.NameOf(from)} joined the mission");
                    break;
                case PartyKind.Decline when _mode == Mode.Hosting && m.PartyId == _partyId:
                    Say($"Co-op: {link.NameOf(from)} stays where they are for now");
                    break;
                case PartyKind.Reward when _mode == Mode.Member && from == _host && m.PartyId == _partyId && m.Amount > 0:
                    int amount = Math.Min(m.Amount, MaxRewardCents);
                    if ((long)MONEY._MONEY_GET_CASH_BALANCE() + amount > int.MaxValue / 2) break;   // never near an overflow
                    MONEY._MONEY_INCREMENT_CASH_BALANCE(amount, MISC.GET_HASH_KEY("ADD_REASON_DEFAULT"));
                    Say($"Co-op: mission money shared: +${amount / 100.0:0.00}");
                    CoopScript.Log($"party {_partyId}: received ${amount / 100.0:0.00}");
                    break;
                case PartyKind.End when from == _host && m.PartyId == _partyId:
                    Leave();
                    _mode = Mode.None;
                    Say($"Co-op: {link.NameOf(from)} ended the mission party");
                    break;
            }
        }

        // Member: the host's story mission started, reached a checkpoint, failed, restarted or ended (Transition notice,
        // sent twice: a repeat within a few seconds is the same one).
        public void OnTransition(byte from, string text, ServerLink link, long now)
        {
            if (_mode != Mode.Member || from != _host || !Sync.MissionTransitions) return;
            var t = TransitionMsg.Read(text);
            if (t == null) return;
            if (_transition != null && t.Write() == _transition.Write() && now - _transitionMs < 5000) return;
            _transition = t; _transitionMs = now;
            CoopScript.Log($"party {_partyId}: the host's mission: {t.Write()}");
            if (!Activities.Busy) Say(t.Line(link.NameOf(from)));
        }

        // The transition the cover talks about: recent ones only.
        TransitionKind? Recent(long now, int withinMs) => _transition != null && now - _transitionMs < withinMs ? _transition.Kind : (TransitionKind?)null;

        // hostState: the host's latest state (null if we have none yet). mission: the story mission running in our own
        // game (the host's transitions). down: we're down (DownState).
        public void Tick(ServerLink link, PlayerState? hostState, string mission, bool down, long now)
        {
            UpWithHost = false;
            _down = down;
            if (HostWorld.Swapping) { _alpha = 0; return; }   // the host's story is being swapped in: the screen and the player are the restore's
            if (_mode == Mode.Hosting)
            {
                if (!link.IAmHost) { End(link, "you're no longer the host"); return; }
                // What our story mission just did, for the members' screens (twice: UDP).
                var t = _transitions.Tick(mission, MissionProbe.Checkpoint, Game.Player.Character.IsDead || CAM.IS_DEATH_FAIL_CAMERA_RUNNING(), now);
                if (t != null)
                {
                    CoopScript.Log($"party {_partyId}: mission transition: {t.Write()}");
                    if (_members.Count > 0 && Sync.MissionTransitions) { string s = t.Write(); link.SendNotice(Protocol.Broadcast, NoticeKind.Transition, s); link.SendNotice(Protocol.Broadcast, NoticeKind.Transition, s); }
                }
                // Money the host makes in a story mission goes to every member too (not free-roam cash: the party is always on).
                // Not what the mod paid us (gifts, a gift back, the mod's tables): a Give the balance doesn't show yet counts next tick
                // (shortcut: cash spent in the same tick as a Give stays counted as mod money, so that much mission money isn't shared).
                int cash = MONEY._MONEY_GET_CASH_BALANCE(), rise = cash - _lastCash, share = rise - Money.Given;
                Money.Given = Math.Max(0, Money.Given - Math.Max(0, rise));
                if (_lastCash >= 0 && share > 0 && _members.Count > 0 && !Activities.Busy && MissionProbe.StoryMission)   // card winnings (the game's tables or the mod's) aren't mission money
                {
                    link.SendParty(new PartyMsg { Kind = PartyKind.Reward, PartyId = _partyId, Amount = share });
                    CoopScript.Log($"party {_partyId}: shared ${share / 100.0:0.00}");
                }
                _lastCash = cash;
                return;
            }
            if (link.IAmHost)
            {
                if (_mode == Mode.None && !_hostOff && link.Roster.Count > 1) Start(link, true);   // on by default once someone else is here
                if (_mode != Mode.Hosting && _mode != Mode.None) { Leave(); _mode = Mode.None; }
                return;
            }

            _coverWanted = false;
            MemberTick(link, hostState, now);
            DrawCover(now);
        }

        void MemberTick(ServerLink link, PlayerState? hostState, long now)
        {
            if (_mode != Mode.Member) { HoldOwnDeath = false; return; }
            if (hostState == null) return;   // (HoldOwnDeath as last known: a tick at a table doesn't let our death through)
            if (link.HostId != _host) { Leave(); _mode = Mode.None; return; }
            if (Activities.Busy) { CancelArrive(); Show(); _prompt.Tick(false, now); return; }   // in a mini-game or activity: no fades or moves till it's over

            var host = hostState.Value;
            string name = link.NameOf(_host);
            bool hostDead = (host.Flags & StateFlags.Dead) != 0, hostDown = hostDead || (host.Flags & StateFlags.Downed) != 0;
            if ((host.Flags & StateFlags.InMission) != 0) _hostMissionMs = now;
            long sinceMission = _hostMissionMs < 0 ? -1 : now - _hostMissionMs;
            HoldOwnDeath = Sync.MissionTransitions && PartyHold.WaitForHost(true, hostDown, sinceMission);
            if (!hostDead) _hostDeadSince = -1; else if (_hostDeadSince < 0) _hostDeadSince = now;
            // The host's mission is failing: dead (not down: that we could revive) in it, past the seconds DownState
            // takes to bring a host back, or the host's game said so. Nothing to do here but wait for the restart.
            bool hostFailing = Sync.MissionTransitions && hostDead && PartyHold.WaitForHost(true, true, sinceMission)
                               && (Recent(now, 60000) == TransitionKind.Fail || now - _hostDeadSince > HostDeadMs);
            // A host who's down or dead isn't in a cutscene, whatever their screen shows: we stay free to revive them.
            bool hostHidden = (host.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0 && !hostDown;
            var me = Game.Player.Character;
            float dist = me.Position.DistanceTo(CoopScript.ToGame(host.Position));
            bool far = dist > FarDistance;
            Near = !far;

            if (_arrive != Arrive.None) { ArriveTick(name, now); return; }   // being put next to the host, under the black

            // Far from the host and about to be faded out or moved: ask first. Close by, we're in their world already.
            bool wanted = far && !_hidden, go = _prompt.Tick(wanted, now) || (_goNow && wanted);
            _goNow = false;
            if (wanted && !go)
            {
                if (_prompt.Asking && now - _lastSay > 2500)   // keep the question on screen: other subtitles would replace it
                {
                    _lastSay = now;
                    Say($"Co-op: going to {name} in {_prompt.SecondsLeft(now)} s - press N to stay here, Y to go now");
                }
                return;
            }

            if (hostHidden || hostFailing)
            {
                Hide();
                if (hostFailing && !_upAfter) { _upAfter = true; CoopScript.Log($"mission party: {name} died in their mission: us held till they're back"); }
                // Far (we said yes, or the host was moved far off under their fade): over to them now, still black, so
                // their cutscene can play here too. Not to a dead host: they come back at the checkpoint.
                if (far && !hostFailing) { BeginArrive(host, null); ArriveTick(name, now); return; }
                bool cutscene = (host.Flags & StateFlags.InCutscene) != 0;
                if (cutscene && !hostFailing && Cutscenes.Watching) return;   // the host's cutscene plays here too (Cutscenes.cs): no black screen
                _coverWanted = true;
                var recent = Recent(now, 30000);
                if (hostFailing || recent == TransitionKind.Fail) { _line1 = $"{name}'s mission failed"; _line2 = "you'll be with them at the checkpoint"; }
                else if (cutscene) { _line1 = $"{name} is in a cutscene"; _line2 = Cutscenes.Doing != null ? Cutscenes.Doing + "..." : "you'll join them when it ends (it plays in their game)"; }
                else if (recent == TransitionKind.Restart) { _line1 = $"{name} is restarting the mission"; _line2 = "you'll be with them at the checkpoint"; }
                else if (recent == TransitionKind.Start) { _line1 = $"{name} is starting a mission"; _line2 = "you'll join them when it's loaded"; }
                else { _line1 = $"{name} is loading"; _line2 = "you'll join them when it's done"; }
                return;
            }
            if (_hidden)
            {
                // The cutscene or transition is over: join the host while it's still black, then show.
                if (dist > JoinDistance) { BeginArrive(host, null); ArriveTick(name, now); return; }
                Show();
                return;
            }
            if (far)
            {
                Hide();
                BeginArrive(host, $"Co-op: brought you back to {name}");
                ArriveTick(name, now);
            }
        }

        // Next to the host, once our screen is black: placed, then held still till the ground is there (never more than
        // ArriveMaxMs), then shown. A tick at a time: the old move waited inside one tick, and nothing was drawn meanwhile.
        void BeginArrive(PlayerState host, string say)
        {
            _arrive = Arrive.Waiting;
            _arriveAt = Beside(host);
            _arriveSay = say;
        }

        void ArriveTick(string name, long now)
        {
            _coverWanted = true;
            _line1 = $"joining {name}"; _line2 = null;
            var me = Game.Player.Character;
            int mover = RideDouble.Mover(me);
            STREAMING.REQUEST_COLLISION_AT_COORD(_arriveAt);
            if (_arrive == Arrive.Waiting)
            {
                if (_alpha < 255f) return;   // not till the screen is black
                ENTITY.SET_ENTITY_COORDS(mover, _arriveAt, false, false, false, false);
                ENTITY.FREEZE_ENTITY_POSITION(mover, true);   // our horse too, till the ground loads
                _arrive = Arrive.Placed; _arriveMs = now;
                CoopScript.Log($"party: moved next to the host at {_arriveAt}");
                return;
            }
            if (!ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover) && now - _arriveMs < ArriveMaxMs) return;
            if (mover != me.Handle) ENTITY.FREEZE_ENTITY_POSITION(mover, false);
            _arrive = Arrive.None;
            Show();
            if (_arriveSay != null) Say(_arriveSay);
        }

        void Hide()
        {
            if (_hidden) return;
            _hidden = true;
            var me = Game.Player.Character;
            ENTITY.FREEZE_ENTITY_POSITION(me.Handle, true);   // the black screen is drawn each tick (DrawCover), not the game's fade
            CoopScript.Log("mission party: host in a cutscene or loading: screen black with a message, us frozen");
            ENTITY.SET_ENTITY_INVINCIBLE(me.Handle, true);
            PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, false, 0, false);
        }

        void Show()
        {
            if (!_hidden) return;
            _hidden = false;
            var me = Game.Player.Character;
            ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
            if (!_down)   // down, we stay unable to act and unhurt (DownState) until a revive or the get-up below
            {
                ENTITY.SET_ENTITY_INVINCIBLE(me.Handle, false);
                PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, true, 0, false);
            }
            CAM.DO_SCREEN_FADE_IN(800);   // only does anything if the game itself faded us meanwhile
            CoopScript.Log("mission party: the host's cutscene or loading is over: screen back, us free");
            if (_upAfter) { _upAfter = false; UpWithHost = true; }   // the restart's done and we're with them
        }

        // Our own black screen with a line on top: the game's screen fade covers script text, so players saw plain
        // black and thought the game had hung. Faded in over CoverInMs as the host's screen fades, out over CoverOutMs.
        void DrawCover(long now)
        {
            long dt = _alphaMs == 0 ? 0 : Math.Min(100, now - _alphaMs);   // a long tick gap doesn't jump it
            _alphaMs = now;
            _alpha = _coverWanted ? Math.Min(255f, _alpha + dt * 255f / CoverInMs) : Math.Max(0f, _alpha - dt * 255f / CoverOutMs);
            if (_coverWanted && _alpha == 0f) _alpha = 1f;   // the first tick draws something: ArriveTick waits for 255
            if (_alpha <= 0f) return;
            GRAPHICS.DRAW_RECT(0.5f, 0.5f, 1f, 1f, 0, 0, 0, (int)_alpha, true, false);
            if (!_coverWanted || _alpha < 200f) return;
            int a = (int)_alpha;
            if (_line1 != null) Ui.Text(_line1, 0.5f - _line1.Length * 0.00875f * 0.55f, 0.45f, 0.55f, Color.FromArgb(a, 235, 225, 200));
            if (_line2 != null) Ui.Text(_line2, 0.5f - _line2.Length * 0.00875f * 0.4f, 0.5f, 0.4f, Color.FromArgb(Math.Min(a, 220), 200, 190, 170));
        }

        void CancelArrive()
        {
            if (_arrive == Arrive.Placed) ENTITY.FREEZE_ENTITY_POSITION(RideDouble.Mover(Game.Player.Character), false);
            _arrive = Arrive.None;
        }

        public void Leave()
        {
            CancelArrive();
            _upAfter = false;
            HoldOwnDeath = false;
            _hostMissionMs = -1;
            Show();
            _alpha = 0;
            _members.Clear();
            _prompt.Reset();
            _transition = null;
        }

        // Next to the host (a couple of metres behind them), on the ground,
        // horse and all if we ride.
        static Vector3 Beside(PlayerState host)
        {
            double r = host.Heading * Math.PI / 180.0;
            return CoopScript.ToGame(host.Position) + new Vector3((float)Math.Sin(r) * 2.5f, (float)-Math.Cos(r) * 2.5f, 0f);
        }

        // The same, at once (HostWorld after its restore, under its own black screen).
        internal static void MoveTo(PlayerState host)
        {
            var me = Game.Player.Character;
            var at = Beside(host);
            STREAMING.REQUEST_COLLISION_AT_COORD(at);
            int mover = RideDouble.Mover(me);
            ENTITY.SET_ENTITY_COORDS(mover, at, false, false, false, false);
            for (int i = 0; i < 60 && !ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover); i++) Script.Yield();
            CoopScript.Log($"party: moved next to the host at {at}");
        }

        static void Say(string text) { if (!TableGames.Hold(text)) RDR2.UI.Screen.DisplaySubtitle(text); }
    }
}
