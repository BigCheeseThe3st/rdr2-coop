// Story, RCM, side, companion activity & camp dialogue sync outside cutscenes ([Gameplay] MissionDialogue; wire format: src/Net/MissionDialogue.cs).
// Host: watches the active story/side/camp script's pre-extracted roots (MissionDialogueData) and reads Rockstar's
// [24 /*4*/] + .f_97 speaker table from ScriptMemory, broadcasting ID-only play/stop notices (no safe runtime native or
// global exposes the active root or audio block without the per-script table, so uncovered scripts log once and stay silent).
// Guest (in host's world + mission party + near + not in any cutscene): requests <shortCode>AUD text block for native
// localized subtitles, binds stand-in and entity copies via ADD_PED_TO_CONVERSATION, and plays the conversation.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionDialogue
    {
        const int MaxSlots = 32768, Piece = 16384, SpeakerScanMs = 1000, RootScanMs = 250, DiagEveryMs = 5000, BlockTimeoutMs = 3000;

        // Host state
        string _hostRoot, _hostMission, _speakerMission, _loggedNoTableMission, _loggedNoSpeakersMission, _resolvedSide;
        long _hostSentMs, _lastSpeakerScanMs, _lastRootScanMs, _lastDiagMs, _lastScriptScanMs;
        ulong[] _buf;
        uint[] _sideHashes, _campHashes;
        bool _hostLoggedSpeakers;
        int _hostLine = -1;
        List<KeyValuePair<string, int>> _speakers = new List<KeyValuePair<string, int>>();
        List<string> _dynamicRoots = new List<string>();

        // Guest state
        DialogueMsg _pending;
        long _pendingAt, _blockWaitSince = -1;
        bool _blockTimedOut;
        string _playingRoot, _loadedBlock;
        string _doneRoot, _noReplayLogged;   // the conversation we played here and how far (DialogueReplay)
        int _doneLine = -1, _reachedLine;
        long _playStartMs;
        readonly HashSet<string> _boundSpeakers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // [Gameplay] StoryTalkAnywhere (9 Dec 2026, a playtester's wish): a speaker whose copy is missing or far from us is
        // voiced by an invisible stand-in carried on our own character, so the line and its subtitle reach us wherever we
        // are in the party (the copy's own voice is 3D and fades a few dozen metres away). Close speakers keep their copy.
        public static bool TalkAnywhere;
        /// <summary>The invisible speakers: the guest clear keeps them (MirrorWorld).</summary>
        public static readonly HashSet<int> Proxies = new HashSet<int>();
        readonly Dictionary<string, int> _proxy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        const float ProxyBeyond = 15f;

        public void HostTick(ServerLink link, OwnedWorld owned, string mission, bool hostingParty, long now)
        {
            if (!Sync.MissionDialogue || !link.IAmHost || !hostingParty || link.Roster.Count < 2 || MissionProbe.InMissionScene)
            {
                if (!MissionProbe.InMissionScene) _loggedNoTableMission = null;
                _lastSpeakerScanMs = 0;
                SendStop(link, MissionProbe.InMissionScene ? "cutscene started" : "left mission/party");
                return;
            }
            mission = ResolveActiveScript(mission, now);
            if (string.IsNullOrEmpty(mission))
            {
                _loggedNoTableMission = null;
                _lastSpeakerScanMs = 0;
                SendStop(link, "left mission/party");
                return;
            }
            string textBlock = MissionDialogueData.TextBlock(mission);
            string[] roots = MissionDialogueData.Roots(mission);
            if (!string.Equals(_hostMission, mission, StringComparison.OrdinalIgnoreCase))
            {
                SendStop(link, "mission changed");
                _hostMission = mission;
                _speakerMission = null;
                _loggedNoSpeakersMission = null;
                _hostLoggedSpeakers = false;
                _speakers.Clear();
                _dynamicRoots.Clear();
                _lastSpeakerScanMs = 0;
                _lastRootScanMs = 0;
                _lastDiagMs = 0;
            }
            if (string.IsNullOrEmpty(textBlock))
            {
                LogNoTableOnce(mission);
                SendStop(link, "no dialogue table");
                return;
            }

            if (now - _lastSpeakerScanMs >= SpeakerScanMs)
            {
                _lastSpeakerScanMs = now;
                RefreshSpeakers(mission);
            }

            if (roots.Length == 0 && _dynamicRoots.Count == 0)
            {
                if (MissionDialogueData.FrameworkBase(mission) < 0) LogNoTableOnce(mission);
                SendStop(link, "no dialogue roots");
                return;
            }

            string active = IsRootActive(_hostRoot) ? _hostRoot : null;
            if (active == null && (!string.IsNullOrEmpty(_hostRoot) || now - _lastRootScanMs >= RootScanMs))
            {
                _lastRootScanMs = now;
                for (int i = 0; i < roots.Length; i++)
                {
                    if (IsRootActive(roots[i])) { active = roots[i]; break; }
                }
                if (active == null)
                {
                    for (int i = 0; i < _dynamicRoots.Count; i++)
                    {
                        if (IsRootActive(_dynamicRoots[i])) { active = _dynamicRoots[i]; break; }
                    }
                }
            }

            if (active == null)
            {
                SendStop(link, "conversation ended");
                LogHostDiag(mission, textBlock, roots.Length, now);
                return;
            }

            bool isNew = !string.Equals(active, _hostRoot, StringComparison.Ordinal);
            if (!isNew && now - _hostSentMs < DialogueMsg.ResendEveryMs) return;
            if ((isNew || !_hostLoggedSpeakers) && _speakers.Count == 0)
            {
                _lastSpeakerScanMs = now;
                RefreshSpeakers(mission);
            }

            int line = Math.Max(0, AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(active));
            int me = PLAYER.PLAYER_PED_ID();
            var msg = new DialogueMsg { Root = active, TextBlock = textBlock, Line = line };
            var seenHandles = new HashSet<int>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var sp in _speakers)
            {
                if (seenNames.Contains(sp.Key)) continue;
                ushort sid = sp.Value == me ? CutsceneMsg.Host : owned.IdOf(sp.Value);
                if (sid == 0 && sp.Value != me) continue;
                msg.Speakers.Add(new KeyValuePair<string, ushort>(sp.Key, sid));
                seenHandles.Add(sp.Value);
                seenNames.Add(sp.Key);
            }
            foreach (int ally in MissionRoles.Allies())
            {
                if (seenHandles.Contains(ally)) continue;
                string rname = MissionRoles.NameOf(ally);
                if (string.IsNullOrEmpty(rname)) continue;
                string upper = rname.ToUpperInvariant();
                if (!DialogueMsg.SpeakerToken(upper, 23) || seenNames.Contains(upper)) continue;
                ushort sid = owned.IdOf(ally);
                if (sid == 0) continue;
                msg.Speakers.Add(new KeyValuePair<string, ushort>(upper, sid));
                seenHandles.Add(ally);
                seenNames.Add(upper);
            }

            link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, msg.Write());
            _hostSentMs = now;
            if (!isNew && line != _hostLine) CoopScript.Log($"mission dialogue: host {active} at line {line}");
            _hostLine = line;
            if (isNew)
            {
                _hostRoot = active;
                _hostLoggedSpeakers = msg.Speakers.Count > 0;
                string spList = msg.Speakers.Count == 0 ? "none" : string.Join(", ", msg.Speakers.Select(s => s.Key));
                CoopScript.Log($"mission dialogue: host playing {active} ({textBlock}, line {line}, speakers: {spList})");
            }
            else if (!_hostLoggedSpeakers && msg.Speakers.Count > 0)
            {
                _hostLoggedSpeakers = true;
                CoopScript.Log($"mission dialogue: host updated speakers for {active}: {string.Join(", ", msg.Speakers.Select(s => s.Key))}");
            }
        }

        static bool IsRootActive(string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            if (!AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(root)) return false;
            return AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(root) || AUDIO._IS_SCRIPTED_CONVERSION_ONGOING(root);
        }

        void LogHostDiag(string mission, string textBlock, int staticCount, long now)
        {
            if (now - _lastDiagMs < DiagEveryMs) return;
            bool anyConv = AUDIO._IS_ANY_CONVERSATION_PLAYING(true);
            var activePeds = new List<string>();
            int me = PLAYER.PLAYER_PED_ID();
            CheckSpeaking(me, "me", activePeds);
            foreach (var sp in _speakers)
            {
                if (sp.Value != me) CheckSpeaking(sp.Value, sp.Key, activePeds);
            }
            if (!anyConv && activePeds.Count == 0) return;
            _lastDiagMs = now;
            CoopScript.Log($"mission dialogue diag: {mission} ({textBlock}) active=none anyConv={anyConv} staticRoots={staticCount} dynRoots={_dynamicRoots.Count} speech=[{string.Join(", ", activePeds)}]");
        }

        static void CheckSpeaking(int ped, string name, List<string> dst)
        {
            if (ped == 0 || !ENTITY.DOES_ENTITY_EXIST(ped)) return;
            bool sp = AUDIO.IS_ANY_SPEECH_PLAYING(ped);
            bool conv = AUDIO._IS_PED_IN_ANY_CONVERSATION(ped, true);
            if (sp || conv) dst.Add($"{name}:sp={sp}/conv={conv}");
        }

        void RefreshSpeakers(string mission)
        {
            if (!ScriptMemory.Check(ScriptMemory.GameDir())) return;
            uint hash = MISC.GET_HASH_KEY(mission);
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) return;
            int count = Math.Min(MaxSlots, sp > 0 && sp <= size ? sp : size);
            if (count < 98) return;
            if (_buf == null || _buf.Length < count) _buf = new ulong[MaxSlots];
            for (int at = 0; at < count; at += Piece)
                if (ScriptMemory.Read(hash, at, _buf, at, Math.Min(Piece, count - at)) <= 0) return;
            int me = PLAYER.PLAYER_PED_ID();
            int fwBase = MissionDialogueData.FrameworkBase(mission);
            var found = DialogueMsg.FindSpeakerTable(_buf, count, me, fwBase);
            if (found != null && found.Count > 0)
            {
                bool logNew = !string.Equals(_speakerMission, mission, StringComparison.OrdinalIgnoreCase) || found.Count != _speakers.Count;
                _speakers = found;
                _speakerMission = mission;
                if (logNew) CoopScript.Log($"mission dialogue: {mission} speaker table: {string.Join(", ", found.Select(s => s.Key))}");
            }
            else if (!string.Equals(_loggedNoSpeakersMission, mission, StringComparison.OrdinalIgnoreCase))
            {
                _loggedNoSpeakersMission = mission;
                string directInfo = fwBase >= 0 && fwBase + DialogueMsg.FrameworkSpeakerOffset + 97 < count
                    ? $"{_buf[fwBase + DialogueMsg.FrameworkSpeakerOffset]}/{_buf[fwBase + DialogueMsg.FrameworkSpeakerOffset + 97]}"
                    : "n/a";
                CoopScript.Log($"mission dialogue: {mission} speaker table not found yet (count={count}, size={size}, sp={sp}, fwBase={fwBase}, fwSlot5310={directInfo})");
            }
            if (fwBase >= 0)
            {
                var dyn = DialogueMsg.ReadDynamicRoots(_buf, count, fwBase);
                if (dyn.Count != _dynamicRoots.Count || !dyn.SequenceEqual(_dynamicRoots))
                {
                    _dynamicRoots = dyn;
                    if (dyn.Count > 0) CoopScript.Log($"mission dialogue: {mission} dynamic roots ({dyn.Count}): {string.Join(", ", dyn)}");
                }
            }
        }

        void SendStop(ServerLink link, string why)
        {
            if (string.IsNullOrEmpty(_hostRoot)) return;
            link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, new DialogueMsg { Stop = true, Root = _hostRoot }.Write());
            CoopScript.Log($"mission dialogue: host stopped {_hostRoot} ({why})");
            _hostRoot = null;
            _hostLoggedSpeakers = false;
            _hostSentMs = 0;
        }

        public void OnNotice(byte from, byte hostId, string text, long now)
        {
            if (from != hostId) return;
            var msg = DialogueMsg.Read(text);
            if (msg == null) return;
            if (msg.Stop)
            {
                if (_pending != null && string.Equals(_pending.Root, msg.Root, StringComparison.Ordinal)) _pending = null;
                if (string.Equals(_playingRoot, msg.Root, StringComparison.Ordinal)) StopLocal("host stopped " + msg.Root);
                if (string.Equals(_doneRoot, msg.Root, StringComparison.Ordinal)) { _doneRoot = null; _doneLine = -1; _noReplayLogged = null; }   // a later play is a new one
                return;
            }
            if (string.Equals(_playingRoot, msg.Root, StringComparison.Ordinal) && AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(msg.Root)) return;
            if (!DialogueReplay.Play(msg.Root, msg.Line, _doneRoot, _doneLine))
            {
                if (_noReplayLogged != msg.Root)
                {
                    _noReplayLogged = msg.Root;
                    CoopScript.Log($"mission dialogue: {msg.Root} already played here to line {_doneLine}; the host is at line {msg.Line}: not again until the host is past it");
                }
                return;
            }
            if (_pending != null && string.Equals(_pending.Root, msg.Root, StringComparison.Ordinal))
            {
                _pendingAt = now;
                return;
            }
            _pending = msg;
            _pendingAt = now;
            _blockWaitSince = -1;
            _blockTimedOut = false;
        }

        public void GuestTick(bool eligible, MirrorWorld mirror, Func<byte, int> standIn, byte hostId, long now)
        {
            if (!eligible)
            {
                _pending = null;
                if (_playingRoot != null) StopLocal("not eligible / cutscene");
                return;
            }
            if (_playingRoot != null && AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_playingRoot))
                _reachedLine = Math.Max(_reachedLine, AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(_playingRoot));
            if (_playingRoot != null && !AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_playingRoot))
            {
                CoopScript.Log($"mission dialogue: {_playingRoot} finished locally at line {_reachedLine} after {now - _playStartMs} ms");
                Done(_playingRoot);
                _playingRoot = null;
                _boundSpeakers.Clear();
                ClearProxies();
            }
            if (_pending == null) return;
            if (now - _pendingAt > DialogueMsg.StaleMs)
            {
                _pending = null;
                return;
            }
            if (string.Equals(_playingRoot, _pending.Root, StringComparison.Ordinal) && AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(_playingRoot))
            {
                var added = new List<string>();
                foreach (var sp in _pending.Speakers)
                {
                    if (_boundSpeakers.Contains(sp.Key)) continue;
                    int h = Speaker(sp.Key, sp.Value == CutsceneMsg.Host ? standIn(hostId) : mirror.HandleOf(sp.Value), out bool proxy);
                    if (h == 0) continue;
                    AUDIO.ADD_PED_TO_CONVERSATION(_playingRoot, h, sp.Key);
                    _boundSpeakers.Add(sp.Key);
                    added.Add(proxy ? sp.Key + " (proxy)" : sp.Key);
                }
                if (added.Count > 0)
                    CoopScript.Log($"mission dialogue: bound additional speaker(s) for {_playingRoot}: {string.Join(", ", added)}");
                _pending = null;
                return;
            }

            if (!string.IsNullOrEmpty(_pending.TextBlock) && !string.Equals(_loadedBlock, _pending.TextBlock, StringComparison.OrdinalIgnoreCase))
            {
                HUD.TEXT_BLOCK_REQUEST(_pending.TextBlock);
                if (!HUD.TEXT_BLOCK_IS_LOADED(_pending.TextBlock))
                {
                    if (_blockWaitSince < 0) _blockWaitSince = now;
                    if (now - _blockWaitSince < BlockTimeoutMs) return;
                    if (!_blockTimedOut)
                    {
                        _blockTimedOut = true;
                        CoopScript.Log($"mission dialogue: text block {_pending.TextBlock} still not loaded after 3 s; starting {_pending.Root} anyway");
                    }
                }
                else
                {
                    ReleaseBlock();
                    _loadedBlock = _pending.TextBlock;
                }
            }

            if (_playingRoot != null)
            {
                AUDIO.STOP_SCRIPTED_CONVERSATION(_playingRoot, true, true);
                _playingRoot = null;
            }
            _boundSpeakers.Clear();

            bool created = AUDIO.CREATE_NEW_SCRIPTED_CONVERSATION(_pending.Root);
            var bound = new List<string>();
            foreach (var sp in _pending.Speakers)
            {
                int h = Speaker(sp.Key, sp.Value == CutsceneMsg.Host ? standIn(hostId) : mirror.HandleOf(sp.Value), out bool proxy);
                if (h == 0) continue;
                AUDIO.ADD_PED_TO_CONVERSATION(_pending.Root, h, sp.Key);
                _boundSpeakers.Add(sp.Key);
                bound.Add(proxy ? sp.Key + " (proxy)" : sp.Key);
            }
            AUDIO.START_SCRIPT_CONVERSATION(_pending.Root, true, true, false);
            int skips = Math.Min(Math.Max(0, _pending.Line), DialogueReplay.MaxSkip);
            for (int i = 0; i < skips; i++) AUDIO.SKIP_TO_NEXT_SCRIPTED_CONVERSATION_LINE(_pending.Root);

            CoopScript.Log($"mission dialogue: playing {_pending.Root} ({_pending.TextBlock}, line {_pending.Line}, created={created}, bound=[{(bound.Count == 0 ? "none" : string.Join(", ", bound))}])");
            _playingRoot = _pending.Root;
            _reachedLine = skips; _playStartMs = now;
            _pending = null;
        }

        // How far we got with a conversation, so the host's resends don't start it over (DialogueReplay).
        void Done(string root)
        {
            if (!string.Equals(_doneRoot, root, StringComparison.Ordinal)) _noReplayLogged = null;
            _doneLine = string.Equals(_doneRoot, root, StringComparison.Ordinal) ? Math.Max(_doneLine, _reachedLine) : _reachedLine;
            _doneRoot = root;
        }

        public void StopForCutscene()
        {
            _pending = null;
            if (_playingRoot != null) StopLocal("cutscene preparing");
        }

        void StopLocal(string why)
        {
            if (_playingRoot == null) return;
            string root = _playingRoot;
            Done(root);
            _playingRoot = null;
            _boundSpeakers.Clear();
            AUDIO.STOP_SCRIPTED_CONVERSATION(root, true, true);
            ClearProxies();
            CoopScript.Log($"mission dialogue: stopped {root} ({why})");
        }

        // The ped to bind a speaker role to: its copy (or the host's stand-in), or with TalkAnywhere, when that is
        // missing, dead or farther than ProxyBeyond, the role's invisible stand-in on our own character. 0: none.
        int Speaker(string role, int h, out bool proxy)
        {
            proxy = false;
            bool usable = h != 0 && Peds.Exists(h) && !ENTITY.IS_ENTITY_DEAD(h);
            if (!TalkAnywhere) return usable ? h : 0;
            int me = PLAYER.PLAYER_PED_ID();
            if (usable && Peds.Position(h).DistanceTo(Peds.Position(me)) <= ProxyBeyond) return h;
            if (_proxy.TryGetValue(role, out int p) && Peds.Exists(p)) { proxy = true; return p; }
            p = Peds.Spawn(ENTITY.GET_ENTITY_MODEL(me), Peds.Position(me), 0f);
            if (p == 0) return usable ? h : 0;
            ENTITY.SET_ENTITY_VISIBLE(p, false);
            ENTITY.SET_ENTITY_COLLISION(p, false, false);
            ENTITY.SET_ENTITY_INVINCIBLE(p, true);
            ENTITY.ATTACH_ENTITY_TO_ENTITY(p, me, 0, 0f, 0f, 0.6f, 0f, 0f, 0f, false, false, false, false, 0, true, false, false);
            _proxy[role] = p;
            Proxies.Add(p);
            proxy = true;
            return p;
        }

        void ClearProxies()
        {
            if (_proxy.Count == 0) return;
            foreach (int p in _proxy.Values) if (Peds.Exists(p)) { ENTITY.DETACH_ENTITY(p, false, false); Peds.Delete(p); }
            _proxy.Clear();
            Proxies.Clear();
        }

        void ReleaseBlock()
        {
            if (string.IsNullOrEmpty(_loadedBlock)) return;
            HUD._TEXT_BLOCK_DELETE(_loadedBlock);
            _loadedBlock = null;
        }

        string ResolveActiveScript(string storyMission, long now)
        {
            if (!string.IsNullOrEmpty(storyMission)) return storyMission;
            if (now - _lastScriptScanMs < SpeakerScanMs) return _resolvedSide;
            _lastScriptScanMs = now;
            _resolvedSide = FindRunning(MissionDialogueData.SideScripts, ref _sideHashes)
                         ?? FindRunning(MissionDialogueData.CampScripts, ref _campHashes);
            return _resolvedSide;
        }

        static string FindRunning(string[] names, ref uint[] hashes)
        {
            if (hashes == null)
            {
                hashes = new uint[names.Length];
                for (int i = 0; i < names.Length; i++) hashes[i] = MISC.GET_HASH_KEY(names[i]);
            }
            for (int i = 0; i < hashes.Length; i++)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(hashes[i]) > 0) return names[i];
            return null;
        }

        void LogNoTableOnce(string mission)
        {
            if (string.Equals(_loggedNoTableMission, mission, StringComparison.OrdinalIgnoreCase)) return;
            _loggedNoTableMission = mission;
            CoopScript.Log($"mission dialogue: no dialogue table for {mission}: its conversations aren't sent");
        }

        public void Reset()
        {
            _hostRoot = null; _hostMission = null; _speakerMission = null; _loggedNoTableMission = null; _resolvedSide = null;
            _hostSentMs = 0; _lastSpeakerScanMs = 0; _lastRootScanMs = 0; _lastDiagMs = 0; _lastScriptScanMs = 0;
            _speakers.Clear();
            _dynamicRoots.Clear();
            _pending = null;
            _doneRoot = null; _doneLine = -1; _noReplayLogged = null; _hostLine = -1;
            if (_playingRoot != null)
            {
                AUDIO.STOP_SCRIPTED_CONVERSATION(_playingRoot, true, true);
                _playingRoot = null;
            }
            ClearProxies();
            ReleaseBlock();
        }
    }
}
