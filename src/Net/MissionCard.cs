// The host's mission card for guests ([Gameplay] MissionCard; game side: src/Mod/MissionCards.cs). When the host's
// story mission starts, a guest with the host sees its name the way the host's game showed it (the game's own title
// card, from the same text label the mission gives it), and at each new objective the objective line the host's game
// shows ("Ride to the saloon in Valentine"). The host's game reads the label from the story mission table and the line
// from the game's objective log (_UILOG_GET_CACHED_OBJECTIVE, as zzyrrup's fork reads it); it never touches the
// mission. The MissionCard notice (kind 50), broadcast by the host every few seconds while a mission runs and on each
// change (older builds ignore the kind; unknown lines are left for newer builds):
//   mission <script> <label or ->
//   title <the title as the host's game shows it>        (optional: for a guest whose game can't look the label up)
//   objective <the objective line>                       (optional: none now)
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
        public string Objective = "";   // the objective line now, "" for none
        public bool End;                // the mission is over

        public static MissionCard Over => new MissionCard { End = true };

        public string Write()
        {
            if (End) return "end";
            var sb = new StringBuilder("mission ").Append(Mission).Append(' ').Append(Label ?? "-");
            if (Title.Length > 0) sb.Append("\ntitle ").Append(Title);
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
                else if (l.StartsWith("objective ", StringComparison.Ordinal)) c.Objective = Clean(l.Substring(10));
            }
            return c;
        }

        /// <summary>A text label as the game's tables hold them: 1-15 of A-Z a-z 0-9 _ (it goes back to the game as a label).</summary>
        public static bool LabelOk(string s) =>
            !string.IsNullOrEmpty(s) && s.Length <= 15 && s.All(c => c == '_' || c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9');

        static bool Script(string s) => s.Length > 0 && s.Length <= 32 && s.All(c => c == '_' || c < 128 && char.IsLetterOrDigit(c));

        /// <summary>Text for the screen: the game's ~x~ colour codes out, no &lt; &gt; (font markup) or control characters,
        /// one line, at most MaxText characters. It comes from another player's game.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length && sb.Length < MaxText; i++)
            {
                char c = text[i];
                if (c == '~')
                {
                    int j = text.IndexOf('~', i + 1);
                    if (j < 0) break;
                    i = j;
                    continue;
                }
                if (c == '<' || c == '>') continue;
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            return string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }

    /// <summary>Host: the card to send now. The objective log keeps the last mission's final line until the new mission
    /// sets its first, so a line already there when a mission starts (while we watched) isn't this mission's yet.</summary>
    public sealed class CardSource
    {
        string _mission, _stale;
        bool _watched;

        /// <summary>mission: the story mission running (null: none); objective: the game's objective line now.
        /// Null when there's no mission.</summary>
        public MissionCard Next(string mission, string label, string title, string objective)
        {
            objective = MissionCard.Clean(objective);
            if (mission != _mission)
            {
                _stale = mission != null && _watched ? objective : null;   // a mission already running when we started: its line is current
                _mission = mission;
            }
            _watched = true;
            if (mission == null) return null;
            if (_stale != null && objective != _stale) _stale = null;
            return new MissionCard { Mission = mission, Label = MissionCard.LabelOk(label) ? label : null, Title = MissionCard.Clean(title),
                                     Objective = _stale != null ? "" : objective };
        }
    }

    /// <summary>Guest: what of the host's card is still to show. The title once a mission (a different mission, or the
    /// same one again after the host's card went quiet for StaleMs), the objective each time it changes; both wait
    /// until the screen is clear (the game side decides that) and only the latest objective is shown.</summary>
    public sealed class CardWatch
    {
        string _mission, _objective = "";
        long _heardMs = long.MinValue / 2;

        public bool TitleDue { get; private set; }
        public bool ObjectiveDue { get; private set; }
        public MissionCard Card { get; private set; }

        public void Heard(MissionCard c, long now)
        {
            if (c == null) return;
            if (c.End) { Reset(); return; }
            bool fresh = c.Mission != _mission || now - _heardMs > MissionCard.StaleMs;
            _heardMs = now;
            Card = c;
            if (fresh)
            {
                _mission = c.Mission;
                _objective = c.Objective;
                TitleDue = true;
                ObjectiveDue = c.Objective.Length > 0;
                return;
            }
            if (c.Objective == _objective) return;
            _objective = c.Objective;
            ObjectiveDue = c.Objective.Length > 0;   // no objective now: nothing new to show
        }

        public void TitleShown() => TitleDue = false;
        public void ObjectiveShown() => ObjectiveDue = false;

        /// <summary>The host's mission is over, the host left, or we're no longer with them: nothing waits.</summary>
        public void Reset()
        {
            _mission = null;
            _objective = "";
            Card = null;
            TitleDue = ObjectiveDue = false;
        }
    }
}
