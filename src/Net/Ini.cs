// Reads RDR2Coop.ini. ScriptHookRDR2DotNet's ScriptSettings found the file but
// returned only defaults under Proton, so this small reader replaces it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace RDR2Coop.Net
{
    public sealed class Ini
    {
        readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static Ini Load(string path) => Parse(File.Exists(path) ? File.ReadAllText(path) : "");

        public static Ini Parse(string text)
        {
            var ini = new Ini();
            string section = "";
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[' && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim(); continue; }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                ini._values[section + "." + line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return ini;
        }

        public string Get(string section, string key, string fallback) =>
            _values.TryGetValue(section + "." + key, out var v) && v.Length > 0 ? v : fallback;

        public int Get(string section, string key, int fallback) =>
            int.TryParse(Get(section, key, ""), out int v) ? v : fallback;

        // Sets [Coop] key=value lines in the file, keeping its comments and other
        // settings (the same rules as the installers).
        public static void SetCoop(string path, IDictionary<string, string> values) => Set(path, "Coop", values);

        /// <summary>Writes keys into a section (added at the end if missing); a key's first occurrence anywhere is replaced.</summary>
        public static void Set(string path, string section, IDictionary<string, string> values)
        {
            string text = File.Exists(path) ? File.ReadAllText(path) : "";
            File.WriteAllText(path, Apply(text, section, values));
        }

        public static string Apply(string text, string section, IDictionary<string, string> values)
        {
            foreach (var kv in values)
            {
                // Only inside the section: Chat=, Ping=, PartyList= ... are under both [Convenience] (on/off) and [Keys] (a key).
                var head = new Regex(@"^\[" + Regex.Escape(section) + @"\][ \t]*\r?$", RegexOptions.Multiline).Match(text);
                if (head.Success)
                {
                    int start = head.Index + head.Value.TrimEnd('\r').Length;
                    var next = new Regex(@"^[ \t]*\[", RegexOptions.Multiline).Match(text, start);
                    int end = next.Success ? next.Index : text.Length;
                    var line = new Regex("^" + Regex.Escape(kv.Key) + "[ \t]*=[^\\r\\n]*", RegexOptions.Multiline).Match(text.Substring(start, end - start));
                    text = line.Success
                        ? text.Substring(0, start + line.Index) + kv.Key + "=" + kv.Value + text.Substring(start + line.Index + line.Length)
                        : text.Insert(start, "\r\n" + kv.Key + "=" + kv.Value);   // right under the header, keeping its line ending
                }
                else if (section == "Coop") text = "[Coop]\r\n" + kv.Key + "=" + kv.Value + "\r\n" + text;
                else text = text.TrimEnd('\r', '\n') + "\r\n\r\n[" + section + "]\r\n" + kv.Key + "=" + kv.Value + "\r\n";
            }
            return text;
        }
    }
}
