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
        const int StoryCharacter = 79;   // HostWorld's Model global: which story character the game thinks we are (logged only)
        static long _nextMs, _woreMs;
        static int _quickResets;   // the game put our own model back soon after we wore another

        public static bool Swapped => _on != 0;

        /// <summary>0 = our own character.</summary>
        public static void Want(uint model)
        {
            if (model == _want) return;
            _want = model; _failed = 0; _nextMs = 0; _quickResets = 0;
            CoopScript.Log(model == 0 ? "appear as: our own character" : $"appear as: {model:X8} (ourselves too, outside story missions)");
        }

        public static void Tick(long now)
        {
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
            string hold = MissionProbe.StoryMission ? "a story mission" : MissionProbe.InMissionScene ? "a story cutscene" : null;
            uint target = hold != null || _want == _failed ? 0 : _want;
            if (target == _on) return;
            if (_on != 0) Back(hold ?? (_want == 0 ? "picked our own character" : "another model picked"));
            if (target != 0) Wear(target, PLAYER.PLAYER_PED_ID(), now);
        }

        /// <summary>The mod is stopping: never leave the player as someone else.</summary>
        public static void Stop() { if (_on != 0) Back("the mod stopped"); }

        static void Wear(uint model, int me, long now)
        {
            if (!Peds.Load(model)) { _failed = model; CoopScript.Log($"appear as: model {model:X8} isn't in this game: staying ourselves"); return; }
            _own = ENTITY.GET_ENTITY_MODEL(me);
            _ownLook = Looks.Capture(me);
            uint gunBefore = Peds.CurrentWeapon(me);
            uint storyBefore = (uint)MissionProbe.GInt(StoryCharacter);
            PLAYER.SET_PLAYER_MODEL(PLAYER.PLAYER_ID(), model, false);   // the model stays loaded while worn (released in Back): a test, 7 Dec
            int ped = PLAYER.PLAYER_PED_ID();
            uint took = ENTITY.GET_ENTITY_MODEL(ped);   // logged only: the swap may land a frame later
            if (!PED.IS_PED_HUMAN(ped))
            {
                _failed = model; _on = model;
                Back("not a person (others still see it)");
                return;
            }
            PED._SET_RANDOM_OUTFIT_VARIATION(ped, true);   // a story model has no clothes until given an outfit
            _on = model; _woreMs = now;
            CoopScript.Log($"appear as: we're {model:X8} now (own model {_own:X8}, ped {me} -> {ped} is {took:X8}, {_ownLook.Tags.Count} outfit pieces kept; story character global {storyBefore:X8}; weapon in hand {gunBefore:X8} -> {Peds.CurrentWeapon(ped):X8})");
        }

        static void Back(string why)
        {
            uint was = _on;
            _on = 0;
            if (was != 0) STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(was);
            if (_own == 0 || !Peds.Load(_own)) { CoopScript.Log($"appear as: couldn't load our own model {_own:X8} back ({why})"); return; }
            PLAYER.SET_PLAYER_MODEL(PLAYER.PLAYER_ID(), _own, false);
            STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(_own);
            int ped = PLAYER.PLAYER_PED_ID();
            if (_ownLook.Tags != null && _ownLook.Tags.Count > 0) Looks.Apply(ped, _ownLook);
            else PED._SET_RANDOM_OUTFIT_VARIATION(ped, true);
            CoopScript.Log($"appear as: back to our own character from {was:X8} ({why}; outfit {(_ownLook.Tags?.Count ?? 0)} pieces back)");
        }
    }
}
