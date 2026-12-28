// Queued host-world transitions, host settle gate, restart detection, live catch-up, and safe landing rules (#106).
// SettleGate, HostRestarted, and CatchUpLive are adapted from IceMunkz's closed PR #90 and coop-seamless branch.
// Pure .NET (no game calls) so every transition rule and blocker state can be tested in NetTests.
using System;

namespace RDR2Coop.Net
{
    public enum WorldMoveKind { None, Join, Leave, Reswap, CharacterSwitch }

    // Question: our own Y/N about the last session's checkpoint is up (it showed as Saving until 11 Dec).
    public enum WorldBlocker { None, Swap, Loading, Intro, Cutscene, Fade, Dead, Saving, OwnMission, Activity, Question, SaveSearch }

    public static class WorldBlockerInfo
    {
        public static string Slug(WorldBlocker blocker)
        {
            switch (blocker)
            {
                case WorldBlocker.Swap: return "swap";
                case WorldBlocker.Loading: return "loading";
                case WorldBlocker.Intro: return "intro";
                case WorldBlocker.Cutscene: return "cutscene";
                case WorldBlocker.Fade: return "fade";
                case WorldBlocker.Dead: return "dead";
                case WorldBlocker.Saving: return "saving";
                case WorldBlocker.OwnMission: return "own-mission";
                case WorldBlocker.Activity: return "activity";
                case WorldBlocker.Question: return "question";
                case WorldBlocker.SaveSearch: return "save-search";
                default: return "none";
            }
        }

        public static string Label(WorldBlocker blocker)
        {
            switch (blocker)
            {
                case WorldBlocker.Swap: return "world swap";
                case WorldBlocker.Loading: return "loading screen";
                case WorldBlocker.Intro: return "prologue intro";
                case WorldBlocker.Cutscene: return "cutscene";
                case WorldBlocker.Fade: return "fade";
                case WorldBlocker.Dead: return "respawn";
                case WorldBlocker.Saving: return "save";
                case WorldBlocker.OwnMission: return "mission";
                case WorldBlocker.Activity: return "activity";
                case WorldBlocker.Question: return "Y/N question";
                case WorldBlocker.SaveSearch: return "search for your saves";
                default: return "";
            }
        }

        public static bool IsLongWait(WorldBlocker blocker) =>
            blocker == WorldBlocker.Cutscene || blocker == WorldBlocker.Fade || blocker == WorldBlocker.Loading || blocker == WorldBlocker.Intro;
    }

    /// <summary>One pending guest story transition at a time, with named blockers, replacement rules, and 3-minute stuck logging.</summary>
    public sealed class HostWorldQueue
    {
        public const long StuckWaitMs = 180000;

        public WorldMoveKind Kind { get; private set; }
        public string Reason { get; private set; } = "";
        public long QueuedAtMs { get; private set; } = -1;
        public WorldBlocker LastBlocker { get; private set; }
        public long BlockerSinceMs { get; private set; } = -1;
        public bool StuckLogged { get; private set; }
        public bool SubtitleShown { get; set; }

        public bool HasMove => Kind != WorldMoveKind.None;

        public void Clear()
        {
            Kind = WorldMoveKind.None;
            Reason = "";
            QueuedAtMs = -1;
            LastBlocker = WorldBlocker.None;
            BlockerSinceMs = -1;
            StuckLogged = false;
            SubtitleShown = false;
        }

        public void Request(WorldMoveKind kind, string reason, long nowMs)
        {
            if (kind == WorldMoveKind.None) { Clear(); return; }

            if (Kind == WorldMoveKind.None)
            {
                SetMove(kind, reason, nowMs);
                return;
            }

            if (kind == WorldMoveKind.Leave)
            {
                if (Kind != WorldMoveKind.Leave) SetMove(WorldMoveKind.Leave, reason, nowMs);
                else if (!string.IsNullOrEmpty(reason)) Reason = reason;
                return;
            }

            if (Kind == WorldMoveKind.Leave) return;   // a pending Leave wins over everything

            if (Kind == WorldMoveKind.Join)
            {
                if (kind == WorldMoveKind.Reswap) return;   // a Reswap while Join is queued stays Join
                if (kind == WorldMoveKind.CharacterSwitch) SetMove(WorldMoveKind.CharacterSwitch, reason, nowMs);
                return;
            }

            if (Kind == WorldMoveKind.Reswap)
            {
                if (kind == WorldMoveKind.CharacterSwitch || kind == WorldMoveKind.Join) SetMove(kind, reason, nowMs);
                else if (!string.IsNullOrEmpty(reason)) Reason = reason;
                return;
            }

            if (Kind == WorldMoveKind.CharacterSwitch)
            {
                if (!string.IsNullOrEmpty(reason)) Reason = reason;
            }
        }

        void SetMove(WorldMoveKind kind, string reason, long nowMs)
        {
            Kind = kind;
            Reason = reason ?? "";
            QueuedAtMs = nowMs;
            LastBlocker = WorldBlocker.None;
            BlockerSinceMs = -1;
            StuckLogged = false;
            SubtitleShown = false;
        }

        /// <summary>Evaluates the queued move against the current blocker. Returns true when ready to run now.</summary>
        public bool Evaluate(WorldBlocker blocker, long nowMs, out bool blockerChanged, out bool stuckNow, out long waitSeconds)
        {
            blockerChanged = false;
            stuckNow = false;
            waitSeconds = 0;
            if (Kind == WorldMoveKind.None) return false;

            if (blocker == WorldBlocker.None)
            {
                waitSeconds = QueuedAtMs >= 0 ? Math.Max(0, (nowMs - QueuedAtMs) / 1000) : 0;
                return true;
            }

            if (blocker != LastBlocker)
            {
                LastBlocker = blocker;
                BlockerSinceMs = nowMs;
                StuckLogged = false;
                SubtitleShown = false;
                blockerChanged = true;
            }

            waitSeconds = BlockerSinceMs >= 0 ? Math.Max(0, (nowMs - BlockerSinceMs) / 1000) : 0;
            if (!StuckLogged && WorldBlockerInfo.IsLongWait(blocker) && BlockerSinceMs >= 0 && nowMs - BlockerSinceMs >= StuckWaitMs)
            {
                StuckLogged = true;
                stuckNow = true;
            }
            return false;
        }

        public string MoveSlug()
        {
            switch (Kind)
            {
                case WorldMoveKind.Join: return "join";
                case WorldMoveKind.Leave: return "leave";
                case WorldMoveKind.Reswap: return "reswap";
                case WorldMoveKind.CharacterSwitch: return "character-switch";
                default: return "none";
            }
        }

        public string SubtitleText(string hostName)
        {
            if (Kind == WorldMoveKind.None || LastBlocker == WorldBlocker.None) return null;
            if (LastBlocker == WorldBlocker.Intro) return "Co-op: joining after the prologue intro";
            string host = string.IsNullOrEmpty(hostName) ? "the host" : hostName;
            if (LastBlocker == WorldBlocker.Question && Kind != WorldMoveKind.Leave)
                return $"Co-op: answer Y or N first, then you join {host}'s story";
            string label = WorldBlockerInfo.Label(LastBlocker);
            switch (Kind)
            {
                case WorldMoveKind.Leave: return $"Co-op: back to your own story after the {label}";
                case WorldMoveKind.Reswap: return $"Co-op: catching up with {host}'s story after the {label}";
                default: return $"Co-op: joining {host}'s story after the {label}";
            }
        }

        public string StatusText(string hostName)
        {
            if (Kind == WorldMoveKind.None) return null;
            string host = string.IsNullOrEmpty(hostName) ? "host" : hostName;
            string action;
            switch (Kind)
            {
                case WorldMoveKind.Leave: action = "back to own story"; break;
                case WorldMoveKind.Reswap: action = $"catching up with {host}"; break;
                case WorldMoveKind.CharacterSwitch: action = $"switching to {host}'s character"; break;
                default: action = $"joining {host}'s story"; break;
            }
            if (LastBlocker == WorldBlocker.Question)
                return $"host world: {action} (answer Y or N first)";
            if (LastBlocker != WorldBlocker.None)
                return $"host world: {action} (waiting for {WorldBlockerInfo.Slug(LastBlocker)})";
            return $"host world: {action}";
        }
    }

    /// <summary>Host-side stream gate (adapted from IceMunkz's PR #90): holds world streaming while restarting, loading, faded, or dead.</summary>
    public sealed class SettleGate
    {
        public const int SettleMs = 3000;
        long _calmSince = -1;
        bool _everBusy;

        public bool IsOpen { get; private set; } = true;

        public bool Tick(bool busy, long now)
        {
            bool was = IsOpen;
            if (busy)
            {
                _everBusy = true;
                _calmSince = -1;
                IsOpen = false;
            }
            else
            {
                if (_everBusy && _calmSince < 0) _calmSince = now;
                IsOpen = !_everBusy || now - _calmSince >= SettleMs;
            }
            return IsOpen != was;
        }
    }

    public static class StoryPull
    {
        public const int ClockBackMs = 5000;
        public const int PostLeaveRestartTimeoutMs = 45000;
        public const int Winter1ReleaseMs = 10000;

        /// <summary>How long our own Chapter 1 mission may restart behind the black fade. winter1 never starts its first cutscene
        /// while we hold the fade and the freeze, only seconds after they go (#156); the others start theirs within 9 s.</summary>
        public static int PostLeaveHoldMs(string runningMission) =>
            runningMission == "winter1" ? Winter1ReleaseMs : PostLeaveRestartTimeoutMs;
        public const float NextToM = 20f;

        /// <summary>Whether the story globals are where the 1491.50 scripts keep them. Null: the right build (its mission table is
        /// there), but the game's "player" global still holds our body from before a model change; look again.</summary>
        public static bool? GlobalsFit(int playerGlobal, int playerPed, string missionTable4)
            => missionTable4 != "mudtown1" ? false : playerGlobal == playerPed ? true : (bool?)null;

        /// <summary>Whether a guest may join the host's story now (adapted from IceMunkz's PR #90).</summary>
        public static bool CanJoin(bool calm, bool ownMissionClear, bool keepOwnMissions, Func<string> ownStoryMission)
        {
            if (!calm) return false;
            if (ownMissionClear) return true;
            return !keepOwnMissions && ownStoryMission != null && ownStoryMission() != null;
        }

        /// <summary>Holds MissionParty prompts and moves unconditionally while world swap, mission end, queued join,
        /// prologue intro, own unjoined cutscene/Chapter 1 state, or post-leave restart is active.</summary>
        public static bool HoldParty(
            bool swapping,
            bool endingOwnMission,
            bool joinQueuedOrAsking,
            bool inOwnPrologueIntro,
            bool ownCutsceneNotJoined,
            bool restartingOwnMission,
            bool guestInChapter1NotJoined) =>
            swapping || endingOwnMission || joinQueuedOrAsking || inOwnPrologueIntro
            || ownCutsceneNotJoined || restartingOwnMission || guestInChapter1NotJoined;

        public static bool NeedsPlacing(float distanceToHost) => distanceToHost > NextToM;

        /// <summary>The host's mod clock jumped backwards: their scripts or game restarted (adapted from IceMunkz's PR #90).</summary>
        public static bool HostRestarted(int lastMs, int nowMs) => lastMs >= 0 && nowMs < lastMs - ClockBackMs;

        /// <summary>After a brief link drop: live catch-up needs no second restore when camp, character, and epoch still match.</summary>
        public static bool CatchUpLive(bool inHostStory, ulong[] mine, ulong[] host, uint guestEpoch, uint hostEpoch) =>
            inHostStory && mine != null && host != null
            && WorldLayout.CampOf(mine) == WorldLayout.CampOf(host)
            && WorldLayout.ChapterOf(mine) == WorldLayout.ChapterOf(host)
            && WorldLayout.ModelOf(mine) == WorldLayout.ModelOf(host)
            && (hostEpoch == 0 || guestEpoch == 0 || guestEpoch == hostEpoch);

        /// <summary>Tracks the host's last safe on-foot/alive position for placement fallback when they are in mid-air or dead.</summary>
        public static Vec3 SafeHostPosition(Vec3 currentPos, PoseFlags pose, bool mounted, int vehicleId, bool dead, ref Vec3? lastSafeOnFoot)
        {
            bool safeOnFoot = !dead && !mounted && vehicleId == 0 && (pose & (PoseFlags.Falling | PoseFlags.Ragdoll)) == 0;
            if (safeOnFoot) lastSafeOnFoot = currentPos;
            if (!dead && (pose & (PoseFlags.Falling | PoseFlags.Ragdoll)) == 0) return currentPos;
            return lastSafeOnFoot ?? currentPos;
        }

        public static bool KeepFadedForHostCutscene(StateFlags hostFlags) =>
            (hostFlags & (StateFlags.InCutscene | StateFlags.ScreenFaded)) != 0
            && (hostFlags & (StateFlags.Downed | StateFlags.Dead)) == 0;

        /// <summary>Checks whether pos lies inside the playable map envelope for the target chapter/camp (e.g. Grizzlies West in Ch.1, Guarma in Ch.5, or mainland).</summary>
        public static bool InWorldBounds(Vec3 pos, int chapter, int camp)
        {
            if (float.IsNaN(pos.X) || float.IsInfinity(pos.X)
                || float.IsNaN(pos.Y) || float.IsInfinity(pos.Y)
                || float.IsNaN(pos.Z) || float.IsInfinity(pos.Z)
                || (pos.X * pos.X + pos.Y * pos.Y) <= 1f)
                return false;
            if (chapter == 0 || camp == 43)   // Chapter 1: Grizzlies West / Colter / Adler Ranch / winter4 train envelope
                return pos.X >= -2600f && pos.X <= 400f && pos.Y >= 400f && pos.Y <= 3400f;
            if (chapter == 4 || camp == 22)   // Chapter 5: Guarma envelope (long_update.c:984)
                return pos.X >= 200f && pos.X <= 3900f && pos.Y >= -9800f && pos.Y <= -5600f;
            return pos.X >= -5800f && pos.X <= 4200f && pos.Y >= -4800f && pos.Y <= 4400f;
        }

        /// <summary>Clamps an out-of-bounds target position to fallback (if valid for chapter/camp) or CampAnchor.</summary>
        public static Vec3 ClampToWorldBounds(Vec3 pos, int chapter, int camp, Vec3 fallback, out bool clamped)
        {
            if (InWorldBounds(pos, chapter, camp))
            {
                clamped = false;
                return pos;
            }
            clamped = true;
            return InWorldBounds(fallback, chapter, camp) ? fallback : WorldLayout.CampAnchor(chapter, camp);
        }

        /// <summary>True while the player is still in the Chapter 1 prologue intro (WS_COLTER_STAGE_WINTER1_INTRO active
        /// in Global_40.f_283[1] bit 13, or winter1 is running before the player has control in Colter).</summary>
        public static bool IsPrologueIntro(int chapter, string ownMission, bool winIntroWorldState, bool hasPlayerControl) =>
            chapter == 0 && (winIntroWorldState || (ownMission == "winter1" && !hasPlayerControl));

        /// <summary>When leaving back to a mid-mission Chapter 1 save (e.g. winter1), main.c:157 resets flow to stage 0
        /// and activates Win_Intro; automatically restart it behind the black fade while keeping the player frozen.</summary>
        public static bool ShouldAutoRestartPostLeave(string ownMission, int chapter) =>
            !string.IsNullOrEmpty(ownMission) && chapter == 0;

        /// <summary>Whether post-leave Chapter 1 restart behind the black fade may release the freeze/fade now.
        /// Never unfreezes early while still in WS_COLTER_STAGE_WINTER1_INTRO without player control.</summary>
        public static bool ShouldFinishPostLeaveRestart(
            bool inMissionScene,
            bool inPrologueIntro,
            bool hasPlayerControl,
            bool fadedOut,
            bool ownMissionRunning,
            long elapsedMs,
            int holdMs) =>
            inMissionScene
            || (elapsedMs >= 2000 && !fadedOut && ownMissionRunning && !inPrologueIntro && hasPlayerControl)
            || elapsedMs > holdMs;

        /// <summary>Whether MissionBlock may hold FLOW_DO_MISSION_NOW (Global_1935630 bit 1&lt;&lt;20).
        /// While inHostStory is true, NEVER clear bit 20 on death so a brief lethal hit cannot relaunch winter1
        /// inside the host's world. Outside host story, release bit 20 on death or own-mission restart.</summary>
        public static bool ShouldSuppressFlow(bool blockingGuestMissions, bool inHostStory, bool restartingOwnMission, bool playerDead) =>
            blockingGuestMissions && !restartingOwnMission && (inHostStory || !playerDead);

        /// <summary>Whether MissionBlock should move story mission start points out of reach for a guest.
        /// Never block while auto-restarting our own Ch.1 mission right after leaving a host world.</summary>
        public static bool ShouldBlockOwnMissions(bool ownMissionsAsGuest, bool connectedAsGuest, bool inHostStory, bool restartingOwnMission) =>
            !ownMissionsAsGuest && !restartingOwnMission && (connectedAsGuest || inHostStory);

        /// <summary>Whether joining should wait on WS_COLTER_STAGE_WINTER1_INTRO / winter1 pre-control.
        /// Bypassed when post-leave Ch.1 auto-restart is in progress (StartAsking cancels it cleanly) or timed out.</summary>
        public static bool ShouldBlockOnPrologueIntro(bool isPrologueIntro, bool restartingOwnMission, bool ownRestartTimedOut) =>
            isPrologueIntro && !restartingOwnMission && !ownRestartTimedOut;

        /// <summary>Post-leave Ch.1 auto-restart holds CAM.DO_SCREEN_FADE_OUT(0) itself; don't treat that self-fade
        /// as a WorldBlocker.Fade that prevents StartAsking from cancelling the restart and joining the host.</summary>
        public static bool IgnoreSelfFadeForJoin(bool restartingOwnMission, bool inMissionScene) =>
            restartingOwnMission && !inMissionScene;

        /// <summary>Effective own mission name for SaveGuard when joining a host.
        /// If a post-leave/startup-recovery Ch.1 mission restart was cancelled for the join before the mission
        /// thread launched, preserve postLeaveMission so own-mission.txt still restarts it after leaving.</summary>
        public static string EffectiveOwnMissionForSaveGuard(string runningOwnMission, string postLeaveMission, bool cancelledOwnRestartForJoin) =>
            !string.IsNullOrEmpty(runningOwnMission)
                ? runningOwnMission
                : (cancelledOwnRestartForJoin && !string.IsNullOrEmpty(postLeaveMission) ? postLeaveMission : null);
    }
}
