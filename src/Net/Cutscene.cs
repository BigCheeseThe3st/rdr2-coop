// Story cutscenes on guests' screens (0.9.0-beta.8.4, [Gameplay] Cutscenes): while one plays in the host's game, the
// host sends what it is and who plays in it, and each guest in the mission party plays the same anim scene in their
// own game with their copies in it (game side: src/Mod/Cutscenes.cs). The Cutscene notice, broadcast by the host:
//   scene <label> <playback list> <time s> <x> <y> <z> <rx> <ry> <rz>    the anim scene "cutscene@<label>", where
//                                                                        the host's runs (0 0 0: the scene's own
//                                                                        place) and how far it has got
//   part <name> <entity id>                                              one per line: the host's NPC, horse, wagon
//   part <name> @                                                        or prop playing <name> (ids as in the
//                                                                        host's world packets); @: the host himself
//   next <list> ...                                                      the playback lists (phases) the mission has
//                                                                        queued next, up to 4: load them early
//   end <label>                                                          it's over
// Pure: format, checks and the playback-rate rule are tested without the game.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RDR2Coop.Net
{
    public sealed class CutsceneMsg
    {
        public const int MaxParts = 24, SendEveryMs = 1000, StaleMs = 4000;
        public const ushort Host = 0;      // part id meaning the host's own character

        public string Label, List = "NormalStart";
        public bool End;
        public float Time;
        public Vec3 Origin, Rotation;
        public readonly List<KeyValuePair<string, ushort>> Parts = new List<KeyValuePair<string, ushort>>();
        public readonly List<string> Next = new List<string>();   // phases the mission has queued after List

        public string Write()
        {
            if (End) return "end " + Label;
            var sb = new StringBuilder();
            sb.Append(string.Format(CultureInfo.InvariantCulture, "scene {0} {1} {2:0.00} {3:0.00} {4:0.00} {5:0.00} {6:0.0} {7:0.0} {8:0.0}",
                                    Label, List, Time, Origin.X, Origin.Y, Origin.Z, Rotation.X, Rotation.Y, Rotation.Z));
            if (Next.Count > 0) sb.Append("\nnext " + string.Join(" ", Next.Where(n => Name(n, 32)).Take(4)));
            foreach (var p in Parts.Take(MaxParts))
            {
                string line = "\npart " + p.Key + " " + (p.Value == Host ? "@" : p.Value.ToString(CultureInfo.InvariantCulture));
                if (sb.Length + line.Length > NoticeMsg.MaxBytes) break;
                sb.Append(line);
            }
            return sb.ToString();
        }

        /// <summary>Null for anything that isn't a well-formed notice.</summary>
        public static CutsceneMsg Read(string text)
        {
            var lines = (text ?? "").Split('\n');
            var f = lines[0].Split(' ');
            if (f.Length == 2 && f[0] == "end" && Name(f[1], 32)) return new CutsceneMsg { Label = f[1], End = true };
            if (f.Length < 10 || f[0] != "scene" || !Name(f[1], 32) || !Name(f[2], 32)) return null;
            var n = new float[7];
            for (int i = 0; i < 7; i++)
                if (!float.TryParse(f[3 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || float.IsNaN(n[i]) || Math.Abs(n[i]) > 20000f) return null;
            if (n[0] < 0 || n[0] > 3600) return null;
            var m = new CutsceneMsg { Label = f[1], List = f[2], Time = n[0], Origin = new Vec3(n[1], n[2], n[3]), Rotation = new Vec3(n[4], n[5], n[6]) };
            foreach (var l in lines.Skip(1))
            {
                var p = l.Split(' ');
                if (p[0] == "next") { foreach (var q in p.Skip(1).Take(4)) if (Name(q, 32)) m.Next.Add(q); continue; }
                if (p.Length != 3 || p[0] != "part" || !Name(p[1], 48) || m.Parts.Count >= MaxParts) continue;
                if (p[2] == "@") m.Parts.Add(new KeyValuePair<string, ushort>(p[1], Host));
                else if (ushort.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id != 0) m.Parts.Add(new KeyValuePair<string, ushort>(p[1], id));
            }
            return m;
        }

        static bool Name(string s, int max) => s.Length > 0 && s.Length <= max && s.All(c => c == '_' || c == '-' || c == '^' || c < 128 && char.IsLetterOrDigit(c));   // Horse_01^1

        /// <summary>How fast our copy plays to catch the host's up: a second behind runs 1.5x, ahead runs slower;
        /// within 0.15 s it's 1. hostTime is the host's time now (its last report plus the time since).</summary>
        public static float Rate(float hostTime, float ourTime)
        {
            float d = hostTime - ourTime;
            return Math.Abs(d) < 0.15f ? 1f : Math.Max(0.25f, Math.Min(3f, 1f + d * 0.5f));
        }
    }

    /// <summary>A guest whose scene starts late (slow to load, or they arrived mid-way): there's no native that sets an
    /// anim scene's time, so the scene runs fast, its sound faded out, under the black screen until it's level with the
    /// host's, then plays on at CutsceneMsg.Rate. Only while the host's notices are fresh: an old one's time is a guess.
    /// Gives up after GiveUpMs (a game that won't play it faster): then it plays on, behind.</summary>
    public sealed class CutsceneCatchUp
    {
        public const float From = 1.5f, To = 0.25f, FastRate = 6f;
        public const int FreshMs = 1000, GiveUpMs = 20000;
        long _since;

        public bool Active { get; private set; }
        public bool GaveUp { get; private set; }

        /// <summary>The rate for this tick (FastRate while catching up, else 1). ageMs: how old the host's last notice is.</summary>
        public float Step(float hostTime, float ourTime, long ageMs, long now)
        {
            float behind = hostTime - ourTime;
            if (Active)
            {
                if (behind <= To || ageMs > FreshMs) Active = false;
                else if (now - _since > GiveUpMs) { Active = false; GaveUp = true; }
            }
            else if (!GaveUp && ageMs <= FreshMs && behind > From) { Active = true; _since = now; }
            return Active ? FastRate : 1f;
        }

        public void Reset() { Active = false; GaveUp = false; }
    }

    /// <summary>When a guest's copy of the host's cutscene fails (won't load, went away, ended early), it's tried again
    /// a few times while the host's still plays, instead of black for the rest of it (before: one 8 s try per cutscene).</summary>
    public sealed class CutsceneRetry
    {
        public const int MaxTries = 3, WaitMs = 4000;
        /// <summary>A load this long is given up (the host's cutscene going on, or its end, normally decides first).</summary>
        public const int LoadMs = 45000;
        /// <summary>Less than this left of the host's: not started (it would barely show), black till it ends.</summary>
        public const float NearEnd = 2f;
        string _label;
        int _fails;
        long _failedAt;

        public bool MayTry(string label, long now) => label != _label || (_fails < MaxTries && now - _failedAt >= WaitMs);
        public bool GaveUp(string label) => label == _label && _fails >= MaxTries;
        public int Fails(string label) => label == _label ? _fails : 0;

        public void Failed(string label, long now)
        {
            if (label != _label) { _label = label; _fails = 0; }
            _fails++;
            _failedAt = now;
        }

        /// <summary>Not tried again (too little of it left).</summary>
        public void GiveUp(string label) { _label = label; _fails = MaxTries; }

        public void Reset() { _label = null; _fails = 0; }

        public static bool WorthStarting(float hostTime, float duration) => duration <= 0f || hostTime < duration - NearEnd;
    }
}
