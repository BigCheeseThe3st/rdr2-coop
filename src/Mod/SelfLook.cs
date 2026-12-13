// [Coop] AppearAs on our own character too (the author, 6 Dec 2026: "if the player picks appear as then they also see
// themselves as that"). Our player becomes that model outside story missions; for a story mission or cutscene, while
// dead, and when the mod stops, it goes back to our own character with the outfit it had (the story's scenes expect
// Arthur or John). People only: an animal model is shown to the others but not put on us.
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class SelfLook
    {
        static uint _want, _own, _on, _failed;   // _on: the model we're wearing now (0 = our own)
        static Appearance _ownLook;
        const int StoryCharacter = 79;   // Global_40.f_39: which story character the game thinks we are
        const int StoryCharacter2 = 1935632;   // Global_1935630.f_2: set with it by the game's own switch (startup_sp func_90)

        // Arthur or John on ourselves for real (the author, 8 Dec 2026: "that's fine make it happen", knowing a save made
        // meanwhile keeps the picked character): the game's two "which character" values are set as its own switch does,
        // else it rebuilds us as our own character a second later (beta.12-15 logs: the value stayed ours). The shared
        // world never carries the picked one: HostWorld reads and sends RealStoryModel and keeps the host's writes to it
        // here, so partners' games and the host-world checks see who we really are. Back puts the real values back.
        const uint ArthurModel = 0x0D7114C9, JohnModel = 0x00B69710;
        static bool _story;
        static long _real79;
        static int _real2;
        static int _storyResets;
        public static bool StoryOverride => _story;
        public static long Real79 => _real79;
        public static uint RealStoryModel => _story ? (uint)_real79 : (uint)MissionProbe.GInt(StoryCharacter);
        public static void HostWrote79(long v) => _real79 = v;   // the host's world changed the real one while we wear another

        static unsafe long* G(int global) => (long*)Game.GetGlobalPtr(global).MemoryAddress;

        static unsafe void SetStory(uint model)
        {
            long* a = G(StoryCharacter), b = G(StoryCharacter2);
            if (a == null || b == null) return;
            if (!_story) { _real79 = *a; _real2 = *(int*)b; _story = true; }
            *(int*)a = unchecked((int)model);
            *(int*)b = unchecked((int)model);
        }

        static unsafe void UnsetStory()
        {
            if (!_story) return;
            _story = false;
            long* a = G(StoryCharacter), b = G(StoryCharacter2);
            if (a != null) *a = _real79;
            if (b != null) *(int*)b = _real2;
        }
        static long _nextMs, _woreMs;
        static int _quickResets;   // the game put our own model back soon after we wore another

        public static bool Swapped => _on != 0;

        // [Coop] AppearOutfit: which of the worn model's own outfits (they include hair and hat). The game's wardrobe and
        // shops dress the story character, not a worn model, so this is how a John or Sadie changes clothes (#131).
        static int _outfit;
        public static int OutfitCount => _on != 0 ? PED.GET_NUM_META_PED_OUTFITS(PLAYER.PLAYER_PED_ID()) : 0;
        public static void WantOutfit(int n)
        {
            if (n < 0) n = 0;
            if (n == _outfit) return;
            _outfit = n;
            if (_on != 0) Dress(PLAYER.PLAYER_PED_ID());
        }

        /// <summary>Dresses the worn character again (an Online character's choices changed).</summary>
        public static void Redress() { if (_on != 0) Dress(PLAYER.PLAYER_PED_ID()); }

        static void Dress(int ped)
        {
            uint model = ENTITY.GET_ENTITY_MODEL(ped);
            if (OnlineWardrobe.IsOnline(model)) { OnlineWardrobe.Dress(ped, model == OnlineWardrobe.FemaleModel); return; }
            int count = PED.GET_NUM_META_PED_OUTFITS(ped);
            if (count <= 0) { PED._SET_RANDOM_OUTFIT_VARIATION(ped, true); CoopScript.Log("appear as: this model has no outfits of its own: a random one"); return; }
            int pick = System.Math.Min(_outfit, count - 1);
            PED._EQUIP_META_PED_OUTFIT_PRESET(ped, pick, false);
            PED._UPDATE_PED_VARIATION(ped, false, true, true, true, false);
            CoopScript.Log($"appear as: outfit {pick + 1} of {count}");
        }

        /// <summary>0 = our own character.</summary>
        public static void Want(uint model)
        {
            if (model == _want) return;
            _want = model; _failed = 0; _nextMs = 0; _quickResets = 0;
            CoopScript.Log(model == 0 ? "appear as: our own character" : $"appear as: {model:X8} (ourselves too, outside story missions)");
        }

        public static void Tick(long now)
        {
            if (_story && _on != 0 && (uint)MissionProbe.GInt(StoryCharacter) != _on)   // a host-world update or a script set it back
            {
                if (_storyResets++ < 5) CoopScript.Log($"appear as: the story character value went back to {(uint)MissionProbe.GInt(StoryCharacter):X8}: {_on:X8} again");
                SetStory(_on);
            }
            if (now < _nextMs) return;
            _nextMs = now + 1000;
            int me = PLAYER.PLAYER_PED_ID();
            if (me == 0 || ENTITY.IS_ENTITY_DEAD(me)) return;   // never swap a dead player: the death screen owns them
            if (_on != 0 && ENTITY.GET_ENTITY_MODEL(me) != _on)   // a save load or respawn put our own character back by itself
            {
                uint now_ = ENTITY.GET_ENTITY_MODEL(me), was = _on;
                long after = now - _woreMs;
                _on = 0;
                // 0.9.1-beta.11 logs: on some games it comes back within a second, every second (flicker, weapon dropped each time)
                _quickResets = after < 10000 ? _quickResets + 1 : 0;
                if (_quickResets >= 2)
                {
                    _failed = _want;
                    if (now_ == _own && _ownLook.Tags != null && _ownLook.Tags.Count > 0) Looks.Apply(me, _ownLook);
                    CoopScript.Log($"appear as: the game put our own character {now_:X8} back {_quickResets} times within 10 s of wearing {was:X8} (ped {me}): staying ourselves; partners still see {was:X8}");
                    return;
                }
                CoopScript.Log($"appear as: the game made us {now_:X8} again {after} ms after we wore {was:X8} (story character global {(uint)MissionProbe.GInt(StoryCharacter):X8}; ped {me}): wearing it again outside story missions");
            }
            // With the model fake on, missions and cutscenes see the story character and we stay as we are (no swap at a
            // mission's start: each swap is a new player ped, and a running mission losing its ped failed it, lominsa 11 Dec).
            bool faked = _on != 0 && ModelFake.Set(me, _on, (uint)MissionProbe.GInt(StoryCharacter));
            string hold = faked || (_on == 0 && ModelFake.Enabled && ModelFake.Available) ? null
                        : MissionProbe.StoryMission ? "a story mission" : MissionProbe.InMissionScene ? "a story cutscene" : null;
            uint target = hold != null || _want == _failed ? 0 : _want;
            // "Appear as" our own model: nothing to wear. Swapping to a fresh copy of ourselves still gave a new player ped
            // at every cutscene, and the host fell through the world (13 Dec ticket, Arthur as Arthur).
            if (target != 0 && target == (_on != 0 ? _own : ENTITY.GET_ENTITY_MODEL(me))) target = 0;
            if (target == _on) return;
            if (_on != 0) Back(hold ?? (_want == 0 ? "picked our own character" : "another model picked"));
            if (target != 0) Wear(target, PLAYER.PLAYER_PED_ID(), now);
        }

        // Story cutscenes while we wear another model (13 Dec): the mission gives the player its part only after the scene
        // has loaded, and the engine then turns down a body that isn't the story character's. Given the part as soon as the
        // scene exists (before it loads), the engine takes us and we play it. The scene puts the story character's beard
        // and hair on whoever plays the part, so we dress again when it ends.
        static int _scene, _sceneRunMs;
        public static void SceneTick(int scene)
        {
            if (_on == 0) { _scene = 0; return; }
            if (_scene != 0 && (scene != _scene || !ANIMSCENE.DOES_ANIM_SCENE_EXIST(_scene)))
            {
                _scene = 0;
                Redress();
                CoopScript.Log("appear as: story cutscene over: dressed again");
            }
            if (scene != 0 && scene != _scene && ANIMSCENE.DOES_ANIM_SCENE_EXIST(scene))
            {
                _scene = scene;
                int me = PLAYER.PLAYER_PED_ID();
                bool john = RealStoryModel == MISC.GET_HASH_KEY("player_three");
                var given = new System.Collections.Generic.List<string>();
                foreach (var n in john ? new[] { "John", "player_three" } : new[] { "Arthur", "player_zero" })
                {
                    if (ANIMSCENE._GET_ANIM_SCENE_PED(scene, n, false) > 0) continue;   // the scene already has someone there
                    ANIMSCENE.SET_ANIM_SCENE_ENTITY(scene, n, me, 0);
                    given.Add(n);
                }
                CoopScript.Log($"appear as: story cutscene {scene}: gave ourselves the part{(given.Count > 0 ? " " + string.Join("/", given) : ": already ours")}");
                _sceneRunMs = 0;
            }
            // The scene puts the story character's beard and hair on us when it starts: dress again 1 s into it, once.
            if (_scene != 0 && _sceneRunMs >= 0 && ANIMSCENE.IS_ANIM_SCENE_RUNNING(_scene, false))
            {
                if (_sceneRunMs == 0) _sceneRunMs = System.Environment.TickCount;
                else if (System.Environment.TickCount - _sceneRunMs > 1000) { _sceneRunMs = -1; Redress(); CoopScript.Log("appear as: story cutscene running: dressed again"); }
            }
        }

        /// <summary>The mod is stopping: never leave the player as someone else.</summary>
        // No waiting here: Script.Wait outside the main loop threw and skipped the rest of the mod's clean-up (12 Dec logs).
        public static void Stop() { if (_on != 0) Back("the mod stopped", false); }

        static void Wear(uint model, int me, long now)
        {
            if (!Peds.Load(model)) { _failed = model; CoopScript.Log($"appear as: model {model:X8} isn't in this game: staying ourselves"); return; }
            _own = ENTITY.GET_ENTITY_MODEL(me);
            _ownLook = Looks.Capture(me);
            uint gunBefore = Peds.CurrentWeapon(me);
            uint storyBefore = (uint)MissionProbe.GInt(StoryCharacter);
            // Off since beta.19: setting the story character (beta.18) crashed guests in a loop and failed Arthur's missions
            // for a John guest (8 Dec logs: mission state -1 after every switch). shortcut: model-only swap until a safe way is found.
            bool story = false && (model == ArthurModel || model == JohnModel) && model != _own;
            if (story) SetStory(model);
            PLAYER.SET_PLAYER_MODEL(PLAYER.PLAYER_ID(), model, false);   // the model stays loaded while worn (released in Back): a test, 7 Dec
            int ped = PLAYER.PLAYER_PED_ID();
            uint took = ENTITY.GET_ENTITY_MODEL(ped);   // logged only: the swap may land a frame later
            if (!PED.IS_PED_HUMAN(ped))
            {
                _failed = model; _on = model;
                Back("not a person (others still see it)");
                return;
            }
            Dress(ped);   // a story model has no clothes until given an outfit: one of its own (random ones had no hair)
            // The model fake answers the game's check itself; the hold (medium_update skips its check) is the fallback.
            if (!ModelFake.Set(ped, model, (uint)MissionProbe.GInt(StoryCharacter))) HoldModel(true);
            _on = model; _woreMs = now;
            if (story) CoopScript.Log($"appear as: the game now has us as story character {model:X8} too (was {storyBefore:X8}; put back when we go back)");
            CoopScript.Log($"appear as: we're {model:X8} now (own model {_own:X8}, ped {me} -> {ped} is {took:X8}, {_ownLook.Tags.Count} outfit pieces kept; story character global {storyBefore:X8}; weapon in hand {gunBefore:X8} -> {Peds.CurrentWeapon(ped):X8})");
        }

        // The game's medium_update script puts the player back to the story character's model whenever they differ
        // ("the game made us Arthur again 1 s after", lominsa's 11 Dec log). It skips that check while this global is
        // set; no story script ever sets it (read only there and in the pause-menu replay launcher's copy of the check).
        const int HoldModelGlobal = 1835009;
        static int _holdWas = -1;
        static unsafe void HoldModel(bool on)
        {
            int* p = (int*)Game.GetGlobalPtr(HoldModelGlobal).MemoryAddress;
            if (p == null) return;
            if (on) { if (_holdWas < 0) _holdWas = *p; *p = 1; }
            else if (_holdWas >= 0) { *p = _holdWas; _holdWas = -1; }
        }

        static void Back(string why, bool wait = true)
        {
            uint was = _on;
            _on = 0;
            ModelFake.Set(0, 0, 0);
            HoldModel(false);
            UnsetStory();
            if (was != 0) STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(was);
            if (_own == 0 || !Peds.Load(_own, wait)) { CoopScript.Log($"appear as: couldn't load our own model {_own:X8} back ({why})"); return; }
            PLAYER.SET_PLAYER_MODEL(PLAYER.PLAYER_ID(), _own, false);
            STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(_own);
            int ped = PLAYER.PLAYER_PED_ID();
            if (_ownLook.Tags != null && _ownLook.Tags.Count > 0) Looks.Apply(ped, _ownLook);
            else PED._SET_RANDOM_OUTFIT_VARIATION(ped, true);
            CoopScript.Log($"appear as: back to our own character from {was:X8} ({why}; outfit {(_ownLook.Tags?.Count ?? 0)} pieces back)");
        }
    }
}
