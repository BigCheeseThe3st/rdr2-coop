// Playing the host's story together ("always together", community build; the rules: src/Net/Together.cs). Players
// don't manage a party: a guest in the session is with the host. Their screen goes black while the host is in a
// cutscene or a faded transition (drawn by the mod with a line saying why, bug #23: the game's own fade hid any text),
// and they are put next to the host when it ends. Far from the host (hunting, say) a guest goes where they like in
// free roam; when the host is in a story mission they get a short countdown ("going to <host>'s mission in 10 s -
// press N to stay here") and are put next to the host. One co-op menu row lets a guest play apart ("Go off on my own"
// / "Rejoin <host>"); N on the countdown does the same. On their own they're reminded when the host starts a mission,
// and riding back to the host makes them with the host again. The host has no switch to forget: [Gameplay]
// KeepTogether=No in the ini is the only off switch.
// (Before: a mission party the host started and could switch off, a 30 s "going to the host" question whenever a
// member was far off even in free roam, and N holding it off for 5 minutes, then asking again.)
// The mission itself only runs in the host's game; guests take part through the copied NPCs and vehicles.
// Older builds: the host still sends the old Invite (again every 30 s: UDP loses some) so their guests follow as
// before, and a guest still answers an older host's Invite and End.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionParty
    {
        const float FarDistance = GuestTogether.FarM;   // past this we're out of the host's world anyway
        const int MaxRewardCents = 50000;   // one payment: no story mission pays more than $500 at once
        const int RepeatMs = 10000;         // a guest's choice goes again this often (UDP loses some)
        const int AnnounceMs = 30000;       // and the host's Invite/End

        /// <summary>How the co-op menu opens, for the lines that point to it.</summary>
        public static string MenuKeys = "F10 twice";

        // host
        bool _hosting;
        uint _partyId;
        readonly HashSet<byte> _solo = new HashSet<byte>();   // guests who said they're on their own
        List<byte> _guests = new List<byte>();
        long _lastAnnounce = -AnnounceMs;
        int _lastCash = -1;
        readonly Random _rng = new Random();

        // guest
        readonly GuestTogether _together = new GuestTogether();
        byte _host;
        uint _hostParty;       // the host's party id from its Invite: older hosts check it on Accept/Decline
        readonly ComeAlong _countdown = new ComeAlong();
        bool _goNow, _rejoinNow, _hostWasInMission, _goneSaid;
        long _lastSay, _lastChoiceSent = -RepeatMs, _nowMs, _hostMissionMs = -1;
        bool _hidden;          // our screen is black and we are frozen for the host's cutscene or loading

        /// <summary>Guest: kept with the host (the default): covered for their cutscenes, brought to their missions.</summary>
        public bool IsMember => _together.With;
        public bool Near { get; private set; }   // with the host and within reach of them
        /// <summary>Host: guests come along with us (someone else is here and KeepTogether isn't No).</summary>
        public bool IsHosting => _hosting;
        /// <summary>Host: the guests with us (companion play assigns each of them a mission ped).</summary>
        public IReadOnlyCollection<byte> Members => _guests;

        public string Status(ServerLink link)
        {
            if (link == null) return "";
            if (link.IAmHost)
                return !Sync.KeepTogether ? "guests aren't brought to you (KeepTogether=No)"
                     : !_hosting ? "nobody else here yet" : _solo.Count == 0 ? $"{_guests.Count} with you" : $"{_guests.Count} with you, {_solo.Count} on their own";
            if (_host == 0) return "no host here";
            return _countdown.Asking ? $"going to {link.NameOf(_host)}'s mission (N stays)" : _together.Status(link.NameOf(_host));
        }

        // ---- the co-op menu row (guests) ---------------------------------------------------------------------------

        public string MenuLabel(ServerLink link) => link == null || link.IAmHost || _host == 0 ? null : _together.MenuLabel(link.NameOf(_host));
        public string MenuHelp(ServerLink link) => link == null || _host == 0 ? null : _together.MenuHelp(link.NameOf(_host));

        public void MenuAct(ServerLink link)
        {
            if (link == null) return;
            if (link.IAmHost) { Say("Co-op: you're the host - your guests come along with you"); return; }
            if (_host == 0 || _together.HostAlone) return;
            string name = link.NameOf(_host);
            if (_together.Solo)
            {
                _together.Rejoin();
                _rejoinNow = true;   // the move waits for the tick (and for a mini-game to end)
                SendChoice(link, _nowMs, true);
                Say($"Co-op: going back to {name}");
                CoopScript.Log("together: rejoining the host");
            }
            else GoSolo(link, name, "picked in the co-op menu");
        }

        void GoSolo(ServerLink link, string name, string why)
        {
            _together.GoSolo();
            _countdown.Reset();
            _rejoinNow = false;
            Show();   // never left black or frozen: going off on your own is also the way out of a cover
            SendChoice(link, _nowMs, true);
            Say($"Co-op: you're on your own - {name}'s missions and cutscenes won't pull you in. {MenuKeys} > Rejoin {name} to go back");
            CoopScript.Log($"together: on our own ({why})");
        }

        // Our choice to the host: the notice (repeated: the host counts us with them unless it says otherwise), and on a
        // change the old Accept/Decline for an older host (Amount 1: newer hosts know the notice says it already).
        void SendChoice(ServerLink link, long now, bool changed)
        {
            if (_host == 0) return;
            _lastChoiceSent = now;
            string word = _together.Solo ? Together.Own : Together.With;
            link.SendNotice(_host, NoticeKind.Together, word);
            if (!changed) return;
            link.SendNotice(_host, NoticeKind.Together, word);
            if (_hostParty != 0) link.SendParty(new PartyMsg { Kind = _together.Solo ? PartyKind.Decline : PartyKind.Accept, PartyId = _hostParty, Amount = 1 });
        }

        // Y/N while the countdown is on screen. True when the key was ours.
        public bool OnKey(System.Windows.Forms.Keys key, ServerLink link)
        {
            if (_host == 0 || !_countdown.Asking) return false;
            if (key == System.Windows.Forms.Keys.N && _countdown.Stay()) { GoSolo(link, link.NameOf(_host), "N on the countdown"); return true; }
            if (key == System.Windows.Forms.Keys.Y && _countdown.GoNow()) { _goNow = true; return true; }
            return false;
        }

        // Host: someone joined or left: tell them at once what our game does, and forget who left.
        public void OnRoster(ServerLink link)
        {
            if (!link.IAmHost) return;
            _solo.RemoveWhere(id => !link.Roster.Exists(e => e.Id == id));
            _lastAnnounce = -AnnounceMs;
        }

        // Host: a guest went off on their own or is with us again (NoticeKind.Together).
        public void OnTogether(byte from, string text, ServerLink link)
        {
            if (!link.IAmHost) return;
            bool? solo = Together.ReadSolo(text);
            if (solo == null) return;
            if (solo.Value ? !_solo.Add(from) : !_solo.Remove(from)) return;   // a repeat
            Say(solo.Value ? $"Co-op: {link.NameOf(from)} went off on their own" : $"Co-op: {link.NameOf(from)} is with you again");
            CoopScript.Log($"together: {link.NameOf(from)} {(solo.Value ? "went off on their own" : "is with us again")}");
        }

        public void OnMessage(byte from, PartyMsg m, ServerLink link)
        {
            switch (m.Kind)
            {
                // The host's game brings guests along (an older host's party, or ours repeated): nothing to answer
                // but an older host's Accept, once per party.
                case PartyKind.Invite when from == link.HostId && !link.IAmHost:
                    SyncHost(link);   // before our first tick with this host: its party id must survive that tick
                    if (_together.SetHostAlone(false) && _host == from) Say($"Co-op: {link.NameOf(from)} brings everyone along again");
                    if (m.PartyId == _hostParty) break;
                    _hostParty = m.PartyId;
                    CoopScript.Log($"together: {link.NameOf(from)}'s game brings guests along (party {m.PartyId})");
                    if (!_together.Solo) link.SendParty(new PartyMsg { Kind = PartyKind.Accept, PartyId = _hostParty });
                    break;
                case PartyKind.End when from == link.HostId && !link.IAmHost:
                    SyncHost(link);
                    if (!_together.SetHostAlone(true)) break;
                    Show(); _countdown.Reset();
                    Say($"Co-op: {link.NameOf(from)} plays without bringing guests along - you go where you like");
                    CoopScript.Log($"together: {link.NameOf(from)}'s game doesn't bring guests along");
                    break;
                // An older guest's N (it holds its own move off for 5 minutes and stays with us).
                case PartyKind.Decline when link.IAmHost && m.Amount == 0:
                    Say($"Co-op: {link.NameOf(from)} stays where they are for now");
                    break;
                case PartyKind.Reward when !link.IAmHost && from == link.HostId && _together.With && m.Amount > 0:
                    int amount = Math.Min(m.Amount, MaxRewardCents);
                    if ((long)MONEY._MONEY_GET_CASH_BALANCE() + amount > int.MaxValue / 2) break;   // never near an overflow
                    MONEY._MONEY_INCREMENT_CASH_BALANCE(amount, MISC.GET_HASH_KEY("ADD_REASON_DEFAULT"));
                    Say($"Co-op: mission money shared: +${amount / 100.0:0.00}");
                    CoopScript.Log($"together: received ${amount / 100.0:0.00}");
                    break;
            }
        }

        // hostState: the host's latest state (null if we have none yet); hostSilentMs: how long since we heard from the
        // host. menuOpen: the co-op menu is up: our black screen isn't drawn over it ("Go off on my own" is the way out).
        public void Tick(ServerLink link, PlayerState? hostState, long hostSilentMs, bool menuOpen, long now)
        {
            _nowMs = now;
            if (HostWorld.Swapping) return;   // the host's story is being swapped in: the screen and the player are the restore's
            if (link.IAmHost)
            {
                if (_host != 0) { Leave(); _host = 0; _together.SetHost(0); }   // we were a guest a moment ago
                HostTick(link);
                return;
            }
            if (_hosting) { _hosting = false; _guests.Clear(); _solo.Clear(); CoopScript.Log("together: we're no longer the host"); }
            GuestTick(link, hostState, hostSilentMs, menuOpen, now);
        }

        void HostTick(ServerLink link)
        {
            long now = _nowMs;
            bool others = link.Roster.Count > 1, want = others && Sync.KeepTogether;
            if (want && !_hosting)
            {
                _hosting = true;
                _lastCash = MONEY._MONEY_GET_CASH_BALANCE();
                Money.Given = 0;   // what the mod paid before is in _lastCash already
                _partyId = (uint)_rng.Next(1, int.MaxValue);
                _lastAnnounce = -AnnounceMs;
                CoopScript.Log($"together: guests come along with us (party {_partyId} for older builds)");
            }
            else if (!want && _hosting) { _hosting = false; _guests.Clear(); }
            // Again and again: an Invite lost on the way left an older guest out of the party for good. End: our game
            // doesn't bring guests along (KeepTogether=No).
            if (others && now - _lastAnnounce >= AnnounceMs)
            {
                _lastAnnounce = now;
                link.SendParty(new PartyMsg { Kind = _hosting ? PartyKind.Invite : PartyKind.End, PartyId = _partyId });
            }
            if (!_hosting) return;
            _guests = Together.Guests(link.Roster.Select(e => e.Id), link.MyId, _solo);
            // Money the host makes in a story mission goes to every guest too (not free-roam cash).
            // Not what the mod paid us (gifts, a gift back, the mod's tables): a Give the balance doesn't show yet counts next tick
            // (shortcut: cash spent in the same tick as a Give stays counted as mod money, so that much mission money isn't shared).
            int cash = MONEY._MONEY_GET_CASH_BALANCE(), rise = cash - _lastCash, share = rise - Money.Given;
            Money.Given = Math.Max(0, Money.Given - Math.Max(0, rise));
            if (_lastCash >= 0 && share > 0 && _guests.Count > 0 && !Activities.Busy && MissionProbe.StoryMission)   // card winnings (the game's tables or the mod's) aren't mission money
            {
                link.SendParty(new PartyMsg { Kind = PartyKind.Reward, PartyId = _partyId, Amount = share });
                CoopScript.Log($"together: shared ${share / 100.0:0.00}");
            }
            _lastCash = cash;
        }

        // Guest: who the host is now. A new host (or none) starts us with them again, from a clean screen.
        void SyncHost(ServerLink link)
        {
            byte host = link.HostId != 0 && link.Roster.Count > 1 && link.Roster.Exists(e => e.Id == link.HostId) ? link.HostId : (byte)0;
            if (!_together.SetHost(host)) return;
            Leave();
            _host = host; _hostParty = 0; _hostWasInMission = false; _goneSaid = false; _hostMissionMs = -1;
            if (host != 0) CoopScript.Log($"together: with {link.NameOf(host)} (the host)");
        }

        void GuestTick(ServerLink link, PlayerState? hostState, long hostSilentMs, bool menuOpen, long now)
        {
            SyncHost(link);
            if (_host == 0) { Near = false; return; }
            if (now - _lastChoiceSent >= RepeatMs) SendChoice(link, now, false);
            if (hostState == null) return;
            var host = hostState.Value;
            string name = link.NameOf(_host);
            bool inMission = (host.Flags & StateFlags.InMission) != 0;
            if (inMission) _hostMissionMs = now;
            bool missionStarted = inMission && !_hostWasInMission;
            _hostWasInMission = inMission;
            var me = Game.Player.Character;
            float dist = me.Position.DistanceTo(CoopScript.ToGame(host.Position));
            // A host who's down or dead isn't in a cutscene, whatever their screen shows: we stay free to revive them.
            bool hostHidden = (host.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0 && (host.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0;

            if (!_together.With)
            {
                // On our own, or the host's game doesn't bring guests along: nothing covers or moves us.
                Near = false; _countdown.Reset(); Show();
                if (_together.CameBack(dist, hostHidden))
                {
                    SendChoice(link, now, true);
                    Say($"Co-op: you're back with {name}");
                    CoopScript.Log("together: rode back to the host: with them again");
                }
                else if (_together.Solo && missionStarted && !Activities.Busy)
                    Say($"Co-op: {name} started a mission - {MenuKeys} > Rejoin {name} to go with them");
                return;
            }

            if (Activities.Busy) { Show(); _countdown.Reset(); return; }   // in a mini-game or activity: no fades or moves till it's over
            // The host's game went quiet (froze, closed, a very long load): never leave us black and frozen meanwhile.
            if (Together.HostGone(hostSilentMs))
            {
                if (_hidden && !_goneSaid) { _goneSaid = true; Say($"Co-op: {name} hasn't answered for a while - you can move again"); }
                Show(); _countdown.Reset();
                return;
            }
            _goneSaid = false;
            if (_together.Greet()) Say($"Co-op: you're with {name} - you'll go along into their missions ({MenuKeys} > Go off on my own to play apart)");

            bool missionNow = _hostMissionMs >= 0 && now - _hostMissionMs < GuestTogether.MissionWindowMs;
            bool far = dist > FarDistance;
            Near = !far;

            // Rejoin from the menu: next to the host now.
            if (_rejoinNow)
            {
                _rejoinNow = false;
                if (dist > 20f) { FadeAndMove(host); Say($"Co-op: you're with {name} again"); return; }
                Say($"Co-op: you're with {name} again");
            }

            // Far in free roam: go where you like (the host's fast travel, sleep or a shop's fade leave us be).
            if (Together.LeaveAlone(far, _hidden, missionNow)) { _countdown.Reset(); return; }
            // Far while the host is in a story mission: a short countdown, then over to them.
            bool wanted = Together.AskToComeAlong(true, far, _hidden, missionNow), go = _countdown.Tick(wanted, now) || (_goNow && wanted);
            _goNow = false;
            if (wanted && !go)
            {
                if (now - _lastSay > 2500)   // keep the line on screen: other subtitles would replace it
                {
                    _lastSay = now;
                    Say($"Co-op: going to {name}'s mission in {_countdown.SecondsLeft(now)} s - press N to stay here, Y to go now");
                }
                return;
            }

            if (hostHidden)
            {
                Hide();
                // Far (the countdown ran out, or the host was moved far off under their fade): over to them now, so their
                // cutscene can play here too.
                if (far) FadeAndMove(host);
                if (Cutscenes.Playing) return;   // the host's cutscene plays here too (Cutscenes.cs): no black screen
                if (!menuOpen) DrawWaiting(name, (host.Flags & StateFlags.InCutscene) != 0);
                if (now - _lastSay > 4000) { _lastSay = now; Say($"Co-op: {name} is in a cutscene"); }
                return;
            }
            if (_hidden)
            {
                // The cutscene or transition is over: join the host, then show.
                if (dist > 20f) MoveTo(host);
                Show();
                return;
            }
            if (far)   // the countdown ran out (only in a mission: LeaveAlone took free roam)
            {
                FadeAndMove(host);
                Say($"Co-op: you're with {name} for their mission");
            }
        }

        static void FadeAndMove(PlayerState host)
        {
            CAM.DO_SCREEN_FADE_OUT(300);
            for (int i = 0; i < 20 && !CAM.IS_SCREEN_FADED_OUT(); i++) Script.Yield();
            MoveTo(host);
            CAM.DO_SCREEN_FADE_IN(800);
        }

        void Hide()
        {
            if (_hidden) return;
            _hidden = true;
            var me = Game.Player.Character;
            ENTITY.FREEZE_ENTITY_POSITION(me.Handle, true);   // the black screen is drawn each tick (DrawWaiting), not the game's fade
            CoopScript.Log("together: host in a cutscene or loading: screen black with a message, us frozen");
            ENTITY.SET_ENTITY_INVINCIBLE(me.Handle, true);
            PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, false, 0, false);
        }

        void Show()
        {
            if (!_hidden) return;
            _hidden = false;
            var me = Game.Player.Character;
            ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
            ENTITY.SET_ENTITY_INVINCIBLE(me.Handle, false);
            PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, true, 0, false);
            CAM.DO_SCREEN_FADE_IN(800);   // only does anything if the game itself faded us meanwhile
            CoopScript.Log("together: the host's cutscene or loading is over (or we're on our own): screen back, us free");
        }

        // Our own black screen with a line on top, every tick while hidden: the game's screen fade
        // covers script text, so players saw plain black and thought the game had hung.
        static void DrawWaiting(string host, bool cutscene)
        {
            GRAPHICS.DRAW_RECT(0.5f, 0.5f, 1f, 1f, 0, 0, 0, 255, true, false);
            string line = cutscene ? $"{host} is in a cutscene" : $"{host} is loading";
            string next = $"you'll join them when it ends ({MenuKeys} > Go off on my own to play apart)";
            Ui.Text(line, 0.5f - line.Length * 0.00875f * 0.55f, 0.45f, 0.55f, Color.FromArgb(255, 235, 225, 200));
            Ui.Text(next, 0.5f - next.Length * 0.00875f * 0.4f, 0.5f, 0.4f, Color.FromArgb(220, 200, 190, 170));
        }

        public void Leave()
        {
            Show();
            _countdown.Reset();
            _rejoinNow = false; _goNow = false;
        }

        // Next to the host (a couple of metres behind them), on the ground,
        // horse and all if we ride.
        internal static void MoveTo(PlayerState host)
        {
            var me = Game.Player.Character;
            double r = host.Heading * Math.PI / 180.0;
            var at = CoopScript.ToGame(host.Position) + new Vector3((float)Math.Sin(r) * 2.5f, (float)-Math.Cos(r) * 2.5f, 0f);
            STREAMING.REQUEST_COLLISION_AT_COORD(at);
            int mover = RideDouble.Mover(me);
            ENTITY.SET_ENTITY_COORDS(mover, at, false, false, false, false);
            for (int i = 0; i < 60 && !ENTITY.HAS_COLLISION_LOADED_AROUND_ENTITY(mover); i++) Script.Yield();
            CoopScript.Log($"party: moved next to the host at {at}");
        }

        static void Say(string text) { if (!TableGames.Hold(text)) RDR2.UI.Screen.DisplaySubtitle(text); }
    }
}
