// The Character tab's camera, like Online's creator: it frames the part of the body the selected row changes (head,
// upper body, legs, feet, or the whole character) and glides between them. The menu calls Want each frame it shows the
// tab; Tick (every frame) hands back the game's camera once nothing has asked for a moment.
using System;
using RDR2.Math;
using RDR2.Native;

namespace RDR2Coop.Mod
{
    static class CharacterCam
    {
        enum Zone { Whole, Head, Upper, Legs, Feet }

        static int _cam;
        static Zone _zone;
        static long _wantMs = -1;
        static PickList _list;          // a preview list opened from a row keeps that row's framing while it's open
        static Vector3 _pos, _at;
        static float _fov;
        static bool _placed;

        static Zone Of(string row)
        {
            switch (row)
            {
                case "Head": case "Eyes": case "Hair": case "Beard": case "Hat": case "Glasses": case "Mask": case "Neckwear":
                case "Necktie":
                    return Zone.Head;
                case "Upper body": case "Shirt": case "Vest": case "Suspenders": case "Coat (open)": case "Coat (closed)":
                case "Poncho": case "Cloak": case "Gloves":
                    return Zone.Upper;
                case "Lower body": case "Belt": case "Belt buckle": case "Gun belt": case "Trousers": case "Skirt": case "Chaps":
                    return Zone.Legs;
                case "Boots": case "Spats":
                    return Zone.Feet;
                default:
                    return Zone.Whole;
            }
        }

        /// <summary>The Character tab is showing with this row selected (null: none).</summary>
        public static void Want(string row) { _zone = Of(row); _wantMs = Environment.TickCount; }

        /// <summary>A preview list for this row just opened: keep its framing while it stays open.</summary>
        public static void Hold(string row) { Want(row); _list = PickList.Current; }

        public static void Tick()
        {
            long now = Environment.TickCount;
            if (_list != null && PickList.Current == _list) _wantMs = now;
            else _list = null;
            int me = PLAYER.PLAYER_PED_ID();
            if (now - _wantMs > 250 || me == 0 || ENTITY.IS_ENTITY_DEAD(me) || PED.IS_PED_IN_ANY_VEHICLE(me, false) || PED.IS_PED_ON_MOUNT(me))
            {
                Stop();
                return;
            }
            Frame(me, out Vector3 pos, out Vector3 at, out float fov);
            if (_cam == 0)
            {
                _cam = CAM.CREATE_CAM("DEFAULT_SCRIPTED_CAMERA", false);
                if (!CAM.DOES_CAM_EXIST(_cam)) { _cam = 0; _wantMs = -1; CoopScript.Log("character camera: no camera"); return; }
                _placed = false;
            }
            if (!_placed) { _pos = pos; _at = at; _fov = fov; }
            else
            {
                const float k = 0.12f;   // per frame: about half a second to settle at 60 fps
                _pos += (pos - _pos) * k; _at += (at - _at) * k; _fov += (fov - _fov) * k;
            }
            CAM.SET_CAM_COORD(_cam, _pos);
            CAM.POINT_CAM_AT_COORD(_cam, _at);
            CAM.SET_CAM_FOV(_cam, _fov);
            if (!_placed)
            {
                _placed = true;
                CAM.SET_CAM_ACTIVE(_cam, true);
                CAM.RENDER_SCRIPT_CAMS(true, true, 500, true, false, 0);
            }
        }

        // In front of the character, a little to their left, aiming past them so they stand right of the menu panel.
        static void Frame(int me, out Vector3 pos, out Vector3 at, out float fov)
        {
            Vector3 root = ENTITY.GET_ENTITY_COORDS(me, true, true);
            int bone = ENTITY.GET_ENTITY_BONE_INDEX_BY_NAME(me, "SKEL_Head");
            Vector3 head = bone >= 0 ? ENTITY.GET_WORLD_POSITION_OF_ENTITY_BONE(me, bone) : root + new Vector3(0f, 0f, 0.65f);
            Vector3 fwd = ENTITY.GET_ENTITY_FORWARD_VECTOR(me);
            fwd.Z = 0f;
            if (fwd.Length() < 0.01f) fwd = new Vector3(0f, 1f, 0f);
            fwd.Normalize();
            var side = new Vector3(fwd.Y, -fwd.X, 0f);   // the character's right
            float tall = Math.Max(0.4f, head.Z - root.Z);  // root is about hip height
            Vector3 target; float dist;
            switch (_zone)
            {
                case Zone.Head: target = head + new Vector3(0f, 0f, 0.03f); dist = 0.85f; fov = 40f; break;
                case Zone.Upper: target = root + new Vector3(0f, 0f, tall * 0.6f); dist = 1.35f; fov = 45f; break;
                case Zone.Legs: target = root - new Vector3(0f, 0f, tall * 0.55f); dist = 1.45f; fov = 45f; break;
                case Zone.Feet: target = root - new Vector3(0f, 0f, tall * 1.3f); dist = 1.25f; fov = 45f; break;
                default: target = root + new Vector3(0f, 0f, tall * 0.1f); dist = 3.0f; fov = 45f; break;
            }
            pos = target + fwd * dist + side * (dist * 0.35f) + new Vector3(0f, 0f, _zone == Zone.Feet ? 0.25f : 0.05f);
            at = target + side * (dist * 0.32f);   // aim to their right: they sit right of centre on screen
        }

        /// <summary>Back to the game's camera. Safe to call any time.</summary>
        public static void Stop()
        {
            _list = null;
            if (_cam == 0) return;
            CAM.SET_CAM_ACTIVE(_cam, false);
            CAM.RENDER_SCRIPT_CAMS(false, true, 500, true, false, 0);
            CAM.DESTROY_CAM(_cam, false);
            _cam = 0; _placed = false;
        }
    }
}
