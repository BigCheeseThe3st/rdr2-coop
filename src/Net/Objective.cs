// The host's mission objectives on guests' maps ([Gameplay] GuestObjectives; from Erekle2909's fork): inside a story
// mission the game marks where to go, who to get or the area to reach with blips the mission keeps in its own script
// statics; which statics, for each mission, comes from the decompiled 1491.50 scripts (ObjectiveData.cs, made by
// tools/make-objective-table.py). The host's game reads those statics, asks the game where each marker is (the same
// question the mission itself asks of them) and sends the places; a guest with the host gets a yellow marker for each
// and a GPS route to the nearest (game side: src/Mod/MissionObjectives.cs). The Objective notice (kind 49), broadcast
// by the host, a line per marker (empty: no objective now; older builds ignore the kind):
//   goal <x> <y> <z>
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

    public static class Objectives
    {
        public const int Max = 4, SendEveryMs = 1000, ResendMs = 5000, StaleMs = 12000;
        // NearHost: a marker this close to the host is the host's own wagon or horse, not a place to go.
        // Moved: a goal that has moved less than this is the same goal (a walking target).
        public const float NearHost = 15f, Moved = 10f;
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
        public static bool Changed(IList<Vec3> before, IList<Vec3> now) =>
            before.Count != now.Count || before.Zip(now, (a, b) => Dist(a, b) >= Moved).Any(x => x);

        /// <summary>A value from a marker slot worth asking the game about: the game's marker handles are positive and
        /// well under 2^24 (seen 6659..226818); anything else is a slot used for something else at the time.
        /// Only the lower half counts (MissionMap.Handle): what the mission itself passes to the game.</summary>
        public static bool LooksLikeMarker(long v) => MissionMap.Handle((ulong)v) != 0;

        /// <summary>The places to send: not the host's own wagon or horse (near the host), one of each place, at most Max.</summary>
        public static List<Vec3> Pick(IEnumerable<Vec3> markers, Vec3 host)
        {
            var picked = new List<Vec3>();
            foreach (var m in markers)
            {
                if (!Ok(m) || Dist(m, host) < NearHost || picked.Any(p => Dist(p, m) < Same)) continue;
                picked.Add(m);
                if (picked.Count == Max) break;
            }
            return picked;
        }

        public static string Encode(IList<Vec3> goals)
        {
            var sb = new StringBuilder();
            foreach (var g in goals.Take(Max))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(string.Format(CultureInfo.InvariantCulture, "goal {0:0.0} {1:0.0} {2:0.0}", g.X, g.Y, g.Z));
            }
            return sb.ToString();
        }

        /// <summary>Null for anything that isn't a well-formed notice; empty: the host has no objective now.</summary>
        public static List<Vec3> Decode(string text)
        {
            var goals = new List<Vec3>();
            if (string.IsNullOrEmpty(text)) return goals;
            foreach (var l in text.Split('\n'))
            {
                var f = l.Trim().Split(' ');
                if (f.Length != 4 || f[0] != "goal") return null;
                var n = new float[3];
                for (int i = 0; i < 3; i++)
                    if (!float.TryParse(f[1 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || !(Math.Abs(n[i]) <= Limit)) return null;
                if (goals.Count < Max) goals.Add(new Vec3(n[0], n[1], n[2]));
            }
            return goals;
        }

        /// <summary>Where our GPS route goes: never for the host or over our own waypoint; to the nearest of the host's
        /// mission objectives, else the host's waypoint (not while our own game runs a story mission).</summary>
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
}
