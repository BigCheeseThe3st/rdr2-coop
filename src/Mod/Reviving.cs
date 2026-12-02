// Reviving a partner who is down: the reviver's side (the rules are in Net/Revive.cs, the downed player's side in
// DownState.cs). When a partner goes down: a line saying who and how far, the HUD's short info sound, and an
// objective marker on the map named "Revive <name>" (ours: never shared as a mission objective). While their
// stand-in is here: a red beam on it from afar and "<name> - DOWN, 34 m" over it. Within 3 m, on foot: "Hold F7 to
// revive <name>" with a bar; holding [Keys] Revive for 2.5 s sends the revive (a tap did it before, by accident too,
// and the only hint was a subtitle every 2 s that hid a story mission's own lines). The revive is sent again each
// second while they still show down, for 3 s (a lost packet). Nothing is drawn in a cutscene; everything goes when
// they're up, they leave, the session ends or the mod stops.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RDR2;
using RDR2.Math;
using RDR2.Native;
using RDR2Coop.Net;
using Screen = RDR2.UI.Screen;

namespace RDR2Coop.Mod
{
    sealed class Reviving
    {
        public Keys Key = Keys.F7;   // [Keys] Revive
        // [Gameplay] ReviveMarkers: the alert line and sound when a partner goes down, the "Revive <name>" map marker, and
        // the beam and label over them. No: none of these (the hold prompt next to them stays).
        public static bool ShowMarkers = true;
        readonly ReviveHold _hold = new ReviveHold();
        readonly Dictionary<byte, int> _blips = new Dictionary<byte, int>();
        HashSet<byte> _down = new HashSet<byte>();
        long _blipMs;
        bool _pressed;
        uint _cylinder;

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

        // The key went down: the tick says why nothing happens if nobody is in reach. The hold itself is read each tick.
        public bool OnKey(Keys k)
        {
            if (Key == Keys.None || k != Key) return false;
            _pressed = true;
            return true;
        }

        // Every tick while connected. meDown: DownState.IsDown. stateOf: a partner's latest state (null: none yet);
        // puppetOf: their stand-in here (null: none).
        public void Tick(ServerLink link, Ped me, bool meDown, Func<byte, PlayerState?> stateOf, Func<byte, Puppet> puppetOf, long now)
        {
            bool scene = MissionProbe.InMissionScene || Cutscenes.Playing;
            var myPos = me.Position;
            var down = new HashSet<byte>();
            var near = new List<(byte id, bool downed, float dist)>();
            foreach (var e in link.Roster)
            {
                if (e.Id == link.MyId) continue;
                var st = stateOf(e.Id);
                if (st == null || (st.Value.Flags & StateFlags.Downed) == 0) continue;
                down.Add(e.Id);
                var p = Here(puppetOf(e.Id));
                near.Add((e.Id, true, p != null ? p.Position.DistanceTo(myPos) : -1f));
                if (_down.Contains(e.Id)) continue;
                // Just went down: say so, once.
                float d = Vec3.Distance(st.Value.Position, CoopScript.ToNet(myPos));
                CoopScript.Log($"revive: {link.NameOf(e.Id)} is down {d:0} m away");
                if (!meDown && ShowMarkers) { Say(ReviveRules.DownAlert(link.NameOf(e.Id), d, Key.ToString())); AUDIO.PLAY_SOUND_FRONTEND("INFO", "HUD_SHOP_SOUNDSET", true, 0); }
            }
            foreach (var id in _down.Where(id => !down.Contains(id)).ToList())
            {
                RemoveBlip(id);
                if (link.Roster.Exists(e => e.Id == id) && _hold.JustRevived != id) CoopScript.Log($"revive: {link.NameOf(id)} is up again");
            }
            _down = down;

            if (ShowMarkers) Markers(link, stateOf, puppetOf, myPos, scene, now);

            bool canAct = !meDown && !me.IsDead && !me.IsOnMount && !PED.IS_PED_IN_ANY_VEHICLE(me.Handle, false) && !scene && !Activities.Busy && !TableGames.Busy;
            byte target = ReviveRules.Target(near);
            bool holding = Key != Keys.None && (GetAsyncKeyState((int)(Key & Keys.KeyCode)) & 0x8000) != 0;
            byte done = _hold.Tick(target, holding, canAct, now);
            if (done != 0)
            {
                Send(link, done);
                Say($"Co-op: you revived {link.NameOf(done)}");
                Stats.Add("revives");
                CoopScript.Log($"revive: we revived {link.NameOf(done)}");
            }
            byte sent = _hold.JustRevived;
            if (sent != 0 && _hold.Resend(sent, down.Contains(sent), now)) { Send(link, sent); CoopScript.Log($"revive: {link.NameOf(sent)} still shows down: sent again"); }

            if (_pressed)
            {
                _pressed = false;
                if (target == 0 || !canAct) Say(WhyNot(link, near, meDown, me, scene));
            }
            if (target != 0 && canAct) Prompt(link.NameOf(target), _hold.JustRevived == target, _hold.Progress(now));
        }

        static void Send(ServerLink link, byte id) => link.SendParty(new PartyMsg { Kind = PartyKind.Revive, Members = new List<byte> { id } });

        string WhyNot(ServerLink link, List<(byte id, bool downed, float dist)> near, bool meDown, Ped me, bool scene)
        {
            if (meDown || me.IsDead) return "Co-op: you're down yourself";
            if (near.Count == 0) return "Co-op: nobody is down";
            if (scene) return "Co-op: not during a cutscene";
            if (me.IsOnMount || PED.IS_PED_IN_ANY_VEHICLE(me.Handle, false)) return "Co-op: get off your horse or out of the wagon to revive";
            var closest = near.Where(n => n.dist >= 0).OrderBy(n => n.dist).FirstOrDefault();
            if (closest.id == 0) return $"Co-op: {link.NameOf(near[0].id)} is down - follow the marker on your map";
            if (closest.dist > ReviveRules.Reach) return $"Co-op: {link.NameOf(closest.id)} is {closest.dist:0} m away - get right next to them";
            return "Co-op: finish what you're doing first";
        }

        // The map marker for each downed partner (moved once a second), and while their stand-in is here a beam and
        // their name over it, every frame.
        unsafe void Markers(ServerLink link, Func<byte, PlayerState?> stateOf, Func<byte, Puppet> puppetOf, Vector3 myPos, bool scene, long now)
        {
            if (_down.Count == 0) return;
            if (now - _blipMs >= 1000)
            {
                _blipMs = now;
                foreach (var id in _down)
                {
                    var st = stateOf(id);
                    if (st == null) continue;
                    var at = CoopScript.ToGame(st.Value.Position);
                    if (_blips.TryGetValue(id, out int b) && b != 0 && MAP.DOES_BLIP_EXIST(b)) { MAP.SET_BLIP_COORDS(b, at); continue; }
                    Blips.Mine.Remove(b);
                    b = MAP.BLIP_ADD_FOR_COORDS(MISC.GET_HASH_KEY("BLIP_STYLE_OBJECTIVE"), at);
                    _blips[id] = b;
                    if (b == 0) continue;
                    MAP._SET_BLIP_NAME(b, "Revive " + Plain(link.NameOf(id)));
                    Blips.Mine.Add(b);   // ours: never sent as a mission objective
                }
            }
            if (scene || CAM.IS_SCREEN_FADED_OUT()) return;
            if (_cylinder == 0) _cylinder = MISC.GET_HASH_KEY("MARKERTYPE_CYLINDER");
            foreach (var id in _down)
            {
                var p = Here(puppetOf(id));
                if (p == null) continue;
                var pos = p.Position;
                float d = pos.DistanceTo(myPos);
                if (d > ReviveRules.Reach * 2f)   // a beam to find them by, not in our face once we're there
                    GRAPHICS._DRAW_MARKER(_cylinder, pos.X, pos.Y, pos.Z - 1f, 0f, 0f, 0f, 0f, 0f, 0f, 0.6f, 0.6f, 6f,
                                          230, 60, 50, 140, false, false, 2, false, null, null, false);
                var head = pos + new Vector3(0f, 0f, 1.0f);
                float x = 0f, y = 0f;
                if (!ENTITY.IS_ENTITY_ON_SCREEN(p.Handle) || !GRAPHICS.GET_SCREEN_COORD_FROM_WORLD_COORD(head, &x, &y)) continue;
                string label = $"{link.NameOf(id)} - DOWN, {d:0} m";
                const float scale = 0.35f;
                Ui.Text(label, x - label.Length * 0.00875f * scale, y - 0.07f * scale, scale, Alert);
            }
        }

        static readonly Color Alert = Color.FromArgb(240, 235, 90, 70), Body = Color.FromArgb(235, 240, 230, 210);

        // Above the game's subtitles, in the middle: "Hold F7 to revive Pete95" and a bar that fills while held.
        void Prompt(string name, bool sent, float progress)
        {
            string line = sent ? $"Reviving {name}..." : $"Hold {Key} to revive {name}";
            const float scale = 0.45f;
            Ui.Text(line, 0.5f - line.Length * 0.00875f * scale, 0.62f, scale, Body);
            const float w = 220f, h = 8f, x = 640f - w / 2f, y = 478f;
            Ui.Box(x, y, w, h, Color.FromArgb(160, 0, 0, 0));
            float fill = sent ? 1f : progress;
            if (fill > 0f) Ui.Box(x, y, w * fill, h, Color.FromArgb(230, 235, 200, 90));
        }

        // Someone left: their marker goes.
        public void OnRoster(ICollection<byte> ids)
        {
            foreach (var id in _blips.Keys.Where(id => !ids.Contains(id)).ToList()) RemoveBlip(id);
            _down.RemoveWhere(id => !ids.Contains(id));
        }

        // The session is over or the mod stops: every marker goes.
        public void Clear()
        {
            foreach (var id in _blips.Keys.ToList()) RemoveBlip(id);
            _down.Clear();
            _hold.Reset();
            _pressed = false;
        }

        void RemoveBlip(byte id)
        {
            if (!_blips.TryGetValue(id, out int b)) return;
            Blips.Remove(ref b);
            _blips.Remove(id);
        }

        static Puppet Here(Puppet p) => p != null && p.Exists && !Cutscenes.Scripted.Contains(p.Handle) ? p : null;   // not one playing the host in a cutscene
        static string Plain(string s) => new string((s ?? "").Where(c => c != '~' && c != '<' && c != '>').ToArray());   // names come from strangers
        static void Say(string text) { if (!TableGames.Hold(text)) Screen.DisplaySubtitle(text); }
    }
}
