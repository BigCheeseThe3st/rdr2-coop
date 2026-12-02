// Party down and revive rules (pure: no game calls; DownState.cs and Reviving.cs do the game side).
// Who can revive: any other player in the session who isn't down or dead in their own game, however far, knocked
// over, in a cutscene or loading. While anyone else is in the session the game's own death is held back and we're
// brought back down instead (a host's death in a story mission fails it for everyone: 2 Dec, the host died for real
// whenever the guest was down, because a down partner switched that hold off). Down, the game's own death goes
// ahead only when every player has been down or dead for EveryoneDownMs (nobody left to help: a story mission
// fails as usual), or when we bleed out. Bleeding out pauses while the area's owner is in a cutscene or loading
// (nobody can reach us then), never for longer than MaxDownMs in all. Reviving is a hold, not a tap: HoldMs next to
// the stand-in of a downed partner, then the revive is sent (PartyKind.Revive, as every build since 0.8 reads it).
using System;
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    /// <summary>Another player in the session, as the down rules see them.</summary>
    public struct Partner
    {
        public byte Id;
        public string Name;
        public bool Down;        // down or dead in their own game: can't revive anyone right now
        public float Distance;   // metres from us; negative: unknown (no position from them yet)
    }

    public enum DownStep { Stay, CalmUp, BleedOut, EveryoneDown, Alone }

    public static class ReviveRules
    {
        public const float Reach = 3f;          // from a downed partner's stand-in (it's drawn within 3 m of where they lie)
        public const int HoldMs = 2500;         // holding the revive key this long revives
        public const int BringBackForMs = 5000; // a death we can't undo in this long is let through (never stuck dead)
        public const int ResendForMs = 3000;    // after a revive, sent again each second while they still show down (a lost packet)

        /// <summary>Down or dead in their game: no help to anyone right now.</summary>
        public static bool IsDown(StateFlags f) => (f & (StateFlags.Downed | StateFlags.Dead)) != 0;

        /// <summary>Whether the game's own death is held back (we're brought back down instead): someone else is in
        /// the session and we haven't let this death through on purpose. A down, far or busy partner still counts.</summary>
        public static bool HoldDeath(int partners, bool letThrough) => partners > 0 && !letThrough;

        /// <summary>Partners who could revive us, nearest first (unknown distances last).</summary>
        public static List<Partner> Helpers(IEnumerable<Partner> partners) =>
            partners.Where(p => !p.Down).OrderBy(p => p.Distance < 0 ? float.MaxValue : p.Distance).ToList();

        /// <summary>The nearest downed partner within Reach of us, or 0. candidates: (id, downed, metres to their stand-in; negative: none here).</summary>
        public static byte Target(IEnumerable<(byte id, bool downed, float dist)> candidates)
        {
            byte best = 0;
            float bestD = Reach;
            foreach (var c in candidates)
                if (c.downed && c.dist >= 0 && c.dist <= bestD) { best = c.id; bestD = c.dist; }
            return best;
        }

        /// <summary>m:ss</summary>
        public static string Clock(int seconds) { seconds = Math.Max(0, seconds); return $"{seconds / 60}:{seconds % 60:00}"; }

        /// <summary>What a downed player reads under "You're down": who can help, then the timer. everyoneDownLeft:
        /// seconds until the game's death because every player is down (negative: someone is up).
        /// heldBy: who's in a cutscene or loading while the bleed-out is paused (null: not paused).</summary>
        public static List<string> DownLines(IEnumerable<Partner> partners, int bleedLeft, int everyoneDownLeft, string heldBy, string reviveKey)
        {
            var lines = new List<string>();
            var all = partners.ToList();
            var helpers = Helpers(all);
            if (helpers.Count == 0)
                lines.Add(all.Count == 1 ? $"{all[0].Name} is down too - unless one of you gets up, you die in {Math.Max(0, everyoneDownLeft)} s"
                                         : $"Everyone is down - unless someone gets up, you die in {Math.Max(0, everyoneDownLeft)} s");
            else
            {
                var near = helpers[0];
                string where = near.Distance < 0 ? "" : $" ({near.Distance:0} m away)";
                string others = helpers.Count == 1 ? "" : helpers.Count == 2 ? $" or {helpers[1].Name}" : $" or {helpers.Count - 1} others";
                lines.Add($"{near.Name}{where}{others} can revive you: they hold {reviveKey} next to you");
            }
            lines.Add(heldBy != null ? $"Bleeding out paused while {heldBy} is in a cutscene or loading ({Clock(bleedLeft)} left)"
                                     : $"You bleed out in {Clock(bleedLeft)} - or get up yourself once the fight around you is over");
            return lines;
        }

        /// <summary>The line partners get when someone goes down.</summary>
        public static string DownAlert(string name, float distance, string reviveKey) =>
            distance < 0 ? $"Co-op: {name} is down - find them (marked on your map) and hold {reviveKey} next to them to revive"
                         : $"Co-op: {name} is down {distance:0} m away - go to them (marked on your map) and hold {reviveKey} to revive";
    }

    /// <summary>One stretch down: the get-up, bleed-out and everyone-down timers.</summary>
    public sealed class DownClock
    {
        public const int CalmMs = 10000;          // no enemy near fought for this long: we get up by ourselves
        public const int BleedOutMs = 180000;     // down this long without a revive: the game's own death (lawmen never stop; the author, 30 Oct)
        public const int MaxDownMs = 600000;      // paused or not, never down longer than this (a cutscene flag that never clears)
        public const int EveryoneDownMs = 8000;   // every player down or dead this long: the game's own death (covers a partner
                                                  // being brought back from their game's death, up to 5 s, and the state's delay)

        long _since = -1, _last, _bled, _calmSince = -1, _allDownSince = -1;

        public bool Running => _since >= 0;
        public void Start(long now) { _since = now; _last = now; _bled = 0; _calmSince = -1; _allDownSince = -1; }
        public void Stop() { _since = -1; _calmSince = -1; _allDownSince = -1; }

        /// <summary>Each tick while down. partners: other players in the session; allOthersDown: each of them is down
        /// or dead; combat: an enemy near us fought just now; held: the area's owner is in a cutscene or loading.</summary>
        public DownStep Tick(long now, int partners, bool allOthersDown, bool combat, bool held)
        {
            if (!Running) Start(now);
            long dt = Math.Max(0, now - _last);
            _last = now;
            if (!held) _bled += dt;
            if (partners <= 0) return DownStep.Alone;
            if (!allOthersDown) _allDownSince = -1;
            else if (_allDownSince < 0) _allDownSince = now;
            else if (now - _allDownSince >= EveryoneDownMs) return DownStep.EveryoneDown;
            if (_bled >= BleedOutMs || now - _since >= MaxDownMs) return DownStep.BleedOut;
            if (combat || held) _calmSince = -1;
            else if (_calmSince < 0) _calmSince = now;
            else if (now - _calmSince >= CalmMs) return DownStep.CalmUp;
            return DownStep.Stay;
        }

        /// <summary>Seconds until we bleed out.</summary>
        public int BleedSecondsLeft(long now)
        {
            if (!Running) return BleedOutMs / 1000;
            long left = Math.Min(BleedOutMs - _bled, MaxDownMs - (now - _since));
            return (int)Math.Max(0, (left + 999) / 1000);
        }

        /// <summary>Seconds until the game's death because everyone is down; -1 while someone is up.</summary>
        public int EveryoneDownSecondsLeft(long now) => _allDownSince < 0 ? -1 : (int)Math.Max(0, (EveryoneDownMs - (now - _allDownSince) + 999) / 1000);
    }

    /// <summary>The reviver's side: hold the key next to a downed partner for HoldMs.</summary>
    public sealed class ReviveHold
    {
        byte _target, _sentTo;
        long _since = -1, _sentAt = -1, _resentAt = -1;
        bool _waitRelease;   // a revive just went: the key must be let go before the next hold (never two in one press)

        public byte Target => _target;
        public bool Holding => _since >= 0;

        /// <summary>Each tick. target: the downed partner in reach (0: none); holding: the revive key is down; canAct:
        /// we're up, alive, on foot and not in a cutscene. Returns the partner to revive when the hold completes (once).</summary>
        public byte Tick(byte target, bool holding, bool canAct, long now)
        {
            if (!holding) _waitRelease = false;
            if (target == 0 || !canAct || !holding || _waitRelease || target != _target) { _since = -1; _target = canAct ? target : (byte)0; return 0; }
            if (_since < 0) { _since = now; return 0; }
            if (now - _since < ReviveRules.HoldMs) return 0;
            _since = -1;
            _waitRelease = true;
            _sentTo = target; _sentAt = _resentAt = now;
            return target;
        }

        /// <summary>0-1 of the hold done.</summary>
        public float Progress(long now) => _since < 0 ? 0f : Math.Min(1f, (now - _since) / (float)ReviveRules.HoldMs);

        /// <summary>Whether to send the last revive again: they still show down a second after it went (a lost or
        /// late packet), for up to ResendForMs. Their game ignores a revive once they're up, so a spare one is harmless.</summary>
        public bool Resend(byte id, bool stillDown, long now)
        {
            if (_sentAt < 0 || id != _sentTo) return false;
            if (!stillDown || now - _sentAt > ReviveRules.ResendForMs) { _sentAt = -1; _sentTo = 0; return false; }
            if (now - _resentAt < 1000) return false;
            _resentAt = now;
            return true;
        }

        /// <summary>Who we revived just now (0: nobody, or long enough ago): the prompt says "reviving" meanwhile.</summary>
        public byte JustRevived => _sentAt >= 0 ? _sentTo : (byte)0;

        public void Reset() { _target = 0; _sentTo = 0; _since = _sentAt = _resentAt = -1; _waitRelease = false; }
    }
}
