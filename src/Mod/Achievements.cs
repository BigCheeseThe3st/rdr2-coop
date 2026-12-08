// Built-in guest story achievements (#104, pure diff/mirror logic in Net/AchievementDiff.cs).
// Host mirrors achievement progress deltas & mission ratings over NoticeKind.Achievement; guest observes synced
// story globals after HostWorld.Joined and applies/dry-runs unlocked intents once no story mission is blocking.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Achievements
    {
        public static bool On = false;      // [Gameplay] GuestAchievements=No
        public static bool DryRun = true;   // [Gameplay] AchievementsDryRun=Yes

        const int PollEveryMs = 1000;
        static readonly string JournalPath = Path.Combine("RDR2Coop", "achievements.tsv");
        static readonly string PendingPath = Path.Combine("RDR2Coop", "achievements-pending.txt");
        static readonly string RatingsPath = Path.Combine("RDR2Coop", "achievements-ratings.tsv");

        readonly AchievementJournal _journal = new AchievementJournal();
        readonly PendingAchievementStore _pendingStore = new PendingAchievementStore();
        readonly AchievementTracker _tracker;
        readonly MissionRatingSnapshot _ratings = new MissionRatingSnapshot();
        readonly Dictionary<string, int> _hostGoalProg = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _hostRatings = new Dictionary<string, int>(StringComparer.Ordinal);

        bool _journalLoaded;
        bool _layoutChecked;
        bool _layoutOk;
        bool _hostBaselined;
        bool _needsStartupRestore;
        bool _restoreAttempted;
        long _nextPollMs;

        public Achievements()
        {
            _tracker = new AchievementTracker(_journal);
        }

        // Pure file check at constructor time (no game natives yet): recovers leftover rating snapshots after a crash.
        public void AtStart()
        {
            try
            {
                if (!File.Exists(RatingsPath)) return;
                if (_ratings.LoadLines(File.ReadAllLines(RatingsPath, Encoding.UTF8)))
                {
                    _needsStartupRestore = true;
                    _restoreAttempted = false;
                    CoopScript.Log($"achievements: found leftover own mission ratings snapshot ({_ratings.FormatSummary()}): will restore");
                }
                else
                {
                    File.Delete(RatingsPath);
                }
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't read own mission ratings snapshot: " + e.Message);
            }
        }

        public void Clear()
        {
            _tracker.Reset();
            ResetHostMirror();
            if (_ratings.HasSnapshot && !_restoreAttempted) RestoreOwnRatings("session cleared");
        }

        public void OnAbort()
        {
            RestoreOwnRatings("mod aborted");
            Clear();
        }

        void ResetHostMirror()
        {
            _hostBaselined = false;
            _hostGoalProg.Clear();
            _hostRatings.Clear();
        }

        public void Tick(ServerLink link, HostWorld hostWorld, long now)
        {
            if (_needsStartupRestore && MissionProbe.GlobalsOk && !HostWorld.Swapping)
            {
                _needsStartupRestore = false;
                RestoreOwnRatings("startup recovery");
            }

            if (!On || link == null || link.State != LinkState.Connected)
            {
                if (_tracker.HasBaseline || _tracker.PendingCount > 0 || _hostBaselined || (_ratings.HasSnapshot && !_restoreAttempted)) Clear();
                return;
            }
            if (now < _nextPollMs) return;
            _nextPollMs = now + PollEveryMs;

            if (link.IAmHost)
            {
                if (_tracker.HasBaseline || _tracker.PendingCount > 0) _tracker.Reset();
                if ((hostWorld != null && hostWorld.InHostStory) || HostWorld.Swapping)
                {
                    if (_hostBaselined) ResetHostMirror();
                    return;
                }
                HostTick(link);
                return;
            }

            if (_hostBaselined) ResetHostMirror();
            EnsureJournalLoaded();
            if (!EnsureLayout()) return;

            _tracker.Step(true, false, link.HostId, hostWorld != null && hostWorld.Joined, HostWorld.Swapping,
                          now, ReadSnapshot, CoopScript.Log);

            if (_tracker.HasBaseline) EnsureRatingSnapshot();

            // Global_1572899 is SP (-1) / MP (0); use live mission threads (MissionProbe.StoryMission) rather than Global_1572872.
            bool spUnlocked = UNLOCK.UNLOCK_IS_UNLOCKED(MISC.GET_HASH_KEY("SP_ACHIEVEMENTS"));
            bool missionBlocked = MissionProbe.GInt(AchievementGlobals.SpMode) != -1
                                  || MissionProbe.StoryMission;

            _tracker.Flush(spUnlocked, missionBlocked, DryRun, ApplyNative, (intent, isDry) =>
            {
                if (!isDry) AppendJournal(intent);
                else
                {
                    string hostName = link.NameOf(link.HostId) ?? "";
                    int hostCh = MissionProbe.GlobalsOk ? MissionProbe.GInt(AchievementGlobals.Chapter) : 0;
                    string missionCtx = intent.Kind == AchievementAwardKind.MissionRating ? intent.TargetId : (MissionProbe.SceneLabel ?? "");
                    var added = _pendingStore.Add(intent, DateTime.UtcNow, _journal, hostName, hostCh, missionCtx);
                    if (added != null) AppendPending(added);
                }
                CoopScript.Say(isDry
                    ? $"Co-op: achievement (DryRun) - {intent.DisplayName}"
                    : $"Co-op: achievement - {intent.DisplayName}");
            }, CoopScript.Log);
        }

        public void OnNotice(byte from, string text, ServerLink link, HostWorld hostWorld)
        {
            if (!On || link == null || link.IAmHost || from != link.HostId) return;
            if (hostWorld == null || !hostWorld.Joined || HostWorld.Swapping) return;
            var intent = AchievementMirror.TryParse(text);
            if (intent != null) _tracker.Enqueue(intent);
        }

        void HostTick(ServerLink link)
        {
            uint sp = MISC.GET_HASH_KEY("SP_ACHIEVEMENTS");
            if (!_hostBaselined)
            {
                foreach (var g in AchievementMirror.MirrorGoals)
                    _hostGoalProg[g.Goal] = STATS.CHAL_ACHIEVEMENT_GET_PROGRESS_INT(sp, MISC.GET_HASH_KEY(g.Goal));
                foreach (var m in AchievementMirror.MilestoneMissions)
                    _hostRatings[m.Gxt] = MISSIONDATA.MISSIONDATA_GET_RATING(MISC.GET_HASH_KEY(m.Gxt));
                _hostBaselined = true;
                CoopScript.Log("achievements: host mirror baseline ready");
                return;
            }

            foreach (var g in AchievementMirror.MirrorGoals)
            {
                int cur = STATS.CHAL_ACHIEVEMENT_GET_PROGRESS_INT(sp, MISC.GET_HASH_KEY(g.Goal));
                int prev = _hostGoalProg.TryGetValue(g.Goal, out int p) ? p : cur;
                if (cur > prev)
                {
                    string payload = AchievementMirror.FormatGoal(g.Goal, cur - prev, cur);
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Achievement, payload);
                    CoopScript.Log($"achievements: sent mirror {payload}");
                    _hostGoalProg[g.Goal] = cur;
                }
            }

            foreach (var m in AchievementMirror.MilestoneMissions)
            {
                int cur = MISSIONDATA.MISSIONDATA_GET_RATING(MISC.GET_HASH_KEY(m.Gxt));
                int prev = _hostRatings.TryGetValue(m.Gxt, out int p) ? p : cur;
                if (cur > prev && cur >= 3)
                {
                    string payload = AchievementMirror.FormatMission(m.Gxt, cur);
                    link.SendNotice(Protocol.Broadcast, NoticeKind.Achievement, payload);
                    CoopScript.Log($"achievements: sent mirror {payload}");
                    _hostRatings[m.Gxt] = cur;
                }
            }
        }

        bool EnsureLayout()
        {
            if (_layoutChecked) return _layoutOk;
            if (!MissionProbe.GlobalsOk) return false;
            _layoutChecked = true;
            int len = MissionProbe.GInt(AchievementGlobals.MissionStatusBase);
            string wnt2 = MissionProbe.GlobalText(AchievementGlobals.StoryTableBase + 1 + 1 * 74 + 8, 12);
            string mud1 = MissionProbe.GlobalText(AchievementGlobals.StoryTableBase + 1 + 4 * 74 + 8, 12);
            string rckpt3 = MissionProbe.GlobalText(AchievementGlobals.RcTableBase + 1 + 55 * 49 + 3, 12);
            _layoutOk = len == 771 && wnt2 == "WNT2" && mud1 == "MUD1" && rckpt3 == "RCKPT3";
            if (!_layoutOk)
                CoopScript.Log($"achievements: table check failed (len {len}, tags '{wnt2}'/'{mud1}'/'{rckpt3}'): disabled");
            return _layoutOk;
        }

        void EnsureJournalLoaded()
        {
            if (_journalLoaded) return;
            _journalLoaded = true;
            try
            {
                if (File.Exists(JournalPath))
                    _journal.LoadLines(File.ReadAllLines(JournalPath, Encoding.UTF8));
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't read journal: " + e.Message);
            }
            try
            {
                if (File.Exists(PendingPath))
                {
                    bool pruned = _pendingStore.LoadLines(File.ReadAllLines(PendingPath, Encoding.UTF8), _journal);
                    if (pruned) SavePendingFile();
                    if (_pendingStore.Count > 0)
                        CoopScript.Log($"achievements: loaded {_pendingStore.Count} pending intent(s) from {PendingPath}");
                }
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't read pending file: " + e.Message);
            }
        }

        void AppendPending(PendingAchievement item)
        {
            try
            {
                string dir = Path.GetDirectoryName(PendingPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(PendingPath, item.FormatLine() + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't write pending file: " + e.Message);
            }
        }

        void SavePendingFile()
        {
            try
            {
                if (_pendingStore.Count == 0)
                {
                    if (File.Exists(PendingPath)) File.Delete(PendingPath);
                    return;
                }
                string dir = Path.GetDirectoryName(PendingPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllLines(PendingPath, _pendingStore.FormatAllLines(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't save pending file: " + e.Message);
            }
        }

        public string MenuLabel()
        {
            EnsureJournalLoaded();
            return _pendingStore.Count == 0 ? null : $"Achievements: {_pendingStore.Count} pending from test mode - award now";
        }

        public string MenuHelp()
        {
            EnsureJournalLoaded();
            if (_pendingStore.Count == 0) return null;
            return $"Pending ({_pendingStore.Count}): {FormatPendingNames(120)}. Enter opens award or discard (asks Y/N; awards cannot be undone).";
        }

        public void MenuOpen(ServerLink link, HostWorld hostWorld)
        {
            EnsureJournalLoaded();
            if (_pendingStore.Count == 0) { CoopScript.Say("Co-op: no pending achievements"); return; }
            string names = FormatPendingNames(96);
            var rows = new List<(string, Action)>
            {
                ($"Award all ({_pendingStore.Count}) now: {FormatPendingNames(44)}", () => ConfirmAward(link, hostWorld)),
                ($"Discard all ({_pendingStore.Count}) pending (do not award)", () => ConfirmDiscard()),
                ("Cancel", null),
            };
            PickList.Open($"Pending achievements ({_pendingStore.Count})", rows, hint: names);
        }

        void ConfirmAward(ServerLink link, HostWorld hostWorld)
        {
            int n = _pendingStore.Count;
            if (n == 0) return;
            PickList.Confirm($"Award {n} pending achievement(s)?",
                $"{FormatPendingNames(96)} — Permanent, cannot be undone! Press Y to award, N to cancel.",
                () => AwardPendingNow(link, hostWorld),
                () => CoopScript.Say("Co-op: pending achievements kept"),
                waitMs: 800);
        }

        void ConfirmDiscard()
        {
            int n = _pendingStore.Count;
            if (n == 0) return;
            PickList.Confirm($"Discard {n} pending achievement(s)?",
                $"{FormatPendingNames(96)} — Removes them without awarding. Press Y to discard, N to cancel.",
                () =>
                {
                    int dropped = _pendingStore.DiscardAll();
                    SavePendingFile();
                    CoopScript.Log($"achievements: discarded {dropped} pending intent(s)");
                    CoopScript.Say($"Co-op: discarded {dropped} pending achievement(s)");
                },
                () => CoopScript.Say("Co-op: pending achievements kept"),
                waitMs: 800);
        }

        void AwardPendingNow(ServerLink link, HostWorld hostWorld)
        {
            EnsureJournalLoaded();
            if (_pendingStore.Count == 0) { CoopScript.Say("Co-op: no pending achievements"); return; }
            bool spUnlocked = UNLOCK.UNLOCK_IS_UNLOCKED(MISC.GET_HASH_KEY("SP_ACHIEVEMENTS"));
            bool joined = link != null && !link.IAmHost && hostWorld != null && hostWorld.Joined;
            bool swapping = HostWorld.Swapping;
            bool missionBlocked = (MissionProbe.GlobalsOk && MissionProbe.GInt(AchievementGlobals.SpMode) != -1)
                                  || MissionProbe.StoryMission;
            if (joined) EnsureRatingSnapshot();
            var res = _pendingStore.AwardAll(spUnlocked, joined, swapping, missionBlocked, _journal, ApplyNative,
                                             item => AppendJournal(item.ToIntent()), SavePendingFile, CoopScript.Log);
            if (res.BlockedReason != null)
            {
                CoopScript.Say($"Co-op: cannot award now - {res.BlockedReason}");
                return;
            }
            if (res.Awarded > 0)
                CoopScript.Say($"Co-op: awarded {res.Awarded} achievement(s)" + (res.Failed > 0 ? $" ({res.Failed} failed, kept pending)" : ""));
            else if (res.AlreadyComplete > 0)
                CoopScript.Say($"Co-op: {res.AlreadyComplete} achievement(s) already complete");
            else if (res.Failed > 0)
                CoopScript.Say("Co-op: pending award failed (details in RDR2Coop.log)");
        }

        string FormatPendingNames(int maxChars)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _pendingStore.Items.Count; i++)
            {
                string part = _pendingStore.Items[i].DisplayName;
                if (string.IsNullOrEmpty(part)) part = _pendingStore.Items[i].TargetId;
                if (sb.Length > 0) sb.Append(", ");
                if (sb.Length + part.Length > maxChars)
                {
                    int rest = _pendingStore.Items.Count - i;
                    sb.Append($"+{rest} more");
                    break;
                }
                sb.Append(part);
            }
            return sb.ToString();
        }

        void AppendJournal(AchievementIntent intent)
        {
            try
            {
                string dir = Path.GetDirectoryName(JournalPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string line = AchievementJournal.FormatLine(intent.EventKey, DateTime.UtcNow, $"{intent.Kind}:{intent.TargetId}={intent.Value}");
                File.AppendAllText(JournalPath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't write journal: " + e.Message);
            }
        }

        static bool IsRecordCompleted(int recId)
        {
            if (recId <= 0 || recId >= 771) return false;
            int status = MissionProbe.GInt(AchievementGlobals.MissionStatusBase + 1 + recId * 7 + 1);
            return status == 5 || status == 6;
        }

        static AchievementSnapshot ReadSnapshot()
        {
            var snap = new AchievementSnapshot
            {
                Chapter = MissionProbe.GInt(AchievementGlobals.Chapter),
                Camp = MissionProbe.GInt(AchievementGlobals.Camp),
                TithingCents = MissionProbe.GInt(AchievementGlobals.TithingCents),
            };

            for (int i = 0; i < 77; i++)
            {
                int recId = MissionProbe.GInt(AchievementGlobals.StoryTableBase + 1 + i * 74 + 1);
                if (IsRecordCompleted(recId))
                {
                    snap.CompletedStoryIndices.Add(i);
                    if (i == AchievementGlobals.StoryIdxMary3) snap.Mary3Done = true;
                }
            }

            for (int i = 0; i < 156; i++)
            {
                int recId = MissionProbe.GInt(AchievementGlobals.RcTableBase + 1 + i * 49 + 15);
                if (IsRecordCompleted(recId))
                {
                    int flags = MissionProbe.GInt(AchievementGlobals.RcTableBase + 1 + i * 49 + 12);
                    if ((flags & (1 << 29)) != 0) snap.CompletedRcFinalsIndices.Add(i);
                    if (i == AchievementGlobals.RcIdxCrackpot3) snap.Crackpot3Done = true;
                }
            }

            for (int id = 651; id <= 750; id++)
            {
                if (!IsRecordCompleted(id)) continue;
                uint h = unchecked((uint)MissionProbe.GInt(AchievementGlobals.MissionStatusBase + 1 + id * 7 + 5));
                if (AchievementGlobals.FwbHoverlookHashes.Contains(h)) snap.FwbHoverlookDone = true;
                if (AchievementGlobals.FwbClemensHashes.Contains(h)) snap.FwbClemensDone = true;
                if (AchievementGlobals.FwbShadyHashes.Contains(h)) snap.FwbShadyDone = true;
            }

            int hsMask = 0;
            for (int i = 0; i < 8; i++)
            {
                int flags = MissionProbe.GInt(AchievementGlobals.HomesteadBase + 1 + i * 7 + 5);
                if ((flags & (1 << 26)) != 0) hsMask |= (1 << i);
            }
            snap.HomesteadMask = hsMask;
            return snap;
        }

        void EnsureRatingSnapshot()
        {
            if (_ratings.HasSnapshot || !MissionProbe.GlobalsOk) return;
            if (!_ratings.Capture(ReadMissionRating)) return;
            _restoreAttempted = false;
            try
            {
                SaveRatingsFile();
                CoopScript.Log($"achievements: saved own mission ratings snapshot ({_ratings.FormatSummary()})");
            }
            catch (Exception e)
            {
                CoopScript.Log("achievements: couldn't save own mission ratings snapshot: " + e.Message);
            }
        }

        void SaveRatingsFile()
        {
            string dir = Path.GetDirectoryName(RatingsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = RatingsPath + ".tmp";
            File.WriteAllLines(tmp, _ratings.FormatAllLines(), Encoding.UTF8);
            File.Copy(tmp, RatingsPath, true);
            File.Delete(tmp);
        }

        public void RestoreOwnRatings(string reason = null)
        {
            if (!_ratings.HasSnapshot) return;
            if (!MissionProbe.GlobalsOk)
            {
                _needsStartupRestore = true;
                return;
            }
            _needsStartupRestore = false;
            try
            {
                var res = _ratings.Restore(ReadMissionRating, WriteMissionRating, CoopScript.Log);
                if (res.AllClean)
                {
                    _restoreAttempted = false;
                    if (File.Exists(RatingsPath)) File.Delete(RatingsPath);
                }
                else
                {
                    _restoreAttempted = true;
                    SaveRatingsFile();
                }
            }
            catch (Exception e)
            {
                _restoreAttempted = true;
                CoopScript.Log($"achievements: couldn't restore own mission ratings ({reason ?? ""}): {e.Message}");
            }
        }

        static int ReadMissionRating(string gxt) =>
            MISSIONDATA.MISSIONDATA_GET_RATING(MISC.GET_HASH_KEY(gxt));

        static void WriteMissionRating(string gxt, int rating) =>
            MISSIONDATA._MISSIONDATA_SET_MISSION_RATING(MISC.GET_HASH_KEY(gxt), rating);

        AchievementApplyResult ApplyNative(AchievementIntent intent)
        {
            switch (intent.Kind)
            {
                case AchievementAwardKind.GoalInt:
                    {
                        uint sp = MISC.GET_HASH_KEY("SP_ACHIEVEMENTS");
                        uint goal = MISC.GET_HASH_KEY(intent.TargetId);
                        int before = STATS.CHAL_ACHIEVEMENT_GET_PROGRESS_INT(sp, goal);
                        if (STATS.CHAL_ACHIEVEMENT_IS_COMPLETE(sp, goal))
                            return AchievementApplyResult.Skip($"progress={before}, alreadyComplete=True");
                        STATS.CHAL_ADD_GOAL_PROGRESS_INT(sp, goal, intent.Value);
                        int after = STATS.CHAL_ACHIEVEMENT_GET_PROGRESS_INT(sp, goal);
                        bool nowComplete = STATS.CHAL_ACHIEVEMENT_IS_COMPLETE(sp, goal);
                        return AchievementApplyResult.Ok($"progress {before}->{after}, complete={nowComplete}");
                    }
                case AchievementAwardKind.ScoreId:
                    STATS.CHAL_ADD_GOAL_PROGRESS_INT_BY_SCORE_ID(MISC.GET_HASH_KEY(intent.TargetId), intent.Value);
                    return AchievementApplyResult.Ok($"score +{intent.Value}");
                case AchievementAwardKind.MissionRating:
                    {
                        EnsureRatingSnapshot();
                        int before = ReadMissionRating(intent.TargetId);
                        if (before >= intent.Value)
                            return AchievementApplyResult.Skip($"rating {before}>={intent.Value}");
                        WriteMissionRating(intent.TargetId, intent.Value);
                        int after = ReadMissionRating(intent.TargetId);
                        return AchievementApplyResult.Ok($"rating {before}->{after}");
                    }
            }
            return AchievementApplyResult.Skip("unknown kind");
        }
    }
}
