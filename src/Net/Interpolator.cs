// Smooths a partner's movement. States come about 30 times a second ([Net] SendHz) with network jitter,
// so they are drawn a little in the past and blended between the two either side of that moment.
// Each state carries the sender's clock (TimeMs): spacing them by that clock instead of by when they
// happened to arrive takes the jitter out (a late packet no longer makes the stand-in pause and then
// hurry). The delay starts at [Net] SmoothingMs and grows on a jittery link, so there is nearly always a
// newer state to blend towards. The blend follows their speed (a curve, not straight lines between
// samples), and a jump between two states (a teleport) is never blended through.
// When the sender's clock can't be used (it doesn't move forward), arrival times space them, as before.
using System;
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    public sealed class Interpolator
    {
        struct Entry
        {
            public long ArrivedMs;
            public PlayerState State;
        }

        const int MaxEntries = 32;       // ~1 s at 30 Hz: four times the longest delay (MaxDelayMs)
        const int MaxDelayMs = 250;
        const uint RestartGap = 300;     // sequence numbers this far back: their mod started again, not a late packet
        const int ResyncMs = 1000;       // a state this much later than the clock offset says: the offset is wrong (their clock jumped)
        const double CreepPerMs = 0.001; // the offset may drift up 1 ms a second (two PCs' clocks don't run quite alike)

        readonly List<Entry> _buffer = new List<Entry>();
        readonly int _baseDelayMs;
        readonly int _maxExtrapolateMs;
        uint _lastSeq;
        bool _any;

        bool _timed = true;              // the sender's clock moves forward: use it
        bool _haveOffset;
        double _offset;                  // arrival minus sender time, at its least: the fastest a state ever came
        long _offsetAtMs;
        float _jitterMs;                 // how much later than the fastest the states come, on average
        float _intervalMs = 33f;         // between their states, on average
        float _delayMs;
        long _lastSampleMs;
        bool _sampled;

        /// <summary>[Visuals] SmoothMovement: No spaces states by arrival and blends in straight lines (as before 0.9.1).</summary>
        public static bool Smooth = true;

        public Interpolator(int delayMs = 70, int maxExtrapolateMs = 250)
        {
            _baseDelayMs = Math.Max(0, delayMs);
            _maxExtrapolateMs = maxExtrapolateMs;
            _delayMs = _baseDelayMs;
        }

        public bool HasData => _any;
        public int DelayMs => (int)_delayMs;
        public float JitterMs => _jitterMs;
        public bool SenderTimed => Smooth && _timed && _haveOffset;

        public void Clear()
        {
            _buffer.Clear();
            _any = false;
            _lastSeq = 0;
            _timed = true;
            _haveOffset = false;
            _jitterMs = 0f;
            _intervalMs = 33f;
            _delayMs = _baseDelayMs;
            _sampled = false;
        }

        // Returns false for duplicates and stale (out-of-order) snapshots.
        public bool Push(PlayerState s, long arrivedMs)
        {
            if (_any && s.Seq <= _lastSeq)
            {
                if (_lastSeq - s.Seq < RestartGap) return false;
                Clear();   // their mod started again (sequence numbers began anew): a fresh stream
            }
            if (_buffer.Count > 0)
            {
                var prev = _buffer[_buffer.Count - 1];
                int step = unchecked(s.TimeMs - prev.State.TimeMs);
                if (step <= 0) _timed = false;   // a clock that doesn't move forward (or none): arrival times from now on
                else if (step < 1000) _intervalMs += (Math.Max(5, step) - _intervalMs) * 0.1f;
            }
            if (_timed)
            {
                double sample = arrivedMs - (double)s.TimeMs;
                if (!_haveOffset || sample < _offset || sample - _offset > ResyncMs)
                {
                    if (_haveOffset && sample - _offset > ResyncMs) _jitterMs = 0f;
                    _offset = sample;
                    _haveOffset = true;
                }
                else _offset = Math.Min(sample, _offset + (arrivedMs - _offsetAtMs) * CreepPerMs);
                _offsetAtMs = arrivedMs;
                _jitterMs += ((float)(sample - _offset) - _jitterMs) * 0.1f;
            }
            _lastSeq = s.Seq;
            _any = true;
            _buffer.Add(new Entry { ArrivedMs = arrivedMs, State = s });
            if (_buffer.Count > MaxEntries) _buffer.RemoveRange(0, _buffer.Count - MaxEntries);
            return true;
        }

        // Where a state sits on our clock: when it would have arrived with no delay on the way, or when it did.
        double TimeOf(Entry e) => SenderTimed ? e.State.TimeMs + _offset : e.ArrivedMs;

        public PlayerState Sample(long nowMs)
        {
            if (_buffer.Count == 0) throw new InvalidOperationException("no snapshots yet");
            AdaptDelay(nowMs);
            double t = nowMs - _delayMs;

            if (t <= TimeOf(_buffer[0])) return _buffer[0].State;

            for (int i = _buffer.Count - 1; i > 0; i--)
            {
                double ta = TimeOf(_buffer[i - 1]), tb = TimeOf(_buffer[i]);
                if (t >= ta && t <= tb)
                {
                    double span = Math.Max(1.0, tb - ta);
                    return Blend(_buffer[i - 1].State, _buffer[i].State, (float)((t - ta) / span), (float)(span / 1000.0));
                }
            }

            // Newer than anything we have: carry on along the last velocity,
            // but not for long, so a lost connection doesn't send them flying.
            var last = _buffer[_buffer.Count - 1];
            float ahead = (float)Math.Min(t - TimeOf(last), _maxExtrapolateMs) / 1000f;
            var s = last.State;
            if ((s.Flags & (StateFlags.Downed | StateFlags.Dead)) != 0) return s;   // lying still
            s.Position = s.Position + s.Velocity * ahead;
            if (s.Mounted || (s.Flags & StateFlags.Driving) != 0) s.MountPosition = s.MountPosition + s.Velocity * ahead;
            return s;
        }

        // Timed states only: the delay follows the jitter (one interval plus twice the jitter, never under the
        // setting), up quickly and down slowly, so playback never visibly speeds up or slows down.
        void AdaptDelay(long nowMs)
        {
            long dt = _sampled ? Math.Max(0, Math.Min(100, nowMs - _lastSampleMs)) : 0;
            _sampled = true;
            _lastSampleMs = nowMs;
            if (!SenderTimed || _baseDelayMs == 0) { _delayMs = _baseDelayMs; return; }
            float target = Math.Min(MaxDelayMs, Math.Max(_baseDelayMs, _intervalMs + 2f * _jitterMs + 5f));
            float change = target - _delayMs;
            _delayMs += Math.Max(-0.05f * dt, Math.Min(0.1f * dt, change));
        }

        static PlayerState Blend(PlayerState a, PlayerState b, float t, float seconds)
        {
            // Mounting, dismounting or a model change can't be blended; snap
            // to whichever side we're closer to. A teleport neither.
            if (a.Flags != b.Flags || a.PedModel != b.PedModel || a.MountModel != b.MountModel
                || Steering.IsJump(Vec3.Distance(a.Position, b.Position), seconds))
                return t < 0.5f ? a : b;

            var s = b;
            s.Position = Curve(a.Position, b.Position, a.Velocity, b.Velocity, t, seconds);
            s.Velocity = Vec3.Lerp(a.Velocity, b.Velocity, t);
            s.Heading = LerpAngle(a.Heading, b.Heading, t);
            s.MountPosition = Curve(a.MountPosition, b.MountPosition, a.Velocity, b.Velocity, t, seconds);
            s.MountHeading = LerpAngle(a.MountHeading, b.MountHeading, t);
            return s;
        }

        // Between two positions along their velocities (a cubic Hermite curve): round a bend it follows the bend
        // instead of cutting corners and changing speed at every state. When the velocities don't fit how far
        // they moved (a wall, a ragdoll, an older sender), a straight line as before.
        public static Vec3 Curve(Vec3 p0, Vec3 p1, Vec3 v0, Vec3 v1, float t, float seconds)
        {
            var moved = new Vec3(p1.X - p0.X, p1.Y - p0.Y, p1.Z - p0.Z);
            var said = (v0 + v1) * (0.5f * seconds);
            float miss = Vec3.Distance(moved, said);
            if (!Smooth || seconds <= 0f || seconds > 0.5f || miss > 0.5f * moved.Length + 0.25f) return Vec3.Lerp(p0, p1, t);
            float t2 = t * t, t3 = t2 * t;
            float h00 = 2 * t3 - 3 * t2 + 1, h10 = t3 - 2 * t2 + t, h01 = -2 * t3 + 3 * t2, h11 = t3 - t2;
            return p0 * h00 + v0 * (h10 * seconds) + p1 * h01 + v1 * (h11 * seconds);
        }

        // Headings are degrees in [0, 360); go the short way round.
        public static float LerpAngle(float a, float b, float t)
        {
            float d = ((b - a) % 360f + 540f) % 360f - 180f;
            float r = a + d * t;
            return (r % 360f + 360f) % 360f;
        }
    }
}
