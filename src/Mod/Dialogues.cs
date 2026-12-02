// Story dialogue heard by guests ([Gameplay] Dialogue; the notice and the rules: src/Net/Dialogue.cs). Host: while a
// story mission runs, asks the game about each conversation the mission can start (DialogueRoots: no native lists the
// ones playing), and while one plays says which, how far it has got and who speaks (the mission's speaker table, read
// from its statics with the loader's script memory). Guest: starts the same conversation in its own game with its
// copies, and the host's stand-in, as the speakers; follows the host's line, pauses with it and stops with it.
// What each native does is taken from how the game's own mission scripts use it (decompiled 1491.50 scripts): the
// shared dialogue code makes a conversation with CREATE_NEW_SCRIPTED_CONVERSATION, adds every speaker with
// ADD_PED_TO_CONVERSATION, starts it with START_SCRIPT_CONVERSATION(root, true, true, clone) and, to start at a later
// line, calls 0x40CA665AB9D8D505(root, line) right after; odriscolls1 pauses with PAUSE_SCRIPTED_CONVERSATION(root, true,
// false, false, false) and restarts when 0x0CB3D1919E8D7CBA(root) is 3. Not yet tried in game.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Dialogues
    {
        const ulong ConversationState = 0x0CB3D1919E8D7CBA;   // 3 while paused (odriscolls1 restarts it then, pauses it otherwise)
        const ulong StartAtLine = 0x40CA665AB9D8D505;         // (root, line) after START_SCRIPT_CONVERSATION: from that line
        const int PausedState = 3;
        const int RootsPerTick = 48;                          // asked about each tick: a mission's 100-300 roots several times a second
        const int TableSlots = 65536;                         // statics searched for the speaker table (odriscolls1's is at 9506)
        const int QuietMs = 1000;                             // not playing for this long: over (not just between two lines)
        const int LoadMs = 10000;                             // ours never started playing in this time: given up

        // Host
        sealed class Playing { public int Seq; public string Root, Sent; public long SentMs, QuietSince = -1; }
        readonly Dictionary<string, Playing> _playing = new Dictionary<string, Playing>(StringComparer.OrdinalIgnoreCase);
        string _mission;
        string[] _roots;
        int _next, _seq = new Random().Next(1, 1 << 28);       // a new range each start, so guests never take a new one for an old one
        readonly List<int> _tables = new List<int>();
        long _scannedMs = -100000, _speakersMs = -100000;
        bool _noMemoryLogged, _missLogged;
        ulong[] _mem;
        readonly ulong[] _tableBuf = new ulong[SpeakerTable.Size];
        List<KeyValuePair<string, ushort>> _speakers = new List<KeyValuePair<string, ushort>>();
        string _speakersLogged;

        // Guest
        DialogueMsg _want, _end;
        long _wantMs, _endMs;
        byte _from;
        int _haveSeq, _skippedFor = -1;
        string _haveRoot;
        bool _havePaused, _seenPlaying;
        long _startMs, _quietSince = -1, _clearingSince;
        int _clearingSeq;
        readonly Dictionary<string, int> _added = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // speaker name -> our ped
        readonly HashSet<int> _done = new HashSet<int>();      // conversations played (or given up): never again
        readonly HashSet<string> _blocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // ---- Host ----

        public void HostTick(ServerLink link, OwnedWorld owned, string mission, long now)
        {
            if (_haveSeq != 0) Stop("we host now");
            if (!Sync.Dialogue || mission == null || link.Roster.Count < 2) { EndAll(link); _mission = null; return; }
            if (mission != _mission)
            {
                EndAll(link);
                _mission = mission;
                _roots = DialogueRoots.For(mission);
                _next = 0;
                _tables.Clear(); _scannedMs = _speakersMs = -100000; _missLogged = false;
                CoopScript.Log(_roots == null ? $"dialogue: {mission} has no conversations we know" : $"dialogue: listening for {mission}'s {_roots.Length} conversations");
            }
            if (_roots == null) return;
            for (int k = 0; k < Math.Min(RootsPerTick, _roots.Length); k++)
            {
                string root = _roots[_next++ % _roots.Length];
                if (!_playing.ContainsKey(root) && Running(root, out _))
                    _playing[root] = new Playing { Seq = ++_seq, Root = root };
            }
            if (_playing.Count == 0) return;
            foreach (var p in _playing.Values.ToList())
            {
                if (!Running(p.Root, out bool paused))
                {
                    if (p.QuietSince < 0) p.QuietSince = now;
                    if (now - p.QuietSince < QuietMs) continue;
                    if (p.Sent != null)
                    {
                        string end = new DialogueMsg { Seq = p.Seq, Root = p.Root, Line = LastLine(p.Sent), End = true }.Write();
                        link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, end);
                        link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, end);
                        CoopScript.Log($"dialogue: {p.Root} over");
                    }
                    _playing.Remove(p.Root);
                    continue;
                }
                p.QuietSince = -1;
                int line = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(p.Root);
                if (line < 0) continue;   // made, not started yet
                var m = new DialogueMsg { Seq = p.Seq, Root = p.Root, Line = Math.Min(line, DialogueMsg.MaxLine), Paused = paused };
                m.Speakers.AddRange(Speakers(owned, now));
                string text = m.Write();
                if (text == p.Sent && now - p.SentMs < DialogueMsg.KeepAliveMs) continue;
                if (p.Sent == null) CoopScript.Log($"dialogue: {p.Root} playing, speakers {(m.Speakers.Count == 0 ? "none shared" : string.Join(", ", m.Speakers.Select(s => s.Key)))}");
                link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, text);
                if (p.Sent == null) link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, text);   // the start matters most: twice (UDP)
                p.Sent = text; p.SentMs = now;
            }
        }

        // Playing as the mission itself tells (created and playing), or paused by it (odriscolls1: state 3).
        static bool Running(string root, out bool paused)
        {
            paused = false;
            if (!AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(root)) return false;
            paused = Function.Call<int>(ConversationState, root) == PausedState;
            return paused || AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(root);
        }

        static int LastLine(string sent) { var m = DialogueMsg.Read(sent); return m != null ? m.Line : -1; }

        void EndAll(ServerLink link)
        {
            foreach (var p in _playing.Values)
                if (p.Sent != null && link != null) link.SendNotice(Protocol.Broadcast, NoticeKind.Dialogue, new DialogueMsg { Seq = p.Seq, Root = p.Root, Line = LastLine(p.Sent), End = true }.Write());
            _playing.Clear();
        }

        // The mission's speakers that guests have: our own character, and NPCs we share (an id in our world packets).
        List<KeyValuePair<string, ushort>> Speakers(OwnedWorld owned, long now)
        {
            if (now - _speakersMs < 500) return _speakers;
            _speakersMs = now;
            var list = new List<KeyValuePair<string, ushort>>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int me = PLAYER.PLAYER_PED_ID();
            foreach (var e in TableEntries(now))
            {
                int ped = e.Key;
                if (names.Contains(e.Value) || ped <= 0) continue;
                ushort id = ped == me ? DialogueMsg.Host
                    : Peds.Exists(ped) && ENTITY.IS_ENTITY_A_PED(ped) && !ENTITY.IS_ENTITY_DEAD(ped) ? owned.IdOf(ped) : (ushort)0;
                if (id == 0 && ped != me) continue;   // gone, dead, or not shared: no copy anywhere to say it
                names.Add(e.Value);
                list.Add(new KeyValuePair<string, ushort>(e.Value, id));
            }
            _speakers = list;
            string log = string.Join(", ", list.Select(s => s.Key));
            if (log != _speakersLogged) { _speakersLogged = log; CoopScript.Log($"dialogue: speakers guests have: {(log.Length == 0 ? "none" : log)}"); }
            return list;
        }

        // The speaker tables (src/Net/Dialogue.cs, SpeakerTable): searched for in the mission's statics, then read where found.
        IEnumerable<KeyValuePair<int, string>> TableEntries(long now)
        {
            if (!ScriptMemory.Check(ScriptMemory.GameDir()))
            {
                if (!_noMemoryLogged) { _noMemoryLogged = true; CoopScript.Log("dialogue: no script memory (needs the .NET 9 build and its loader): who speaks is unknown, guests won't hear the story"); }
                yield break;
            }
            uint hash = MISC.GET_HASH_KEY(_mission);
            bool stale = _tables.Count == 0 ? now - _scannedMs > 5000 : now - _scannedMs > 30000;   // a table counts once it has a speaker; the banter one can come later
            if (stale) Scan(hash, now);
            foreach (int at in _tables.ToList())
            {
                if (ScriptMemory.Read(hash, at, _tableBuf, 0, _tableBuf.Length) <= 0) { _tables.Clear(); yield break; }
                var entries = SpeakerTable.Read(_tableBuf, 0, _tableBuf.Length);
                if (entries == null) { _tables.Remove(at); _scannedMs = -100000; continue; }   // gone or rewritten: look again next time
                foreach (var e in entries) yield return e;
            }
        }

        void Scan(uint hash, long now)
        {
            _scannedMs = now;
            if (ScriptMemory.Info(hash, out int size, out int sp) <= 0) return;
            int count = Math.Min(sp > 0 && sp <= size ? sp : size, TableSlots);
            if (count <= 0) return;
            if (_mem == null || _mem.Length < count) _mem = new ulong[count];
            for (int at = 0; at < count; at += 16384)
                if (ScriptMemory.Read(hash, at, _mem, at, Math.Min(16384, count - at)) <= 0) return;
            var found = SpeakerTable.Find(_mem, count);
            if (found.SequenceEqual(_tables) && (found.Count > 0 || _missLogged)) return;
            _tables.Clear(); _tables.AddRange(found);
            _missLogged = true;
            CoopScript.Log(found.Count == 0 ? $"dialogue: no speaker table in {_mission}'s memory yet ({count} slots)"
                : $"dialogue: {_mission}'s speaker tables at slots {string.Join(", ", found)}: " + string.Join("; ", found.Select(f => string.Join(", ", SpeakerTable.Read(_mem, f, count).Select(e => e.Value)))));
        }

        // ---- Guest ----

        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from != link.HostId || link.IAmHost) return;
            var m = DialogueMsg.Read(text);
            if (m == null) return;
            if (from != _from) { _from = from; _done.Clear(); _want = _end = null; }   // a new host numbers its own
            if (m.End) { _end = m; _endMs = now; _done.Add(m.Seq); return; }
            if (_done.Contains(m.Seq) && m.Seq != _haveSeq) return;
            if (_want != null && m.Seq < _want.Seq && now - _wantMs < DialogueMsg.StaleMs) return;   // two at once: the newest one plays here
            _want = m; _wantMs = now;
        }

        /// <summary>Guest side, every tick: standIn gives a player's stand-in here.</summary>
        public void GuestTick(MirrorWorld mirror, Func<byte, int> standIn, byte host, long now)
        {
            if (!Sync.Dialogue) { if (_haveSeq != 0) Stop("switched off"); return; }
            if (_haveSeq != 0) Follow(mirror, standIn, host, now);
            var w = _want;
            if (w == null || w.Seq == _haveSeq || _done.Contains(w.Seq) && w.Seq != _haveSeq || now - _wantMs > DialogueMsg.StaleMs) return;
            if (_haveSeq != 0) Stop("the host started " + w.Root);
            Start(w, mirror, standIn, host, now);
        }

        int Resolve(ushort id, MirrorWorld mirror, Func<byte, int> standIn, byte host)
        {
            int h = id == DialogueMsg.Host ? standIn(host) : mirror.HandleOf(id);
            return h != 0 && Peds.Exists(h) && !ENTITY.IS_ENTITY_DEAD(h) && PED.IS_PED_HUMAN(h) ? h : 0;
        }

        void Start(DialogueMsg w, MirrorWorld mirror, Func<byte, int> standIn, byte host, long now)
        {
            var cast = new List<KeyValuePair<string, int>>();
            foreach (var s in w.Speakers)
            {
                int h = Resolve(s.Value, mirror, standIn, host);
                if (h != 0) cast.Add(new KeyValuePair<string, int>(s.Key, h));
            }
            if (cast.Count == 0) return;   // nobody who talks is here (we're away from the host): nothing to hear; asked again next tick
            string block = DialogueRules.TextBlock(w.Root);   // the mission's subtitles, as its own script loads them
            if (block != null && _blocks.Add(block) && HUD._DOES_TEXT_BLOCK_EXIST(block) && !HUD.TEXT_BLOCK_IS_LOADED(block)) HUD.TEXT_BLOCK_REQUEST(block);
            if (AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(w.Root))
            {
                // Still made here from before: cleared now, made afresh on a later tick (given up after a few seconds).
                if (_clearingSeq != w.Seq) { _clearingSeq = w.Seq; _clearingSince = now; }
                AUDIO.STOP_SCRIPTED_CONVERSATION(w.Root, false, false);
                if (now - _clearingSince > 3000) { _done.Add(w.Seq); CoopScript.Log($"dialogue: {w.Root} is still made here from before: not played"); }
                return;
            }
            if (!AUDIO.CREATE_NEW_SCRIPTED_CONVERSATION(w.Root))
            {
                _done.Add(w.Seq);
                CoopScript.Log($"dialogue: couldn't make {w.Root} here");
                return;
            }
            _added.Clear();
            foreach (var c in cast) { AUDIO.ADD_PED_TO_CONVERSATION(w.Root, c.Value, c.Key); _added[c.Key] = c.Value; }
            AUDIO.START_SCRIPT_CONVERSATION(w.Root, true, true, false);
            if (w.Line > 0) Function.Call(StartAtLine, w.Root, w.Line);   // the host's is under way: join at its line
            _haveSeq = w.Seq; _haveRoot = w.Root; _havePaused = false; _skippedFor = w.Line;
            _startMs = now; _seenPlaying = false; _quietSince = -1;
            _done.Add(w.Seq);
            if (_done.Count > 512) _done.Clear();
            CoopScript.Log($"dialogue: playing the host's {w.Root} here from line {w.Line}, speakers {string.Join(", ", cast.Select(c => c.Key))} (of {w.Speakers.Count})");
        }

        void Follow(MirrorWorld mirror, Func<byte, int> standIn, byte host, long now)
        {
            string root = _haveRoot;
            bool created = AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(root);
            if (created && (_havePaused || AUDIO.IS_SCRIPTED_CONVERSATION_PLAYING(root))) { _seenPlaying = true; _quietSince = -1; }
            else
            {
                if (_quietSince < 0) _quietSince = now;
                if (!created || _seenPlaying && now - _quietSince >= QuietMs)
                {
                    if (created) AUDIO.STOP_SCRIPTED_CONVERSATION(root, false, false);   // let go of it, as it's done
                    CoopScript.Log($"dialogue: {root} finished here");
                    Forget();
                    return;
                }
                if (!_seenPlaying && now - _startMs > LoadMs) { Stop("it never started playing here (lines not loaded?)"); return; }
            }
            foreach (var a in _added)
                if (!Peds.Exists(a.Value) || ENTITY.IS_ENTITY_DEAD(a.Value)) { Stop($"{a.Key}'s copy is gone"); return; }
            int ours = AUDIO.GET_CURRENT_SCRIPTED_CONVERSATION_LINE(root);
            if (_end != null && _end.Seq == _haveSeq)
            {
                if (DialogueRules.StopAfterEnd(ours, _end.Line, now - _endMs)) Stop("the host's is over");
                return;
            }
            var w = _want;
            if (w == null || w.Seq != _haveSeq) return;   // a newer one: GuestTick takes over
            if (now - _wantMs > DialogueMsg.StaleMs) { Stop("no word from the host"); return; }
            foreach (var s in w.Speakers)   // a copy that turned up after the start
            {
                if (_added.ContainsKey(s.Key)) continue;
                int h = Resolve(s.Value, mirror, standIn, host);
                if (h == 0) continue;
                AUDIO.ADD_PED_TO_CONVERSATION(root, h, s.Key);
                _added[s.Key] = h;
            }
            if (w.Paused != _havePaused)
            {
                _havePaused = w.Paused;
                if (w.Paused) AUDIO.PAUSE_SCRIPTED_CONVERSATION(root, true, false, false, false);
                else AUDIO.RESTART_SCRIPTED_CONVERSATION(root);
            }
            if (!w.Paused && DialogueRules.Skip(ours, w.Line, _skippedFor))
            {
                _skippedFor = w.Line;
                AUDIO.SKIP_TO_NEXT_SCRIPTED_CONVERSATION_LINE(root);
            }
        }

        /// <summary>Stops the conversation the host's has us playing (guest side), if any.</summary>
        public void Stop(string reason)
        {
            if (_haveSeq == 0) return;
            if (AUDIO._IS_SCRIPTED_CONVERSATION_CREATED(_haveRoot)) AUDIO.STOP_SCRIPTED_CONVERSATION(_haveRoot, false, false);
            CoopScript.Log($"dialogue: stopped {_haveRoot} here: {reason}");
            Forget();
        }

        void Forget() { _haveSeq = 0; _haveRoot = null; _added.Clear(); _havePaused = false; _skippedFor = -1; }

        /// <summary>Session over: stop ours, forget the host's.</summary>
        public void Clear()
        {
            Stop("session ended");
            _playing.Clear(); _mission = null; _want = _end = null; _done.Clear(); _from = 0;
        }
    }
}
