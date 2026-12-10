// The host's mission card and localized objective text for guests ([Gameplay] MissionCard; from IceMunkz PR #80 and
// zzyrrup's fork, notice & rules: src/Net/MissionCard.cs). Host: reads the mission's name label from the story table,
// and reads the current objective GXT hash (1491.50 f_5302 via ObjectiveLabelData) to send ID-only objlabel <block> <label>
// when known and placeholder-free, falling back to _UILOG_GET_CACHED_OBJECTIVE only when no static label is reachable
// (rcm_*, formatted ~1~/~a~ lines). Guest: requests the short text block (e.g. WNT1), resolves the objective in their own
// game language, and shows it via CoopScript.Say once cutscenes/fades/pause clear (never _UI_FEED_POST_OBJECTIVE).
using System;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionCards
    {
        public enum Style { Off, Box }
        public static Style Show = Style.Off;   // [Gameplay] MissionCard, off by default

        const int ReadEveryMs = 750, AfterTitleMs = 3500, BlockTimeoutMs = 3000;

        // Host
        readonly CardSource _source = new CardSource();
        long _readMs = long.MinValue / 2, _sentMs;
        string _sent = "", _labelFor, _label, _title = "", _lastResolvedLog;
        string _loggedNoLabelsFor, _lastHintRawLog, _cachedRawMission, _cachedRawText, _cachedMatchedLabel;
        readonly ulong[] _hashBuf = new ulong[1];
        bool _disabled;

        // Guest
        readonly CardWatch _watch = new CardWatch();
        long _titleAtMs = long.MinValue / 2, _blockWaitSince = -1;
        string _loadedBlock, _loggedWaitKey;
        bool _blockTimedOut;

        /// <summary>Host side, every tick. mission: the story (or story rcm_*) mission running here, null for none.</summary>
        public void HostTick(ServerLink link, string mission, long now)
        {
            if (now - _readMs < ReadEveryMs) return;
            _readMs = now;
            if (Show == Style.Off || _disabled) mission = null;
            if (mission != _labelFor) { _labelFor = mission; ReadTitle(mission); }
            string objBlock = null, objLabel = null, objFallback = "";
            bool hintActive = false;
            if (mission != null) ReadObjective(mission, out objBlock, out objLabel, out objFallback, out hintActive);
            // Followed alone too: a guest who joins mid-mission gets the current objective, not stale pre-mission text.
            var card = _source.Next(mission, _label, _title, objBlock, objLabel, objFallback, hintActive);
            if (link.Roster.Count < 2) { _sent = ""; return; }
            string text = card == null ? (_sent.Length > 0 && _sent != "end" ? "end" : "") : card.Write();
            if (text.Length == 0 || text == "end" && _sent == "end") return;
            if (text == _sent && now - _sentMs < MissionCard.ResendMs) return;
            if (text != _sent) CoopScript.Log("mission card for the guests: " + text.Replace('\n', '|'));
            link.SendNotice(Protocol.Broadcast, NoticeKind.MissionCard, text);
            if (text == "end") link.SendNotice(Protocol.Broadcast, NoticeKind.MissionCard, text);   // the last word, twice
            _sent = text;
            _sentMs = now;
        }

        void ReadTitle(string mission)
        {
            _label = mission == null ? null : MissionProbe.MissionLabel(mission);
            _title = _label != null ? LabelText(_label) : "";
            _lastResolvedLog = null;
            _lastHintRawLog = null;
            _cachedRawMission = null;
            _cachedRawText = null;
            _cachedMatchedLabel = null;
            if (mission == null) _loggedNoLabelsFor = null;
            if (mission != null) CoopScript.Log($"mission card: {mission} label {_label ?? "-"}, title '{_title}'");
        }

        void ReadObjective(string mission, out string objBlock, out string objLabel, out string fallback, out bool hintActive)
        {
            objBlock = null;
            objLabel = null;
            fallback = "";
            hintActive = false;
            try
            {
                int slot = ObjectiveLabelData.HashSlot(mission);
                if (slot >= 0 && ScriptMemory.Check(ScriptMemory.GameDir())
                    && ScriptMemory.Read(MISC.GET_HASH_KEY(mission), slot, _hashBuf) > 0)
                {
                    uint h = (uint)_hashBuf[0];
                    if (h != 0)
                    {
                        string lbl = ObjectiveLabelData.Lookup(mission, h, out bool hasPlaceholder);
                        if (AcceptLabel(mission, lbl, hasPlaceholder, out objBlock, out objLabel, out hintActive))
                            return;
                    }
                }

                string raw = UILOG._UILOG_GET_CACHED_OBJECTIVE() ?? "";
                if (slot < 0)
                {
                    string[] knownLabels = ObjectiveLabelData.LabelsFor(mission);
                    if (knownLabels.Length == 0)
                    {
                        if (!string.Equals(_loggedNoLabelsFor, mission, StringComparison.OrdinalIgnoreCase))
                        {
                            _loggedNoLabelsFor = mission;
                            CoopScript.Log($"objectives: no labels for {mission}: sending the host's text");
                        }
                    }
                    else if (!string.IsNullOrEmpty(raw))
                    {
                        string matched = MatchCachedLabel(mission, raw, knownLabels);
                        if (AcceptLabel(mission, matched, ObjectiveLabelData.HasPlaceholder(matched), out objBlock, out objLabel, out hintActive))
                            return;
                    }
                }

                if (MissionCard.IsControlHintText(raw))
                {
                    hintActive = true;
                    if (!string.Equals(raw, _lastHintRawLog, StringComparison.Ordinal))
                    {
                        _lastHintRawLog = raw;
                        CoopScript.Log($"objective hint ignored (input glyph): {MissionCard.Clean(raw)}");
                    }
                    return;
                }
                fallback = MissionCard.Clean(raw);
            }
            catch (Exception e)
            {
                _disabled = true;
                CoopScript.Log("mission card: disabled for this session: " + e.Message);
            }
        }

        bool AcceptLabel(string mission, string lbl, bool hasPlaceholder, out string objBlock, out string objLabel, out bool hintActive)
        {
            objBlock = null;
            objLabel = null;
            hintActive = false;
            if (string.IsNullOrEmpty(lbl)) return false;
            if (MissionCard.IsHintLabel(lbl))
            {
                hintActive = true;
                if (!string.Equals(lbl, _lastResolvedLog, StringComparison.Ordinal))
                {
                    _lastResolvedLog = lbl;
                    CoopScript.Log($"objective hint ignored: {lbl}");
                }
                return true;
            }
            if (!hasPlaceholder && HUD.DOES_TEXT_LABEL_EXIST(lbl))
            {
                objBlock = ObjectiveLabelData.TextBlock(mission);
                objLabel = lbl;
                if (!string.Equals(lbl, _lastResolvedLog, StringComparison.Ordinal))
                {
                    _lastResolvedLog = lbl;
                    CoopScript.Log($"objective: {lbl} (block {objBlock ?? "-"})");
                }
                return true;
            }
            return false;
        }

        string MatchCachedLabel(string mission, string raw, string[] knownLabels)
        {
            if (string.Equals(_cachedRawMission, mission, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_cachedRawText, raw, StringComparison.Ordinal))
                return _cachedMatchedLabel;

            _cachedRawMission = mission;
            _cachedRawText = raw;
            _cachedMatchedLabel = null;

            string rawLocal = MissionCard.CleanLocalGxt(raw);
            string rawClean = MissionCard.Clean(raw);
            for (int i = 0; i < knownLabels.Length; i++)
            {
                string lbl = knownLabels[i];
                if (!HUD.DOES_TEXT_LABEL_EXIST(lbl)) continue;
                string gxt = HUD.GET_FILENAME_FOR_AUDIO_CONVERSATION(lbl);
                if (string.IsNullOrEmpty(gxt)) continue;
                if (string.Equals(raw, gxt, StringComparison.Ordinal)
                    || (rawLocal.Length >= 4 && string.Equals(rawLocal, MissionCard.CleanLocalGxt(gxt), StringComparison.Ordinal))
                    || (rawClean.Length >= 4 && string.Equals(rawClean, MissionCard.Clean(gxt), StringComparison.Ordinal)))
                {
                    _cachedMatchedLabel = lbl;
                    return lbl;
                }
            }
            return null;
        }

        static string LabelText(string label, bool keepInputs = false)
        {
            try
            {
                if (string.IsNullOrEmpty(label) || !HUD.DOES_TEXT_LABEL_EXIST(label)) return "";
                string raw = HUD.GET_FILENAME_FOR_AUDIO_CONVERSATION(label);
                return keepInputs ? MissionCard.CleanLocalGxt(raw) : MissionCard.Clean(raw);
            }
            catch (Exception) { return ""; }
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId || link.IAmHost) return;
            var card = MissionCard.Read(text);
            if (card == null) return;
            _watch.Heard(card, now);
        }

        /// <summary>Guest side, every tick. withHost: in host's mission party; hostState: latest host state.</summary>
        public void GuestTick(bool withHost, PlayerState? hostState, string hostName, long now)
        {
            if (withHost) _watch.MarkWithHost();
            if (Show == Style.Off || (!withHost && !_watch.TitleDue && !_watch.ObjectiveDue && !_watch.Ended))
            {
                if (_watch.TitleDue || _watch.ObjectiveDue || _watch.Card != null) _watch.Reset();
                ReleaseBlock();
                _loggedWaitKey = null;
                return;
            }
            if (_watch.Card == null && !string.IsNullOrEmpty(_loadedBlock)) ReleaseBlock();
            if (!_watch.TitleDue && !_watch.ObjectiveDue) { _loggedWaitKey = null; return; }
            // Wait until cutscenes, fades, and pause menu are clear so text appears cleanly like native mission updates.
            string wait = MissionCard.WaitReason(
                withHost,
                _watch.Ended,
                Cutscenes.Playing || MissionProbe.InMissionScene,
                CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT(),
                HUD.IS_PAUSE_MENU_ACTIVE(),
                hostState.HasValue && (hostState.Value.Flags & StateFlags.InCutscene) != 0,
                hostState.HasValue && (hostState.Value.Flags & StateFlags.ScreenFaded) != 0);
            if (wait != null)
            {
                var waitingCard = _watch.Card;
                if (waitingCard != null)
                {
                    string key = waitingCard.Mission + "|" + wait;
                    if (_loggedWaitKey != key)
                    {
                        _loggedWaitKey = key;
                        CoopScript.Log($"mission card: {waitingCard.Mission} waiting ({wait})");
                    }
                }
                return;
            }
            _loggedWaitKey = null;

            var card = _watch.Card;
            if (card == null) return;

            if (!_watch.Ended && card.ObjectiveLabel != null && !string.IsNullOrEmpty(card.ObjectiveBlock)
                && !string.Equals(_loadedBlock, card.ObjectiveBlock, StringComparison.OrdinalIgnoreCase))
            {
                HUD.TEXT_BLOCK_REQUEST(card.ObjectiveBlock);
                if (!HUD.TEXT_BLOCK_IS_LOADED(card.ObjectiveBlock))
                {
                    if (_blockWaitSince < 0) _blockWaitSince = now;
                    if (now - _blockWaitSince < BlockTimeoutMs) return;
                    if (!_blockTimedOut)
                    {
                        _blockTimedOut = true;
                        CoopScript.Log($"mission card: text block {card.ObjectiveBlock} not loaded after 3 s; showing fallback");
                    }
                }
                else
                {
                    ReleaseBlock();
                    _loadedBlock = card.ObjectiveBlock;
                    _blockWaitSince = -1;
                    _blockTimedOut = false;
                }
            }

            string host = MissionCard.Clean(hostName);
            string objText = ResolveObjective(card);

            if (_watch.TitleDue)
            {
                bool ended = _watch.Ended;
                _watch.TitleShown();
                string title = card.Label != null ? LabelText(card.Label) : "";
                if (title.Length == 0) title = card.Title;
                if (title.Length == 0 && card.Label == null && objText.Length == 0)
                {
                    CoopScript.Log($"mission card: {card.Mission} has no title to show");
                    if (ended) ReleaseBlock();
                    return;
                }
                string head = title.Length > 0 ? title : card.Mission;
                string line = $"Co-op: {host}'s mission: {head}" + (!ended && objText.Length > 0 ? " - " + objText : "");
                CoopScript.Say(line);
                _watch.ObjectiveShown();   // title and initial objective on the same line
                _titleAtMs = now;
                CoopScript.Log($"mission card: {host}'s mission {card.Mission} '{title}' shown" + (ended ? " (after mission ended)" : objText.Length > 0 ? $" (obj: '{objText}')" : ""));
                if (ended) ReleaseBlock();
                return;
            }

            if (now - _titleAtMs < AfterTitleMs) return;   // show subsequent objectives after the title settles
            _watch.ObjectiveShown();
            if (objText.Length == 0) return;
            CoopScript.Say($"Co-op: {host}'s objective: {objText}");
            CoopScript.Log($"objective: {card.ObjectiveLabel ?? "-"} -> '{objText}' shown");
        }

        static string ResolveObjective(MissionCard card)
        {
            if (!string.IsNullOrEmpty(card.ObjectiveLabel))
            {
                string localized = LabelText(card.ObjectiveLabel, keepInputs: true);
                if (localized.Length > 0) return localized;
            }
            return card.Objective ?? "";
        }

        void ReleaseBlock()
        {
            _blockWaitSince = -1;
            _blockTimedOut = false;
            if (string.IsNullOrEmpty(_loadedBlock)) return;
            try { HUD._TEXT_BLOCK_DELETE(_loadedBlock); } catch (Exception) { }
            _loadedBlock = null;
        }

        /// <summary>The session is over or the mod stops: nothing waits, text block is freed, and a new session's host sends its card again.</summary>
        public void Clear()
        {
            _watch.Reset();
            ReleaseBlock();
            _sent = ""; _labelFor = null; _label = null; _title = ""; _lastResolvedLog = null; _loggedWaitKey = null;
            _loggedNoLabelsFor = null; _lastHintRawLog = null; _cachedRawMission = null; _cachedRawText = null; _cachedMatchedLabel = null;
            _disabled = false;
        }
    }
}
