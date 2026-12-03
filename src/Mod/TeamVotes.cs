// Team votes in the host's story missions ([Gameplay] SkipVote, ChoiceVote; the rules and the wire: src/Net/TeamVote.cs).
// The host's game counts every vote, since it's the one that acts; everyone sees the same panel and votes with keys.
//
// Skipping a story cutscene: while partners are in the mission party, the host's own skip key (INPUT_SKIP_CUTSCENE:
// Space, Enter, left click) is held off, as the mission scripts themselves do when a scene mustn't be skipped; holding
// it for a second asks the team instead. A guest holding the same key while the host's cutscene plays asks the host's
// game to start the vote. If it passes, the host's game calls TRIGGER_ANIM_SCENE_SKIP on the scene, the call the
// mission makes itself when its "hold to skip" prompt completes (decompiled 1491.50 scripts), so the mission goes on
// as after a normal skip; guests stop their copy at once and the black screen covers them till the host's ends.
//
// Choices: every mission registers its prompts in the shared prompt table (MissionProbe.ReadPromptSlots). Two or more
// active ones from the same script, each on a different dialogue or decision control (ChoiceCatalog: lock-on replies,
// accept/decline, interrogation), are a choice; the panel shows their texts from ChoiceCatalog. Meanwhile the host's
// keys for them are held off (DISABLE_CONTROL_ACTION; pressing one counts as the host's vote). The winner is then
// pressed for the host by feeding its control (SET_CONTROL_VALUE_NEXT_FRAME) while the prompt shows, until the prompt
// says it completed or goes away. Whether the game's prompts take a fed control isn't known (nothing public says), so
// after a few seconds without effect the host is asked to hold the key themselves, the other options still held off.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class TeamVotes
    {
        public static bool SkipOn = true, ChoiceOn = true;   // [Gameplay] SkipVote, ChoiceVote

        const uint SkipControl = 0xCDC4E4E9;   // INPUT_SKIP_CUTSCENE
        // INPUT_SELECT_QUICKSELECT_* on 1-4: held off while a vote is up, so 1-4 vote instead of switching weapons.
        static readonly uint[] NumberControls = { 0xE6F612E4, 0x1CE6D9EB, 0x4F49CC4C, 0x8F9F9E58 };
        const ulong TriggerSkip = 0x4B85B3CF9197AEDF;        // TRIGGER_ANIM_SCENE_SKIP
        const ulong SkipAllowed = 0x4CDFFE3189EBDBD0;        // _IS_ANIM_SCENE_SKIPPABLE: the scripts offer their skip prompt only while this says yes
        const ulong FeedControl = 0xE8A25867FBA3B05E;        // SET_CONTROL_VALUE_NEXT_FRAME
        const ulong HasHoldMode = 0xB60C9F9ED47ABB76, HoldDone = 0xE0F65F0640EF0617;
        const ulong HasMashMode = 0xCD072523791DDC1B, MashDone = 0x845CE958416DC473, StandardDone = 0xC92AC953F0A982AE;

        const int HoldMs = 1000;           // the skip key held this long asks (a stray click doesn't)
        const int AskAgainMs = 5000, NoAnswerMs = 4000;
        const int RefreshMs = 2000, StaleMs = 5000;    // the host says the open vote again; a guest drops one not said again
        const int SkipAgainMs = 20000;     // after the team chose to watch, the same cutscene isn't asked about again for this long
        const int ChoiceAgainMs = 20000;   // the same prompts (an interrogation's Question / Beat) aren't voted on again for this long
        const int FeedMs = 4000;           // feeding the winner's control this long without effect: the host presses it
        const int ApplyMs = 60000;         // the winner waits this long for the prompt to show and complete, then lets go
        const int ScanMs = 250, ResultMs = 5000;
        static readonly Color Title = Color.FromArgb(255, 235, 200, 120), Body = Color.FromArgb(255, 235, 225, 200), Dim = Color.FromArgb(220, 200, 190, 170), Mine = Color.FromArgb(255, 170, 220, 150);

        // What's on screen, for everyone (the host's own vote too).
        sealed class View
        {
            public int Id; public VoteKind Kind; public byte By; public string[] Options; public int[] Counts;
            public byte[] Voted, Eligible; public long EndsMs, HeardMs; public int Mine = -1;
        }
        View _view;
        string _result; long _resultUntil;

        // Host
        TeamVote _vote;
        int _nextId = Environment.TickCount & 0x7FFF;
        long _lastOpenMs;
        string _voteLabel;                              // a skip vote's cutscene
        long _skipHeld = -1; bool _skipHoldUsed;
        string _watchLabel, _skippedLabel; long _watchMs;
        sealed class Opt { public int Slot, Prompt; public uint Control; public string Text; }
        List<Opt> _opts;                                // the choice being voted on or applied
        string _optsKey;
        int _winner = -1; long _applyMs, _feedMs = -1; bool _manual; string _applyLine;
        readonly Dictionary<string, long> _doneChoices = new Dictionary<string, long>();
        readonly List<MissionProbe.PromptSlot> _slots = new List<MissionProbe.PromptSlot>();
        readonly ulong[] _one = new ulong[1];
        long _lastScan;
        string _skipLogged;
        readonly List<byte> _eligible = new List<byte>();   // who votes: us and the mission party's members still here
        bool _team;                                          // there's a team to ask (the party is on, someone's in it)

        // Guest
        long _askHeld = -1, _askedMs = -AskAgainMs; bool _askHoldUsed, _askAnswered = true;

        public void Tick(ServerLink link, bool hosting, IReadOnlyCollection<byte> members, bool member, bool hostCutscene, string mission, long now)
        {
            if (link.IAmHost) HostTick(link, hosting, members, mission, now);
            else GuestTick(link, member, hostCutscene, now);
            if (_view != null)
            {
                foreach (uint c in NumberControls) PAD.DISABLE_CONTROL_ACTION(0, c, false);
                if (!PickList.IsOpen) Draw(link, now);
            }
            if (_result != null && now < _resultUntil && _view == null) Ui.Panel(new List<(string, Color)> { (_result, Body) }, 520f, 380f, 600f);
            if (_applyLine != null && link.IAmHost) Ui.Panel(new List<(string, Color)> { (_applyLine, Title) }, 520f, 380f, 556f);
        }

        // ---------------------------------------------------------------- host

        void HostTick(ServerLink link, bool hosting, IReadOnlyCollection<byte> members, string mission, long now)
        {
            var roster = new HashSet<byte>(link.Roster.Select(e => e.Id));
            _eligible.Clear();
            _eligible.Add(link.MyId);
            if (hosting) _eligible.AddRange(members.Where(id => roster.Contains(id) && id != link.MyId));
            bool team = hosting && _eligible.Count >= 2 && !Activities.Busy;
            _team = team;

            if (_vote != null) _vote.SetEligible(_eligible);
            HostSkip(link, team && SkipOn, now);
            HostChoice(link, team && ChoiceOn, mission, now);

            if (_vote == null) return;
            if (_vote.Tick(now)) { Finish(link, now); return; }
            if (now - _lastOpenMs >= RefreshMs)
            {
                _lastOpenMs = now;
                link.SendNotice(Protocol.Broadcast, NoticeKind.TeamVote, VoteMsg.OpenOf(_vote, now).Write());
            }
            ShowOwn(link, now);
        }

        void HostSkip(ServerLink link, bool on, long now)
        {
            bool scene = MissionProbe.InMissionScene && MissionProbe.Scene != 0;
            string label = scene ? MissionProbe.SceneLabel ?? "?" : null;
            if (_vote != null && _vote.Kind == VoteKind.Skip && (!on || label != _voteLabel)) { _vote.Cancel(); Finish(link, now); }
            if (!scene) _skippedLabel = null;   // a mission restart plays the same scene again: asked about again
            if (!on || !scene || label == _skippedLabel) { _skipHeld = -1; _skipHoldUsed = false; return; }
            PAD.DISABLE_CONTROL_ACTION(0, SkipControl, false);   // our skip key asks the team instead of skipping for everyone
            if (!PAD.IS_DISABLED_CONTROL_PRESSED(0, SkipControl)) { _skipHeld = -1; _skipHoldUsed = false; return; }
            if (_skipHeld < 0) _skipHeld = now;
            if (_skipHoldUsed || now - _skipHeld < HoldMs) return;
            _skipHoldUsed = true;
            AskSkip(link, link.MyId, label, now);
        }

        // A player (us or a guest) wants the host's cutscene skipped.
        void AskSkip(ServerLink link, byte by, string label, long now)
        {
            string who = by == link.MyId ? "you" : link.NameOf(by);
            if (_vote != null)
            {
                if (_vote.Kind == VoteKind.Skip) _vote.Cast(by, TeamVote.Skip);   // already asked: a yes
                return;
            }
            if (label == _watchLabel && now - _watchMs < SkipAgainMs)
            {
                if (by == link.MyId) CoopScript.Say($"Co-op: the team chose to watch this one (ask again in {(SkipAgainMs - (now - _watchMs) + 999) / 1000} s)");
                else link.SendNotice(by, NoticeKind.TeamVote, VoteMsg.DenySkip(true).Write());
                return;
            }
            int scene = MissionProbe.Scene;
            bool allowed = Function.Call<bool>(SkipAllowed, scene);
            if (!allowed && !SkipPromptShown())
            {
                CoopScript.Log($"team vote: {who} asked to skip {label}, but the mission doesn't offer a skip now");
                if (by == link.MyId) CoopScript.Say("Co-op: this cutscene can't be skipped right now");
                else link.SendNotice(by, NoticeKind.TeamVote, VoteMsg.DenySkip(false).Write());
                return;
            }
            Open(link, VoteKind.Skip, by, null, now);
            _voteLabel = label;
            _vote.Cast(by, TeamVote.Skip);
            CoopScript.Log($"team vote {_vote.Id}: {who} asked to skip {label} (voters: {string.Join(", ", _vote.Eligible.Select(link.NameOf))})");
        }

        // The mission's own "hold to skip" prompt is up (the table holds it with the skip control).
        bool SkipPromptShown()
        {
            MissionProbe.ReadPromptSlots(_slots);
            return _slots.Any(s => s.Control == SkipControl && s.Active);
        }

        void HostChoice(ServerLink link, bool on, string mission, long now)
        {
            if (_opts != null) { TendChoice(link, on, now); return; }
            if (!on || _vote != null || !MissionProbe.StoryMission || MissionProbe.InMissionScene || now - _lastScan < ScanMs) return;
            _lastScan = now;
            MissionProbe.ReadPromptSlots(_slots);
            // The largest set of active choice prompts made by one script, each on its own control.
            var group = _slots.Where(s => s.Active && ChoiceCatalog.IsChoiceControl(s.Control))
                              .GroupBy(s => s.Owner).OrderByDescending(g => g.Count()).FirstOrDefault()?.OrderBy(s => s.Slot).ToList();
            if (group == null || group.Count < 2) return;
            string key = string.Join(",", group.Select(s => s.Slot + ":" + s.Prompt));
            if (_doneChoices.TryGetValue(key, out long at) && now - at < ChoiceAgainMs) return;
            foreach (var old in _doneChoices.Where(kv => now - kv.Value >= ChoiceAgainMs).Select(kv => kv.Key).ToList()) _doneChoices.Remove(old);
            if (group.Select(s => s.Control).Distinct().Count() != group.Count)
            {
                // Two options on one key (sean1's "Cut Sean down / Cut Sean free"): no way to press the right one.
                if (_skipLogged != key) { _skipLogged = key; CoopScript.Log($"team vote: choice prompts share a key ({key}): left to the host"); }
                return;
            }
            if (group.Count > TeamVote.MaxOptions) group = group.Take(TeamVote.MaxOptions).ToList();
            var texts = ChoiceCatalog.Lookup(mission, group.Select(s => (s.Slot, s.Control)).ToList(), StaticOf(mission), out bool skip);
            if (skip)
            {
                if (_skipLogged != key) { _skipLogged = key; CoopScript.Log($"team vote: {mission} prompts {key} aren't a choice (catalog): no vote"); }
                return;
            }
            _opts = group.Select((s, i) => new Opt { Slot = s.Slot, Prompt = s.Prompt, Control = s.Control, Text = texts[i] ?? $"Option {i + 1}" }).ToList();
            _optsKey = key;
            _winner = -1; _manual = false; _feedMs = -1; _applyLine = null;
            Open(link, VoteKind.Choice, link.MyId, _opts.Select(o => o.Text + " [" + ChoiceCatalog.KeyName(o.Control) + "]").ToList(), now);
            CoopScript.Log($"team vote {_vote.Id}: {mission} choice: " + string.Join("; ", _opts.Select(o => $"slot {o.Slot} prompt {o.Prompt} control {o.Control:X8} '{o.Text}'")));
        }

        // A mission static's value through the loader's script memory (null: can't be read; texts then go by key alone).
        Func<int, long?> StaticOf(string mission)
        {
            if (mission == null || !ScriptMemory.Check(ScriptMemory.GameDir())) return null;
            uint hash = MISC.GET_HASH_KEY(mission);
            var cache = new Dictionary<int, long?>();
            return i =>
            {
                if (cache.TryGetValue(i, out var v)) return v;
                v = ScriptMemory.Read(hash, i, _one) > 0 ? (long)(int)(uint)_one[0] : (long?)null;
                cache[i] = v;
                return v;
            };
        }

        // Every tick while a choice is being voted on or applied.
        void TendChoice(ServerLink link, bool on, long now)
        {
            bool gone = _opts.Any(o => MissionProbe.PromptIn(o.Slot) != o.Prompt || !HUD._UI_PROMPT_IS_VALID(o.Prompt));
            if (_vote != null && _vote.Kind == VoteKind.Choice)
            {
                if (gone || !on) { _vote.Cancel(); Finish(link, now); return; }
                for (int i = 0; i < _opts.Count; i++)
                {
                    PAD.DISABLE_CONTROL_ACTION(0, _opts[i].Control, false);   // not the host's alone: the team decides
                    if (PAD.IS_DISABLED_CONTROL_JUST_PRESSED(0, _opts[i].Control) && HUD._UI_PROMPT_IS_ACTIVE(_opts[i].Prompt))
                        Cast(link, i, now);   // the host pressing an option votes for it
                }
                return;
            }
            if (_winner < 0) { ReleaseChoice(now, null); return; }
            var w = _opts[_winner];
            if (MissionProbe.PromptIn(w.Slot) != w.Prompt || !HUD._UI_PROMPT_IS_VALID(w.Prompt)) { ReleaseChoice(now, "the prompt went away (taken)"); return; }
            if (Completed(w.Prompt)) { ReleaseChoice(now, "completed"); return; }
            if (now - _applyMs > ApplyMs) { ReleaseChoice(now, $"not taken in {ApplyMs / 1000} s: the host's again"); return; }
            for (int i = 0; i < _opts.Count; i++) if (i != _winner) PAD.DISABLE_CONTROL_ACTION(0, _opts[i].Control, false);
            bool active = HUD._UI_PROMPT_IS_ACTIVE(w.Prompt);
            string key = ChoiceCatalog.KeyName(w.Control);
            if (!active)
            {
                _feedMs = -1;   // a lock-on reply shows only while the host focuses that person
                _applyLine = $"The team chose \"{w.Text}\": it's made when the prompt shows again (focus the person if it's a reply)";
                return;
            }
            if (_manual) { _applyLine = $"The team chose \"{w.Text}\": hold {key} to choose it"; return; }
            if (_feedMs < 0) { _feedMs = now; CoopScript.Log($"team vote: pressing '{w.Text}' (control {w.Control:X8}) for the host"); }
            Function.Call(FeedControl, 0, w.Control, 1f);
            _applyLine = $"The team chose \"{w.Text}\"";
            if (now - _feedMs > FeedMs)
            {
                _manual = true;
                CoopScript.Log($"team vote: feeding control {w.Control:X8} for {FeedMs / 1000} s didn't complete '{w.Text}': the host is asked to hold {key}");
                CoopScript.Say($"Co-op: the team chose \"{w.Text}\" - hold {key} to choose it");
            }
        }

        static bool Completed(int prompt)
        {
            if (Function.Call<bool>(HasMashMode, prompt)) return Function.Call<bool>(MashDone, prompt);
            if (Function.Call<bool>(HasHoldMode, prompt)) return Function.Call<bool>(HoldDone, prompt);
            return Function.Call<bool>(StandardDone, prompt, 0);
        }

        void ReleaseChoice(long now, string why)
        {
            if (why != null) CoopScript.Log($"team vote: the team's choice {why}");
            if (_optsKey != null) _doneChoices[_optsKey] = now;
            _opts = null; _optsKey = null; _winner = -1; _manual = false; _feedMs = -1; _applyLine = null;
        }

        void Open(ServerLink link, VoteKind kind, byte by, IList<string> options, long now)
        {
            _nextId = (_nextId + 1) & 0x7FFFFFFF;
            _view = null;
            _vote = new TeamVote(_nextId, kind, by, link.MyId, options, _eligible, now);
            _lastOpenMs = 0;   // said on the next refresh, this tick or the next
            _result = null;
        }

        void Finish(ServerLink link, long now)
        {
            var v = _vote;
            _vote = null;
            _view = null;
            string res = VoteMsg.ResultOf(v).Write();
            link.SendNotice(Protocol.Broadcast, NoticeKind.TeamVote, res);
            link.SendNotice(Protocol.Broadcast, NoticeKind.TeamVote, res);
            CoopScript.Log($"team vote {v.Id}: {v.Kind} over ({v.End}): " + string.Join(", ", v.Options.Select((o, i) => $"{o} {v.Counts[i]}")) +
                           (v.Winner >= 0 ? $" -> {v.Options[v.Winner]}" : " -> no result"));
            ShowResult(link, VoteMsg.ResultOf(v), now);
            if (v.Kind == VoteKind.Skip)
            {
                if (v.Winner == TeamVote.Skip && v.End != VoteEnd.Gone && MissionProbe.InMissionScene && MissionProbe.Scene != 0)
                {
                    Function.Call(TriggerSkip, MissionProbe.Scene);   // what the mission's own skip prompt does
                    _skippedLabel = _voteLabel;
                    CoopScript.Log($"team vote: skipped {_voteLabel} (TRIGGER_ANIM_SCENE_SKIP on scene {MissionProbe.Scene})");
                }
                else if (v.End != VoteEnd.Gone) { _watchLabel = _voteLabel; _watchMs = now; }
                _voteLabel = null;
                return;
            }
            if (_opts == null) return;
            if (v.Winner < 0)
            {
                if (v.End == VoteEnd.Nobody) CoopScript.Say("Co-op: nobody voted - your call");
                ReleaseChoice(now, v.End == VoteEnd.Gone ? "vote was called off: the prompts went away" : "had no votes: the host's call");
                return;
            }
            _winner = v.Winner; _applyMs = now; _feedMs = -1; _manual = false;
        }

        // The host's panel shows the vote as it stands.
        void ShowOwn(ServerLink link, long now)
        {
            var m = VoteMsg.OpenOf(_vote, now);
            int mine = _vote.BallotOf(link.MyId);
            _view = new View { Id = m.Id, Kind = m.Kind, By = m.By, Options = m.Options, Counts = m.Counts, Voted = m.Voted, Eligible = m.Eligible,
                               EndsMs = now + m.LeftMs, HeardMs = now, Mine = mine };
        }

        // ---------------------------------------------------------------- guest

        void GuestTick(ServerLink link, bool member, bool hostCutscene, long now)
        {
            if (_vote != null || _opts != null) { _vote = null; _opts = null; _applyLine = null; }   // we were the host a moment ago
            if (_view != null && now - _view.HeardMs > StaleMs) { CoopScript.Log($"team vote {_view.Id}: the host stopped saying it (gone, or an older build): dropped"); _view = null; }
            if (!_askAnswered && now - _askedMs > NoAnswerMs)
            {
                _askAnswered = true;
                CoopScript.Say($"Co-op: {link.NameOf(link.HostId)}'s game didn't answer the skip request (an older co-op build?)");
            }
            if (!SkipOn || !member || !hostCutscene) { _askHeld = -1; _askHoldUsed = false; return; }
            if (Cutscenes.Active) PAD.DISABLE_CONTROL_ACTION(0, SkipControl, false);   // our copy of the scene is the host's to end
            bool held = PAD.IS_DISABLED_CONTROL_PRESSED(0, SkipControl) || PAD.IS_CONTROL_PRESSED(0, SkipControl);
            if (!held) { _askHeld = -1; _askHoldUsed = false; }
            else
            {
                if (_askHeld < 0) _askHeld = now;
                if (!_askHoldUsed && now - _askHeld >= HoldMs)
                {
                    _askHoldUsed = true;
                    if (_view != null && _view.Kind == VoteKind.Skip) Cast(link, TeamVote.Skip, now);
                    else if (_view == null && now - _askedMs >= AskAgainMs)
                    {
                        _askedMs = now; _askAnswered = false;
                        string ask = VoteMsg.AskSkip().Write();
                        link.SendNotice(link.HostId, NoticeKind.TeamVote, ask);
                        link.SendNotice(link.HostId, NoticeKind.TeamVote, ask);
                        CoopScript.Say("Co-op: asking everyone to skip the cutscene...");
                        CoopScript.Log("team vote: we asked the host to skip the cutscene");
                    }
                }
            }
            if (_view == null && !PickList.IsOpen)   // how to ask, low on the screen under the scene
                Ui.Text("Hold Space to ask to skip", 0.5f - 25 * 0.00875f * 0.32f, 0.93f, 0.32f, Dim);
        }

        // ---------------------------------------------------------------- both

        public void OnNotice(byte from, string text, ServerLink link, Cutscenes cutscenes, long now)
        {
            var m = VoteMsg.Read(text);
            if (m == null) return;
            if (link.IAmHost)
            {
                // Only from a member of our mission party, while our story cutscene plays and there's a team to ask.
                if (m.Word == VoteMsg.Ask && SkipOn && _team && _eligible.Contains(from) && MissionProbe.InMissionScene && MissionProbe.Scene != 0)
                {
                    string label = MissionProbe.SceneLabel ?? "?";
                    if (label != _skippedLabel && (_vote == null || _vote.Kind == VoteKind.Skip)) AskSkip(link, from, label, now);
                }
                else if (m.Word == VoteMsg.Ballot && _vote != null && m.Id == _vote.Id && _vote.Cast(from, m.Option)) _lastOpenMs = 0;   // tally shows at once
                return;
            }
            if (from != link.HostId) return;
            switch (m.Word)
            {
                case VoteMsg.Deny:
                    _askAnswered = true;
                    CoopScript.Say(m.Watching ? "Co-op: the team just chose to watch this one - ask again a bit later" : "Co-op: this cutscene can't be skipped right now");
                    break;
                case VoteMsg.Open:
                    _askAnswered = true;
                    bool fresh = _view == null || _view.Id != m.Id;
                    int mine = fresh ? -1 : _view.Mine;
                    _view = new View { Id = m.Id, Kind = m.Kind, By = m.By, Options = m.Options, Counts = m.Counts, Voted = m.Voted, Eligible = m.Eligible,
                                       EndsMs = now + m.LeftMs, HeardMs = now, Mine = mine };
                    if (fresh)
                    {
                        _result = null;
                        CoopScript.Log($"team vote {m.Id}: {m.Kind} opened by {link.NameOf(m.By)}: {string.Join(" / ", m.Options)}");
                        if (m.Kind == VoteKind.Skip && m.By == link.MyId) _view.Mine = TeamVote.Skip;   // ours: we asked, so we said skip
                    }
                    // Our vote didn't arrive (both copies lost): again.
                    if (_view.Mine >= 0 && Array.IndexOf(m.Voted, link.MyId) < 0 && Array.IndexOf(m.Eligible, link.MyId) >= 0)
                        link.SendNotice(link.HostId, NoticeKind.TeamVote, VoteMsg.BallotFor(m.Id, _view.Mine).Write());
                    break;
                case VoteMsg.Result:
                    if (_view == null && _result != null && now < _resultUntil) break;   // the second copy
                    _view = null;
                    ShowResult(link, m, now);
                    CoopScript.Log($"team vote {m.Id}: over ({m.End}), " + (m.Option >= 0 ? m.Options[m.Option] : "no result"));
                    if (m.Kind == VoteKind.Skip && m.Option == TeamVote.Skip && m.End != VoteEnd.Gone && Cutscenes.Active) cutscenes.SkipHere("the team skipped it");
                    break;
            }
        }

        /// <summary>Y / N on a skip vote, 1-4 on a choice. True when the key was a vote.</summary>
        public bool OnKey(Keys key, ServerLink link, long now)
        {
            if (_view == null) return false;
            int option = -1;
            if (_view.Kind == VoteKind.Skip) option = key == Keys.Y ? TeamVote.Skip : key == Keys.N ? TeamVote.Watch : -1;
            else if (key >= Keys.D1 && key <= Keys.D4) option = key - Keys.D1;
            else if (key >= Keys.NumPad1 && key <= Keys.NumPad4) option = key - Keys.NumPad1;
            if (option < 0 || option >= _view.Options.Length) return false;
            Cast(link, option, now);
            return true;
        }

        void Cast(ServerLink link, int option, long now)
        {
            if (_view == null) return;
            _view.Mine = option;
            if (link.IAmHost) { if (_vote != null && _vote.Cast(link.MyId, option)) _lastOpenMs = 0; return; }
            string b = VoteMsg.BallotFor(_view.Id, option).Write();
            link.SendNotice(link.HostId, NoticeKind.TeamVote, b);
            link.SendNotice(link.HostId, NoticeKind.TeamVote, b);
        }

        void ShowResult(ServerLink link, VoteMsg m, long now)
        {
            string tally = string.Join(", ", m.Options.Select((o, i) => $"{o} {(i < m.Counts.Length ? m.Counts[i] : 0)}"));
            if (m.End == VoteEnd.Gone) _result = m.Kind == VoteKind.Skip ? "Skip vote called off (the cutscene ended)" : "Vote called off (the choice went away)";
            else if (m.Kind == VoteKind.Skip) _result = (m.Option == TeamVote.Skip ? "Skipping the cutscene" : "Watching on") + $" ({tally})";
            else if (m.Option < 0) _result = $"Nobody voted: {link.NameOf(link.HostId)} chooses";
            else _result = $"The team chose \"{m.Options[m.Option]}\" ({tally})";
            _resultUntil = now + ResultMs;
            CoopScript.Say("Co-op: " + _result);
        }

        void Draw(ServerLink link, long now)
        {
            var v = _view;
            int left = (int)Math.Max(0, (v.EndsMs - now + 999) / 1000);
            var lines = new List<(string, Color)>();
            bool voter = Array.IndexOf(v.Eligible, link.MyId) >= 0;
            if (v.Kind == VoteKind.Skip)
            {
                lines.Add(($"{(v.By == link.MyId ? "You want" : link.NameOf(v.By) + " wants")} to skip the cutscene ({left} s)", Title));
                lines.Add(($"Y  skip   ({v.Counts[0]})", v.Mine == 0 ? Mine : Body));
                lines.Add(($"N  watch  ({v.Counts[1]})", v.Mine == 1 ? Mine : Body));
                lines.Add(("More skips than watches skips it; a tie watches. No answer doesn't count.", Dim));
            }
            else
            {
                lines.Add(($"Team choice in {link.NameOf(link.HostId)}'s mission ({left} s)", Title));
                for (int i = 0; i < v.Options.Length; i++)
                    lines.Add(($"{i + 1}  {v.Options[i]}  ({v.Counts[i]})", v.Mine == i ? Mine : Body));
                lines.Add((link.IAmHost ? "Press 1-" + v.Options.Length + " or the prompt's key. Most votes wins; a tie goes your way."
                                        : "Press 1-" + v.Options.Length + ". Most votes wins; a tie goes the host's way.", Dim));
            }
            var waiting = v.Eligible.Where(id => Array.IndexOf(v.Voted, id) < 0).Select(link.NameOf).ToList();
            if (!voter) lines.Add(("(you're not in the mission party: watching only)", Dim));
            else if (waiting.Count > 0) lines.Add(("Waiting for: " + string.Join(", ", waiting), Dim));
            Ui.Panel(lines, 520f, 380f, 450f);
        }

        public void Clear()
        {
            _vote = null; _view = null; _opts = null; _optsKey = null; _applyLine = null; _result = null;
            _winner = -1; _manual = false; _feedMs = -1;
            _skipHeld = -1; _skipHoldUsed = false; _askHeld = -1; _askHoldUsed = false; _askAnswered = true;
            _watchLabel = _skippedLabel = _voteLabel = null;
            _doneChoices.Clear();
        }
    }
}
