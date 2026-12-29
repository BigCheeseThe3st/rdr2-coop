// The host's world for guests (0.9.0-beta.9, [Gameplay] HostWorld; the format and checks: src/Net/WorldShare.cs, the
// queued transitions & settle gate: src/Net/StoryPull.cs, the guest's saves: src/Net/SaveGuard.cs).
// Host: holds streaming while restarting/loading (SettleGate), bumps its world epoch on script restarts, chapter,
// camp or character changes, sends reswap, and streams diffs + sums twice a second.
// Guest: queues Join/Leave/Reswap transitions through HostWorldQueue with named blockers, tells the player what is
// waiting, rejects diffs from mismatched epochs, catches up live after brief link blips when unchanged, and places
// safely next to the host behind the restore fade. Ticked every frame (CoopScript.HostWorldTick).
//
// 1491.50 story/prologue internals used by StoryPull (#107):
// - Global_1572887.f_12 is Story/MP mode (-1 in SP, 0 in MP), not active-mission state. Running mission deed is
//   Global_1572864.f_8 (-1 idle, 1..770 running) plus active threads in MissionProbe.Names.
// - startup_sp.c:472 FORCE_CLEANUP(2) skips winter1.c:13857-13882 cleanup; FORCE_CLEANUP(1 << 12) (4096) aborts cleanly
//   behind the fade and clears Ch.1 residuals (WEATHERVOL_CHPT1_SNOWSTORM IPL, Win_Intro/Main_World cullbox, snow).
// - Colter winter boundary checks Global_1897952.f_38/.f_39/.f_40 (relocated by Chapter1Boundary).
// - Leaving before winter1 completes triggers main.c:157 SP flow reset (Global_1572864.f_3 = 4136), so own-mission.txt
//   suppresses AutosaveTick until reload.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class HostWorld
    {
        public static bool On = true;
        public static bool Pull = true;   // [Gameplay] StoryPull=Yes: end own Ch.1 / story mission behind fade to join (#107)
        public static bool Swapping { get; private set; }   // the restore is running: the screen is ours (black); others keep off
        public static bool HoldsParty { get; private set; }   // StoryPull: holding MissionParty prompts/moves while swapping/pulling
        public static bool EndsOwnMissions => On && Pull && !Sync.OwnMissionsAsGuest;

        const int Flags = 1572864 + 3, Restart = 43889, SpMode = 1572887 + 12, MissionStageRecord = 1572864 + 8, Chapter = 4323, Camp = 4324, Model = 79, Spawned = 21;
        const int StoryMissionTable = 1835011, StoryMissionSize = 74, FlowControlFlags = 1935630, SuppressFlowMissionNow = 1 << 20;
        // WS_COLTER_STAGE_WINTER1_INTRO: main.c:32326 (func_847 = 44) -> main.c:15868-15873 (Global_40.f_283[44/31] bit 44%31).
        // Global_40.f_283 length header is at Global_323 (13); element [1] bit 13 is at Global_325.
        const int ColterWorldStateGlobal = 325, ColterWinter1IntroBit = 1 << 13;
        const int EndMissionTimeoutMs = 20000, WaitDiagEveryMs = 5000, IplScanEveryMs = 1000, IplRepeatMs = 5000, IplApplyEveryMs = 2000, HostSilentAfterMs = 8000, HostSilentSayMs = 10000;
        const string OwnMissionFileName = "own-mission.txt";
        // Story flow: the save keeps a copy at Global_40.f_40 (243 slots), the running scripts use Global_1879534.f_7301;
        // the game copies one to the other at save (flow_controller func_1492) and load (startup_sp func_128).
        const int FlowSave = 80, FlowLive = 1879534 + 7301, FlowSlots = 243;
        const int JoinAfterMs = 8000, AskEveryMs = 4000, MissEveryMs = 2000, GuardEveryMs = 2000, SwapTimeoutMs = 90000, RetryLeaveMs = 15000;
        // A dropped connection waits this long before our own story comes back: a guest whose link blipped went to their
        // own story and straight back into the host's, two swaps a time (a tester, 30 Oct, three times in half an hour).
        const int DropGraceMs = 30000;
        // A guest's own player (cash, horse, items, clothes: WorldLayout.Own) goes into own-world.bin every CheckpointMs while
        // in the host's story, and the game saves their own story as soon as it's back (the author, 30 Oct: what a guest buys in
        // the host's game should reach their own save by itself). After a crash the checkpoint can be brought back (asked).
        const int CheckpointMs = 120000, CheckpointRetryMs = 15000, AutosaveAfterMs = 3000;
        const uint AutosaveType = 0xF4AE69EC;   // SAVEGAMETYPE_SP_AUTOSAVE, as the game's own autosaves (flow_controller, long_update)
        long _lastCheckpointMs, _autosaveAt = -1, _askRecoverMs = -1, _lastRecoverSay;
        bool _ownFromFile, _ownRestartTimedOut;   // the leave restores own-world.bin's own player as it is (the checkpoint), not the live one; timed-out Ch.1 restart cleared intro hold
        long _outSinceMs = -1;
        static readonly string GameDir = "RDR2Coop", OwnDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RDR2Coop");
        internal static readonly string ModDir = ModFolder.Pick(GameDir, OwnDir);
        static readonly string Root = Path.Combine(ModDir, "backup");
        static readonly string OwnFile = Path.Combine(Root, "own-world.bin");
        static readonly string OwnMissionFile = Path.Combine(Root, OwnMissionFileName);
        // Written when we start taking our own story back, deleted once it's back in the game: a mod that starts again
        // before then (the loader starts it twice when a save loads, 30 Oct: the second start only ended the guard and
        // left a guest in the host's story with saving unguarded) finishes the job.
        static readonly string LeaveFile = Path.Combine(Root, "leave.pending");

        // host
        readonly Dictionary<byte, Queue<string>> _outgoing = new Dictionary<byte, Queue<string>>();
        readonly Dictionary<byte, (uint id, List<string> pieces)> _transfers = new Dictionary<byte, (uint, List<string>)>();
        readonly HashSet<byte> _guests = new HashSet<byte>();
        readonly SettleGate _hostGate = new SettleGate();
        ulong[] _sent, _scratch;
        uint _seq, _transfer, _epoch = 1;
        int _hostChapter = -1, _hostCamp = -1;
        uint _hostModel;
        bool _hostWasRestarting, _hostSawMainGone;
        long _lastDiffMs, _lastSumsMs, _lastPieceMs, _lastIplScanMs, _lastIplSendMs;
        string _lastHostIplLine;

        // guest
        enum G { Off, Asking, EndingMission, Swapping, Joined, LeavePending, Leaving }
        G _g = G.Off;
        readonly WorldStateAssembler _asm = new WorldStateAssembler();
        readonly HostWorldQueue _queue = new HostWorldQueue();
        readonly Chapter1Boundary _ch1Boundary = new Chapter1Boundary();
        HashSet<uint> _hostIpls = new HashSet<uint>();
        readonly HashSet<uint> _appliedIpls = new HashSet<uint>();
        ulong[] _world, _pending;      // our view of the host's world; a world waiting to be swapped in
        bool _pendingOwn, _reasking, _endOwnStarted, _endOwnCh1, _endOwnForLeave, _heldFlowSuppress, _loggedHostSilent, _cancelledOwnRestartForJoin;   // leaving; asking again while joined; aborting story mission
        string _reaskReason = "", _lastHostName = "", _postLeaveMission = "";
        SaveGuard _guard;              // set = we're (or may be) in someone else's story: saves guarded
        long _connectedMs = -1, _lastAskMs, _lastMissMs, _lastGuardMs, _lastChunkAskMs, _leaveFailedMs = -RetryLeaveMs, _holdFadeSinceMs = -1, _endingMissionMs = -1, _lastAbortMs = -1, _lastWaitDiagMs = -WaitDiagEveryMs, _nowMs, _restartingOwnMissionMs = -1, _lastIplApplyMs, _askingSinceMs = -1, _lastWaitHostSayMs = -1, _lastJoinedMissionWarnMs = -10000;
        uint _lastSumsSeq = uint.MaxValue, _lastDiffSeq, _guestEpoch;
        int _swapStep, _leftRepeats, _lastHostTimeMs = -1;
        long _swapMs;
        byte _host;
        bool _holdFade;
        Vec3? _lastSafeHostPos;
        readonly Func<byte, PlayerState?> _stateOf;

        public HostWorld(Func<byte, PlayerState?> stateOf) { _stateOf = stateOf; }

        public bool InHostStory => _guard != null;
        /// <summary>A guest whose join into the host's story is still waiting (asking for the world, or queued).</summary>
        public bool JoinWaiting => On && !InHostStory && (_g == G.Asking || _queue.Kind == WorldMoveKind.Join || _queue.Kind == WorldMoveKind.CharacterSwitch);
        public bool StoryPullTimedOut { get; private set; }
        public bool RestartingOwnMission { get; private set; }
        public string Status => _queue.StatusText(_lastHostName);
        public bool Joined => _g == G.Joined;
        public Action BeforeOwnRestore;

        /// <summary>Every frame, connected or not, host or guest.</summary>
        public void Tick(ServerLink link, long now)
        {
            _nowMs = now;
            PostLeaveTick(now);
            bool connected = link != null && link.State == LinkState.Connected;
            if (_g == G.EndingMission) { HoldsParty = true; EndOwnMissionTick(link, now); return; }
            if (_g == G.Swapping || _g == G.Leaving) { HoldsParty = true; SwapTick(link, now); return; }
            bool inHostStory = InHostStory;
            bool inIntro = !inHostStory && IsPrologueIntroNow(out _, out _);
            bool ownCut = !inHostStory && MissionProbe.InMissionScene;
            bool joinPending = connected && !link.IAmHost && On && (_g == G.Asking || _queue.Kind == WorldMoveKind.Join || _queue.Kind == WorldMoveKind.CharacterSwitch);
            bool ch1NotJoined = connected && !link.IAmHost && On && _g != G.Joined && MissionProbe.GlobalsOk && MissionProbe.GInt(Chapter) == 0;
            if (inHostStory || (_g == G.Off && _restartingOwnMissionMs < 0 && !inIntro && Game.Player != null && PLAYER.IS_PLAYER_CONTROL_ON(Game.Player.Handle)))
                _ownRestartTimedOut = false;
            HoldsParty = StoryPull.HoldParty(Swapping, false, joinPending, inIntro, ownCut, RestartingOwnMission, ch1NotJoined)
                         || (!inHostStory && _queue.Kind == WorldMoveKind.Leave);
            GuardTick(now);
            CheckpointTick(now);
            AutosaveTick(now);
            if (_askRecoverMs >= 0) AskRecover(now);
            if (connected && _leftRepeats > 0 && now - _lastAskMs >= 1000) { _leftRepeats--; _lastAskMs = now; link.SendNotice(_host, NoticeKind.WorldShare, "left"); }
            if (connected && link.IAmHost && !InHostStory && _g == G.Off) { HoldsParty = false; _ch1Boundary.Restore(); HostTick(link, now); return; }
            GuestTick(link, connected && !link.IAmHost && link.Roster.Count > 1, now);
        }

        // ---- host ----------------------------------------------------------------------------------------------

        void HostTick(ServerLink link, long now)
        {
            if (_guests.Count == 0 && _outgoing.Count == 0) { _sent = null; _hostChapter = -1; _hostWasRestarting = false; _hostSawMainGone = false; _lastHostIplLine = null; return; }
            int mainCount = SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(MISC.GET_HASH_KEY("main"));
            bool restarting = (MissionProbe.GInt(Flags) & 32) != 0;
            bool meMissing = Game.Player == null || Game.Player.Character == null || !Game.Player.Character.Exists();
            bool dead = !meMissing && ENTITY.IS_ENTITY_DEAD(Game.Player.Character.Handle);
            bool faded = CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT();
            bool saving = MISC._GET_STATUS_OF_SAVEGAME_OPERATION(0) == 1 || MISC._GET_STATUS_OF_SAVEGAME_OPERATION(1) == 1;
            if (restarting) _hostWasRestarting = true;
            if (mainCount == 0) _hostSawMainGone = true;
            bool hostBusy = restarting || meMissing || dead || faded || saving || mainCount == 0 || !Ready();
            if (_hostGate.Tick(hostBusy, now))
                CoopScript.Log(_hostGate.IsOpen ? "host world: host settled: resuming world stream" : "host world: holding world stream while host is restarting or faded");

            if (now - _lastPieceMs >= 100 && _hostGate.IsOpen)   // full transfers, paced while settled
            {
                _lastPieceMs = now;
                foreach (var kv in _outgoing.ToList())
                {
                    for (int i = 0; i < WorldShare.PiecesPerTick && kv.Value.Count > 0; i++) link.SendNotice(kv.Key, NoticeKind.WorldShare, kv.Value.Dequeue());
                    if (kv.Value.Count == 0) _outgoing.Remove(kv.Key);
                }
            }
            if (_guests.Count == 0 || hostBusy || !_hostGate.IsOpen) return;

            int ch = MissionProbe.GInt(Chapter), camp = MissionProbe.GInt(Camp);
            uint model = SelfLook.RealStoryModel;   // beta.18: Appear as rewrites global 79; the real character only
            if (_hostChapter < 0) { _hostChapter = ch; _hostCamp = camp; _hostModel = model; _hostWasRestarting = false; _hostSawMainGone = false; }
            else
            {
                string bump = _hostSawMainGone || _hostWasRestarting ? "scripts restarted"
                            : ch != _hostChapter ? "chapter changed"
                            : camp != _hostCamp ? "camp moved"
                            : model != _hostModel ? "character changed"
                            : null;
                if (bump != null)
                {
                    _hostChapter = ch; _hostCamp = camp; _hostModel = model;
                    _hostWasRestarting = false; _hostSawMainGone = false;
                    uint oldEpoch = _epoch;
                    _epoch++;
                    _sent = null;
                    _outgoing.Clear();
                    _transfers.Clear();
                    string msg = WorldShare.FormatReswap(_epoch, bump);
                    CoopScript.Log($"host world: epoch {oldEpoch} -> {_epoch} ({bump}): sending reswap to {_guests.Count} guest(s)");
                    foreach (byte g in _guests) link.SendNotice(g, NoticeKind.WorldShare, msg);
                    return;
                }
            }

            if (now - _lastDiffMs >= WorldShare.SendEveryMs)
            {
                _lastDiffMs = now;
                if (_scratch == null) _scratch = new ulong[WorldLayout.Total];
                ReadLive(_scratch);
                if (_sent != null)
                {
                    var lines = WorldShare.Diff(++_seq, _sent, _scratch, _epoch);
                    List<string> plain = null;   // the same changes without the epoch tag, for guests older than beta.26
                    foreach (byte g in _guests)
                    {
                        var ls = lines;
                        if (EpochFor(g) == 0) { if (plain == null) plain = WorldShare.Diff(_seq, _sent, _scratch, 0); ls = plain; }
                        foreach (var l in ls) link.SendNotice(g, NoticeKind.WorldShare, l);
                    }
                    if (lines.Count > 8) CoopScript.Log($"host world: {lines.Count} change lines this time");
                }
                var t = _sent ?? new ulong[WorldLayout.Total];   // reuse the two buffers (no 290 KB garbage twice a second)
                _sent = _scratch; _scratch = t;
            }
            if (now - _lastSumsMs >= WorldShare.SumsEveryMs && _sent != null)
            {
                _lastSumsMs = now;
                foreach (byte g in _guests) foreach (var l in WorldShare.Sums(_seq, _sent, EpochFor(g))) link.SendNotice(g, NoticeKind.WorldShare, l);
            }
            if (now - _lastIplScanMs >= IplScanEveryMs)
            {
                _lastIplScanMs = now;
                var active = new List<uint>();
                foreach (uint h in MissionIpls.Known)
                    if (STREAMING.IS_IPL_ACTIVE_HASH(h)) active.Add(h);
                string iplLine = MissionIpls.FormatNotice(active);
                bool changed = iplLine != _lastHostIplLine;
                if (changed)
                {
                    _lastHostIplLine = iplLine;
                    if (active.Count > 0 || now > IplScanEveryMs)
                        CoopScript.Log($"host world: active mission IPLs changed ({active.Count}): {iplLine}");
                }
                if (changed || now - _lastIplSendMs >= IplRepeatMs)
                {
                    _lastIplSendMs = now;
                    foreach (byte g in _guests) link.SendNotice(g, NoticeKind.WorldShare, iplLine);
                }
            }
        }

        // 0.9.0 guests drop every world line ending in " e=N" and stay in their own story without a word (10 Dec, artic's report).
        uint EpochFor(byte guest) => RDR2Coop.Net.Relay.BuildById.TryGetValue(guest, out var b) && !WorldShare.KnowsEpochs(b) ? 0 : _epoch;

        void HostNotice(byte from, string text, ServerLink link)
        {
            if (InHostStory || _g != G.Off) return;   // we're in someone else's story ourselves: never serve it on
            var f = text.Split(' ');
            switch (f[0])
            {
                case "want":
                    if (!Ready()) { CoopScript.Log($"host world: {link.NameOf(from)} asked, but " + (MissionProbe.GlobalsWaiting ? "the game's scripts don't have our new body yet: they ask again" : "this game's globals don't match the 1491.50 layout")); return; }
                    if (!_hostGate.IsOpen) { CoopScript.Log($"host world: {link.NameOf(from)} asked while host is busy: waiting to settle"); return; }
                    var live = new ulong[WorldLayout.Total];
                    ReadLive(live);
                    var pieces = WorldShare.Pieces(++_transfer, WorldShare.Pack(live), SelfLook.RealStoryModel, EpochFor(from));
                    _transfers[from] = (_transfer, pieces);
                    _outgoing[from] = new Queue<string>(pieces);
                    _guests.Add(from);
                    _sent = null;   // the next diff starts from the next read
                    _lastIplSendMs = 0;   // push active mission IPLs on the very next host tick
                    CoopScript.Log($"host world: sending our world (epoch {_epoch}) to {link.NameOf(from)} ({pieces.Count} pieces)");
                    break;
                case "miss":
                    if (f.Length < 3 || !_transfers.TryGetValue(from, out var tr) || f[1] != tr.id.ToString()) return;
                    if (!_outgoing.TryGetValue(from, out var q)) _outgoing[from] = q = new Queue<string>();
                    foreach (var p in f.Skip(2).Take(256)) if (int.TryParse(p, out int i) && i >= 0 && i < tr.pieces.Count) q.Enqueue(tr.pieces[i]);
                    break;
                case "chunk":
                    if (_sent != null && _guests.Contains(from) && f.Length == 2 && int.TryParse(f[1], out int c) && c >= 0 && c < WorldLayout.Chunks)
                        foreach (var l in WorldShare.Chunk(_seq, _sent, c, EpochFor(from))) link.SendNotice(from, NoticeKind.WorldShare, l);
                    break;
                case "left":
                    if (_guests.Remove(from)) CoopScript.Log($"host world: {link.NameOf(from)} is back in their own world");
                    _transfers.Remove(from); _outgoing.Remove(from);
                    break;
            }
        }

        public void OnRosterLeft(byte id) { _guests.Remove(id); _outgoing.Remove(id); _transfers.Remove(id); }

        // ---- guest ---------------------------------------------------------------------------------------------

        void GuardTick(long now)
        {
            if (_guard == null || now - _lastGuardMs < GuardEveryMs) return;
            _lastGuardMs = now;
            try { foreach (var d in _guard.Check()) CoopScript.Log("host world: save guard: " + d); }
            catch (Exception e) { CoopScript.Log("host world: save guard (will retry): " + e.Message); }
        }

        void GuestTick(ServerLink link, bool inSession, long now)
        {
            bool connected = link != null && link.State == LinkState.Connected;
            if (connected && link.HostId != 0) _lastHostName = link.NameOf(link.HostId);
            if (connected && _host != 0 && _stateOf(_host) is PlayerState hs)
            {
                StoryPull.SafeHostPosition(hs.Position, hs.Pose, hs.Mounted, hs.VehicleId, hs.Dead, ref _lastSafeHostPos);
                if (_g == G.Joined && InHostStory && StoryPull.HostRestarted(_lastHostTimeMs, hs.TimeMs))
                {
                    uint nextEpoch = _guestEpoch + 1;
                    CoopScript.Log($"host world: epoch {_guestEpoch} -> {nextEpoch} (host restarted): reswap queued");
                    _queue.Request(WorldMoveKind.Reswap, "host restarted", now);
                }
                _lastHostTimeMs = hs.TimeMs;
            }
            else if (!connected)
            {
                _lastHostTimeMs = -1;
            }

            if (_holdFade)
            {
                bool hostClear = !inSession || (_stateOf(_host) is PlayerState h2 && !StoryPull.KeepFadedForHostCutscene(h2.Flags));
                if (hostClear || now - _holdFadeSinceMs > 60000)
                {
                    _holdFade = false;
                    if (CAM.IS_SCREEN_FADED_OUT()) CAM.DO_SCREEN_FADE_IN(800);
                    CoopScript.Log("host world: host cutscene over: fade lifted");
                }
            }

            bool want = On && inSession;
            if (_g == G.LeavePending && !_queue.HasMove)
                _queue.Request(WorldMoveKind.Leave, "retry leave", now);

            // Leaving: out of the host's session for DropGraceMs (the saves stay guarded meanwhile), or a new host.
            if (InHostStory && !want)
            {
                if (_g == G.LeavePending || _queue.Kind == WorldMoveKind.Leave)
                {
                    _outSinceMs = -1;
                    ProcessQueue(link, now);
                    return;
                }
                if (_outSinceMs < 0) { _outSinceMs = now; CoopScript.Log($"host world: out of the host's session: staying in their story for {DropGraceMs / 1000} s in case it's a blip"); }
                if (now - _outSinceMs >= DropGraceMs)
                {
                    _outSinceMs = -1;
                    BeginLeave("out of the host's session", now);
                    ProcessQueue(link, now);
                }
                return;
            }
            if (_outSinceMs >= 0)
            {
                _outSinceMs = -1;
                if (InHostStory && link != null && link.HostId == _host) { Reask(link, "blip", "back in the host's session", now); return; }
            }
            if (InHostStory && link != null && link.HostId != _host)
            {
                // Begun once, then carried through: begun again every tick, it never happened while connected.
                if (_g != G.LeavePending) BeginLeave($"the host changed ({_host} -> {link.HostId})", now);
                ProcessQueue(link, now);
                return;
            }
            if (!want)
            {
                _connectedMs = -1;
                _askingSinceMs = -1;
                _ch1Boundary.Restore();
                if (_g == G.Asking) { _g = G.Off; _pending = null; _asm.Reset(); _cancelledOwnRestartForJoin = false; }
                if (_queue.Kind != WorldMoveKind.Leave) _queue.Clear();
                if (_queue.Kind == WorldMoveKind.Leave) ProcessQueue(link, now);
                return;
            }

            if (InHostStory && _g == G.Joined && MissionProbe.GlobalsOk && MissionProbe.GInt(Chapter) == 0)
            {
                Vec3 center = _host != 0 && _stateOf(_host) is PlayerState curHost && StoryPull.InWorldBounds(curHost.Position, 0, 43)
                    ? curHost.Position
                    : _lastSafeHostPos ?? WorldLayout.CampAnchor(0, 43);
                _ch1Boundary.EnsureAt(center, now);
            }
            else
            {
                _ch1Boundary.Restore();
            }

            if (InHostStory && _g == G.Joined)
            {
                SyncGuestIpls(now);
                if (EndsOwnMissions && now - _lastJoinedMissionWarnMs >= 10000 && OwnStoryMission() is string unexpectedOwn)
                {
                    _lastJoinedMissionWarnMs = now;
                    CoopScript.Log($"host world: warning: own mission {unexpectedOwn} is running while Joined (keeping flow bit 1<<20 held)");
                }
            }

            if (_connectedMs < 0) _connectedMs = now;
            if (_g == G.Off && !InHostStory && !_queue.HasMove && now - _connectedMs > JoinAfterMs)
            {
                if (MissionProbe.GlobalsWaiting) return;   // a moment after the mod restarted: not a different build
                if (!Ready()) { CoopScript.Log("host world: this game's globals don't match the 1491.50 layout: staying in our own world"); On = false; return; }
                _queue.Request(WorldMoveKind.Join, "session joined", now);
            }

            if (_g == G.Asking && _queue.Kind != WorldMoveKind.Leave)
            {
                if (link.HostId != _host) StartAsking(link.HostId);   // the host changed while we asked (not in their story yet)
                if (now - _lastAskMs >= AskEveryMs && !_asm.Started) { _lastAskMs = now; link.SendNotice(_host, NoticeKind.WorldShare, "want"); }
                if (!_asm.Started && _askingSinceMs >= 0 && now - _askingSinceMs >= HostSilentAfterMs
                    && (_lastWaitHostSayMs < 0 || now - _lastWaitHostSayMs >= HostSilentSayMs))
                {
                    _lastWaitHostSayMs = now;
                    if (!_loggedHostSilent)
                    {
                        _loggedHostSilent = true;
                        CoopScript.Log($"host world: no reply from {link.NameOf(_host)} after {(now - _askingSinceMs) / 1000} s (their game may be paused or loading)");
                    }
                    CoopScript.Say($"Co-op: waiting for {link.NameOf(_host)} (their game may be paused or loading)");
                }
                if (_asm.Started && now - _lastMissMs >= MissEveryMs)
                {
                    _lastMissMs = now;
                    var miss = _asm.Missing();
                    if (miss.Count > 0) link.SendNotice(_host, NoticeKind.WorldShare, "miss " + _asm.Id + " " + string.Join(" ", miss.Take(120)));
                }
            }

            ProcessQueue(link, now);
        }

        void ProcessQueue(ServerLink link, long now)
        {
            if (!_queue.HasMove) return;

            if (_queue.Kind == WorldMoveKind.Leave && _g == G.LeavePending && now - _leaveFailedMs < RetryLeaveMs)
                return;

            var blocker = CurrentBlocker(_queue.Kind);
            bool ready = _queue.Evaluate(blocker, now, out bool blockerChanged, out bool stuckNow, out long waitSec);
            if (!ready)
            {
                if (blockerChanged)
                {
                    CoopScript.Log($"host world: {_queue.MoveSlug()} queued: waiting for {WorldBlockerInfo.Slug(blocker)} ({waitSec} s)");
                    if (!_queue.SubtitleShown && _queue.SubtitleText(_lastHostName) is string sub)
                    {
                        _queue.SubtitleShown = true;
                        CoopScript.Say(sub);
                    }
                }
                if (blockerChanged || now - _lastWaitDiagMs >= WaitDiagEveryMs)
                {
                    _lastWaitDiagMs = now;
                    CoopScript.Log($"host world: {_queue.MoveSlug()} waiting: {FormatWaitDiagnostics()}");
                }
                if (stuckNow)
                    CoopScript.Log($"host world: {_queue.MoveSlug()} queued: still waiting for {WorldBlockerInfo.Slug(blocker)} after {waitSec} s (never forced)");
                return;
            }

            switch (_queue.Kind)
            {
                case WorldMoveKind.Leave:
                    if (_pendingOwn)
                    {
                        if (OwnStoryMission() is string leaveMission) BeginMissionEndAndSwap(leaveMission, now, forLeave: true);
                        else BeginSwap(link, now);
                    }
                    break;
                case WorldMoveKind.Reswap:
                    if (_g == G.Joined)
                    {
                        Reask(link, _queue.Reason, _queue.Reason, now);
                        _queue.Request(WorldMoveKind.Join, _queue.Reason, now);
                        return;
                    }
                    if (_g == G.Asking && _pending != null && _askRecoverMs < 0 && _autosaveAt < 0)
                    {
                        if (EndsOwnMissions && OwnStoryMission() is string reswapMission)
                            BeginMissionEndAndSwap(reswapMission, now, forLeave: false);
                        else
                            BeginSwap(link, now);
                    }
                    break;
                case WorldMoveKind.Join:
                case WorldMoveKind.CharacterSwitch:
                    if (_g == G.Off && !InHostStory && link != null)
                    {
                        StartAsking(link.HostId);
                        CoopScript.Log($"host world: asking {link.NameOf(_host)} for their world");
                    }
                    if (_g == G.Asking && _pending != null && _askRecoverMs < 0 && _autosaveAt < 0)
                    {
                        if (!InHostStory && EndsOwnMissions && OwnStoryMission() is string missionName)
                            BeginMissionEndAndSwap(missionName, now, forLeave: false);
                        else
                            BeginSwap(link, now);
                    }
                    break;
            }
        }

        bool IsPrologueIntroNow(out bool winIntroState, out bool hasControl)
        {
            int ch = MissionProbe.GlobalsOk ? MissionProbe.GInt(Chapter) : -1;
            winIntroState = MissionProbe.GlobalsOk && (MissionProbe.GInt(ColterWorldStateGlobal) & ColterWinter1IntroBit) != 0;
            hasControl = Game.Player != null && PLAYER.IS_PLAYER_CONTROL_ON(Game.Player.Handle);
            return StoryPull.IsPrologueIntro(ch, OwnStoryMission(), winIntroState, hasControl);
        }

        WorldBlocker CurrentBlocker(WorldMoveKind move)
        {
            if (Swapping || _g == G.EndingMission) return WorldBlocker.Swap;
            if (!Ready() || Game.Player == null || Game.Player.Character == null || !Game.Player.Character.Exists())
                return WorldBlocker.Loading;
            if (MissionProbe.GlobalsOk && (MissionProbe.GInt(35) != Game.Player.Character.Handle || MissionProbe.GInt(SpMode) != -1))
                return WorldBlocker.Loading;
            if (move == WorldMoveKind.Join && !InHostStory
                && StoryPull.ShouldBlockOnPrologueIntro(IsPrologueIntroNow(out _, out _), RestartingOwnMission, _ownRestartTimedOut || _cancelledOwnRestartForJoin))
                return WorldBlocker.Intro;
            if (MissionProbe.InMissionScene) return WorldBlocker.Cutscene;
            if ((CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT())
                && !(move == WorldMoveKind.Join && StoryPull.IgnoreSelfFadeForJoin(RestartingOwnMission, MissionProbe.InMissionScene)))
                return WorldBlocker.Fade;
            if (ENTITY.IS_ENTITY_DEAD(Game.Player.Character.Handle)) return WorldBlocker.Dead;
            if (MISC._GET_STATUS_OF_SAVEGAME_OPERATION(0) == 1 || MISC._GET_STATUS_OF_SAVEGAME_OPERATION(1) == 1)
                return WorldBlocker.Saving;
            string runningOwn = OwnStoryMission();
            bool ownMission = runningOwn != null;
            if (ownMission && move == WorldMoveKind.Join && !(EndsOwnMissions && !StoryPullTimedOut))
                return WorldBlocker.OwnMission;
            if (Activities.Busy) return WorldBlocker.Activity;
            if (move != WorldMoveKind.Leave && _askRecoverMs >= 0)
                return WorldBlocker.Question;   // a Y brings our own story back first, so the join waits for the answer
            if (move != WorldMoveKind.Leave && _autosaveAt >= 0)
                return WorldBlocker.Saving;
            if (move != WorldMoveKind.Leave && !InHostStory && SearchingSaves()) return WorldBlocker.SaveSearch;
            return WorldBlocker.None;
        }

        string FormatWaitDiagnostics()
        {
            bool ready = Ready();
            bool pedOk = Game.Player != null && Game.Player.Character != null && Game.Player.Character.Exists();
            int g35 = MissionProbe.GlobalsOk ? MissionProbe.GInt(35) : 0;
            int spMode = MissionProbe.GlobalsOk ? MissionProbe.GInt(SpMode) : 0;
            int stageRecord = MissionProbe.GlobalsOk ? MissionProbe.GInt(MissionStageRecord) : -1;
            bool cutscene = MissionProbe.InMissionScene;
            bool fade = CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT();
            bool dead = pedOk && ENTITY.IS_ENTITY_DEAD(Game.Player.Character.Handle);
            bool saving = MISC._GET_STATUS_OF_SAVEGAME_OPERATION(0) == 1 || MISC._GET_STATUS_OF_SAVEGAME_OPERATION(1) == 1;
            string ownMission = OwnStoryMission() ?? "none";
            bool activity = Activities.Busy;
            bool loading = !ready || !pedOk || (MissionProbe.GlobalsOk && (g35 != Game.Player.Character.Handle || spMode != -1));
            IsPrologueIntroNow(out bool winIntro, out bool hasCtrl);
            return $"cutscene={(cutscene ? 1 : 0)}, fade={(fade ? 1 : 0)}, dead={(dead ? 1 : 0)}, saving={(saving ? 1 : 0)}, " +
                   $"question={(_askRecoverMs >= 0 ? 1 : 0)}, autosave={(_autosaveAt >= 0 ? 1 : 0)}, " +
                   $"ownMission={ownMission} (stageRecord={stageRecord}, spMode={spMode}, intro={(winIntro ? 1 : 0)}, ctrl={(hasCtrl ? 1 : 0)}), activity={(activity ? 1 : 0)}, loading={(loading ? 1 : 0)}, swap={(Swapping ? 1 : 0)}, ready={(ready ? 1 : 0)}";
        }

        unsafe void StartAsking(byte host)
        {
            RestartingOwnMission = false;
            if (_restartingOwnMissionMs >= 0)
            {
                _restartingOwnMissionMs = -1;
                _cancelledOwnRestartForJoin = true;
                STREAMING.SET_MAPDATACULLBOX_ENABLED("Main_World", true);
                STREAMING.SET_MAPDATACULLBOX_ENABLED("Win_Intro", false);
                if (Game.Player != null) PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, true, 0, false);
                var me = Game.Player?.Character;
                if (me != null && me.Exists()) ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
                CAM.DO_SCREEN_FADE_IN(400);
                CoopScript.Log($"host world: cancelled own-mission restart behind fade to join host (keeping own-mission '{_postLeaveMission}' and intro bit)");
            }
            _host = host; _asm.Reset(); _pending = null; _lastAskMs = 0; _lastDiffSeq = 0; _lastSumsSeq = uint.MaxValue;
            _askingSinceMs = _nowMs; _lastWaitHostSayMs = -1; _loggedHostSilent = false;
            _reasking = InHostStory; _g = G.Asking;
            if (!InHostStory) SearchingSaves();   // starts it now: usually done by the time the host's world is here
        }

        unsafe void PostLeaveTick(long now)
        {
            if (_restartingOwnMissionMs < 0) return;
            var me = Game.Player?.Character;
            bool pedOk = me != null && me.Exists();
            bool dead = pedOk && ENTITY.IS_ENTITY_DEAD(me.Handle);
            if (dead)
            {
                _restartingOwnMissionMs = -1;
                RestartingOwnMission = false;
                _postLeaveMission = "";
                if (MissionProbe.GlobalsOk && Ptr(FlowControlFlags) != null)
                    *(int*)Ptr(FlowControlFlags) &= ~SuppressFlowMissionNow;
                ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
                CoopScript.Log("host world: player died during own-mission restart: released flow hold and unfreezing for respawn");
                return;
            }
            if (MissionProbe.GlobalsOk && Ptr(FlowControlFlags) != null)
                *(int*)Ptr(FlowControlFlags) &= ~SuppressFlowMissionNow;
            bool inIntro = IsPrologueIntroNow(out _, out bool hasCtrl);
            bool fadedOut = CAM.IS_SCREEN_FADED_OUT() || CAM.IS_SCREEN_FADING_OUT();
            string own = OwnStoryMission();
            int holdMs = StoryPull.PostLeaveHoldMs(own);
            long elapsed = now - _restartingOwnMissionMs;
            if (StoryPull.ShouldFinishPostLeaveRestart(MissionProbe.InMissionScene, inIntro, hasCtrl, fadedOut, own != null, elapsed, holdMs))
            {
                bool timedOut = elapsed > holdMs && !MissionProbe.InMissionScene;
                _restartingOwnMissionMs = -1;
                RestartingOwnMission = false;
                _postLeaveMission = "";
                if (pedOk) ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
                if (timedOut)
                {
                    STREAMING.SET_MAPDATACULLBOX_ENABLED("Main_World", true);
                    STREAMING.SET_MAPDATACULLBOX_ENABLED("Win_Intro", false);
                    if (Game.Player != null) PLAYER.SET_PLAYER_CONTROL(Game.Player.Handle, true, 0, false);
                    if (MissionProbe.GlobalsOk && Ptr(ColterWorldStateGlobal) != null)
                        *(int*)Ptr(ColterWorldStateGlobal) &= ~ColterWinter1IntroBit;
                    _ownRestartTimedOut = true;
                    CAM.DO_SCREEN_FADE_IN(800);
                    string state = $"after {elapsed} ms (running {own ?? "none"}, intro {inIntro}, control {hasCtrl}, faded {fadedOut}); restored player control, cleared winter1 intro bit, and dropped fade";
                    CoopScript.Log(holdMs < StoryPull.PostLeaveRestartTimeoutMs
                        ? $"host world: own mission {own} released so its intro can start, {state}"
                        : $"host world: own-mission restart timed out {state}");
                }
                else
                {
                    CoopScript.Log(MissionProbe.InMissionScene
                        ? "host world: own mission intro cutscene started cleanly"
                        : "host world: own mission intro control active: unfreezing");
                }
            }
            else
            {
                if (!fadedOut && !MissionProbe.InMissionScene) CAM.DO_SCREEN_FADE_OUT(0);
                if (pedOk) ENTITY.FREEZE_ENTITY_POSITION(me.Handle, true);
            }
        }

        void GuestNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId || !On || from != _host) return;
            if (MissionIpls.TryParseNotice(text, out var parsedIpls))
            {
                _hostIpls = parsedIpls;
                if (_g == G.Joined && InHostStory) SyncGuestIpls(now, force: true);
                return;
            }
            if (text.StartsWith("full "))
            {
                if (_g != G.Asking || _pending != null) return;   // late resent pieces after the world is complete
                var w = _asm.Add(text);
                if (_asm.Started) _askingSinceMs = -1;
                if (w == null) return;
                if (_asm.Model != SelfLook.RealStoryModel)
                {
                    CoopScript.Log($"host world: the host plays another character ({_asm.Model:X8}, we're {SelfLook.RealStoryModel:X8}): staying in our own world");
                    CoopScript.Say($"Co-op: {link.NameOf(from)} plays a different character, so you stay in your own story for now");
                    On = false;
                    _queue.Clear();
                    if (InHostStory) BeginLeave("the host plays another character", now); else { _g = G.Off; _pending = null; }
                    return;
                }
                if (_reasking && _reaskReason == "blip" && _world != null && StoryPull.CatchUpLive(InHostStory, _world, w, _guestEpoch, _asm.Epoch))
                {
                    var changed = WorldLayout.CatchUp(_world, w);
                    if (changed.Count > 0) WriteLive(changed);
                    _guestEpoch = _asm.Epoch;
                    _reasking = false;
                    _reaskReason = "";
                    _pending = null;
                    _queue.Clear();
                    _g = G.Joined;
                    CoopScript.Log($"host world: back after blip (epoch {_guestEpoch}, camp {WorldLayout.CampOf(w)}): caught up live ({changed.Count} globals updated)");
                    return;
                }
                _pending = w; _pendingOwn = false;
                if (!_queue.HasMove) _queue.Request(WorldMoveKind.Reswap, _reaskReason.Length > 0 ? _reaskReason : "reswap", now);
                CoopScript.Log($"host world: {link.NameOf(from)}'s world is here (epoch {_asm.Epoch}, camp {(int)(uint)w[Camp - WorldLayout.First]}, ours {MissionProbe.GInt(Camp)})");
                return;
            }
            if (_g == G.Off && !InHostStory && text.StartsWith("sums ")) { link.SendNotice(from, NoticeKind.WorldShare, "left"); return; }   // the host thinks we joined
            if (_g != G.Joined || _world == null) return;
            if (text.StartsWith("diff "))
            {
                var f = text.Split(' ');
                if (uint.TryParse(f[1], out uint seq) && seq < _lastDiffSeq) return;   // an older change arriving late: the sums fix anything it held
                int campWas = (int)(uint)_world[Camp - WorldLayout.First];
                var changed = WorldShare.Apply(text, _world, out uint msgEpoch);
                if (changed == null) return;
                if (_guestEpoch != 0 && msgEpoch != 0 && msgEpoch != _guestEpoch)
                {
                    if (msgEpoch > _guestEpoch)
                    {
                        CoopScript.Log($"host world: epoch {_guestEpoch} -> {msgEpoch} (diff from newer epoch): reswap queued");
                        _queue.Request(WorldMoveKind.Reswap, "newer epoch", now);
                    }
                    return;   // stop writing diffs from an old or mismatched epoch until reswap finishes
                }
                _lastDiffSeq = Math.Max(_lastDiffSeq, seq);
                WriteLive(changed);
                if ((int)(uint)_world[Camp - WorldLayout.First] != campWas)
                {
                    CoopScript.Log($"host world: epoch {_guestEpoch} -> {_guestEpoch + 1} (the host's camp moved): reswap queued");
                    _queue.Request(WorldMoveKind.Reswap, "the host's camp moved", now);
                }
            }
            else if (text.StartsWith("sums "))
            {
                var f = text.Split(' ');
                if (!uint.TryParse(f[1], out uint seq)) return;
                var bad = WorldShare.Mismatches(text, _world, out uint msgEpoch);
                if (bad == null) return;
                if (_guestEpoch != 0 && msgEpoch != 0 && msgEpoch != _guestEpoch)
                {
                    if (msgEpoch > _guestEpoch)
                    {
                        CoopScript.Log($"host world: epoch {_guestEpoch} -> {msgEpoch} (sums from newer epoch): reswap queued");
                        _queue.Request(WorldMoveKind.Reswap, "newer epoch", now);
                    }
                    return;
                }
                if (bad.Count == 0) return;
                if (seq == _lastSumsSeq && now - _lastChunkAskMs < 1000) return;
                _lastSumsSeq = seq; _lastChunkAskMs = now;
                foreach (int c in bad.Take(8)) link.SendNotice(from, NoticeKind.WorldShare, "chunk " + c);
            }
            else if (WorldShare.TryParseReswap(text, out uint reswapEpoch, out string why))
            {
                CoopScript.Log($"host world: epoch {_guestEpoch} -> {(reswapEpoch > 0 ? reswapEpoch : _guestEpoch + 1)} ({why}): reswap queued");
                _queue.Request(WorldMoveKind.Reswap, why, now);
            }
        }

        void Reask(ServerLink link, string reasonKey, string why, long now)
        {
            if (_g != G.Joined) return;
            _reaskReason = reasonKey ?? "";
            CoopScript.Log($"host world: {why}: taking their world again");
            StartAsking(_host);
            if (_reaskReason != "blip" && !_queue.HasMove) _queue.Request(WorldMoveKind.Reswap, why, now);
        }

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (string.IsNullOrEmpty(text) || text.Length > NoticeMsg.MaxBytes) return;
            if (link.IAmHost) HostNotice(from, text, link); else GuestNotice(from, text, link, now);
        }

        // Start-up: a join that didn't end (Insert, a crash, the game quit). Same game process -> our own world back.
        // A new process: the game loaded the newest save; if the guard finds the host's world written there, that's what
        // is loaded now: take our own world back too. Otherwise just end the guard.
        public void AtStart(long now)
        {
            if (ModDir != GameDir) CoopScript.Log($"host world: save backups and your own story are kept in {ModDir} ({(SaveGuard.Pending(Root) != null ? "a join from there hasn't ended" : "no write access to RDR2Coop\\ in the game folder, or a restore from there is waiting")})");
            var pending = SaveGuard.Pending(Root);
            if (pending == null) return;
            DateTime started;
            try { started = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime(); } catch (Exception) { started = DateTime.MaxValue; }
            DateTime marked = File.GetLastWriteTimeUtc(Path.Combine(Root, SaveGuard.Marker));
            _guard = pending;
            bool sameProcess = started < marked;
            List<string> moved = new List<string>();
            try { moved = pending.Check(true); foreach (var d in moved) CoopScript.Log("host world: after the last session: " + d); }
            catch (Exception e) { CoopScript.Log("host world: save check after the last session (will retry): " + e.Message); }
            bool leaving = File.Exists(LeaveFile);
            string ownMission = null;
            try { if (File.Exists(OwnMissionFile)) ownMission = File.ReadAllText(OwnMissionFile).Trim(); } catch (Exception) { }
            bool ownExists = File.Exists(OwnFile);
            CoopScript.Log($"host world: recovery at start: sameProcess={sameProcess}, movedSaves={moved.Count}, leavePending={leaving}, ownMission={ownMission ?? "none"}, ownWorldExists={ownExists}");
            if ((sameProcess || moved.Count > 0) && ownExists)
            {
                CoopScript.Log(leaving ? "host world: taking our own story back didn't finish before the mod restarted: doing it now"
                             : sameProcess ? "host world: the mod restarted while in the host's story: taking our own story back"
                                           : "host world: the game loaded a save of the host's story after the last session: taking our own story back");
                BeginLeave(null, now);
                return;
            }
            if (leaving)
            {
                try { File.Delete(LeaveFile); CoopScript.Log("host world: cleared stale leave.pending from previous process (your own clean save loaded)"); }
                catch (Exception e) { CoopScript.Log("host world: couldn't delete stale leave.pending: " + e.Message); }
            }
            if (File.Exists(OwnMissionFile))
            {
                try { File.Delete(OwnMissionFile); } catch (Exception) { }
            }
            EndGuard(leaving
                ? "the last session ended before leaving finished (new game process loaded your own saves); save guard ended"
                : "the last session ended in the host's story; your own saves are back");
            // The game loaded our own save from before the session: what we had in the host's story (the last checkpoint)
            // isn't in it. Offered back, not forced: skip if the previous session joined from an active story mission.
            if (ownExists)
            {
                if (!string.IsNullOrEmpty(ownMission))
                    CoopScript.Log($"host world: previous session joined mid-mission ({ownMission}): skipping checkpoint recovery prompt");
                else if (CheckpointDiffers())
                {
                    _askRecoverMs = now;
                    CoopScript.Log("host world: the last session's money, horse and items (its checkpoint) aren't in this save: asking (Y/N)");
                }
            }
        }

        // Every CheckpointMs in the host's story: our own player as it is now, into own-world.bin (written aside, then moved).
        void CheckpointTick(long now)
        {
            if (!InHostStory || _g != G.Joined || now - _lastCheckpointMs < CheckpointMs || !File.Exists(OwnFile)) return;
            _lastCheckpointMs = now;
            try
            {
                var own = ReadOwnFile();
                var live = new ulong[WorldLayout.Total];
                ReadLive(live);
                int changed = 0;
                var slots = new List<string>();
                for (int i = 0; i < own.Length; i++)
                    if (WorldLayout.IsOwn(WorldLayout.First + i) && own[i] != live[i])
                    {
                        own[i] = live[i];
                        if (++changed <= 8) slots.Add("Global_" + (WorldLayout.First + i));
                    }
                if (changed == 0) return;
                var bytes = new byte[own.Length * 8];
                Buffer.BlockCopy(own, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(OwnFile + ".new", bytes);
                File.Copy(OwnFile + ".new", OwnFile, true);
                try { File.Delete(OwnFile + ".new"); }   // already kept; the next checkpoint writes over what's left
                catch (Exception e) { CoopScript.Log("host world: checkpoint kept, its temporary file couldn't be removed: " + e.Message); }
                CoopScript.Log($"host world: checkpoint: your own player ({changed} values changed: {string.Join(", ", slots)}{(changed > 8 ? "..." : "")}) kept for your own story");
            }
            catch (Exception e)
            {
                _lastCheckpointMs = now - CheckpointMs + CheckpointRetryMs;   // an antivirus or backup program can hold the file for a moment
                CoopScript.Log($"host world: checkpoint failed, again in {CheckpointRetryMs / 1000} s: " + e.Message);
            }
        }

        static ulong[] ReadOwnFile()
        {
            var bytes = File.ReadAllBytes(OwnFile);
            if (bytes.Length != WorldLayout.Total * 8) throw new InvalidDataException($"{bytes.Length} bytes");
            var own = new ulong[WorldLayout.Total];
            Buffer.BlockCopy(bytes, 0, own, 0, bytes.Length);
            return own;
        }

        // Whether own-world.bin's own player differs from the one loaded now (nothing to bring back otherwise).
        static bool CheckpointDiffers()
        {
            try
            {
                var own = ReadOwnFile();
                var live = new ulong[WorldLayout.Total];
                ReadLive(live);
                for (int i = 0; i < own.Length; i++) if (WorldLayout.IsOwn(WorldLayout.First + i) && own[i] != live[i]) return true;
            }
            catch (Exception e) { CoopScript.Log("host world: couldn't read the last checkpoint: " + e.Message); }
            return false;
        }

        // Our own story is back: the game saves it, as its own autosave does, so what we bought in the host's story is in it.
        void AutosaveTick(long now)
        {
            if (_autosaveAt < 0 || now < _autosaveAt || Swapping) return;
            _autosaveAt = -1;
            bool ok = SAVE.SAVEGAME_SAVE_SP(AutosaveType);
            CoopScript.Log($"host world: saved your own story (autosave {(ok ? "started" : "refused by the game")})");
            if (ok) CoopScript.Say("Co-op: your own story saved, with what you bought in the host's story");
        }

        const long RecoverAskMs = 120000;

        void AskRecover(long now)
        {
            if (now - _askRecoverMs > RecoverAskMs)
            {
                _askRecoverMs = -1;
                // Aside, as a decline keeps it: the next join would write over it.
                try { File.Move(OwnFile, OwnFile + ".unanswered-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); } catch (Exception) { }
                CoopScript.Log("host world: no answer about the last session's checkpoint: left as it is (kept aside in " + Root + ")");
                return;
            }
            bool joinWaits = _queue.Kind == WorldMoveKind.Join || _queue.Kind == WorldMoveKind.CharacterSwitch || _queue.Kind == WorldMoveKind.Reswap;
            string host = _lastHostName.Length > 0 ? _lastHostName : "the host";
            long left = Math.Max(0, (RecoverAskMs - (now - _askRecoverMs)) / 1000);
            if (now - _lastRecoverSay > 3000)
            {
                _lastRecoverSay = now;
                CoopScript.Say(joinWaits ? $"Co-op: answer Y or N to join {host}: bring back your money, horse and items from the last session?"
                                         : "Co-op: you left the host's story without saving. Bring back your money, horse and items from it? Y / N");
            }
            // The subtitle alone went unseen (11 Dec): a panel too, top centre, every frame while the question is up.
            if (HUD.IS_PAUSE_MENU_ACTIVE() || CAM.IS_SCREEN_FADED_OUT()) return;
            Ui.Panel(new List<(string, System.Drawing.Color)>
            {
                ("Co-op: answer Y or N", System.Drawing.Color.FromArgb(255, 230, 190, 60)),
                ("Your last session in the host's story wasn't saved.", System.Drawing.Color.White),
                ("Bring back the money, horse and items you had there?", System.Drawing.Color.White),
                ("Y = bring them back      N = leave it as it is", System.Drawing.Color.White),
                (joinWaits ? $"Joining {host} waits for your answer ({left} s, then: left as it is)" : $"{left} s, then: left as it is",
                 System.Drawing.Color.FromArgb(255, 200, 200, 200)),
            }, 560f, 652f - 280f, 120f);
        }

        /// <summary>Y or N while the checkpoint question is up. True when the key was ours.</summary>
        public bool OnKey(System.Windows.Forms.Keys key)
        {
            if (_askRecoverMs >= 0 && (key == System.Windows.Forms.Keys.Y || key == System.Windows.Forms.Keys.N))
            {
                _askRecoverMs = -1;
                if (key == System.Windows.Forms.Keys.N)
                {
                    try { File.Move(OwnFile, OwnFile + ".declined-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")); } catch (Exception) { }
                    CoopScript.Log("host world: checkpoint declined (kept aside in " + Root + ")");
                    CoopScript.Say("Co-op: left as it is");
                    return true;
                }
                CoopScript.Log("host world: bringing back the last session's checkpoint");
                _ownFromFile = true;
                BeginLeave(null, _nowMs);
                return true;
            }
            return false;
        }

        void EndGuard(string say)
        {
            try
            {
                foreach (var d in _guard.End(Root)) CoopScript.Log("host world: save guard: " + d);
                _guard = null;
                if (say != null) CoopScript.Log("host world: " + say);
            }
            catch (Exception e) { CoopScript.Log("host world: ending the save guard failed (will retry): " + e.Message); }
        }

        void BeginLeave(string why, long now)
        {
            if (why != null) CoopScript.Log($"host world: {why}: taking our own story back");
            if (MissionProbe.GlobalsOk) BeforeOwnRestore?.Invoke();
            _ownRestartTimedOut = false;
            _cancelledOwnRestartForJoin = false;
            _ch1Boundary.Restore();
            ClearGuestIpls();
            _world = null; _reasking = false; _reaskReason = ""; _asm.Reset();
            _holdFade = false; _askingSinceMs = -1;
            try
            {
                var bytes = File.ReadAllBytes(OwnFile);
                if (bytes.Length != WorldLayout.Total * 8) throw new InvalidDataException($"{bytes.Length} bytes");
                var own = new ulong[WorldLayout.Total];
                Buffer.BlockCopy(bytes, 0, own, 0, bytes.Length);
                _pending = own; _pendingOwn = true; _g = G.LeavePending;
                try { File.WriteAllText(LeaveFile, DateTime.UtcNow.ToString("o")); } catch (Exception e) { CoopScript.Log("host world: couldn't mark the leave as pending: " + e.Message); }
                _queue.Request(WorldMoveKind.Leave, why ?? "leave", now);
            }
            catch (Exception e)
            {
                CoopScript.Log("host world: couldn't read our own story (" + e.Message + "): saves stay guarded until the game restarts");
                CoopScript.Say("Co-op: your own story couldn't be put back; your saves are kept safe. Restart the game to get it back.");
                _g = G.Off;   // the guard stays on: nothing of the host's world reaches the saves
            }
        }

        /// <summary>The mod stopping (Insert) mid-restore: never leave the player frozen behind a black screen.</summary>
        public unsafe void OnAbort()
        {
            _stopSearch = true;
            RestartingOwnMission = false;
            _cancelledOwnRestartForJoin = false;
            _ch1Boundary.Restore();
            ClearGuestIpls();
            if (_restartingOwnMissionMs >= 0)
            {
                _restartingOwnMissionMs = -1;
                var me = Game.Player?.Character;
                if (me != null && me.Exists()) ENTITY.FREEZE_ENTITY_POSITION(me.Handle, false);
                CAM.DO_SCREEN_FADE_IN(500);
            }
            SetFlowSuppress(false);
            if (!MissionBlock.HoldingFlowSuppress && MissionProbe.GlobalsOk && Ptr(FlowControlFlags) != null)
                *(int*)Ptr(FlowControlFlags) &= ~SuppressFlowMissionNow;
            if (!Swapping) return;
            if ((MissionProbe.GInt(Flags) & 32) != 0) *(int*)Ptr(Spawned) |= 4096;
            *(int*)Ptr(Flags) &= ~4096;
            CAM.DO_SCREEN_FADE_IN(500);
            Swapping = false;
        }

        // ---- the swap: the game's own menu-less restore with a world of our choosing in softsave slot 1 ----------

        bool StartSaveGuard(string ownMissionName)
        {
            try
            {
                string profile = ProfileFolder();
                if (profile == null) { CoopScript.Log("host world: no save folder found: not joining (your saves couldn't be guarded)"); CoopScript.Say("Co-op: your game's save folder wasn't found, so you stay in your own story (the host's missions and people won't match yours). Save once from the pause menu, then join again"); _pending = null; _g = G.Off; On = false; return false; }
                Directory.CreateDirectory(Root);
                var own = new ulong[WorldLayout.Total];
                ReadLive(own);
                var bytes = new byte[own.Length * 8];
                Buffer.BlockCopy(own, 0, bytes, 0, bytes.Length);
                File.WriteAllBytes(OwnFile, bytes);
                if (!string.IsNullOrEmpty(ownMissionName)) File.WriteAllText(OwnMissionFile, ownMissionName);
                else try { File.Delete(OwnMissionFile); } catch (Exception) { }
                _guard = SaveGuard.Begin(profile, Root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
                CoopScript.Log($"host world: saves in {profile} backed up to {_guard.Backup}; own story kept in {OwnFile}");
                return true;
            }
            catch (Exception e)
            {
                CoopScript.Log("host world: backup failed (" + e.Message + "): not joining");
                // 0x80070185: the saves are OneDrive "online-only" files and OneDrive isn't running (10 Dec logs)
                bool cloud = e.HResult == unchecked((int)0x80070185) || e.Message.IndexOf("cloud file", StringComparison.OrdinalIgnoreCase) >= 0;
                CoopScript.Say(cloud ? "Co-op: your saves are in OneDrive and OneDrive isn't running, so they can't be backed up. Start OneDrive, then join again (you stay in your own story until then)"
                                     : "Co-op: your saves couldn't be backed up, so you stay in your own story (details in scripts\\RDR2Coop.log)");
                _pending = null; _g = G.Off; On = false;
                return false;
            }
        }

        void BeginMissionEndAndSwap(string missionName, long now, bool forLeave = false)
        {
            _endOwnForLeave = forLeave;
            string guardMission = StoryPull.EffectiveOwnMissionForSaveGuard(missionName, _postLeaveMission, _cancelledOwnRestartForJoin);
            if (!forLeave && !InHostStory && !StartSaveGuard(guardMission)) return;
            CAM.DO_SCREEN_FADE_OUT(500);
            _endOwnCh1 = MissionProbe.GlobalsOk && MissionProbe.GInt(Chapter) == 0;
            _endOwnStarted = false;
            _endingMissionMs = now;
            _lastAbortMs = 0;
            SetFlowSuppress(true);
            _g = G.EndingMission;
            _queue.Clear();
            CoopScript.Log($"host world: ending {(forLeave ? "mission" : "our own mission")} {missionName} before {(forLeave ? "leaving" : "joining")}");
            CoopScript.Say(forLeave ? "Co-op: back to your own story..." : "Co-op: leaving your mission behind before joining...");
        }

        unsafe void SetFlowSuppress(bool on)
        {
            if (on)
            {
                if (!MissionProbe.GlobalsOk) return;
                long* p = Ptr(FlowControlFlags);
                if (p != null) { *(int*)p |= SuppressFlowMissionNow; _heldFlowSuppress = true; }
                return;
            }
            if (!_heldFlowSuppress) return;
            _heldFlowSuppress = false;
            if (!MissionBlock.HoldingFlowSuppress && MissionProbe.GlobalsOk)
            {
                long* p = Ptr(FlowControlFlags);
                if (p != null) *(int*)p &= ~SuppressFlowMissionNow;
            }
        }

        unsafe void EndOwnMissionTick(ServerLink link, long now)
        {
            GuardTick(now);
            SetFlowSuppress(true);
            if (!_endOwnStarted)
            {
                _endOwnStarted = true;
                _lastAbortMs = now;
                AbortOwnMissions();
                return;
            }
            bool missionGone = OwnStoryMission() == null;
            if (!missionGone)
            {
                if (now - _lastAbortMs >= 2000 && now - _endingMissionMs < EndMissionTimeoutMs)
                {
                    _lastAbortMs = now;
                    AbortOwnMissions();
                }
                if (now - _endingMissionMs < EndMissionTimeoutMs) return;
                if (_endOwnForLeave || _pendingOwn)
                {
                    CoopScript.Log("host world: ending mission before leave timed out after 20 s: proceeding with own-story restore anyway");
                    BeginSwap(link, now);
                    return;
                }
                SetFlowSuppress(false);
                StoryPullTimedOut = true;
                CoopScript.Log("host world: ending our own mission timed out after 20 s: staying in our own story");
                CAM.DO_SCREEN_FADE_IN(500);
                try { File.Delete(OwnMissionFile); } catch (Exception) { }
                if (InHostStory) EndGuard("couldn't end own mission before joining");
                _pending = null; _queue.Clear(); _g = G.Off;
                return;
            }
            CoopScript.Log($"host world: own mission ended cleanly in {now - _endingMissionMs} ms");
            ClearEndedMissionState(_endOwnCh1, _pending != null && WorldLayout.ChapterOf(_pending) == 0);
            BeginSwap(link, now);
        }

        static string OwnStoryMission()
        {
            foreach (var n in MissionProbe.Names)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(MISC.GET_HASH_KEY(n)) > 0) return n;
            return null;
        }

        // Clean abort path verified in 1491.50 scripts (winter1.c:13857-13882): FORCE_CLEANUP cause (1 << 12) = 4096
        // cleanly tears down story mission threads/HUD/animscenes without touching core SP scripts (which only register 1 << 9).
        static unsafe void AbortOwnMissions()
        {
            const int CauseMissionAbort = 1 << 12;
            if (MissionProbe.GlobalsOk)
            {
                for (int i = 0; i < 77; i++)
                {
                    int tid = MissionProbe.GInt(StoryMissionTable + 1 + i * StoryMissionSize + 16);
                    if (tid > 0) PLAYER.FORCE_CLEANUP_FOR_THREAD_WITH_THIS_ID(tid, CauseMissionAbort);
                }
            }
#if !NET48
            var wanted = new HashSet<uint>();
            foreach (var n in MissionProbe.Names) wanted.Add(MISC.GET_HASH_KEY(n));
            SCRIPTS.SCRIPT_THREAD_ITERATOR_RESET();
            while (true)
            {
                int tid = SCRIPTS.SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID();
                if (tid == 0) break;
                uint h = SCRIPTS._GET_HASH_OF_THREAD(tid);
                if (wanted.Contains(h)) PLAYER.FORCE_CLEANUP_FOR_THREAD_WITH_THIS_ID(tid, CauseMissionAbort);
            }
#endif
        }

        static unsafe void ClearEndedMissionState(bool clearCh1, bool targetIsCh1 = false)
        {
            if (!MissionProbe.GlobalsOk) return;
            // Clear residual mission stage & retry globals so flow_controller and SaveGame don't think a mission is active.
            for (int off = 8; off <= 10; off++) if (Ptr(1572864 + off) != null) *(int*)Ptr(1572864 + off) = -1;
            for (int off = 11; off <= 15; off++) if (Ptr(1572864 + off) != null) *(int*)Ptr(1572864 + off) = 0;
            if (Ptr(1572864 + 21) != null) *(int*)Ptr(1572864 + 21) = 0;
            if (Ptr(1572864 + 22) != null) *(float*)Ptr(1572864 + 22) = 1.0f;
            if (Ptr(1347343) != null) *(int*)Ptr(1347343) = -1;
            if (Ptr(1347343 + 1) != null) *(int*)Ptr(1347343 + 1) = -1;
            if (Ptr(1347343 + 2) != null) *(int*)Ptr(1347343 + 2) = -1;
            if (Ptr(1898164 + 162) != null) *(int*)Ptr(1898164 + 162) = 0;
            if (Ptr(1898164 + 163) != null) *(int*)Ptr(1898164 + 163) = 0;
            if (Ptr(1898164 + 164) != null) *(int*)Ptr(1898164 + 164) = 0;
            if (Ptr(1935630) != null) *(int*)Ptr(1935630) &= ~((1 << 11) | (1 << 21));
            if (Ptr(16) != null) *(int*)Ptr(16) = 0;
            if (Ptr(36580) != null) *(int*)Ptr(36580) = 0;
            if (Ptr(36605) != null) *(int*)Ptr(36605) = 0;
            if (clearCh1)
            {
                if (!targetIsCh1)
                {
                    Chapter1Boundary.StopAbandonScriptIfRunning(clearFlagAlways: true);
                    STREAMING.REMOVE_IPL_HASH(MISC.GET_HASH_KEY("WEATHERVOL_CHPT1_SNOWSTORM"));
                    MISC.CLEAR_WEATHER_TYPE_PERSIST();
                }
                STREAMING.SET_MAPDATACULLBOX_ENABLED("Main_World", true);
                STREAMING.SET_MAPDATACULLBOX_ENABLED("Win_Intro", false);
                CLOCK._SET_MILLISECONDS_PER_GAME_MINUTE(2000);
                MAP.DISPLAY_RADAR(true);
                HUD._DISABLE_HUD_CONTEXT(MISC.GET_HASH_KEY("HUD_CTX_SP_INTRO_HORSE_ITEMS_RESTRICTED"));
            }
        }

        unsafe void BeginSwap(ServerLink link, long now)
        {
            if (!_pendingOwn && !InHostStory && !StartSaveGuard(StoryPull.EffectiveOwnMissionForSaveGuard(null, _postLeaveMission, _cancelledOwnRestartForJoin))) return;
            if (_pendingOwn) BeforeOwnRestore?.Invoke();
            CoopScript.Say(_pendingOwn ? "Co-op: back to your own story..." : $"Co-op: joining {link?.NameOf(_host)}'s story...");
            _queue.Clear();
            CAM.DO_SCREEN_FADE_OUT(500);
            MISC._QUEUE_SAVEGAME_OPERATION(1);
            _swapStep = 1; _swapMs = now; Swapping = true;
            _g = _pendingOwn ? G.Leaving : G.Swapping;
        }

        unsafe void SwapTick(ServerLink link, long now)
        {
            GuardTick(now);
            long t = now - _swapMs;
            switch (_swapStep)
            {
                case 1:   // the fresh slot-1 snapshot, then the world into slot 1 (always our own player in it), then the restart
                    int st = MISC._GET_STATUS_OF_SAVEGAME_OPERATION(1);
                    if (st == 1 && t < 10000) return;
                    var mine = new ulong[WorldLayout.Total];
                    ReadLive(mine);
                    var world = _ownFromFile ? _pending : WorldLayout.Merge(_pending, mine);   // the checkpoint's own player as it is
                    _ownFromFile = false;
                    if (!_pendingOwn && _stateOf(_host) is PlayerState spawnHost)
                    {
                        int tgtCh = WorldLayout.ChapterOf(world), tgtCamp = WorldLayout.CampOf(world);
                        var spawnPos = StoryPull.ClampToWorldBounds(spawnHost.Position, tgtCh, tgtCamp, WorldLayout.SpawnOf(world), out _);
                        WorldLayout.SetSpawn(world, spawnPos.X, spawnPos.Y, spawnPos.Z);
                    }
                    int at = 0;
                    for (int k = 0; k < WorldLayout.Blocks.GetLength(0); k++)
                    {
                        long* dst = Ptr(WorldLayout.Blocks[k, 1] + 1 + WorldLayout.Blocks[k, 2]);
                        int n = WorldLayout.Blocks[k, 2];
                        if (dst == null) { CoopScript.Log("host world: softsave slot missing: stopped"); Failed(now); return; }
                        fixed (ulong* src = &world[at]) Buffer.MemoryCopy(src, dst, 8L * n, 8L * n);
                        at += n;
                    }
                    *(int*)Ptr(Flags) |= 8 | 32 | 4096;   // restart from slot 1, rerun the spawn step; never 2 (a mission retry)
                    BRAIN.DISABLE_SCRIPT_BRAIN_SET(1);
                    BRAIN.DISABLE_SCRIPT_BRAIN_SET(2);
                    SCRIPTS._0x11B0A0B282FA9B10(false);
                    *(int*)Ptr(Restart) = 1;
                    _world = _pendingOwn ? null : world;
                    CoopScript.Log($"host world: restore started (snapshot status {st}, {(_pendingOwn ? "our own story" : "the host's story")})");
                    _swapStep = 2; _swapMs = now;
                    return;
                case 2:   // the restart: main waits for the spawn step's signal; send it once the scripts are back
                    bool restarting = (MissionProbe.GInt(Flags) & 32) != 0;
                    if (restarting && !_pendingOwn && _heldFlowSuppress) SetFlowSuppress(true);
                    if (restarting && t > 3000 && (MissionProbe.GInt(Spawned) & 4096) == 0 && SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(MISC.GET_HASH_KEY("main")) > 0)
                    {
                        *(int*)Ptr(Spawned) |= 4096;
                        CoopScript.Log($"host world: sent the spawn-done signal after {t} ms");
                    }
                    if (restarting && t < SwapTimeoutMs) return;
                    if (restarting) { CoopScript.Log("host world: the restore didn't finish in 90 s"); Failed(now); return; }
                    *(int*)Ptr(Flags) &= ~4096;
                    CopyFlowToLive();
                    CoopScript.Log($"host world: restore finished in {t} ms (camp {MissionProbe.GInt(Camp)})");
                    string leaveOwnMission = null;
                    bool autoRestartCh1 = false;
                    if (_pendingOwn)
                    {
                        try { if (File.Exists(OwnMissionFile)) { leaveOwnMission = File.ReadAllText(OwnMissionFile).Trim(); File.Delete(OwnMissionFile); } }
                        catch (Exception e) { CoopScript.Log("host world: couldn't read " + OwnMissionFile + ": " + e.Message); }
                        autoRestartCh1 = StoryPull.ShouldAutoRestartPostLeave(leaveOwnMission, MissionProbe.GlobalsOk ? MissionProbe.GInt(Chapter) : -1);
                    }
                    SetFlowSuppress(false);
                    bool keepFaded = false;
                    if (!_pendingOwn && _stateOf(_host) is PlayerState host)
                    {
                        var safePos = StoryPull.SafeHostPosition(host.Position, host.Pose, host.Mounted, host.VehicleId, host.Dead, ref _lastSafeHostPos);
                        int tgtCh = WorldLayout.ChapterOf(_world), tgtCamp = WorldLayout.CampOf(_world);
                        var placed = StoryPull.ClampToWorldBounds(safePos, tgtCh, tgtCamp, WorldLayout.SpawnOf(_world), out bool clamped);
                        if (tgtCh == 0) _ch1Boundary.EnsureAt(placed, now, force: true);
                        else
                        {
                            _ch1Boundary.Restore();
                            Chapter1Boundary.StopAbandonScriptIfRunning(clearFlagAlways: true);
                            STREAMING.REMOVE_IPL_HASH(MISC.GET_HASH_KEY("WEATHERVOL_CHPT1_SNOWSTORM"));
                            MISC.CLEAR_WEATHER_TYPE_PERSIST();
                            STREAMING.SET_MAPDATACULLBOX_ENABLED("Main_World", true);
                            STREAMING.SET_MAPDATACULLBOX_ENABLED("Win_Intro", false);
                        }
                        if (clamped)
                            CoopScript.Log($"host world: host position ({safePos.X:0.0}, {safePos.Y:0.0}, {safePos.Z:0.0}) outside playable bounds for chapter {tgtCh} (camp {tgtCamp}): placing at ({placed.X:0.0}, {placed.Y:0.0}, {placed.Z:0.0})");
                        var target = host;
                        target.Position = placed;
                        MissionParty.MoveTo(target);
                        keepFaded = StoryPull.KeepFadedForHostCutscene(host.Flags);
                    }
                    if (autoRestartCh1)
                    {
                        if (!CAM.IS_SCREEN_FADED_OUT() && !CAM.IS_SCREEN_FADING_OUT()) CAM.DO_SCREEN_FADE_OUT(0);
                        var me = Game.Player?.Character;
                        if (me != null && me.Exists()) ENTITY.FREEZE_ENTITY_POSITION(me.Handle, true);
                        _postLeaveMission = leaveOwnMission;
                        _restartingOwnMissionMs = now;
                        RestartingOwnMission = true;
                        CoopScript.Log($"host world: returned to unfinished chapter 1 ({leaveOwnMission}): restarting mission behind fade");
                        CoopScript.Say($"Co-op: back in your own story, restarting {leaveOwnMission}...");
                    }
                    else if (keepFaded) { _holdFade = true; _holdFadeSinceMs = now; CoopScript.Log("host world: host in a cutscene: keeping fade until it ends"); }
                    else CAM.DO_SCREEN_FADE_IN(800);
                    Swapping = false;
                    _pending = null;
                    if (_pendingOwn)
                    {
                        _ch1Boundary.Restore();
                        ClearGuestIpls();
                        _leftRepeats = 3;   // tell the host a few times (UDP)
                        _guestEpoch = 0;
                        try { File.Delete(LeaveFile); } catch (Exception) { }
                        BeforeOwnRestore?.Invoke();
                        if (_guard != null) EndGuard(null);
                        if (autoRestartCh1 && MissionProbe.GlobalsOk && Ptr(FlowControlFlags) != null)
                            *(int*)Ptr(FlowControlFlags) &= ~SuppressFlowMissionNow;
                        if (string.IsNullOrEmpty(leaveOwnMission))
                        {
                            _autosaveAt = now + AutosaveAfterMs;   // the game saves our own story, with what we had in the host's
                            CoopScript.Say("Co-op: back in your own story");
                        }
                        else
                        {
                            // 1491.50 main.c:157 resets flow if winter1 isn't done on softsave restore; skip autosave so their checkpoint save stays intact.
                            _autosaveAt = -1;
                            CoopScript.Log($"host world: joined from a running mission ({leaveOwnMission}): skipped autosave so your save stays at its checkpoint");
                            if (!autoRestartCh1)
                                CoopScript.Say($"Co-op: back in your own story (you joined mid-mission '{leaveOwnMission}': load your last save from the pause menu to resume cleanly)");
                        }
                        _g = G.Off;
                    }
                    else
                    {
                        _guestEpoch = _asm.Epoch;
                        _askingSinceMs = -1;
                        _cancelledOwnRestartForJoin = false;
                        _postLeaveMission = "";
                        CoopScript.Say(_reasking ? "Co-op: caught up with the host's story" : $"Co-op: you're in {link?.NameOf(_host)}'s story");
                        _reasking = false; _reaskReason = "";
                        _g = G.Joined;
                        SyncGuestIpls(now, force: true);
                    }
                    return;
            }
        }

        // A restore that didn't run: undo what we set, fade in, keep the state we started from (a leave is retried,
        // the guard stays on either way).
        unsafe void Failed(long now)
        {
            SetFlowSuppress(false);
            *(int*)Ptr(Restart) = 0;
            *(int*)Ptr(Flags) &= ~(8 | 32 | 4096);
            BRAIN.ENABLE_SCRIPT_BRAIN_SET(1);
            BRAIN.ENABLE_SCRIPT_BRAIN_SET(2);
            SCRIPTS._0x11B0A0B282FA9B10(true);
            CAM.DO_SCREEN_FADE_IN(500);
            Swapping = false;
            if (_pendingOwn) { _g = G.LeavePending; _leaveFailedMs = now; CoopScript.Log("host world: will try taking our own story back again"); }
            else { _g = InHostStory && _reasking ? G.Joined : G.Off; _pending = null; if (_g == G.Off && InHostStory && !_reasking) EndGuard(null); }
        }

        void SyncGuestIpls(long now, bool force = false)
        {
            if (_g != G.Joined || !InHostStory) return;
            if (!force && now - _lastIplApplyMs < IplApplyEveryMs) return;
            _lastIplApplyMs = now;
            foreach (uint h in _hostIpls)
            {
                if (!MissionIpls.IsKnown(h) || STREAMING.IS_IPL_ACTIVE_HASH(h)) continue;
                STREAMING.REQUEST_IPL_HASH(h);
                if (_appliedIpls.Add(h)) CoopScript.Log($"host world: requested host mission IPL {h:x8}");
            }
            var toRequest = new List<uint>();
            var toRemove = new List<uint>();
            MissionIpls.ComputeDiff(_hostIpls, _appliedIpls, toRequest, toRemove);
            foreach (uint h in toRemove)
            {
                STREAMING.REMOVE_IPL_HASH(h);
                _appliedIpls.Remove(h);
                CoopScript.Log($"host world: removed host mission IPL {h:x8}");
            }
        }

        void ClearGuestIpls()
        {
            if (_appliedIpls.Count > 0)
            {
                foreach (uint h in _appliedIpls) STREAMING.REMOVE_IPL_HASH(h);
                CoopScript.Log($"host world: removed {_appliedIpls.Count} host mission IPL(s)");
                _appliedIpls.Clear();
            }
            _hostIpls.Clear();
        }

        // ---- helpers -------------------------------------------------------------------------------------------

        static unsafe bool Ready() => MissionProbe.GlobalsOk && Ptr(2633507) != null && Ptr(40) + 12066 == Ptr(12106) && Ptr(FlowLive) != null;

        // The story globals as they'd be saved now: the live story flow copied into its save place first (as the game
        // does before every save), so the flow is current.
        static unsafe void ReadLive(ulong[] into)
        {
            long* p = Ptr(WorldLayout.First);
            fixed (ulong* d = into) Buffer.MemoryCopy(p, d, 8L * into.Length, 8L * into.Length);
            long* flow = Ptr(FlowLive);
            if (flow != null) for (int i = 0; i < FlowSlots; i++) into[FlowSave - WorldLayout.First + i] = (ulong)flow[i];
            if (SelfLook.StoryOverride) into[Model - WorldLayout.First] = (ulong)SelfLook.Real79;   // who we really are, not Appear as's pick
        }

        static unsafe void CopyFlowToLive()   // after a restore the game copies it itself; harmless to be sure
        {
            long* flow = Ptr(FlowLive), save = Ptr(FlowSave);
            if (flow != null && save != null) Buffer.MemoryCopy(save, flow, 8L * FlowSlots, 8L * FlowSlots);
        }

        unsafe void WriteLive(List<int> globals)
        {
            long* p = Ptr(WorldLayout.First), flow = Ptr(FlowLive);
            foreach (int g in globals)
            {
                long v = (long)_world[g - WorldLayout.First];
                if (g == Model && SelfLook.StoryOverride) { SelfLook.HostWrote79(v); continue; }   // kept as the real one; Appear as's pick stays live
                p[g - WorldLayout.First] = v;
                if (flow != null && g >= FlowSave && g < FlowSave + FlowSlots) flow[g - FlowSave] = v;   // the running scripts read the flow here
            }
        }

        // The profile the running game writes to: newest save written since the game started, else the newest at all.
        public static string SaveFolderSetting = "";   // [Gameplay] SaveFolder: where the game's saves are, when not in Documents
        static System.Threading.Tasks.Task<List<string>> _search;   // the search below: once a session, in the background
        static volatile bool _stopSearch;                           // the mod is stopping

        static string Profiles()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return string.IsNullOrEmpty(docs) ? "" : Path.Combine(docs, "Rockstar Games", "Red Dead Redemption 2", "Profiles");
        }

        static List<string> UsualSaves(string profiles) => !Directory.Exists(profiles) ? new List<string>()
            : Directory.GetDirectories(profiles).Where(d => Directory.GetFiles(d, SaveSearch.Pattern).Length > 0).ToList();

        // Saves elsewhere (Documents moved, OneDrive, another save location): looked for once, off the game's thread. It took
        // up to 44 s in players' logs, and the loader stops the mod when one tick takes 5 s. True while it's still looking.
        static bool SearchingSaves()
        {
            if (_search == null)
            {
                if (SaveFolderSetting.Length > 0) return false;
                try { if (UsualSaves(Profiles()).Count > 0) return false; }
                catch (Exception) { return false; }   // ProfileFolder says what's wrong
                CoopScript.Log("host world: no saves in the usual folder: searching for them in the background");
                _search = System.Threading.Tasks.Task.Run(() => SearchUsualPlaces());
            }
            return !_search.IsCompleted;
        }

        static List<string> SearchUsualPlaces()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), od = Environment.GetEnvironmentVariable("OneDrive") ?? "";
            var roots = new[] { docs, od.Length > 0 ? Path.Combine(od, "Documents") : "", od, Path.Combine(home, "Documents"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), Path.Combine(home, "Saved Games"),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDomain.CurrentDomain.BaseDirectory, Directory.GetCurrentDirectory() };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var ours = new[] { GameDir, OwnDir }.Select(d => Path.GetFullPath(Path.Combine(d, "backup"))).ToList();   // our own backups of the saves: never the game's folder
            var found = SaveSearch.Find(roots, stop: () => _stopSearch).Where(d => !ours.Any(o => Path.GetFullPath(d).StartsWith(o, StringComparison.OrdinalIgnoreCase))).ToList();
            CoopScript.Log($"host world: no saves in Documents\\Rockstar Games\\Red Dead Redemption 2\\Profiles; searched the usual places in {sw.ElapsedMilliseconds} ms{(_stopSearch ? " (cut short: the mod stopped)" : "")}: " +
                           (found.Count == 0 ? "none found (set [Gameplay] SaveFolder= in RDR2Coop.ini to the folder with your saves)" : string.Join(" | ", found)));
            return found;
        }

        static string ProfileFolder()
        {
            try
            {
                string profiles = Profiles();
                List<string> saveDirs;
                if (SaveFolderSetting.Length > 0)
                {
                    saveDirs = SaveSearch.Find(new[] { SaveFolderSetting }, 3);
                    CoopScript.Log($"host world: [Gameplay] SaveFolder {SaveFolderSetting}: {saveDirs.Count} folder(s) with saves");
                }
                else if ((saveDirs = UsualSaves(profiles)).Count == 0)
                {
                    SearchingSaves();   // already done: a join waits for it (CurrentBlocker)
                    if (_search != null) saveDirs = _search.Result;
                }
                var dirs = saveDirs.Where(Directory.Exists).Select(d => (d, t: Directory.GetFiles(d, SaveSearch.Pattern).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max()))
                                   .OrderByDescending(x => x.t).ToList();
                if (dirs.Count == 0)
                {
                    if (SaveFolderSetting.Length == 0 && Directory.Exists(profiles))
                    {
                        var profileDirs = Directory.GetDirectories(profiles);
                        if (profileDirs.Length == 1)
                        {
                            CoopScript.Log($"host world: no SRDR3 save files yet in {profileDirs[0]}: using this profile folder for SaveGuard");
                            return profileDirs[0];
                        }
                    }
                    CoopScript.Log("host world: no folder with a save (SRDR3...) found");
                    return null;
                }
                DateTime started = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
                var since = dirs.Where(x => x.t >= started).ToList();
                if (since.Count > 1) { CoopScript.Log("host world: more than one profile written since the game started: not sure which is yours"); return null; }
                return (since.Count == 1 ? since[0] : dirs[0]).d;
            }
            catch (Exception e) { CoopScript.Log("host world: looking for the save folder failed: " + e.GetType().Name + ": " + e.Message); return null; }
        }

        static unsafe long* Ptr(int global) => (long*)Game.GetGlobalPtr(global).MemoryAddress;
    }
}
