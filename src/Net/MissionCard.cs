// The host's mission card for guests ([Gameplay] MissionCard; game side: src/Mod/MissionCards.cs; from IceMunkz PR #80
// and zzyrrup's fork). When the host's story mission starts, a guest with the host sees its name in their own game's
// language (mission table .f_8 GXT label), and at each new objective the objective text in their own game's language
// when an ID label is available (objlabel <block> <label> from 1491.50 f_5302 + ObjectiveLabelData), falling back to
// _UILOG_GET_CACHED_OBJECTIVE text only when no static label is reachable (rcm_* or formatted ~1~/~a~ objectives).
// The MissionCard notice (kind 50), broadcast on changes and every few seconds:
//   mission <script> <label or ->
//   title <the title as the host's game shows it>        (optional: fallback for a guest whose game can't look up Label)
//   objlabel <block or -> <label>                        (optional: ID-only objective label + GXT block, e.g. WNT1 WNT1_BC_FLW_DCH)
//   objective <the objective line>                       (optional: fallback text when objlabel isn't available)
// and "end" (twice) when the mission is over.
using System;
using System.Linq;
using System.Text;

namespace RDR2Coop.Net
{
    public sealed class MissionCard
    {
        public const int ResendMs = 5000, StaleMs = 20000, MaxText = 160;

        public string Mission;          // the mission's script name (saloon1, rcm_dutch11)
        public string Label;            // its title's text label, null when unknown (rcm_* scripts have none in the table)
        public string Title = "";       // the title in the host's language, "" when unknown
        public string ObjectiveBlock;   // text block to request for ObjectiveLabel (e.g. WNT1), null if none needed
        public string ObjectiveLabel;   // localized objective GXT label id, null when using fallback text
        public string Objective = "";   // fallback objective text, "" when ID-only or none now
        public bool End;                // the mission is over

        public static MissionCard Over => new MissionCard { End = true };

        public string Write()
        {
            if (End) return "end";
            var sb = new StringBuilder("mission ").Append(Mission).Append(' ').Append(Label ?? "-");
            if (Title.Length > 0) sb.Append("\ntitle ").Append(Title);
            if (LabelOk(ObjectiveLabel))
                sb.Append("\nobjlabel ").Append(BlockOk(ObjectiveBlock) ? ObjectiveBlock : "-").Append(' ').Append(ObjectiveLabel);
            if (Objective.Length > 0) sb.Append("\nobjective ").Append(Objective);
            return sb.ToString();
        }

        /// <summary>Null for anything that isn't a well-formed notice.</summary>
        public static MissionCard Read(string text)
        {
            var lines = (text ?? "").Split('\n');
            if (lines[0].Trim() == "end") return Over;
            var head = lines[0].Split(' ');
            if (head.Length < 3 || head[0] != "mission" || !Script(head[1]) || head[2] != "-" && !LabelOk(head[2])) return null;
            var c = new MissionCard { Mission = head[1], Label = head[2] == "-" ? null : head[2] };
            foreach (var l in lines.Skip(1))
            {
                if (l.StartsWith("title ", StringComparison.Ordinal)) c.Title = Clean(l.Substring(6));
                else if (l.StartsWith("objlabel ", StringComparison.Ordinal))
                {
                    var p = l.Substring(9).Trim().Split(' ');
                    if (p.Length >= 2 && (p[0] == "-" || BlockOk(p[0])) && LabelOk(p[1]))
                    {
                        c.ObjectiveBlock = p[0] == "-" ? null : p[0];
                        c.ObjectiveLabel = p[1];
                    }
                }
                else if (l.StartsWith("objective ", StringComparison.Ordinal)) c.Objective = Clean(l.Substring(10));
            }
            return c;
        }

        /// <summary>A GXT text label as the game's tables hold them: 1-32 of A-Z a-z 0-9 _.</summary>
        public static bool LabelOk(string s) =>
            !string.IsNullOrEmpty(s) && s.Length <= 32 && s.All(c => c == '_' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9');

        /// <summary>A GXT text block name (e.g. WNT1, MUD3): 1-16 of A-Z a-z 0-9 _.</summary>
        public static bool BlockOk(string s) =>
            !string.IsNullOrEmpty(s) && s.Length <= 16 && s.All(c => c == '_' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9');

        static bool Script(string s) => s.Length > 0 && s.Length <= 32 && s.All(c => c == '_' || c < 128 && char.IsLetterOrDigit(c));

        /// <summary>True for Rockstar control-hint / help / tutorial labels (*_BC_*, *_H_*, *_HLP_*, *_B_*, *_TUT_*)
        /// rather than real mission objectives (*_OBJ_*).</summary>
        public static bool IsHintLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            string u = label.ToUpperInvariant();
            if (u.Contains("_OBJ_")) return false;
            return u.Contains("_BC_") || u.Contains("_H_") || u.Contains("_HLP_")
                || u.Contains("_B_") || u.Contains("_TUT_") || u.Contains("_HINT_") || u.Contains("_HELP_")
                || u.EndsWith("_HLP", StringComparison.Ordinal) || u.EndsWith("_BC", StringComparison.Ordinal)
                || u.EndsWith("_H", StringComparison.Ordinal) || u.EndsWith("_HINT", StringComparison.Ordinal)
                || u.EndsWith("_HELP", StringComparison.Ordinal);
        }

        /// <summary>True when a raw unlabelled objective string from _UILOG_GET_CACHED_OBJECTIVE embeds native RDR2
        /// input-prompt glyphs (~INPUT_...~ / ~INPUTGROUP_...~), indicating control help rather than an objective.</summary>
        public static bool IsControlHintText(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return false;
            return rawText.IndexOf("~INPUT_", StringComparison.OrdinalIgnoreCase) >= 0
                || rawText.IndexOf("~INPUTGROUP_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Text for the screen from a network notice: the game's ~x~ colour codes out, no &lt; &gt; or control characters.</summary>
        public static string Clean(string text) => CleanCore(text, keepInputsAndColors: false);

        /// <summary>Local GXT resolution: preserves RDR2 ~INPUT_...~ tokens (stripping any |PromptId=... suffix inside
        /// them) and colour tags (~o~, ~e~, ~s~, etc.) so RDR2 draws native button glyphs and colours.</summary>
        public static string CleanLocalGxt(string text) => CleanCore(text, keepInputsAndColors: true);

        static bool IsLocalColorTag(string tag)
        {
            if (tag.Length != 1) return false;
            switch (char.ToLowerInvariant(tag[0]))
            {
                case 'o': case 'e': case 's': case 'r': case 'g': case 'b':
                case 'y': case 'w': case 't': case 'q': case 'm': case 'v':
                case 'p': case 'u': case 'd':
                    return true;
                default:
                    return false;
            }
        }

        static string CleanCore(string text, bool keepInputsAndColors)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int max = keepInputsAndColors ? MaxText * 2 : MaxText;
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length && sb.Length < max; i++)
            {
                char c = text[i];
                if (c == '~')
                {
                    int j = text.IndexOf('~', i + 1);
                    if (j < 0) break;
                    if (keepInputsAndColors)
                    {
                        string inner = text.Substring(i + 1, j - i - 1);
                        if (inner.StartsWith("INPUT_", StringComparison.OrdinalIgnoreCase))
                        {
                            int pipe = inner.IndexOf('|');
                            string inputName = (pipe >= 0 ? inner.Substring(0, pipe) : inner).Trim();
                            if (inputName.Length > 6 && LabelOk(inputName))
                            {
                                sb.Append('~').Append(inputName).Append('~');
                                i = j;
                                continue;
                            }
                        }
                        else if (IsLocalColorTag(inner))
                        {
                            sb.Append('~').Append(inner).Append('~');
                            i = j;
                            continue;
                        }
                        else if (string.Equals(inner, "n", StringComparison.OrdinalIgnoreCase))
                        {
                            sb.Append(' ');
                        }
                    }
                    i = j;
                    continue;
                }
                if (c == '<' || c == '>') continue;
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            return string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }
        /// <summary>Guest: first reason a due card waits to display on screen (null when clear to show).</summary>
        public static string WaitReason(bool withHost, bool ended, bool cutscene, bool faded, bool pauseMenu, bool hostInCutscene, bool hostFaded)
        {
            if (cutscene) return "cutscene";
            if (faded) return "fade";
            if (pauseMenu) return "pause menu";
            if (hostInCutscene) return "host InCutscene";
            if (hostFaded) return "host ScreenFaded";
            if (!withHost && !ended) return "not a party member";
            return null;
        }
    }

    /// <summary>Host: the card to send now. The objective log keeps the last mission's final line until the new mission
    /// sets its first, so a value already there when a mission starts (while we watched) isn't this mission's yet.</summary>
    public sealed class CardSource
    {
        string _mission, _staleKey, _heldBlock, _heldLabel, _heldFallback;
        bool _watched;

        public MissionCard Next(string mission, string label, string title, string objective) =>
            Next(mission, label, title, null, null, objective, false);

        public MissionCard Next(string mission, string label, string title, string objectiveBlock, string objectiveLabel, string objectiveFallback) =>
            Next(mission, label, title, objectiveBlock, objectiveLabel, objectiveFallback, false);

        /// <summary>mission: the story mission running (null: none); objectiveLabel/objectiveBlock: resolved 1491.50 ID when
        /// known; objectiveFallback: cached objective string when ID isn't available; hintActive: current 1491.50 label is a
        /// control hint (*_BC_*, *_H_*), so keep the previous real objective rather than clearing and re-showing it after.
        /// Null when there's no mission.</summary>
        public MissionCard Next(string mission, string label, string title, string objectiveBlock, string objectiveLabel, string objectiveFallback, bool hintActive)
        {
            string fallback = MissionCard.Clean(objectiveFallback);
            string rawLabel = MissionCard.LabelOk(objectiveLabel) ? objectiveLabel : null;
            bool isHint = hintActive || MissionCard.IsHintLabel(rawLabel);
            string validLabel = isHint ? null : rawLabel;
            string validBlock = MissionCard.BlockOk(objectiveBlock) ? objectiveBlock : null;
            string currentKey = validLabel != null ? "L:" + validLabel : (!isHint && fallback.Length > 0 ? "T:" + fallback : "");
            if (mission != _mission)
            {
                _staleKey = mission != null && _watched && currentKey.Length > 0 ? currentKey : null;
                _mission = mission;
                _heldBlock = _heldLabel = _heldFallback = null;
            }
            _watched = true;
            if (mission == null) return null;
            if (_staleKey != null)
            {
                if (currentKey != _staleKey && !isHint) _staleKey = null;
                else
                {
                    return new MissionCard
                    {
                        Mission = mission,
                        Label = MissionCard.LabelOk(label) ? label : null,
                        Title = MissionCard.Clean(title),
                    };
                }
            }

            if (validLabel != null)
            {
                _heldBlock = validBlock;
                _heldLabel = validLabel;
                _heldFallback = "";
            }
            else if (!isHint && fallback.Length > 0)
            {
                _heldBlock = null;
                _heldLabel = null;
                _heldFallback = fallback;
            }

            return new MissionCard
            {
                Mission = mission,
                Label = MissionCard.LabelOk(label) ? label : null,
                Title = MissionCard.Clean(title),
                ObjectiveBlock = _heldLabel != null ? _heldBlock : null,
                ObjectiveLabel = _heldLabel,
                Objective = _heldLabel != null ? "" : (_heldFallback ?? ""),
            };
        }
    }

    /// <summary>Guest: what of the host's card is still to show. The title once a mission (a different mission, or the
    /// same one again after the host's card went quiet for StaleMs), the objective each time it changes; both wait
    /// until the screen is clear (the game side decides that) and only the latest objective is shown.</summary>
    public sealed class CardWatch
    {
        string _mission, _objectiveKey = "";
        long _heardMs = long.MinValue / 2;

        public bool TitleDue { get; private set; }
        public bool ObjectiveDue { get; private set; }
        public bool Ended { get; private set; }
        public bool EverWithHost { get; private set; }
        public MissionCard Card { get; private set; }

        public void MarkWithHost() => EverWithHost = true;

        public void Heard(MissionCard c, long now)
        {
            if (c == null) return;
            if (c.End)
            {
                if (TitleDue && Card != null && EverWithHost)
                {
                    Ended = true;
                    ObjectiveDue = false;
                    return;
                }
                Reset();
                return;
            }
            bool fresh = c.Mission != _mission || Ended || now - _heardMs > MissionCard.StaleMs;
            Ended = false;
            _heardMs = now;
            if (MissionCard.IsHintLabel(c.ObjectiveLabel))
            {
                c = new MissionCard
                {
                    Mission = c.Mission,
                    Label = c.Label,
                    Title = c.Title,
                    ObjectiveBlock = Card?.ObjectiveBlock,
                    ObjectiveLabel = Card?.ObjectiveLabel,
                    Objective = Card?.Objective ?? "",
                };
            }
            Card = c;
            string key = Key(c);
            bool hasObj = key.Length > 0;
            if (fresh)
            {
                _mission = c.Mission;
                _objectiveKey = key;
                TitleDue = true;
                ObjectiveDue = hasObj;
                return;
            }
            if (!hasObj || key == _objectiveKey) return;   // blank gaps keep _objectiveKey so re-arming the same *_OBJ_* doesn't re-show
            _objectiveKey = key;
            ObjectiveDue = true;
        }

        static string Key(MissionCard c)
        {
            if (MissionCard.LabelOk(c.ObjectiveLabel)) return "L:" + c.ObjectiveLabel;
            return c.Objective.Length > 0 ? "T:" + c.Objective : "";
        }

        public void TitleShown()
        {
            TitleDue = false;
            if (Ended) Reset();
        }
        public void ObjectiveShown() => ObjectiveDue = false;

        /// <summary>The host's mission is over, the host left, or we're no longer with them: nothing waits.</summary>
        public void Reset()
        {
            _mission = null;
            _objectiveKey = "";
            Card = null;
            TitleDue = ObjectiveDue = Ended = EverWithHost = false;
        }
    }
}
