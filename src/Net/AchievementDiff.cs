// Built-in guest story achievement diffing, host-mirror wire format, and retry/journal state (#104).
// Pure .NET (no game calls) so it can be tested in NetTests; game reads and natives live in Mod/Achievements.cs.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace RDR2Coop.Net
{
    public enum AchievementAwardKind { GoalInt, ScoreId, MissionRating }

    public sealed class AchievementIntent
    {
        public string Group;
        public string EventKey;
        public AchievementAwardKind Kind;
        public string TargetId;
        public int Value;
        public string DisplayName;
    }

    public sealed class AchievementSnapshot
    {
        public int Chapter;
        public int Camp;
        public int TithingCents;
        public readonly HashSet<int> CompletedStoryIndices = new HashSet<int>();
        public readonly HashSet<int> CompletedRcFinalsIndices = new HashSet<int>();
        public bool Crackpot3Done;
        public bool Mary3Done;
        public bool FwbHoverlookDone;
        public bool FwbClemensDone;
        public bool FwbShadyDone;
        public int HomesteadMask;
    }

    public static class AchievementGlobals
    {
        public const int SpMode = 1572887 + 12;          // Global_1572899: -1 in Single Player, 0 in MP (startup_sp.c:495)
        public const int MissionDeed = 1572864 + 8;      // Global_1572872: mission stage record (-1 at start, >=0 after first checkpoint; not a mission-running flag)
        public const int Chapter = 4323;                 // Global_40.f_4283
        public const int Camp = 4324;                    // Global_40.f_4283.f_1
        public const int TithingCents = 4647;            // Global_40.f_4283.f_324
        public const int MissionStatusBase = 12106;      // array[771 /*7*/] (+1 len header)
        public const int StoryTableBase = 1835011;       // array[77 /*74*/] (+1 len header)
        public const int RcTableBase = 1347702;          // array[156 /*49*/] (+1 len header)
        public const int HomesteadBase = 40 + 9422;      // array[8 /*7*/] (+1 len header)

        public const int StoryIdxWinter2 = 1;            // WNT2
        public const int StoryIdxMary3 = 36;             // MRY3
        public const int StoryIdxOdriscolls5 = 47;       // DST5
        public const int StoryIdxFinale1 = 59;           // FIN1
        public const int StoryIdxBeechers22 = 68;        // BE22
        public const int StoryIdxFinale2 = 76;           // FIN2
        public const int RcIdxCrackpot3 = 55;            // RCKPT3

        public static readonly HashSet<uint> FwbHoverlookHashes = BuildHashes(
            "HAI_HUNTING_02", "HAI_FISHING_01", "HAI_FISHING_02", "HAI_FIVE_FINGER_FILLET_01");
        public static readonly HashSet<uint> FwbClemensHashes = BuildHashes(
            "HAI_HUNTING_06", "HAI_DOMINOES_01", "HAI_COACH_ROBBERY_01", "HAI_COACH_ROBBERY_02", "HAI_FIVE_FINGER_FILLET_02");
        public static readonly HashSet<uint> FwbShadyHashes = BuildHashes(
            "CABR01", "HAI_COACH_ROBBERY_03", "HAI_COACH_ROBBERY_04", "HAI_RUSTLING_02");

        static HashSet<uint> BuildHashes(params string[] names)
        {
            var s = new HashSet<uint>();
            foreach (var n in names) s.Add(Joaat(n));
            return s;
        }

        public static uint Joaat(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            uint h = 0;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c >= 'A' && c <= 'Z') c = (char)(c + 32);
                h += (byte)c;
                h += h << 10;
                h ^= h >> 6;
            }
            h += h << 3;
            h ^= h >> 11;
            h += h << 15;
            return h;
        }
    }

    public static class AchievementDiff
    {
        public static List<AchievementIntent> Compute(AchievementSnapshot prev, AchievementSnapshot curr)
        {
            var list = new List<AchievementIntent>();
            if (prev == null || curr == null) return list;

            if (prev.Chapter == 0 && curr.Chapter >= 1)
                list.Add(Goal("A", "ach:ACH_CHP1", "ACH_CHP1", 1, "Back in the Mud (Chapter 1)"));
            if (prev.Chapter >= 1 && prev.Chapter < 2 && curr.Chapter >= 2)
                list.Add(Goal("A", "ach:ACH_CHP2", "ACH_CHP2", 1, "To Greener Pastures (Chapter 2)"));
            if (prev.Chapter >= 1 && prev.Chapter < 3 && curr.Chapter >= 3)
                list.Add(Goal("A", "ach:ACH_CHP3", "ACH_CHP3", 1, "Settling Feuds (Chapter 3)"));
            if (prev.Chapter >= 1 && prev.Chapter < 4 && curr.Chapter >= 4)
                list.Add(Goal("A", "ach:ACH_CHP4", "ACH_CHP4", 1, "Washed Ashore (Chapter 4)"));
            if (prev.Chapter >= 1 && prev.Chapter < 6 && curr.Chapter >= 6)
                list.Add(Goal("A", "ach:ACH_CHP5", "ACH_CHP5", 1, "No Traitors (Chapter 5)"));

            AddStory(prev, curr, AchievementGlobals.StoryIdxWinter2, "WNT2", "Just a Scratch", list);
            AddStory(prev, curr, AchievementGlobals.StoryIdxOdriscolls5, "DST5", "Third Time Lucky", list);
            AddStory(prev, curr, AchievementGlobals.StoryIdxFinale1, "FIN1", "Redemption", list);
            AddStory(prev, curr, AchievementGlobals.StoryIdxBeechers22, "BE22", "Cowboy Builder", list);
            AddStory(prev, curr, AchievementGlobals.StoryIdxFinale2, "FIN2", "Endless Summer", list);

            if (!prev.Mary3Done && curr.Mary3Done)
                list.Add(Score("A", "score:ACH_LEND_HAND:MRY3", "ACH_LEND_HAND", 1, "Lending a Hand"));

            if (!prev.FwbHoverlookDone && curr.FwbHoverlookDone)
                list.Add(Score("A", "score:ACH_FWB_HOVERLOOK", "ACH_FWB_HOVERLOOK", 1, "Friends With Benefits (Ch. 2)"));
            if (!prev.FwbClemensDone && curr.FwbClemensDone)
                list.Add(Score("A", "score:ACH_FWB_CLEMENS", "ACH_FWB_CLEMENS", 1, "Friends With Benefits (Ch. 3)"));
            if (!prev.FwbShadyDone && curr.FwbShadyDone)
                list.Add(Score("A", "score:ACH_FWB_SHADY", "ACH_FWB_SHADY", 1, "Friends With Benefits (Ch. 4)"));

            foreach (int idx in curr.CompletedRcFinalsIndices)
                if (!prev.CompletedRcFinalsIndices.Contains(idx))
                    list.Add(Goal("A", "rc:strand:" + idx, "ACH_RC", 1, "Western Stranger (Strand #" + idx + ")"));

            if (!prev.Crackpot3Done && curr.Crackpot3Done)
                list.Add(Goal("A", "ach:ACH_RCKPT", "ACH_RCKPT", 1, "Artificial Intelligence"));

            for (int i = 0; i < 8; i++)
            {
                int bit = 1 << i;
                if ((prev.HomesteadMask & bit) == 0 && (curr.HomesteadMask & bit) != 0)
                    list.Add(Goal("C", "homestead:" + i, "ACH_B_AND_E", 1, "Breaking and Entering (#" + (i + 1) + ")"));
            }

            return list;
        }

        static void AddStory(AchievementSnapshot prev, AchievementSnapshot curr, int idx, string gxt, string name, List<AchievementIntent> list)
        {
            if (!prev.CompletedStoryIndices.Contains(idx) && curr.CompletedStoryIndices.Contains(idx))
                list.Add(new AchievementIntent
                {
                    Group = "A",
                    EventKey = "mission:" + gxt,
                    Kind = AchievementAwardKind.MissionRating,
                    TargetId = gxt,
                    Value = 3,
                    DisplayName = name
                });
        }

        static AchievementIntent Goal(string group, string key, string goal, int delta, string name) =>
            new AchievementIntent { Group = group, EventKey = key, Kind = AchievementAwardKind.GoalInt, TargetId = goal, Value = delta, DisplayName = name };

        static AchievementIntent Score(string group, string key, string scoreId, int delta, string name) =>
            new AchievementIntent { Group = group, EventKey = key, Kind = AchievementAwardKind.ScoreId, TargetId = scoreId, Value = delta, DisplayName = name };
    }

    public static class AchievementMirror
    {
        public const string Prefix = "ach:v1:";

        public static readonly (string Goal, string Group, string Title, bool SingleBit)[] MirrorGoals =
        {
            ("ACH_CHP1", "A", "Back in the Mud", true),
            ("ACH_CHP2", "A", "To Greener Pastures", true),
            ("ACH_CHP3", "A", "Settling Feuds", true),
            ("ACH_CHP4", "A", "Washed Ashore", true),
            ("ACH_CHP5", "A", "No Traitors", true),
            ("ACH_GOLDRUSH", "A", "Gold Rush Medal", false),
            ("ACH_LEND_HAND", "A", "Lending a Hand", false),
            ("ACH_RCKPT", "A", "Artificial Intelligence", true),
            ("ACH_ART", "C", "It's Art", true),
            ("ACH_COLLECT", "C", "Collector's Item", true),
            ("ACH_TO_POOR", "C", "Give to the Poor", false),
        };

        public static readonly (int Idx, string Gxt, string Title)[] MilestoneMissions =
        {
            (AchievementGlobals.StoryIdxWinter2, "WNT2", "Just a Scratch"),
            (AchievementGlobals.StoryIdxOdriscolls5, "DST5", "Third Time Lucky"),
            (AchievementGlobals.StoryIdxFinale1, "FIN1", "Redemption"),
            (AchievementGlobals.StoryIdxBeechers22, "BE22", "Cowboy Builder"),
            (AchievementGlobals.StoryIdxFinale2, "FIN2", "Endless Summer"),
        };

        public static string FormatGoal(string goal, int delta, int total) => $"{Prefix}goal:{goal}:{delta}:{total}";
        public static string FormatMission(string gxt, int rating) => $"{Prefix}mission:{gxt}:{rating}";

        public static AchievementIntent TryParse(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal))
                return null;

            string[] parts = text.Substring(Prefix.Length).Split(':');
            if (parts.Length < 3) return null;

            if (parts[0] == "goal" && parts.Length == 4
                && int.TryParse(parts[2], out int delta) && delta > 0
                && int.TryParse(parts[3], out int total) && total >= delta)
            {
                string goal = parts[1];
                foreach (var g in MirrorGoals)
                {
                    if (string.Equals(g.Goal, goal, StringComparison.Ordinal))
                    {
                        return new AchievementIntent
                        {
                            Group = g.Group,
                            EventKey = g.SingleBit ? "ach:" + g.Goal : "mirror:" + g.Goal + ":" + total,
                            Kind = AchievementAwardKind.GoalInt,
                            TargetId = g.Goal,
                            Value = delta,
                            DisplayName = g.Title
                        };
                    }
                }
            }
            else if (parts[0] == "mission" && parts.Length == 3
                     && int.TryParse(parts[2], out int rating) && rating >= 3 && rating <= 5)
            {
                string gxt = parts[1];
                foreach (var m in MilestoneMissions)
                {
                    if (string.Equals(m.Gxt, gxt, StringComparison.Ordinal))
                    {
                        return new AchievementIntent
                        {
                            Group = "A",
                            EventKey = "mission:" + gxt,
                            Kind = AchievementAwardKind.MissionRating,
                            TargetId = gxt,
                            Value = rating,
                            DisplayName = m.Title
                        };
                    }
                }
            }

            return null;
        }
    }

    public sealed class AchievementJournal
    {
        readonly HashSet<string> _awarded = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _dryRunSeen = new HashSet<string>(StringComparer.Ordinal);

        public int AwardedCount => _awarded.Count;
        public int DryRunCount => _dryRunSeen.Count;

        public void LoadLines(IEnumerable<string> lines)
        {
            if (lines == null) return;
            foreach (string raw in lines)
            {
                if (raw == null) continue;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                int tab = line.IndexOf('\t');
                string key = tab >= 0 ? line.Substring(0, tab) : line;
                if (key.Length > 0) _awarded.Add(key);
            }
        }

        public bool Has(string key, bool dryRun)
        {
            if (_awarded.Contains(key)) return true;
            return dryRun && _dryRunSeen.Contains(key);
        }

        public bool Mark(string key, bool dryRun)
        {
            if (dryRun) return _dryRunSeen.Add(key);
            return _awarded.Add(key);
        }

        public static string FormatLine(string key, DateTime utc, string details)
        {
            string safe = (details ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            return $"{key}\t{utc:O}\t{safe}";
        }
    }

    public struct AchievementApplyResult
    {
        public bool Awarded;
        public string Detail;

        public static AchievementApplyResult Ok(string detail = null) =>
            new AchievementApplyResult { Awarded = true, Detail = detail ?? "" };

        public static AchievementApplyResult Skip(string detail = null) =>
            new AchievementApplyResult { Awarded = false, Detail = detail ?? "" };
    }

    public struct MissionRatingRestoreResult
    {
        public int Restored;
        public int Failed;
        public bool AllClean => Failed == 0;
    }

    /// <summary>Snapshots and restores the guest's own MISSIONDATA ratings for MilestoneMissions across a host-world join.</summary>
    public sealed class MissionRatingSnapshot
    {
        readonly Dictionary<string, int> _ownRatings = new Dictionary<string, int>(StringComparer.Ordinal);

        public bool HasSnapshot => _ownRatings.Count > 0;
        public int Count => _ownRatings.Count;

        public bool TryGet(string gxt, out int rating)
        {
            if (string.IsNullOrEmpty(gxt)) { rating = 0; return false; }
            return _ownRatings.TryGetValue(gxt, out rating);
        }

        public bool Capture(Func<string, int> readRating)
        {
            if (HasSnapshot || readRating == null) return false;
            foreach (var m in AchievementMirror.MilestoneMissions)
                _ownRatings[m.Gxt] = readRating(m.Gxt);
            return HasSnapshot;
        }

        public List<string> FormatAllLines()
        {
            var lines = new List<string>(_ownRatings.Count);
            foreach (var m in AchievementMirror.MilestoneMissions)
                if (_ownRatings.TryGetValue(m.Gxt, out int rating))
                    lines.Add($"{m.Gxt}\t{rating.ToString(CultureInfo.InvariantCulture)}");
            return lines;
        }

        public string FormatSummary()
        {
            var parts = new List<string>(_ownRatings.Count);
            foreach (var m in AchievementMirror.MilestoneMissions)
                if (_ownRatings.TryGetValue(m.Gxt, out int rating))
                    parts.Add($"{m.Gxt}={rating}");
            return string.Join(", ", parts);
        }

        public bool LoadLines(IEnumerable<string> lines)
        {
            _ownRatings.Clear();
            if (lines == null) return false;
            foreach (string raw in lines)
            {
                if (raw == null) continue;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] cols = line.Split('\t');
                if (cols.Length < 2) continue;
                string gxt = cols[0].Trim();
                if (!IsMilestoneGxt(gxt)) continue;
                if (!int.TryParse(cols[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rating)
                    || rating < 0 || rating > 5)
                    continue;
                _ownRatings[gxt] = rating;
            }
            return HasSnapshot;
        }

        public MissionRatingRestoreResult Restore(Func<string, int> readRating, Action<string, int> writeRating, Action<string> log)
        {
            var res = new MissionRatingRestoreResult();
            if (!HasSnapshot || readRating == null || writeRating == null) return res;
            var failed = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var m in AchievementMirror.MilestoneMissions)
            {
                if (!_ownRatings.TryGetValue(m.Gxt, out int oldRating)) continue;
                int cur = readRating(m.Gxt);
                if (cur == oldRating) continue;
                writeRating(m.Gxt, oldRating);
                int after = readRating(m.Gxt);
                if (after == oldRating)
                {
                    res.Restored++;
                    log?.Invoke($"achievements: restored own mission rating {m.Gxt} {cur} -> {oldRating}");
                }
                else
                {
                    res.Failed++;
                    failed[m.Gxt] = oldRating;
                    log?.Invoke($"achievements: couldn't restore own mission rating {m.Gxt}: still {after} (wanted {oldRating})");
                }
            }
            _ownRatings.Clear();
            foreach (var kv in failed) _ownRatings[kv.Key] = kv.Value;
            if (res.Failed == 0)
            {
                log?.Invoke(res.Restored > 0
                    ? $"achievements: restored {res.Restored} own mission rating(s)"
                    : "achievements: own mission ratings unchanged (0 restored)");
            }
            else
            {
                log?.Invoke($"achievements: mission rating restore incomplete ({res.Restored} restored, {res.Failed} failed; kept {res.Failed} in snapshot for retry)");
            }
            return res;
        }

        static bool IsMilestoneGxt(string gxt)
        {
            foreach (var m in AchievementMirror.MilestoneMissions)
                if (string.Equals(m.Gxt, gxt, StringComparison.Ordinal))
                    return true;
            return false;
        }
    }

    public sealed class AchievementTracker
    {
        public const int SettleMs = 5000;

        readonly AchievementJournal _journal;
        readonly List<AchievementIntent> _pending = new List<AchievementIntent>();
        readonly HashSet<string> _pendingKeys = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _heldLogged = new HashSet<string>(StringComparer.Ordinal);

        byte _sessionHostId;
        long _joinedAtMs = -1;
        bool _wasReswapping;
        AchievementSnapshot _baseline;

        public AchievementTracker(AchievementJournal journal) { _journal = journal; }

        public bool HasBaseline => _baseline != null;
        public int PendingCount => _pending.Count;

        public void Reset()
        {
            _sessionHostId = 0;
            _joinedAtMs = -1;
            _wasReswapping = false;
            _baseline = null;
            _pending.Clear();
            _pendingKeys.Clear();
            _heldLogged.Clear();
        }

        public void Step(bool connected, bool iAmHost, byte hostId, bool joined, bool swapping, long nowMs,
                         Func<AchievementSnapshot> readSnapshot, Action<string> log)
        {
            if (!connected || iAmHost || (!joined && _baseline == null && !swapping))
            {
                if (_baseline != null || _joinedAtMs >= 0 || _pending.Count > 0)
                {
                    log?.Invoke("achievements: left host story: cleared baseline");
                    Reset();
                }
                return;
            }

            if (hostId != _sessionHostId)
            {
                Reset();
                _sessionHostId = hostId;
            }

            if (swapping || !joined)
            {
                if (_baseline != null && !_wasReswapping)
                {
                    _wasReswapping = true;
                    log?.Invoke("achievements: host-world reswap started: keeping baseline");
                }
                _joinedAtMs = -1;
                return;
            }

            if (_joinedAtMs < 0) { _joinedAtMs = nowMs; return; }
            if (nowMs - _joinedAtMs < SettleMs) return;

            var curr = readSnapshot();
            if (curr == null) return;

            if (_baseline == null)
            {
                _baseline = curr;
                _wasReswapping = false;
                log?.Invoke($"achievements: baseline (chapter {curr.Chapter}, {curr.CompletedStoryIndices.Count} story done)");
                return;
            }

            if (_wasReswapping)
            {
                _wasReswapping = false;
                log?.Invoke($"achievements: reswap settled (chapter {_baseline.Chapter} -> {curr.Chapter})");
            }

            foreach (var intent in AchievementDiff.Compute(_baseline, curr))
                Enqueue(intent);

            _baseline = curr;
        }

        public void Enqueue(AchievementIntent intent)
        {
            if (intent == null || string.IsNullOrEmpty(intent.EventKey)) return;
            if (_pendingKeys.Add(intent.EventKey)) _pending.Add(intent);
        }

        public void Flush(bool spAchievementsUnlocked, bool missionBlocked, bool dryRun,
                          Func<AchievementIntent, AchievementApplyResult> apply, Action<AchievementIntent, bool> persist, Action<string> log)
        {
            if (_pending.Count == 0) return;

            if (!spAchievementsUnlocked)
            {
                foreach (var intent in _pending)
                    log?.Invoke($"achievements: dropped {intent.TargetId}: SP_ACHIEVEMENTS locked (cheats?)");
                _pending.Clear();
                _pendingKeys.Clear();
                _heldLogged.Clear();
                return;
            }

            if (missionBlocked)
            {
                foreach (var intent in _pending)
                    if (_heldLogged.Add(intent.EventKey))
                        log?.Invoke($"achievements: held {intent.TargetId} until the mission ends");
                return;
            }

            var batch = new List<AchievementIntent>(_pending);
            _pending.Clear();
            _pendingKeys.Clear();
            _heldLogged.Clear();

            foreach (var intent in batch)
            {
                if (_journal.Has(intent.EventKey, dryRun))
                {
                    if (!dryRun) log?.Invoke($"achievements: skipped {intent.TargetId} (already in journal)");
                    continue;
                }

                if (dryRun)
                {
                    if (_journal.Mark(intent.EventKey, true))
                    {
                        log?.Invoke($"achievements: would award {intent.TargetId} ({intent.DisplayName}, DryRun)");
                        persist?.Invoke(intent, true);
                    }
                    continue;
                }

                AchievementApplyResult res;
                try
                {
                    res = apply != null ? apply(intent) : AchievementApplyResult.Skip("no applier");
                }
                catch (Exception e)
                {
                    log?.Invoke($"achievements: award {intent.TargetId} ({intent.DisplayName}) failed: {e.Message}");
                    continue;
                }

                if (_journal.Mark(intent.EventKey, false))
                {
                    string suffix = string.IsNullOrEmpty(res.Detail) ? "" : $" [{res.Detail}]";
                    log?.Invoke(res.Awarded
                        ? $"achievements: awarded {intent.TargetId} ({intent.DisplayName}){suffix}"
                        : $"achievements: skipped {intent.TargetId} (already complete){suffix}");
                    persist?.Invoke(intent, false);
                }
            }
        }
    }

    public sealed class PendingAchievement
    {
        public string EventKey;
        public DateTime Utc;
        public AchievementAwardKind Kind;
        public string TargetId;
        public int Value;
        public string DisplayName;
        public string HostName;
        public int HostChapter;
        public string HostMission;

        public AchievementIntent ToIntent() => new AchievementIntent
        {
            Group = "A",
            EventKey = EventKey,
            Kind = Kind,
            TargetId = TargetId,
            Value = Value,
            DisplayName = DisplayName
        };

        public string FormatLine()
        {
            string details = string.Join("|",
                Kind.ToString(),
                CleanField(TargetId),
                Value.ToString(CultureInfo.InvariantCulture),
                CleanField(DisplayName),
                CleanField(HostName),
                HostChapter.ToString(CultureInfo.InvariantCulture),
                CleanField(HostMission));
            return AchievementJournal.FormatLine(EventKey, Utc, details);
        }

        public static PendingAchievement TryParseLine(string raw)
        {
            if (raw == null) return null;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) return null;
            string[] cols = line.Split('\t');
            if (cols.Length < 3) return null;
            string eventKey = cols[0].Trim();
            if (eventKey.Length == 0) return null;
            if (!DateTime.TryParse(cols[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime utc))
                return null;
            string[] parts = cols[2].Split('|');
            if (parts.Length < 4) return null;
            if (!Enum.TryParse(parts[0], false, out AchievementAwardKind kind) || !Enum.IsDefined(typeof(AchievementAwardKind), kind))
                return null;
            string targetId = parts[1].Trim();
            if (targetId.Length == 0) return null;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) || val <= 0)
                return null;
            string displayName = parts[3].Trim();
            string hostName = parts.Length > 4 ? parts[4].Trim() : "";
            int hostChapter = 0;
            if (parts.Length > 5) int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out hostChapter);
            string hostMission = parts.Length > 6 ? parts[6].Trim() : "";

            return new PendingAchievement
            {
                EventKey = eventKey,
                Utc = utc,
                Kind = kind,
                TargetId = targetId,
                Value = val,
                DisplayName = displayName,
                HostName = hostName,
                HostChapter = hostChapter,
                HostMission = hostMission
            };
        }

        static string CleanField(string s) =>
            (s ?? "").Replace('|', ' ').Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    public sealed class PendingAwardResult
    {
        public int Awarded;
        public int AlreadyComplete;
        public int Failed;
        public string BlockedReason;
    }

    /// <summary>Persists DryRun achievement intents across restarts and awards them only on explicit user command.</summary>
    public sealed class PendingAchievementStore
    {
        readonly List<PendingAchievement> _items = new List<PendingAchievement>();
        readonly HashSet<string> _keys = new HashSet<string>(StringComparer.Ordinal);

        public int Count => _items.Count;
        public IReadOnlyList<PendingAchievement> Items => _items;

        /// <summary>Loads pending lines from disk, deduping by EventKey and skipping entries already in the real journal.</summary>
        public bool LoadLines(IEnumerable<string> lines, AchievementJournal journal)
        {
            bool pruned = false;
            if (lines == null) return false;
            foreach (string raw in lines)
            {
                var item = PendingAchievement.TryParseLine(raw);
                if (item == null) { if (!string.IsNullOrWhiteSpace(raw) && !raw.TrimStart().StartsWith("#", StringComparison.Ordinal)) pruned = true; continue; }
                if (journal != null && journal.Has(item.EventKey, false)) { pruned = true; continue; }
                if (!_keys.Add(item.EventKey)) { pruned = true; continue; }
                _items.Add(item);
                journal?.Mark(item.EventKey, true);   // keep DryRun deduped across game restarts
            }
            return pruned;
        }

        public PendingAchievement Add(AchievementIntent intent, DateTime utc, AchievementJournal journal,
                                      string hostName = "", int hostChapter = 0, string hostMission = "")
        {
            if (intent == null || string.IsNullOrEmpty(intent.EventKey)) return null;
            if (journal != null && journal.Has(intent.EventKey, false)) return null;
            if (!_keys.Add(intent.EventKey)) return null;
            var item = new PendingAchievement
            {
                EventKey = intent.EventKey,
                Utc = utc,
                Kind = intent.Kind,
                TargetId = intent.TargetId ?? "",
                Value = intent.Value,
                DisplayName = intent.DisplayName ?? "",
                HostName = hostName ?? "",
                HostChapter = hostChapter,
                HostMission = hostMission ?? ""
            };
            _items.Add(item);
            return item;
        }

        public List<string> FormatAllLines()
        {
            var lines = new List<string>(_items.Count);
            foreach (var item in _items) lines.Add(item.FormatLine());
            return lines;
        }

        public int DiscardAll()
        {
            int n = _items.Count;
            _items.Clear();
            _keys.Clear();
            return n;
        }

        public PendingAwardResult AwardAll(bool spAchievementsUnlocked, bool joinedToHost, bool swapping, bool missionBlocked,
                                           AchievementJournal journal, Func<AchievementIntent, AchievementApplyResult> apply,
                                           Action<PendingAchievement> persistJournal, Action persistPending, Action<string> log)
        {
            var res = new PendingAwardResult();
            if (_items.Count == 0) return res;

            string block = null;
            if (!spAchievementsUnlocked) block = "SP achievements locked (cheats active?)";
            else if (!joinedToHost) block = "join the host's world first (keeps your own save untouched)";
            else if (swapping) block = "host world is swapping, try again in a moment";
            else if (missionBlocked) block = "wait until the story mission ends";

            if (block != null)
            {
                res.BlockedReason = block;
                log?.Invoke("achievements: pending award failed: " + block);
                return res;
            }

            var batch = new List<PendingAchievement>(_items);
            foreach (var item in batch)
            {
                if (journal != null && journal.Has(item.EventKey, false))
                {
                    RemoveItem(item);
                    persistPending?.Invoke();
                    res.AlreadyComplete++;
                    log?.Invoke($"achievements: pending award {item.TargetId} ({item.DisplayName}) skipped (already in journal)");
                    continue;
                }

                log?.Invoke($"achievements: pending award {item.TargetId} ({item.DisplayName})");
                AchievementApplyResult applyRes;
                try
                {
                    applyRes = apply != null ? apply(item.ToIntent()) : AchievementApplyResult.Skip("no applier");
                }
                catch (Exception e)
                {
                    res.Failed++;
                    log?.Invoke($"achievements: pending award {item.TargetId} ({item.DisplayName}) failed: {e.Message}");
                    continue;
                }

                journal?.Mark(item.EventKey, false);
                persistJournal?.Invoke(item);
                RemoveItem(item);
                persistPending?.Invoke();

                string suffix = string.IsNullOrEmpty(applyRes.Detail) ? "" : $" [{applyRes.Detail}]";
                if (applyRes.Awarded)
                {
                    res.Awarded++;
                    log?.Invoke($"achievements: pending award {item.TargetId} ({item.DisplayName}) awarded{suffix}");
                }
                else
                {
                    res.AlreadyComplete++;
                    log?.Invoke($"achievements: pending award {item.TargetId} ({item.DisplayName}) skipped (already complete){suffix}");
                }
            }
            return res;
        }

        void RemoveItem(PendingAchievement item)
        {
            _items.Remove(item);
            _keys.Remove(item.EventKey);
        }
    }
}
