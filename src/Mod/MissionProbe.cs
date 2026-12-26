using System;
// Which story mission is running in this game, read from outside: each
// mission is its own game script, so a running thread of one of these names
// means that mission is on. Also checks once that global 35 holds the player's
// ped, as the public decompiled scripts for 1491.50 say, which tells us the
// globals in those scripts line up with the installed game.
using System.Collections.Generic;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class MissionProbe
    {
        internal static readonly string[] Names =
        {
            "winter1", "winter2", "winter4", "mudtown1", "mudtown2", "mudtown3", "mudtown3b", "mudtown4", "mudtown5",
            "mary1", "mary3", "saloon1", "utopia1", "utopia2", "sean1", "bounty1", "reverend1", "hunting1", "feud1",
            "grays1", "grays2", "grays3", "braithwaites1", "braithwaites2", "braithwaites3", "trelawny1",
            "mob1", "mob2", "mob3", "mob4", "mob5", "odriscolls1", "odriscolls3", "odriscolls4", "odriscolls5",
            "industry1", "industry3", "saint_denis1", "susan1", "guama1", "guama2", "guama3", "fussar1", "fussar2",
            "smuggler2", "gang1", "gang2", "gang3", "cornwall1", "train_robbery1", "train_robbery2", "train_robbery3",
            "train_robbery4", "native1", "native2", "native3", "native_son1", "native_son2", "native_son3",
            "finale1", "finale2", "finale3", "marston1", "marston2", "marston4", "marston5_1", "marston5_2", "marston5_3",
            "laramie1", "marston6", "marston7", "marston8", "beechers2_2", "abigail2_1", "sadie2", "sadie3", "sadie4",
            "sadie5", "dreamanim",
        };

        // Side/stranger/activity missions watched by MissionObjectives and MissionCards (from 1491.50 inventory):
        // StoryMission, the mission party, and cutscenes keep them free-roam as before. Camp scripts are excluded.
        internal static readonly string[] StoryRcmNames =
        {
            "rcm_abigail11", "rcm_abigail22", "rcm_abigail31",
            "rcm_beau_and_penelope10", "rcm_beau_and_penelope11", "rcm_beau_and_penelope12", "rcm_beau_and_penelope20", "rcm_beau_and_penelope21",
            "rcm_beechers11", "rcm_beechers12", "rcm_beechers21",
            "rcm_bh_bandito_mine", "rcm_bh_bandito_shack", "rcm_bh_blackwater_hunt", "rcm_bh_camp_return",
            "rcm_bh_laramie_sleeping", "rcm_bh_sd_saloon", "rcm_bh_shack_escape", "rcm_bh_skinner_brother",
            "rcm_bh_skinner_search", "rcm_bh_wife_and_lover",
            "rcm_bounty_duel1", "rcm_bounty_exconfed1", "rcm_bounty_rancher1",
            "rcm_braithwaites01",
            "rcm_calderon1", "rcm_calderon2", "rcm_calderon21", "rcm_calderon22",
            "rcm_callaway1", "rcm_callaway12", "rcm_callaway2", "rcm_callaway3",
            "rcm_chain_gang1", "rcm_chain_gang2", "rcm_chain_gang3", "rcm_chain_gang4", "rcm_chain_gang5", "rcm_chain_gang6", "rcm_chain_gang7",
            "rcm_coach_robbery1",
            "rcm_collect_cigarette_cards1", "rcm_collect_dinosaur_bones11", "rcm_collect_dinosaur_bones12",
            "rcm_collect_exotics1", "rcm_collect_exotics2", "rcm_collect_exotics3", "rcm_collect_exotics4", "rcm_collect_exotics5", "rcm_collect_exotics6",
            "rcm_collect_rare_fish1", "rcm_collect_rare_fish2", "rcm_collect_rock_faces1", "rcm_collect_rock_faces2",
            "rcm_collect_taxidermy1", "rcm_collect_taxidermy2",
            "rcm_crackpot1", "rcm_crackpot2", "rcm_crackpot3",
            "rcm_crawley1", "rcm_creole1", "rcm_doctors_opinion1",
            "rcm_down1", "rcm_down1_2", "rcm_down2", "rcm_down3",
            "rcm_dusters21", "rcm_dusters61", "rcm_dusters62",
            "rcm_dutch11", "rcm_dutch21", "rcm_dutch31",
            "rcm_edith_down21", "rcm_edith_down22",
            "rcm_evelyn_miller1", "rcm_evelyn_miller2", "rcm_evelyn_miller3", "rcm_evelyn_miller4", "rcm_evelyn_miller5",
            "rcm_exconfed11",
            "rcm_for_my_art1", "rcm_for_my_art2", "rcm_for_my_art3", "rcm_for_my_art4",
            "rcm_fundraiser", "rcm_gang01", "rcm_gang02",
            "rcm_gunslinger1_1", "rcm_gunslinger1_2", "rcm_gunslinger2_1", "rcm_gunslinger3_1", "rcm_gunslinger5_1",
            "rcm_herbalist_camp",
            "rcm_here_kitty_kitty1", "rcm_here_kitty_kitty2", "rcm_here_kitty_kitty3", "rcm_here_kitty_kitty4", "rcm_here_kitty_kitty5",
            "rcm_homerob00", "rcm_homerob01", "rcm_jack2",
            "rcm_mary01", "rcm_mary02", "rcm_mary31", "rcm_marybeth1",
            "rcm_mason1", "rcm_mason2", "rcm_mason3", "rcm_mason4", "rcm_mason5",
            "rcm_mob01", "rcm_mob02", "rcm_monroe11",
            "rcm_mr_mayor1", "rcm_mr_mayor2", "rcm_mr_mayor3",
            "rcm_mudtown3_1", "rcm_mudtown3_2", "rcm_mudtown3_3",
            "rcm_native1", "rcm_native2",
            "rcm_oh_brother1", "rcm_oh_brother2", "rcm_oh_brother3",
            "rcm_pearson1",
            "rcm_poisoned_well1", "rcm_poisoned_well2", "rcm_poisoned_well3", "rcm_poisoned_well4", "rcm_poisoned_well5",
            "rcm_rains_fall1",
            "rcm_ride_the_lightning1", "rcm_ride_the_lightning2", "rcm_ride_the_lightning3", "rcm_ride_the_lightning4",
            "rcm_ride_the_lightning5", "rcm_ride_the_lightning6", "rcm_ride_the_lightning7",
            "rcm_sadie11", "rcm_serial_killer1", "rcm_slave_catcher1", "rcm_slave_catcher2",
            "rcm_strauss11", "rcm_strauss21", "rcm_strauss31", "rcm_strauss32", "rcm_strauss33",
            "rcm_the_odd_fellows1", "rcm_the_odd_fellows2", "rcm_tilly1", "rcm_treasure_hunter",
            "rcm_war_veteran1", "rcm_war_veteran2", "rcm_war_veteran3", "rcm_war_veteran4",
            "loanshark_catfish", "loanshark_horsechase1", "loanshark_hunter", "loanshark_miner1", "loanshark_miner2",
            "loanshark_sellhorse1", "loanshark_soldier", "loanshark_undertaker", "loanshark_womancry",
            "coachrobberies_gang1", "coachrobberies_gang2", "coachrobberies_gang3", "coachrobberies_gang4",
            "act_bankrobbery01", "act_cajav_homerob1", "act_caunc_rustling",
            "act_fishing01", "act_fishing03", "act_fishing06", "act_hunting_2",
        };
        static uint[] _rcmHashes;
        static string _rcm;
        static long _rcmMs = long.MinValue / 2;

        /// <summary>The story rcm_* mission running in this game (null: none), looked for at most once a second.</summary>
        internal static string RunningRcm(long now)
        {
            if (now - _rcmMs < 1000) return _rcm;
            _rcmMs = now;
            if (_rcmHashes == null) { _rcmHashes = new uint[StoryRcmNames.Length]; for (int i = 0; i < StoryRcmNames.Length; i++) _rcmHashes[i] = MISC.GET_HASH_KEY(StoryRcmNames[i]); }
            string running = null;
            for (int i = 0; i < _rcmHashes.Length && running == null; i++)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(_rcmHashes[i]) > 0) running = StoryRcmNames[i];
            if (running != _rcm) CoopScript.Log(running != null ? $"story rcm mission running: {running}" : $"story rcm mission ended: {_rcm}");
            _rcm = running;
            return running;
        }

        readonly List<(string name, uint hash)> _missions = new List<(string, uint)>();
        long _lastCheckMs = -1000;
        bool _checkedGlobal;
        long _globalsSinceMs, _globalsLogMs;

        public string Running { get; private set; }   // null when no story mission runs

        // Global indices from the 1491.50 scripts (Global_N.f_k = N + k;
        // Global_N[i /*size*/].f_k = N + 1 + size * i + k). Only used once the
        // self-check says they fit this game.
        const int StoryMissionTable = 1835011, StoryMissionSize = 74;   // [79]: .f_3 script name
        const int RcmMissionTable = 1347702, RcmMissionSize = 49, RcmMissionCount = 200;   // .f_3 title label, .f_4 script name
        const int StageInfo = 1572864;          // .f_8 mission record, .f_9 checkpoint, .f_10 next stage
        const int SceneHandle = 43800, SceneLabelGlobal = 43802;   // the anim scene story cutscenes play in

        public static bool GlobalsOk { get; private set; }
        /// <summary>The right game build, but its scripts don't have our new body yet (the mod restarted while Appear as was on).</summary>
        public static bool GlobalsWaiting { get; private set; }
        public static bool RcmGlobalsOk { get; private set; }
        public static bool InMissionScene { get; private set; }   // a story cutscene (anim scene) is playing
        public static int Scene { get; private set; }             // ... its anim scene
        public static string SceneLabel { get; private set; }     // ... and label (cutscene@<label>)
        // Testing ([Testing] CutsceneAsStory, Mod/CutsceneTest.cs): a scene the test plays counts as a story cutscene of TestMission.
        internal static int TestScene;
        internal static string TestLabel, TestMission;
        public static bool StoryMission => _storyMission;
        static bool _storyMission;
        int _lastCheckpoint = -2;
        string _lastScene;
        const int PromptTable = 1945188, PromptSize = 18;   // [n]: .f_3 prompt, .f_4 control, .f_6 point, .f_9 radius, .f_11 ped
        long _lastPromptScan;
        string _lastPrompts = "";

        public MissionProbe()
        {
            foreach (var n in Names) _missions.Add((n, MISC.GET_HASH_KEY(n)));
        }

        // Returns true when the running mission changed.
        public bool Tick(long now)
        {
            if (!_checkedGlobal || GlobalsWaiting)
            {
                bool first = !_checkedGlobal;
                _checkedGlobal = true;
                if (first) _globalsSinceMs = now;
                int g = GInt(35), me = PLAYER.PLAYER_PED_ID();
                string mud = GlobalText(StoryMissionTable + 1 + StoryMissionSize * 4 + 3, 32);
                bool? fit = StoryPull.GlobalsFit(g, me, mud);
                GlobalsOk = fit == true;
                GlobalsWaiting = fit == null;
                RcmGlobalsOk = GlobalsOk && string.Equals(GlobalText(RcmMissionTable + 1 + RcmMissionSize * 120 + 4, 32), "rcm_pearson1", StringComparison.OrdinalIgnoreCase);
                if (first || !GlobalsWaiting || now - _globalsLogMs >= 10000)
                {
                    _globalsLogMs = now;
                    CoopScript.Log($"script globals: global 35 = {g}, player ped = {me}, mission table [4] = '{mud}' -> " +
                                   (GlobalsOk ? "decompiled 1491.50 globals match this game"
                                    : GlobalsWaiting ? "the right build, but the game's scripts don't have our new body yet: checking again"
                                    : "globals DON'T match (different build?): global reads off") + (first ? "" : $" ({now - _globalsSinceMs} ms after the first check)"));
                }
#if !NET48
                if (first) unsafe
                {
                    // Logged once: does this game leave leftovers in the upper half of a yes/no answer (read from the lower
                    // half since 1 Nov; before, every check said yes in those games)? IS_PED_SWIMMING is false here.
                    ulong* r = RDR2DN.NativeFunc.Invoke(0x9DE327631295B4C2, (ulong)me);
                    if (r != null) CoopScript.Log($"native answers: IS_PED_SWIMMING raw {*r:X16}: upper half " + ((*r >> 32) != 0 ? "NOT clear (leftovers: yes/no answers are read from the lower half)" : "clear"));
                }
#endif
            }
            if (GlobalsOk) ReadStage();
            if (GlobalsOk && _storyMission && now - _lastPromptScan > 2000) { _lastPromptScan = now; ReadPrompts(); }
            if (now - _lastCheckMs < 1000) return false;
            _lastCheckMs = now;

            string running = null;
            foreach (var m in _missions)
                if (SCRIPTS.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH(m.hash) > 0) { running = m.name; break; }
            _storyMission = running != null;
            if (running == Running) return false;
            CoopScript.Log(running != null ? $"story mission running: {running}" : $"story mission ended: {Running}");
            Running = running;
            return true;
        }

        // Story cutscenes are anim scenes (not the game's "cutscene" system, so
        // ScriptHookRDR2DotNet's cutscene check misses them); the stage engine keeps its checkpoint in
        // globals. Read-only.
        void ReadStage()
        {
            int scene = TestScene != 0 ? TestScene : GInt(SceneHandle);
            if (TestScene == 0) SelfLook.SceneTick(scene);
            InMissionScene = scene != 0 && ANIMSCENE.DOES_ANIM_SCENE_EXIST(scene) && ANIMSCENE.IS_ANIM_SCENE_RUNNING(scene, false);
            Scene = scene;
            string label = !InMissionScene ? null : TestScene != 0 ? TestLabel : GlobalText(SceneLabelGlobal, 24);
            SceneLabel = label;
            if (label != _lastScene)
            {
                CoopScript.Log(label != null ? $"story cutscene playing: {label}" : $"story cutscene over: {_lastScene}");
                CoopScript.StartTrace();   // missions start and end around cutscenes: trace those moments too
                _lastScene = label;
                _sceneSeenMs = label != null ? Environment.TickCount : 0;
            }
            if (_sceneSeenMs != 0 && Environment.TickCount - _sceneSeenMs > 3000) { _sceneSeenMs = 0; LogOwnPart(scene, label); }
            int checkpoint = GInt(StageInfo + 9);
            if (checkpoint != _lastCheckpoint && checkpoint >= -1 && checkpoint < 64)
            {
                CoopScript.Log($"mission stage: record {GInt(StageInfo + 8)}, checkpoint {checkpoint}, next {GInt(StageInfo + 10)}");
                _lastCheckpoint = checkpoint;
            }
        }

        int _sceneSeenMs;

        // What the cutscene engine did with us, 3 s in: an Online character stood still in story cutscenes (13 Dec).
        static void LogOwnPart(int scene, string label)
        {
            if (!ANIMSCENE.DOES_ANIM_SCENE_EXIST(scene)) return;
            int me = PLAYER.PLAYER_PED_ID();
            string part = null;
            foreach (var n in new[] { "ARTHUR", "player_zero", "JOHN", "player_three" })
                if (ANIMSCENE._GET_ANIM_SCENE_PED(scene, n, false) == me) { part = n; break; }
            bool inIt = part == null ? false : ANIMSCENE._HAS_ENTITY_ENTERED_ANIM_SCENE(scene, part);
            CoopScript.Log($"cutscene {label}: we're {(part ?? "no part")} (model {ENTITY.GET_ENTITY_MODEL(me):X8}), entered {inIt}, " +
                           $"playing it {ANIMSCENE.IS_ENTITY_PLAYING_ANIM_SCENE(me, scene)}");
        }

        // Log-only for now: the mission's interaction prompts (talk, loot...)
        // as the shared prompt table holds them, to work out how a guest standing
        // at one could press it.
        void ReadPrompts()
        {
            int count = Math.Min(GInt(PromptTable), 64);
            var parts = new List<string>();
            for (int n = 0; n < count; n++)
            {
                int b = PromptTable + 1 + PromptSize * n;
                int prompt = GInt(b + 3);
                if (prompt == 0 || !HUD._UI_PROMPT_IS_VALID(prompt)) continue;
                var at = GVec(b + 6);
                parts.Add($"#{n} prompt {prompt} active {HUD._UI_PROMPT_IS_ACTIVE(prompt)} control {(uint)GInt(b + 4):X8} " +
                          $"at {at} r {GFloat(b + 9):0.0} ped {GInt(b + 11)}");
            }
            string line = string.Join("; ", parts);
            if (line == _lastPrompts) return;
            _lastPrompts = line;
            CoopScript.Log($"mission prompts ({parts.Count} of {count} slots): {line}");
        }

        // Globals read through their raw address: ScriptHookRDR2DotNet builds made after
        // its 2.2.0 release (still calling themselves 2.2.0) dropped Global.GetInt/GetFloat/GetVector3.
        internal static unsafe int GInt(int global) { var p = (int*)Game.GetGlobalPtr(global).MemoryAddress; return p == null ? 0 : *p; }
        internal static unsafe float GFloat(int global) { var p = (float*)Game.GetGlobalPtr(global).MemoryAddress; return p == null ? 0f : *p; }
        static unsafe RDR2.Math.Vector3 GVec(int global)
        {
            var p = (float*)Game.GetGlobalPtr(global).MemoryAddress;   // x, y, z each in its own 8-byte slot
            return p == null ? default(RDR2.Math.Vector3) : new RDR2.Math.Vector3(p[0], p[2], p[4]);
        }

        // Text stored inline in globals (8-byte slots), as the scripts keep labels.
        internal static unsafe string GlobalText(int global, int maxBytes)
        {
            byte* p = (byte*)Game.GetGlobalPtr(global).MemoryAddress;
            if (p == null) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < maxBytes && p[i] != 0; i++) sb.Append((char)p[i]);
            return sb.ToString();
        }

        /// <summary>The mission's title text label from the story table (.f_8) or RCM table (Global_1347702 .f_3).
        /// Null when the globals don't fit or it isn't registered there.</summary>
        internal static string MissionLabel(string script)
        {
            if (!GlobalsOk || string.IsNullOrEmpty(script)) return null;
            int count = Math.Max(0, Math.Min(GInt(StoryMissionTable), 128));
            for (int i = 0; i < count; i++)
            {
                int b = StoryMissionTable + 1 + StoryMissionSize * i;
                if (!string.Equals(GlobalText(b + 3, 32), script, StringComparison.OrdinalIgnoreCase)) continue;
                string label = GlobalText(b + 8, 16);
                return RDR2Coop.Net.MissionCard.LabelOk(label) ? label : null;
            }
            if (RcmGlobalsOk)
            {
                for (int i = 0; i < RcmMissionCount; i++)
                {
                    int b = RcmMissionTable + 1 + RcmMissionSize * i;
                    if (!string.Equals(GlobalText(b + 4, 32), script, StringComparison.OrdinalIgnoreCase)) continue;
                    string label = GlobalText(b + 3, 12);
                    return RDR2Coop.Net.MissionCard.LabelOk(label) ? label : null;
                }
            }
            return null;
        }
    }
}
