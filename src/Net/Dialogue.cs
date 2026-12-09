// Each mission script's candidate conversation names (DialogueData, generated from the decompiled scripts), for
// the dialogue listener: the game only says whether a conversation plays when asked by its exact name.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RDR2Coop.Net
{
    public static class Dialogue
    {
        static Dictionary<string, string[]> _table;

        /// <summary>The script's candidate names ("MUD3_IG19"...), or none.</summary>
        public static string[] Names(string script)
        {
            if (_table == null) _table = Unpack(DialogueData.Packed);
            return script != null && _table.TryGetValue(script, out var n) ? n : Array.Empty<string>();
        }

        public static int Scripts { get { if (_table == null) _table = Unpack(DialogueData.Packed); return _table.Count; } }

        /// <summary>Lines "script|PRE:a,b;PRE2:c" (raw deflate, base64) -> script -> PRE_a, PRE_b, PRE2_c.</summary>
        public static Dictionary<string, string[]> Unpack(string packed)
        {
            string text;
            using (var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress))
            using (var r = new StreamReader(z, Encoding.UTF8)) text = r.ReadToEnd();
            var table = new Dictionary<string, string[]>();
            foreach (var line in text.Split('\n'))
            {
                int bar = line.IndexOf('|');
                if (bar <= 0) continue;
                var names = new List<string>();
                foreach (var group in line.Substring(bar + 1).Split(';'))
                {
                    int colon = group.IndexOf(':');
                    if (colon <= 0) continue;
                    string prefix = group.Substring(0, colon) + "_";
                    foreach (var part in group.Substring(colon + 1).Split(',')) if (part.Length > 0) names.Add(prefix + part);
                }
                table[line.Substring(0, bar)] = names.ToArray();
            }
            return table;
        }
    }
}
