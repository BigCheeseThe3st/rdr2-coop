// Who our game waits for under the shared pause (src/Mod/SlowMo.cs, [Gameplay] HostPauseForAll): the bookkeeping,
// pure so it can be tested. The wire is the pause's own: NoticeKind.Pause, "1" every second while a player's game is
// paused, "0" when it runs again; a pause not said again for 3 s is over.
//
// The extras ([Gameplay] PauseExtras, from the community build's group pause): one pause holds the others
// LimitMs at most (a pause menu left open, a player gone to bed); a player who leaves the session while paused lets
// everyone play at once instead of after 3 s; "Play on" stops waiting for the pauses on now; our own "Pause everyone"
// (the co-op menu) holds every game, ours too, without the pause menu, LimitMs at most as well. Each such change is a
// note for the game side to tell the player. With the extras off the limit is endless and nobody leaves early,
// which is the pause as it was.
using System;
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    public enum PauseNote : byte
    {
        Lapsed,      // no word from a pausing player for LapseMs (a lost "0", a crash): we play on
        Left,        // they left the session while paused
        TimedOut,    // paused longer than the limit: we play on without them
        PlayOn,      // we chose not to wait (the co-op menu)
        HoldEnded,   // our own "pause everyone" ran out (id 0)
    }

    public struct PauseEvent
    {
        public byte Id;
        public PauseNote Note;
        public PauseEvent(byte id, PauseNote note) { Id = id; Note = note; }
    }

    public sealed class PauseWait
    {
        public const int LapseMs = 3000;           // as SlowMo's: a pause not said again for this long is over
        public const int DefaultLimitMs = 5 * 60000;

        // How long one pause holds the others; int.MaxValue: for as long as it lasts.
        public int LimitMs = DefaultLimitMs;

        sealed class Entry { public long SaidMs, Since; public bool Waived; }
        readonly Dictionary<byte, Entry> _who = new Dictionary<byte, Entry>();
        readonly List<PauseEvent> _notes = new List<PauseEvent>();
        long _holdSince;

        // Our own "pause everyone": we hold too, and tell the others we're paused.
        public bool Holding { get; private set; }
        public void StartHold(long now) { if (!Holding) { Holding = true; _holdSince = now; } }
        public void StopHold() { Holding = false; }

        // A player's "1" (paused, said again every second) or "0" (running again).
        public void OnPause(byte from, bool paused, long now)
        {
            if (!paused) { _who.Remove(from); return; }
            if (!_who.TryGetValue(from, out var e)) _who[from] = e = new Entry { Since = now };
            e.SaidMs = now;
        }

        // Every tick. here: everyone else in the session now (a pausing player missing from it has left); null: don't
        // look (not connected, or the extras are off).
        public void Tick(ICollection<byte> here, long now)
        {
            foreach (var id in _who.Keys.ToList())
            {
                var e = _who[id];
                if (here != null && !here.Contains(id)) { if (!e.Waived) _notes.Add(new PauseEvent(id, PauseNote.Left)); _who.Remove(id); continue; }
                if (now - e.SaidMs > LapseMs) { if (!e.Waived) _notes.Add(new PauseEvent(id, PauseNote.Lapsed)); _who.Remove(id); continue; }
                if (!e.Waived && now - e.Since > LimitMs) { e.Waived = true; _notes.Add(new PauseEvent(id, PauseNote.TimedOut)); }
            }
            if (Holding && now - _holdSince > LimitMs) { Holding = false; _notes.Add(new PauseEvent(0, PauseNote.HoldEnded)); }
        }

        // Players we wait for now (paused, and not given up on), longest first.
        public List<byte> Pausers => _who.Where(kv => !kv.Value.Waived).OrderBy(kv => kv.Value.Since).ThenBy(kv => kv.Key).Select(kv => kv.Key).ToList();

        // This player is paused and we wait for them (their silence isn't "away": nobody plays meanwhile).
        public bool Holds(byte id) => _who.TryGetValue(id, out var e) && !e.Waived;

        // Our game should hold still: someone we wait for is paused, or we paused everyone ourselves.
        public bool Frozen => Holding || _who.Values.Any(e => !e.Waived);

        // Until play goes on by itself: the soonest limit among the pauses we wait for, our own hold included.
        public long LeftMs(long now)
        {
            long left = long.MaxValue;
            foreach (var e in _who.Values) if (!e.Waived) left = Math.Min(left, LimitMs - (now - e.Since));
            if (Holding) left = Math.Min(left, LimitMs - (now - _holdSince));
            return left == long.MaxValue ? 0 : Math.Max(0, left);
        }

        // We don't wait for the pauses on now; the same player's next pause (after their "0") counts again.
        public void PlayOn()
        {
            foreach (var kv in _who)
                if (!kv.Value.Waived) { kv.Value.Waived = true; _notes.Add(new PauseEvent(kv.Key, PauseNote.PlayOn)); }
        }

        public List<PauseEvent> TakeNotes()
        {
            var list = new List<PauseEvent>(_notes);
            _notes.Clear();
            return list;
        }

        // The session ended: nobody is paused, and we hold nobody.
        public void Clear()
        {
            _who.Clear();
            _notes.Clear();
            Holding = false;
        }
    }
}
