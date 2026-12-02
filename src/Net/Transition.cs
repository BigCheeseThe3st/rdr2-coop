// Mission transitions for the mission party (community build, after a tester's guest got a black screen, then dropped,
// when the host's mission failed and restarted from its checkpoint). The host's game says what its story mission just
// did, so each member's screen can say it and fade with the host's, and a member who went down with the host waits for
// the restart instead of dying in their own game (game side: src/Mod/MissionParty.cs). The Transition notice:
//   start <mission>              a story mission started
//   checkpoint <mission> <n>     it reached checkpoint n
//   fail <mission>               it ended with the host dead or on the death screen (the game's "mission failed")
//   restart <mission> <n>        the same mission runs again (a retry from checkpoint n) after a fail or an end
//   end <mission>                it ended any other way (passed, or quit)
// Older builds ignore the kind; without the notice a member still follows the host's state flags as before.
using System;
using System.Globalization;
using System.Linq;

namespace RDR2Coop.Net
{
    public enum TransitionKind { Start, Checkpoint, Fail, Restart, End }

    public sealed class TransitionMsg
    {
        static readonly string[] Words = { "start", "checkpoint", "fail", "restart", "end" };

        public TransitionKind Kind;
        public string Mission;
        public int Checkpoint;

        public string Write() => Kind == TransitionKind.Checkpoint || Kind == TransitionKind.Restart
            ? Words[(int)Kind] + " " + Mission + " " + Checkpoint.ToString(CultureInfo.InvariantCulture)
            : Words[(int)Kind] + " " + Mission;

        /// <summary>Null for anything that isn't a well-formed notice (fields after these are left for newer builds).</summary>
        public static TransitionMsg Read(string text)
        {
            var f = (text ?? "").Split(' ');
            int k = Array.IndexOf(Words, f[0]);
            if (k < 0 || f.Length < 2 || !Name(f[1])) return null;
            var m = new TransitionMsg { Kind = (TransitionKind)k, Mission = f[1] };
            if (m.Kind == TransitionKind.Checkpoint || m.Kind == TransitionKind.Restart)
            {
                if (f.Length < 3 || !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out m.Checkpoint) || m.Checkpoint < 0 || m.Checkpoint > 63) return null;
            }
            return m;
        }

        static bool Name(string s) => s.Length > 0 && s.Length <= 32 && s.All(c => c == '_' || c < 128 && char.IsLetterOrDigit(c));

        /// <summary>The member's line for it (null: nothing to say).</summary>
        public string Line(string host)
        {
            switch (Kind)
            {
                case TransitionKind.Start: return $"Co-op: {host} started a mission";
                case TransitionKind.Checkpoint: return "Co-op: checkpoint";
                case TransitionKind.Fail: return $"Co-op: {host}'s mission failed - you'll restart with them";
                case TransitionKind.Restart: return Checkpoint > 0 ? $"Co-op: back to the checkpoint with {host}" : $"Co-op: the mission starts again with {host}";
                default: return $"Co-op: {host}'s mission is over";
            }
        }
    }

    /// <summary>Host side: turns what the mission probe reads (the running story mission, its checkpoint, whether we're
    /// dead) into transitions, one per change.</summary>
    public sealed class TransitionTracker
    {
        public const int FailWindowMs = 30000;      // dead this recently when the mission ended: it failed
        public const int RestartWindowMs = 120000;  // the same mission again within this of its end: a restart

        string _running, _ended;
        long _endedMs = -1, _deadMs = -1;
        int _checkpoint = -2;

        public TransitionMsg Tick(string running, int checkpoint, bool dead, long now)
        {
            if (dead) _deadMs = now;
            if (running != _running)
            {
                string was = _running;
                _running = running;
                if (running == null)
                {
                    _ended = was; _endedMs = now;
                    bool failed = _deadMs >= 0 && now - _deadMs <= FailWindowMs;
                    _deadMs = -1;
                    return new TransitionMsg { Kind = failed ? TransitionKind.Fail : TransitionKind.End, Mission = was };
                }
                bool again = was == null && running == _ended && _endedMs >= 0 && now - _endedMs <= RestartWindowMs;
                _checkpoint = checkpoint;
                _ended = null; _endedMs = -1;
                return new TransitionMsg { Kind = again ? TransitionKind.Restart : TransitionKind.Start, Mission = running, Checkpoint = Math.Max(0, Math.Min(63, checkpoint)) };
            }
            if (running == null || checkpoint == _checkpoint) return null;
            bool forward = checkpoint > _checkpoint && checkpoint > 0 && checkpoint < 64;
            _checkpoint = checkpoint;
            return forward ? new TransitionMsg { Kind = TransitionKind.Checkpoint, Mission = running, Checkpoint = checkpoint } : null;
        }
    }

    /// <summary>Member side rules, pure.</summary>
    public static class PartyHold
    {
        /// <summary>Whether a downed member's own death waits: the host is down or dead in their story mission (or was
        /// in one within the restart window). The host's game fails and restarts the mission; the member gets up with
        /// them. Their own death would run their own game's death and respawn, away from the host, for nothing.</summary>
        public static bool WaitForHost(bool member, bool hostDownOrDead, long msSinceHostInMission) =>
            member && hostDownOrDead && msSinceHostInMission >= 0 && msSinceHostInMission <= TransitionTracker.RestartWindowMs;
    }
}
