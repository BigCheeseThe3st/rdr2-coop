// enRage's tags and traits for its people, for guests ([Gameplay] GuestNemesisTraits). The co-op patch
// hands us a name per ped (rdr2coop.nameOf) and each player's nemesis lines (rdr2coop.nemesesFor), but
// no traits, and the patch is a binary diff we can't extend here. So, in the game running enRage, this
// looks inside enRage itself (reflection, read only): from the patch's nameOf (its target and every
// static field in enRage's assembly, two levels deep) it finds the collections of enRage's people:
// records with a name and members named like traits, perks, quirks, temper, scars (traits) or rank,
// title, faction, gang, nickname (tag). It only reads, never calls into enRage, and anything odd ends
// in "nothing found" (logged once with what it saw), never an error in play.
// Untested against enRage itself: enRage's types aren't public, so the member names are a guess that
// the log line ("enRage traits: ...") confirms or not.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class EnrageTraits
    {
        static readonly string[] TagWords = { "rank", "title", "faction", "gang", "nickname", "epithet", "role" };
        static readonly string[] TraitWords = { "trait", "perk", "quirk", "temper", "personality", "habit", "scar", "strength", "weakness", "skill" };
        static readonly string[] NotWords = { "portrait", "scared", "scary", "id", "count", "time", "chance", "cooldown", "path", "file" };
        static readonly string[] NameWords = { "fullname", "displayname", "name" };
        static readonly string[] HandleWords = { "handle", "pedhandle", "ped", "pedid", "entity", "entityhandle" };
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const int MaxRecords = 4000, MaxVisits = 3000;

        sealed class Kind
        {
            public MemberInfo Name, Handle;
            public List<MemberInfo> Tags = new List<MemberInfo>(), Traits = new List<MemberInfo>();
        }

        sealed class Source
        {
            public object Owner;   // null: a static field
            public FieldInfo Field;
            public Kind Kind;
        }

        static readonly Dictionary<Type, Kind> Kinds = new Dictionary<Type, Kind>();
        static List<Source> _sources;
        static Delegate _for;
        static long _triedMs = long.MinValue / 2, _indexMs = long.MinValue / 2;
        static int _logged = -1;
        static Dictionary<int, NemesisTag.Entry> _byHandle = new Dictionary<int, NemesisTag.Entry>();
        static List<KeyValuePair<string, NemesisTag.Entry>> _byName = new List<KeyValuePair<string, NemesisTag.Entry>>();

        /// <summary>enRage's tag and traits for a ped it runs, or null.</summary>
        public static NemesisTag.Entry? ForPed(int handle, long now)
        {
            Index(now);
            return _byHandle.TryGetValue(handle, out var e) ? e : (NemesisTag.Entry?)null;
        }

        /// <summary>The traits of the person a line of enRage's own nemesis list is about (the longest name in it), or null.</summary>
        public static NemesisTag.Entry? ForLine(string line, long now)
        {
            Index(now);
            if (string.IsNullOrEmpty(line)) return null;
            foreach (var kv in _byName)   // longest names first
                if (line.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0) return kv.Value;
            return null;
        }

        public static void Clear()
        {
            _sources = null;
            _for = null;
            _byHandle = new Dictionary<int, NemesisTag.Entry>();
            _byName = new List<KeyValuePair<string, NemesisTag.Entry>>();
        }

        // Every 2 s at most: every record enRage holds, by ped and by name.
        static void Index(long now)
        {
            if (now - _indexMs < 2000) return;
            _indexMs = now;
            var byHandle = new Dictionary<int, NemesisTag.Entry>();
            var byName = new Dictionary<string, NemesisTag.Entry>(StringComparer.OrdinalIgnoreCase);
            if (Ready(now))
            {
                int n = 0;
                foreach (var s in _sources)
                    foreach (var r in Records(s))
                    {
                        if (++n > MaxRecords) break;
                        var e = Read(s.Kind, r);
                        if (e == null) continue;
                        string name = NemesisTag.Clean(Get(s.Kind.Name, r) as string, 64);
                        if (name.Length >= 4 && !byName.ContainsKey(name)) byName[name] = e.Value;
                        if (s.Kind.Handle != null && HandleOf(Get(s.Kind.Handle, r)) is int h && h != 0) byHandle[h] = e.Value;
                    }
            }
            _byHandle = byHandle;
            _byName = byName.OrderByDescending(kv => kv.Key.Length).ToList();
        }

        static bool Ready(long now)
        {
            var nameOf = AppDomain.CurrentDomain.GetData("rdr2coop.nameOf") as Delegate;
            if (nameOf == null) { _sources = null; _for = null; return false; }
            if (!ReferenceEquals(nameOf, _for)) { _for = nameOf; _sources = null; _triedMs = long.MinValue / 2; }
            if (_sources != null && _sources.Count > 0) return true;
            if (now - _triedMs < 30000) return false;   // enRage may not have its people loaded yet: look again later
            _triedMs = now;
            try { _sources = Discover(nameOf); }
            catch (Exception e) { _sources = new List<Source>(); CoopScript.Log("enRage traits: couldn't look inside enRage: " + e.GetType().Name + ": " + e.Message); }
            if (_sources.Count != _logged)
            {
                _logged = _sources.Count;
                CoopScript.Log(_sources.Count == 0 ? "enRage traits: no people with traits found inside enRage (yet): guests get names and nemesis tags only"
                    : "enRage traits: reading " + string.Join("; ", _sources.Select(s => s.Field.DeclaringType.Name + "." + s.Field.Name + " (" + Describe(s.Kind) + ")")));
            }
            return _sources.Count > 0;
        }

        static List<Source> Discover(Delegate nameOf)
        {
            var found = new List<Source>();
            var asm = nameOf.Method.DeclaringType?.Assembly;
            if (asm == null) return found;
            var seen = new HashSet<object>(new RefEq());
            if (nameOf.Target != null) Scan(nameOf.Target, nameOf.Target.GetType(), asm, 0, found, seen);
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            foreach (var t in types)
                if (t.IsClass && !t.ContainsGenericParameters && !t.Name.StartsWith("<")) Scan(null, t, asm, 0, found, seen);
            return found.GroupBy(s => (s.Owner, s.Field)).Select(g => g.First()).ToList();
        }

        // The fields of one object (or a type's statics): collections of enRage's people are sources; other enRage objects are looked into.
        static void Scan(object owner, Type type, Assembly asm, int depth, List<Source> found, HashSet<object> seen)
        {
            if (seen.Count > MaxVisits || (owner != null && !seen.Add(owner))) return;
            for (var t = type; t != null && t.Assembly == asm; t = t.BaseType)
                foreach (var f in t.GetFields(All | (owner == null ? BindingFlags.Static : BindingFlags.Instance)))
                {
                    if (f.IsLiteral || f.FieldType.IsPrimitive || f.FieldType == typeof(string) || f.FieldType.IsPointer) continue;
                    object v;
                    try { v = f.GetValue(owner); } catch (Exception) { continue; }
                    if (v == null || v is Delegate) continue;
                    var el = ElementOf(v.GetType());
                    if (el != null)
                    {
                        if (el.Assembly == asm && KindOf(el) is Kind k) found.Add(new Source { Owner = owner, Field = f, Kind = k });
                        continue;
                    }
                    if (depth < 2 && v.GetType().Assembly == asm && v.GetType().IsClass) Scan(v, v.GetType(), asm, depth + 1, found, seen);
                }
        }

        static Type ElementOf(Type t)
        {
            if (t.IsArray) return t.GetElementType();
            if (!typeof(IEnumerable).IsAssignableFrom(t) || t == typeof(string)) return null;
            for (var b = t; b != null; b = b.BaseType)
                if (b.IsGenericType)
                {
                    var args = b.GetGenericArguments();
                    return typeof(IDictionary).IsAssignableFrom(t) ? args[args.Length - 1] : args.Length == 1 ? args[0] : null;
                }
            return null;
        }

        static IEnumerable<object> Records(Source s)
        {
            object v;
            try { v = s.Field.GetValue(s.Owner); } catch (Exception) { return Enumerable.Empty<object>(); }
            var list = new List<object>();
            try
            {
                IEnumerable items = v is IDictionary d ? d.Values : v as IEnumerable;
                if (items != null) foreach (var o in items) { if (o != null) list.Add(o); if (list.Count >= MaxRecords) break; }
            }
            catch (Exception) { }   // changed while we read it: what we have
            return list;
        }

        static Kind KindOf(Type t)
        {
            if (Kinds.TryGetValue(t, out var k)) return k;
            k = new Kind();
            var members = Members(t).ToList();
            foreach (string w in NameWords)
            {
                k.Name = members.FirstOrDefault(m => Plain(m) == w && TypeOf(m) == typeof(string));
                if (k.Name != null) break;
            }
            k.Handle = members.FirstOrDefault(m => HandleWords.Contains(Plain(m)) && (TypeOf(m) == typeof(int) || HandleProp(TypeOf(m)) != null));
            foreach (var m in members)
            {
                if (m == k.Name || m == k.Handle) continue;
                string p = Plain(m);
                if (NotWords.Any(w => p == w || p.EndsWith(w) && w.Length > 2 || p.Contains("portrait"))) continue;
                if (TraitWords.Any(p.Contains)) k.Traits.Add(m);
                else if (TagWords.Any(p.Contains) && !p.Contains("name") || p == "nickname") k.Tags.Add(m);
            }
            if (k.Name == null || k.Tags.Count + k.Traits.Count == 0) k = null;
            Kinds[t] = k;
            return k;
        }

        static IEnumerable<MemberInfo> Members(Type t)
        {
            for (var b = t; b != null && b != typeof(object); b = b.BaseType)
            {
                foreach (var f in b.GetFields(All | BindingFlags.Instance)) yield return f;
                foreach (var p in b.GetProperties(All | BindingFlags.Instance))
                    if (p.CanRead && p.GetIndexParameters().Length == 0 && p.GetMethod != null) yield return p;
            }
        }

        // "<Traits>k__BackingField", "_traits", "m_Traits" -> "traits".
        static string Plain(MemberInfo m)
        {
            string n = m.Name;
            if (n.StartsWith("<")) { int e = n.IndexOf('>'); n = e > 1 ? n.Substring(1, e - 1) : n; }
            if (n.StartsWith("m_")) n = n.Substring(2);
            return n.TrimStart('_').ToLowerInvariant();
        }

        static Type TypeOf(MemberInfo m) => m is FieldInfo f ? f.FieldType : ((PropertyInfo)m).PropertyType;

        static PropertyInfo HandleProp(Type t) => t == null || t.IsPrimitive ? null : t.GetProperty("Handle", BindingFlags.Public | BindingFlags.Instance) is PropertyInfo p && p.PropertyType == typeof(int) ? p : null;

        static object Get(MemberInfo m, object o)
        {
            try { return m is FieldInfo f ? f.GetValue(o) : ((PropertyInfo)m).GetValue(o); }
            catch (Exception) { return null; }
        }

        static int? HandleOf(object v)
        {
            if (v is int i) return i;
            var p = v == null ? null : HandleProp(v.GetType());
            try { return p != null ? (int)p.GetValue(v) : (int?)null; } catch (Exception) { return null; }
        }

        static NemesisTag.Entry? Read(Kind k, object r)
        {
            var tags = k.Tags.SelectMany(m => Words(Get(m, r), Plain(m), true)).ToList();
            var traits = k.Traits.SelectMany(m => Words(Get(m, r), Plain(m), false)).Distinct().ToArray();
            if (tags.Count == 0 && traits.Length == 0) return null;
            return new NemesisTag.Entry { Tag = string.Join(", ", tags.Distinct()), Traits = traits };
        }

        // A member's value as words: text, an enum's names, a true flag's own name, a rank number, a list of those.
        static IEnumerable<string> Words(object v, string member, bool tag, int depth = 0)
        {
            if (v == null) yield break;
            if (v is string s) { if (s.Trim().Length > 0) yield return s.Trim(); yield break; }
            if (v is Enum en)
            {
                foreach (var part in en.ToString().Split(','))
                {
                    string w = Spaced(part.Trim());
                    if (w.Length > 0 && !Regex.IsMatch(w, @"^(none|unknown|default|-?\d+)$", RegexOptions.IgnoreCase)) yield return w;
                }
                yield break;
            }
            if (v is bool b) { if (b) yield return Spaced(Regex.Replace(member, "^(is|has|can)", "")); yield break; }
            if (v is int || v is short || v is byte || v is long || v is float || v is double)
            {
                if (tag && member.Contains("rank") && Convert.ToDouble(v) > 0) yield return "rank " + Convert.ToInt64(v);
                yield break;
            }
            if (depth == 0 && v is IEnumerable list)
            {
                int n = 0;
                foreach (var item in list)
                {
                    foreach (var w in Words(item, member, tag, 1)) yield return w;
                    if (++n >= NemesisTag.MaxTraits) break;
                }
                yield break;
            }
            // One of enRage's own objects (a trait with a name): its name or title.
            var t = v.GetType();
            foreach (string field in new[] { "Name", "Title", "DisplayName", "Label" })
                if (t.GetProperty(field, BindingFlags.Public | BindingFlags.Instance) is PropertyInfo p && p.PropertyType == typeof(string))
                {
                    string w = null;
                    try { w = p.GetValue(v) as string; } catch (Exception) { }
                    if (!string.IsNullOrWhiteSpace(w)) yield return w.Trim();
                    yield break;
                }
        }

        // "HotHeaded" / "hot_headed" -> "Hot headed".
        static string Spaced(string s)
        {
            s = Regex.Replace(s.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ").Trim();
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant();
        }

        static string Describe(Kind k) => "name " + k.Name.Name + (k.Handle != null ? ", ped " + k.Handle.Name : ", no ped")
            + (k.Tags.Count > 0 ? ", tag " + string.Join("/", k.Tags.Select(m => m.Name)) : "")
            + (k.Traits.Count > 0 ? ", traits " + string.Join("/", k.Traits.Select(m => m.Name)) : "");

        sealed class RefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }
    }
}
