// Online clothing choices are separate for each model. Empty uses the base outfit, 0 removes
// a removable piece, and positive numbers select a piece. Partners see the usual look sync.
using System;
using System.Collections.Generic;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static partial class OnlineWardrobe
    {
        public const uint MaleModel = 0xF5C1611E, FemaleModel = 0xA7AF20C0;   // joaat("mp_male"), joaat("mp_female")
        // One model read per menu frame, shared by all visible parts.
        static uint _model;
        static bool _restart;
        public static bool RefreshModel()
        {
            uint model = ENTITY.GET_ENTITY_MODEL(PLAYER.PLAYER_PED_ID());
            bool restart = NeedsRestart;
            if (_model == model && _restart == restart) return false;
            _model = model;
            _restart = restart;
            return true;
        }
        public static bool EditingOnline => IsOnline(_model);
        public static bool IsOnline(uint model) => model == MaleModel || model == FemaleModel;

        public sealed class Category
        {
            public readonly string Key, Label;
            public readonly uint Hash;
            public readonly bool CanRemove;
            readonly uint[] _male, _female;
            public Category(string key, string label, uint hash, bool canRemove, uint[] male, uint[] female)
            { Key = key; Label = label; Hash = hash; CanRemove = canRemove; _male = male; _female = female; }
            public uint[] Of(bool female) => female ? _female : _male;
        }

        static readonly Dictionary<string, int> _male = new Dictionary<string, int>(), _female = new Dictionary<string, int>();
        static string Section(bool female) => female ? "OnlineFemale" : "OnlineMale";

        /// <summary>Reads the choices; true when they changed.</summary>
        public static bool Load(Ini ini)
        {
            bool changed = false;
            foreach (bool female in new[] { false, true })
            {
                var picks = female ? _female : _male;
                foreach (var c in Categories)
                {
                    int v = ini.Get(Section(female), c.Key, -1);
                    picks.TryGetValue(c.Key, out int was);
                    if (v < 0) { if (picks.Remove(c.Key)) changed = true; }
                    else if (!picks.ContainsKey(c.Key) || was != v) { picks[c.Key] = v; changed = true; }
                }
            }
            return changed;
        }

        // The body outfits Rockstar's Online character creator (net_char_creator) equips before any piece:
        // "neutral" body type (func_293's default) and the creator's base outfit (Global_1956875.f_1431.f_106).
        const uint BodyNeutral = 0xE9FC31A2, CreatorBase = 0x68109C55;

        /// <summary>Dresses an Online character the way Rockstar's creator does: reset, body outfits, every piece, update.</summary>
        public static void Dress(int ped, bool female, Category reset = null)
        {
            PED._RESET_PED_COMPONENTS(ped);
            PED._EQUIP_META_PED_OUTFIT(ped, BodyNeutral);
            PED._EQUIP_META_PED_OUTFIT(ped, CreatorBase);
            var picks = female ? _female : _male;
            int applied = 0;
            foreach (var c in Categories)
            {
                // The outfit presets leave Online bodies without a head or body: the body parts default to their first piece.
                int v = c != reset && picks.TryGetValue(c.Key, out int p) ? p : c.CanRemove ? -1 : 1;
                if (Wear(ped, c, female, v)) applied++;
            }
            PED._0xAAB86462966168CE(ped, true);
            PED._UPDATE_PED_VARIATION(ped, false, true, true, true, false);
            CoopScript.Log($"online character: {(female ? "woman" : "man")} dressed, {applied} chosen pieces");
        }

        // One category's choice on the ped (no variation update): 0 takes it off, n wears piece n.
        static bool Wear(int ped, Category c, bool female, int v)
        {
            var pieces = c.Of(female);
            if (v == 0 && c.CanRemove) { PED.REMOVE_TAG_FROM_META_PED(ped, c.Hash, 0); return true; }
            if (v < 1 || v > pieces.Length) return false;
            PED._APPLY_SHOP_ITEM_TO_PED(ped, pieces[v - 1], false, true, false);   // as the creator does; callers update the ped
            return true;
        }

        static int Index(Category c, bool female)
        {
            var picks = female ? _female : _male;
            return picks.TryGetValue(c.Key, out int v) ? MenuValue.PieceIndex(v, c.CanRemove, c.Of(female).Length) : 0;
        }

        static string Describe(Category c)
        {
            bool female = _model == FemaleModel;
            int index = Index(c, female);
            if (index == 0) return "As it came";
            string value = MenuValue.PieceValue(index, c.CanRemove);
            return value == "0" ? "None" : $"{value} of {c.Of(female).Length}";
        }

        /// <summary>The Online clothes weren't loaded at game start (the loader sets RDR2COOP_ONLINE_CLOTHING when they are),
        /// but "Appear as" is now an Online character: a restart enables full customisation.</summary>
        public static bool NeedsRestart => Environment.GetEnvironmentVariable("RDR2COOP_ONLINE_CLOTHING") != "1"
                                           && SettingsTab.AppearAs.StartsWith("mp_", StringComparison.OrdinalIgnoreCase);

        /// <summary>F10 > Character: a restart reminder when needed, then one row per part while wearing an Online
        /// character (a part's pieces show on you as you scroll).</summary>
        public static void AddRows(Func<string, string, string, bool> save)
        {
            ServerBrowser.Extras.Add(new MenuExtra(() => NeedsRestart ? "Restart the game to load Online clothes" : null,
                () => CoopScript.Say("Restart the game, then return to Character."), MenuExtra.Character,
                () => "Online clothing loads when the game starts.", keepOpen: true, group: "Appearance"));
            foreach (var c in Categories)
            {
                void Change(int step)
                {
                    bool female = _model == FemaleModel;
                    int count = c.Of(female).Length;
                    if (!EditingOnline || count == 0) return;
                    if (step == 0) { Browse(c, female, save); return; }
                    int next = MenuValue.Cycle(Index(c, female), step, count + (c.CanRemove ? 2 : 1));
                    save(Section(female), c.Key, MenuValue.PieceValue(next, c.CanRemove));
                }
                ServerBrowser.Extras.Add(new MenuExtra(() => EditingOnline && c.Of(_model == FemaleModel).Length > 0 ? c.Label : null,
                    () => Change(0), MenuExtra.Character,
                    () => NeedsRestart ? "Restart the game to load Online clothing." : "Change to wear it now. Open the list to preview first.",
                    group: "Online character", value: () => Describe(c), change: Change));
            }
        }

        static void Browse(Category c, bool female, Func<string, string, string, bool> save)
        {
            int ped = PLAYER.PLAYER_PED_ID();
            int count = c.Of(female).Length;
            var rows = new List<(string, Action)>();
            void Row(string label)
            {
                string value = MenuValue.PieceValue(rows.Count, c.CanRemove);
                rows.Add((label, () => { if (!save(Section(female), c.Key, value)) Dress(ped, female); }));
            }
            Row("As it came");
            if (c.CanRemove) Row("None");
            for (int i = 1; i <= count; i++) Row($"{c.Label} {i} of {count}");
            PickList.Open(c.Label, rows, () => { if (Peds.Exists(ped)) Dress(ped, female); },
                "Up/Down preview    Left/Right jump 10    Back restores your look",
                onMove: i =>
                {
                    if (!Peds.Exists(ped)) return;
                    if (i == 0) { Dress(ped, female, c); return; }
                    Wear(ped, c, female, int.Parse(MenuValue.PieceValue(i, c.CanRemove)));
                    PED._UPDATE_PED_VARIATION(ped, false, true, true, true, false);
                }, start: Index(c, female));
            CharacterCam.Hold(c.Label);
        }
    }
}
