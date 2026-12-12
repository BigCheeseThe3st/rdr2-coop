// Online characters (11 Dec 2026, Rahhmi's idea): "Appear as" an Online man or woman (mp_male / mp_female), dressed
// piece by piece from the game's own Online pieces (OnlineWardrobe.Data.cs), chosen in F10 > Settings > "Online
// character". Partners see the result through the usual look sync (Looks: the player's meta ped tags).
// A choice per category: missing = as the base outfit has it, 0 = taken off, n = piece n.
using System;
using System.Collections.Generic;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static partial class OnlineWardrobe
    {
        public const uint MaleModel = 0xF5C1611E, FemaleModel = 0xA7AF20C0;   // joaat("mp_male"), joaat("mp_female")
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
        public static void Dress(int ped, bool female)
        {
            PED._RESET_PED_COMPONENTS(ped);
            PED._EQUIP_META_PED_OUTFIT(ped, BodyNeutral);
            PED._EQUIP_META_PED_OUTFIT(ped, CreatorBase);
            var picks = female ? _female : _male;
            int applied = 0;
            foreach (var c in Categories)
            {
                // The outfit presets leave Online bodies without a head or body: the body parts default to their first piece.
                int v = picks.TryGetValue(c.Key, out int p) ? p : c.CanRemove ? -1 : 1;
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

        static string Describe(Category c, bool female)
        {
            var picks = female ? _female : _male;
            if (!picks.TryGetValue(c.Key, out int v)) return c.CanRemove ? "as it came" : $"1 of {c.Of(female).Length}";
            return v == 0 ? "none" : $"{v} of {c.Of(female).Length}";
        }

        /// <summary>The Online clothes weren't loaded at game start (the loader sets RDR2COOP_ONLINE_CLOTHING when they are),
        /// but "Appear as" is now an Online character: a restart enables full customisation.</summary>
        public static bool NeedsRestart => Environment.GetEnvironmentVariable("RDR2COOP_ONLINE_CLOTHING") != "1"
                                           && SettingsTab.AppearAs.StartsWith("mp_", StringComparison.OrdinalIgnoreCase);

        /// <summary>F10 > Character: a restart reminder when needed, then one row per part while wearing an Online
        /// character (a part's pieces show on you as you scroll).</summary>
        public static void AddRows(Func<string, string, string, bool> save)
        {
            ServerBrowser.Extras.Add(new MenuExtra(() => NeedsRestart ? "Restart the game to enable full customisation" : null,
                () => CoopScript.Say("Restart the game: the Online clothes load when the game starts. Then come back to F10 > Character."), MenuExtra.Character,
                () => "You picked an Online character. Their clothes load when the game starts, so restart the game once, then change your look here."));
            foreach (var c in Categories)
            {
                var cat = c;
                ServerBrowser.Extras.Add(new MenuExtra(() =>
                {
                    uint model = ENTITY.GET_ENTITY_MODEL(PLAYER.PLAYER_PED_ID());
                    bool female = model == FemaleModel;
                    return IsOnline(model) && cat.Of(female).Length > 0 ? $"{cat.Label}: {Describe(cat, female)}" : null;
                }, () =>
                {
                    uint model = ENTITY.GET_ENTITY_MODEL(PLAYER.PLAYER_PED_ID());
                    if (IsOnline(model)) Browse(cat, model == FemaleModel, save);
                }, MenuExtra.Character, () => $"Change your {cat.Label.ToLowerInvariant()}: scroll to see each one on you, Enter keeps it. Your partners see it too."));
            }
        }

        static void Browse(Category c, bool female, Func<string, string, string, bool> save)
        {
            int ped = PLAYER.PLAYER_PED_ID();
            var pieces = c.Of(female);
            var picks = female ? _female : _male;
            var values = new List<string>();   // what each row saves ("" = as it came)
            var rows = new List<(string, Action)>();
            void Row(string label, string value) { string v = value; values.Add(v); rows.Add((label, () => save(Section(female), c.Key, v))); }
            Row("As it came", "");
            if (c.CanRemove) Row("None", "0");
            for (int i = 1; i <= pieces.Length; i++) Row($"{c.Label} {i} of {pieces.Length}", i.ToString());
            int start = picks.TryGetValue(c.Key, out int cur) ? values.IndexOf(cur.ToString()) : 0;
            PickList.Open(c.Label, rows, () => Dress(ped, female),
                "Up/Down: next one, Left/Right: 10 at a time, Enter: keep it, Esc: put back what you had", 0,
                onMove: i =>
                {
                    if (!Peds.Exists(ped)) return;
                    if (values[i].Length == 0) { Dress(ped, female); return; }   // as it came: everything else as chosen
                    Wear(ped, c, female, int.Parse(values[i]));
                    PED._UPDATE_PED_VARIATION(ped, false, true, true, true, false);
                }, start: Math.Max(0, start));
        }
    }
}
