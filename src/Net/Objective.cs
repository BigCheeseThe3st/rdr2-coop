// The host's mission objectives on guests' maps ([Gameplay] GuestObjectives; from IceMunkz PR #80 / Erekle2909's fork):
// inside a story mission the game marks where to go, who to get or the area to reach with blips the mission keeps
// in its own script statics; which statics, for each mission, comes from the decompiled 1491.50 scripts
// (ObjectiveData.cs, made by tools/make-objective-table.py). The host's game reads those statics, asks the game where
// each marker is (DOES_BLIP_EXIST / GET_BLIP_COORDS) and sends the places; a guest with the host gets yellow objective
// markers (and area circles when radius > 0) plus a GPS route to the nearest (game side: src/Mod/MissionObjectives.cs).
// The Objective notice (kind 49), broadcast by the host, a line per marker (empty: no objective now):
//   goal <x> <y> <z> [<radius>]
// Table lines: mission|slot,slot+stride x count,... (as MissionMapData.cs: count slots from slot, stride apart); a ?
// after an entry: the mission also keeps people's or wagons' markers there, so only markers on no one count.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RDR2Coop.Net
{
    public struct ObjectiveSlot
    {
        public int Index;
        public bool OffEntitiesOnly;   // the mission puts enemies', friends' or its wagon's markers here too
    }

    public struct ObjectiveGoal : IEquatable<ObjectiveGoal>
    {
        public Vec3 Position;
        public float Radius;   // 0 = point marker, > 0 = radius area in metres

        public ObjectiveGoal(Vec3 position, float radius = 0f)
        {
            Position = position;
            Radius = radius;
        }

        public bool Equals(ObjectiveGoal other) => Position.Equals(other.Position) && Radius.Equals(other.Radius);
        public override bool Equals(object obj) => obj is ObjectiveGoal other && Equals(other);
        public override int GetHashCode() => (Position.GetHashCode() * 397) ^ Radius.GetHashCode();
        public override string ToString() => Radius > 0f ? $"{Position} r={Radius:0.0}" : Position.ToString();
    }

    public struct ObjectiveCandidate
    {
        public ObjectiveGoal Goal;
        public bool Attached;   // attached to an entity (wagon/horse/ped): subject to NearHost filtering

        public ObjectiveCandidate(Vec3 position, float radius = 0f, bool attached = false)
        {
            Goal = new ObjectiveGoal(position, radius);
            Attached = attached;
        }

        public ObjectiveCandidate(ObjectiveGoal goal, bool attached = false)
        {
            Goal = goal;
            Attached = attached;
        }
    }

    public static class Objectives
    {
        public const int Max = 4, SendEveryMs = 750, ResendMs = 5000, StaleMs = 12000;
        // NearHost: a point marker this close to the host is the host's own wagon or horse, not a place to go.
        // Moved: a goal that has moved less than this is the same goal (a walking target).
        public const float NearHost = 15f, Moved = 10f, MaxRadius = 500f;
        const float Limit = 20000f, Same = 2f;

        static Dictionary<string, ObjectiveSlot[]> _all;

        public static Dictionary<string, ObjectiveSlot[]> Parse(IEnumerable<string> lines)
        {
            var all = new Dictionary<string, ObjectiveSlot[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines)
            {
                var f = l.Split('|');
                if (f.Length != 2 || f[0].Length == 0) continue;
                var slots = new List<ObjectiveSlot>();
                foreach (var raw in f[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    bool off = raw.EndsWith("?");
                    var p = (off ? raw.Substring(0, raw.Length - 1) : raw).Split('+');
                    if (!int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int start)) continue;
                    if (p.Length == 1) { slots.Add(new ObjectiveSlot { Index = start, OffEntitiesOnly = off }); continue; }
                    var r = p[1].Split('x');
                    if (r.Length != 2 || !int.TryParse(r[0], NumberStyles.None, CultureInfo.InvariantCulture, out int stride)
                        || !int.TryParse(r[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || stride < 1 || count > 64) continue;
                    for (int i = 0; i < count; i++) slots.Add(new ObjectiveSlot { Index = start + stride * i, OffEntitiesOnly = off });
                }
                all[f[0]] = slots.GroupBy(x => x.Index).Select(g => new ObjectiveSlot { Index = g.Key, OffEntitiesOnly = g.Any(x => x.OffEntitiesOnly) })
                                 .OrderBy(x => x.Index).ToArray();
            }
            return all;
        }

        /// <summary>The script statics a story mission keeps objective markers in (empty: none known).</summary>
        public static ObjectiveSlot[] Slots(string mission)
        {
            if (_all == null) _all = Parse(ObjectiveData.Lines);
            return mission != null && _all.TryGetValue(mission, out var s) ? s : new ObjectiveSlot[0];
        }

        /// <summary>Whether a new set of goals is a different objective (not the same ones moved a little: a walking
        /// target, a wagon on the move): then markers are made again and it's logged.</summary>
        public static bool Changed(IList<ObjectiveGoal> before, IList<ObjectiveGoal> now) =>
            before.Count != now.Count || before.Zip(now, (a, b) => Dist(a.Position, b.Position) >= Moved || Math.Abs(a.Radius - b.Radius) >= 1f).Any(x => x);

        public static bool Changed(IList<Vec3> before, IList<Vec3> now) =>
            before.Count != now.Count || before.Zip(now, (a, b) => Dist(a, b) >= Moved).Any(x => x);

        /// <summary>A value from a marker slot worth asking the game about: only the lower half counts (MissionMap.Handle).</summary>
        public static bool LooksLikeMarker(long v) => MissionMap.Handle((ulong)v) != 0;

        /// <summary>The places to send: not attached markers on the host's own wagon/horse near the host
        /// (unattached place markers like a shed/door at &lt; 15 m stay), one of each place, at most Max.</summary>
        public static List<ObjectiveGoal> Pick(IEnumerable<ObjectiveCandidate> markers, Vec3 host)
        {
            var picked = new List<ObjectiveGoal>();
            foreach (var c in markers)
            {
                var m = c.Goal;
                if (!Ok(m.Position)) continue;
                if (c.Attached && m.Radius <= 0f && Dist(m.Position, host) < NearHost) continue;
                if (picked.Any(p => Dist(p.Position, m.Position) < Same && Math.Abs(p.Radius - m.Radius) < 1f)) continue;
                float r = !float.IsNaN(m.Radius) && m.Radius > 0f ? Math.Min(m.Radius, MaxRadius) : 0f;
                picked.Add(new ObjectiveGoal(m.Position, r));
                if (picked.Count == Max) break;
            }
            return picked;
        }

        public static List<ObjectiveGoal> Pick(IEnumerable<ObjectiveGoal> markers, Vec3 host) =>
            Pick(markers.Select(g => new ObjectiveCandidate(g, attached: true)), host);

        public static List<Vec3> Pick(IEnumerable<Vec3> markers, Vec3 host) =>
            Pick(markers.Select(p => new ObjectiveCandidate(p, 0f, attached: true)), host).Select(g => g.Position).ToList();

        public static string Encode(IList<ObjectiveGoal> goals)
        {
            var sb = new StringBuilder();
            foreach (var g in goals.Take(Max))
            {
                if (sb.Length > 0) sb.Append('\n');
                if (g.Radius > 0f && g.Radius <= MaxRadius)
                    sb.Append(string.Format(CultureInfo.InvariantCulture, "goal {0:0.0} {1:0.0} {2:0.0} {3:0.0}", g.Position.X, g.Position.Y, g.Position.Z, g.Radius));
                else
                    sb.Append(string.Format(CultureInfo.InvariantCulture, "goal {0:0.0} {1:0.0} {2:0.0}", g.Position.X, g.Position.Y, g.Position.Z));
            }
            return sb.ToString();
        }

        public static string Encode(IList<Vec3> goals) =>
            Encode(goals.Select(p => new ObjectiveGoal(p, 0f)).ToList());

        /// <summary>Null for anything that isn't a well-formed notice; empty: the host has no objective now.</summary>
        public static List<ObjectiveGoal> Decode(string text)
        {
            var goals = new List<ObjectiveGoal>();
            if (string.IsNullOrEmpty(text)) return goals;
            foreach (var l in text.Split('\n'))
            {
                var f = l.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length != 4 && f.Length != 5 || f[0] != "goal") return null;
                var n = new float[3];
                for (int i = 0; i < 3; i++)
                    if (!float.TryParse(f[1 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || !(Math.Abs(n[i]) <= Limit)) return null;
                float r = 0f;
                if (f.Length == 5)
                    if (!float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out r) || !(r > 0f && r <= MaxRadius)) return null;
                if (goals.Count < Max) goals.Add(new ObjectiveGoal(new Vec3(n[0], n[1], n[2]), r));
            }
            return goals;
        }

        /// <summary>Where our GPS route goes: never for the host or over our own waypoint; to the nearest of the host's
        /// mission objectives, else the host's waypoint (not while our own game runs a story mission).</summary>
        public static Vec3? Route(bool iAmHost, bool ownWaypoint, bool inMission, IList<ObjectiveGoal> objectives, Vec3 me, Vec3? hostsWaypoint)
        {
            if (iAmHost || ownWaypoint || inMission) return null;
            if (objectives != null && objectives.Count > 0) return objectives.OrderBy(o => Dist(o.Position, me)).First().Position;
            return hostsWaypoint;
        }

        public static Vec3? Route(bool iAmHost, bool ownWaypoint, bool inMission, IList<Vec3> objectives, Vec3 me, Vec3? hostsWaypoint)
        {
            if (iAmHost || ownWaypoint || inMission) return null;
            if (objectives != null && objectives.Count > 0) return objectives.OrderBy(o => Dist(o, me)).First();
            return hostsWaypoint;
        }

        static bool Ok(Vec3 v) => !float.IsNaN(v.X) && !float.IsNaN(v.Y) && !float.IsNaN(v.Z) && Math.Abs(v.X) <= Limit && Math.Abs(v.Y) <= Limit
                                  && Math.Abs(v.Z) <= Limit && (v.X != 0 || v.Y != 0);

        static float Dist(Vec3 a, Vec3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    /// <summary>Guest-side hold: keeps the previous objective markers and GPS route alive after the host reaches and clears
    /// them, until the guest gets within ReachedDistance (15 m), the host sends new non-empty goals, or HoldMaxMs (60 s) passes.</summary>
    public sealed class GuestObjectiveHold
    {
        public const float ReachedDistance = 15f;
        public const int HoldMaxMs = 60000;

        readonly List<ObjectiveGoal> _held = new List<ObjectiveGoal>();
        long _clearedAtMs = -1;

        public bool IsHolding => _clearedAtMs >= 0 && _held.Count > 0;

        public void Clear()
        {
            _held.Clear();
            _clearedAtMs = -1;
        }

        public List<ObjectiveGoal> Update(bool active, IList<ObjectiveGoal> latest, bool latestFresh, Vec3 guestPos, long now)
        {
            if (!active)
            {
                Clear();
                return new List<ObjectiveGoal>();
            }
            if (latestFresh && latest != null && latest.Count > 0)
            {
                _held.Clear();
                _held.AddRange(latest);
                _clearedAtMs = -1;
                return new List<ObjectiveGoal>(_held);
            }
            if (_held.Count == 0) return new List<ObjectiveGoal>();
            if (_clearedAtMs < 0) _clearedAtMs = now;
            if (now - _clearedAtMs >= HoldMaxMs)
            {
                Clear();
                return new List<ObjectiveGoal>();
            }
            _held.RemoveAll(g => Distance(g.Position, guestPos) < ReachedDistance);
            if (_held.Count == 0)
            {
                _clearedAtMs = -1;
                return new List<ObjectiveGoal>();
            }
            return new List<ObjectiveGoal>(_held);
        }

        static float Distance(Vec3 a, Vec3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }
}
