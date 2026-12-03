// The host's mission card for guests ([Gameplay] MissionCard; the notice and the rules: src/Net/MissionCard.cs; the
// idea of a guest showing the host's card from zzyrrup's fork). Host: once a second while a story mission (or a story
// rcm_* one) runs and someone else is here, the mission's name label from the story mission table and the objective
// line from the game's objective log, sent when they change and every 5 s; "end" when the mission is over.
// Guest with the host: when the host's mission starts, its title, and at each new objective the objective line, once
// the screen is clear (no cutscene, no fade, no pause menu). Shown as a line on screen (CoopScript.Say): the game's own
// mission name card and objective line (_UI_FEED_POST_MISSION_NAME / _UI_FEED_POST_OBJECTIVE) need hand-built memory
// blocks, and one wrong pointer there closes the game (an access violation .NET can't catch), so they're not used.
using System;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionCards
    {
        public enum Style { Off, Box }
        public static Style Show = Style.Box;

        const int ReadEveryMs = 1000, AfterTitleMs = 3500;

        // Host
        readonly CardSource _source = new CardSource();
        long _readMs = long.MinValue / 2, _sentMs;
        string _sent = "", _labelFor, _label, _title = "";

        // Guest
        readonly CardWatch _watch = new CardWatch();
        long _titleAtMs = long.MinValue / 2;

        /// <summary>Host side, every tick. mission: the story (or story rcm_*) mission running here, null for none.</summary>
        public void HostTick(ServerLink link, string mission, long now)
        {
            if (now - _readMs < ReadEveryMs) return;
            _readMs = now;
            if (Show == Style.Off) mission = null;
            if (mission != _labelFor) { _labelFor = mission; ReadTitle(mission); }
            // Followed alone too: a guest who joins mid-mission gets the line that's up, not one from before it started.
            var card = _source.Next(mission, _label, _title, mission != null ? Objective() : "");
            if (link.Roster.Count < 2) { _sent = ""; return; }   // nobody to tell
            string text = card == null ? (_sent.Length > 0 && _sent != "end" ? "end" : "") : card.Write();
            if (text.Length == 0 || text == "end" && _sent == "end") return;
            if (text == _sent && now - _sentMs < MissionCard.ResendMs) return;
            if (text != _sent) CoopScript.Log("mission card for the guests: " + text.Replace('\n', '|'));
            link.SendNotice(Protocol.Broadcast, NoticeKind.MissionCard, text);
            if (text == "end") link.SendNotice(Protocol.Broadcast, NoticeKind.MissionCard, text);   // the last word, twice
            _sent = text; _sentMs = now;
        }

        // The mission's title label (story missions; the rcm_* scripts have none in the table) and its text here.
        void ReadTitle(string mission)
        {
            _label = mission == null ? null : MissionProbe.MissionLabel(mission);
            _title = _label != null ? LabelText(_label) : "";
            if (mission != null) CoopScript.Log($"mission card: {mission} label {_label ?? "-"}, title '{_title}'");
        }

        // The objective line the game shows now (the objective log's cached line: what the mission last printed).
        static string Objective()
        {
            try { return MissionCard.Clean(UILOG._UILOG_GET_CACHED_OBJECTIVE()); }
            catch (Exception e) { CoopScript.Log("mission card: objective line: " + e.Message); return ""; }
        }

        static string LabelText(string label)
        {
            try { return HUD.DOES_TEXT_LABEL_EXIST(label) ? MissionCard.Clean(HUD.GET_FILENAME_FOR_AUDIO_CONVERSATION(label)) : ""; }
            catch (Exception) { return ""; }
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId || link.IAmHost) return;
            var card = MissionCard.Read(text);
            if (card == null) return;
            _watch.Heard(card, now);
        }

        /// <summary>Guest side, every tick. withHost: we go with the host into their missions; hostState: the host's
        /// latest state (null: none yet).</summary>
        public void GuestTick(bool withHost, PlayerState? hostState, string hostName, long now)
        {
            if (Show == Style.Off || !withHost) { if (_watch.TitleDue || _watch.ObjectiveDue || _watch.Card != null) _watch.Reset(); return; }
            if (!_watch.TitleDue && !_watch.ObjectiveDue) return;
            // Not over a cutscene, the host's fade (our own black cover then) or a menu: it waits until the screen is clear.
            if (Cutscenes.Playing || MissionProbe.InMissionScene || CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT() || HUD.IS_PAUSE_MENU_ACTIVE()) return;
            if (hostState.HasValue && (hostState.Value.Flags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0) return;
            var card = _watch.Card;
            string host = MissionCard.Clean(hostName);
            if (_watch.TitleDue)
            {
                _watch.TitleShown();
                string title = card.Label != null ? LabelText(card.Label) : "";
                if (title.Length == 0) title = card.Title;
                if (title.Length == 0 && card.Label == null) { CoopScript.Log($"mission card: {card.Mission} has no title to show"); return; }
                string line = $"Co-op: {host}'s mission: {(title.Length > 0 ? title : card.Mission)}" + (card.Objective.Length > 0 ? " - " + card.Objective : "");
                CoopScript.Say(line);
                _watch.ObjectiveShown();   // it's on the same line
                _titleAtMs = now;
                CoopScript.Log($"mission card: {host}'s mission {card.Mission} '{title}' shown");
                return;
            }
            if (now - _titleAtMs < AfterTitleMs) return;   // the objective after the title, as the game does it
            _watch.ObjectiveShown();
            if (card.Objective.Length == 0) return;
            CoopScript.Say($"Co-op: {host}'s objective: {card.Objective}");
            CoopScript.Log($"mission card: {host}'s objective '{card.Objective}' shown");
        }

        /// <summary>The session is over or the mod stops: nothing waits, and a new session's host sends its card again.</summary>
        public void Clear()
        {
            _watch.Reset();
            _sent = ""; _labelFor = null; _label = null; _title = "";
        }
    }
}
