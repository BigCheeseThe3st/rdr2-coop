// Story mission dialogue sync outside cutscenes ([Gameplay] MissionDialogue; game side: src/Mod/MissionDialogue.cs).
// While a story conversation plays in the host's game, the host sends only its root ID, the mission's audio text-block
// name (e.g. "WNT1AUD"), current line index, and the active speaker-to-entity map (host = "@", owned NPCs by entity ID).
// Zero raw dialogue text crosses the wire: guests request the audio text block in their own game language, bind the
// stand-in and entity copies to the same speaker roles via ADD_PED_TO_CONVERSATION, and start the native scripted
// conversation for localized subtitles + positional voice audio.
//
// Wire format (NoticeKind.Dialogue):
//   play <root> <textBlock> <line>
//   spk <speakerName> <@|entityId>     (one per speaker, up to NoticeMsg.MaxBytes)
//   stop <root>
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RDR2Coop.Net
{
    public sealed class DialogueMsg
    {
        public const int ResendEveryMs = 2500, StaleMs = 6000, MaxSpeakers = 24;

        public bool Stop;
        public string Root;
        public string TextBlock;
        public int Line;
        public readonly List<KeyValuePair<string, ushort>> Speakers = new List<KeyValuePair<string, ushort>>();

        public string Write()
        {
            if (Stop) return "stop " + Root;
            var sb = new StringBuilder();
            sb.Append(string.Format(CultureInfo.InvariantCulture, "play {0} {1} {2}", Root, TextBlock, Line));
            foreach (var s in Speakers.Take(MaxSpeakers))
            {
                if (!SpeakerToken(s.Key, 23)) continue;
                string line = "\nspk " + s.Key + " " + (s.Value == CutsceneMsg.Host ? "@" : s.Value.ToString(CultureInfo.InvariantCulture));
                if (sb.Length + line.Length > NoticeMsg.MaxBytes) break;
                sb.Append(line);
            }
            return sb.ToString();
        }

        public static DialogueMsg Read(string text)
        {
            var lines = (text ?? "").Split('\n');
            var f = lines[0].Split(' ');
            if (f.Length == 2 && f[0] == "stop" && Token(f[1], 32)) return new DialogueMsg { Stop = true, Root = f[1] };
            if (f.Length < 4 || f[0] != "play" || !Token(f[1], 32) || !Token(f[2], 16)) return null;
            if (!int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int line) || line < 0 || line > 200) return null;
            var m = new DialogueMsg { Root = f[1], TextBlock = f[2], Line = line };
            foreach (var l in lines.Skip(1))
            {
                var p = l.Split(' ');
                if (p.Length != 3 || p[0] != "spk" || !SpeakerToken(p[1], 23) || m.Speakers.Count >= MaxSpeakers) continue;
                if (p[2] == "@") m.Speakers.Add(new KeyValuePair<string, ushort>(p[1], CutsceneMsg.Host));
                else if (ushort.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out ushort id) && id != 0)
                    m.Speakers.Add(new KeyValuePair<string, ushort>(p[1], id));
            }
            return m;
        }

        public static bool Token(string s, int max) =>
            !string.IsNullOrEmpty(s) && s.Length <= max && s.All(c => c == '_' || c < 128 && char.IsLetterOrDigit(c));

        public static bool SpeakerToken(string s, int max) =>
            !string.IsNullOrEmpty(s) && s.Length <= max && s.All(c => c == '_' || c == '-' || c < 128 && char.IsLetterOrDigit(c));

        /// <summary>Reads a null-terminated little-endian ASCII string spanning consecutive 8-byte script slots.</summary>
        public static string ExtractAscii(ulong[] buf, int slot, int maxSlots)
        {
            if (buf == null || slot < 0 || maxSlots <= 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < maxSlots * 8; i++)
            {
                int idx = slot + i / 8;
                if (idx >= buf.Length) break;
                byte b = (byte)(buf[idx] >> (8 * (i % 8)));
                if (b == 0) break;
                if (b < 32 || b > 126) return null;
                sb.Append((char)b);
            }
            return sb.ToString();
        }

        /// <summary>Finds Rockstar's [24 /*4*/] + .f_97 scripted conversation speaker table inside a mission thread buffer.
        /// Each entry at base+1+4*i stores ped handle at +0 and up to 24-byte speaker name at +1..+3.</summary>
        public static List<KeyValuePair<string, int>> FindSpeakerTable(ulong[] buf, int count, int playerHandle)
        {
            if (buf == null || count < 98) return null;
            int limit = Math.Min(count, buf.Length);
            List<KeyValuePair<string, int>> fallback = null;
            for (int b = 0; b + 97 < limit; b++)
            {
                if (buf[b] != 24UL) continue;
                ulong cntRaw = buf[b + 97];
                if (cntRaw == 0 || cntRaw > 24) continue;
                int n = (int)cntRaw;
                var list = new List<KeyValuePair<string, int>>(n);
                bool ok = true, hasPlayer = false;
                for (int i = 0; i < n; i++)
                {
                    int e = b + 1 + 4 * i;
                    ulong hRaw = buf[e];
                    if ((hRaw >> 32) != 0) { ok = false; break; }
                    int ped = (int)(uint)hRaw;
                    string name = ExtractAscii(buf, e + 1, 3);
                    if (string.IsNullOrEmpty(name) || !SpeakerToken(name, 23) || !char.IsLetter(name[0])) { ok = false; break; }
                    if (ped != 0)
                    {
                        if (playerHandle != 0 && ped == playerHandle) hasPlayer = true;
                        list.Add(new KeyValuePair<string, int>(name, ped));
                    }
                }
                if (!ok || list.Count == 0) continue;
                if (hasPlayer) return list;
                if (list.Count >= 2 && fallback == null) fallback = list;
            }
            return fallback;
        }

        /// <summary>Reads dynamic scripted conversation roots from Rockstar's framework array uParam0->f_1406[i /*41*/].f_22.
        /// Used for procedural ride/ambient chatter roots registered at runtime.</summary>
        public static List<string> ReadDynamicRoots(ulong[] buf, int count, int frameworkBase)
        {
            var roots = new List<string>();
            if (buf == null || frameworkBase < 0) return roots;
            int limit = Math.Min(count, buf.Length);
            int arraySlot = frameworkBase + 1406;
            if (arraySlot >= limit) return roots;
            ulong nRaw = buf[arraySlot];
            if (nRaw == 0 || nRaw > 64) return roots;
            int n = (int)nRaw;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < n; i++)
            {
                int slot = arraySlot + 1 + 41 * i + 22;
                if (slot + 4 > limit) break;
                string root = ExtractAscii(buf, slot, 4);
                if (!string.IsNullOrEmpty(root) && Token(root, 32) && char.IsLetter(root[0]) && seen.Add(root))
                    roots.Add(root);
            }
            return roots;
        }
    }
}
