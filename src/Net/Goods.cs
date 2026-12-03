// The goods the mod moves between players' games at all (community build): trades (src/Net/Trade.cs) and the host's
// story rewards for guests (src/Net/Rewards.cs) both use this list and its line format; the game side is
// src/Mod/PlayerGoods.cs. Only goods the natives move by a plain hash and count: cash, the common shop weapons, ammo
// by type, satchel consumables, herbs and valuables, and (rewards only) the satchels. Never documents, story weapons
// (Arthur's, Dutch's...), kits, the lasso, the fishing rod, horses or clothes.
// Goods in a message: "kind hash count", kind 1 money (cents, hash 0), 2 weapon, 3 ammo, 4 item, 5 satchel; hashes as
// 1-8 hex digits.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RDR2Coop.Net
{
    public enum GoodsKind : byte { Money = 1, Weapon = 2, Ammo = 3, Item = 4, Satchel = 5 }

    public struct Goods
    {
        public GoodsKind Kind;
        public uint Hash;     // 0 for money
        public int Count;     // cents for money
        public Goods(GoodsKind kind, uint hash, int count) { Kind = kind; Hash = hash; Count = count; }
        public Goods With(int count) => new Goods(Kind, Hash, count);
        public long Key => GoodsCatalog.Key(Kind, Hash);
    }

    public sealed class GoodsEntry
    {
        public GoodsKind Kind;
        public string Name, Label;
        public uint Hash;
        public bool Trade, Share;   // in the trade menu; shared from the host's story
    }

    public static class GoodsCatalog
    {
        // One message, at most (a reward is one gain of the host's; a trade is one offer).
        public const int MaxMoneyTrade = 10_000_00, MaxMoneyReward = 500_00, MaxAmmoTrade = 500, MaxAmmoReward = 200, MaxItemTrade = 50, MaxItemReward = 25;

        public static long Key(GoodsKind k, uint hash) => ((long)k << 32) | hash;

        /// <summary>The game's name hash (Jenkins one-at-a-time over the lower-cased name), as GET_HASH_KEY.</summary>
        public static uint Joaat(string s)
        {
            uint h = 0;
            foreach (char c in s.ToLowerInvariant()) { h += c; h += h << 10; h ^= h >> 6; }
            h += h << 3; h ^= h >> 11; h += h << 15;
            return h;
        }

        // Plain shop weapons (femga/rdr3_discoveries weapons.lua; the characters' own and the unique ones left out).
        static readonly string[,] Weapons =
        {
            { "weapon_revolver_cattleman", "Cattleman Revolver" }, { "weapon_revolver_doubleaction", "Double-Action Revolver" },
            { "weapon_revolver_schofield", "Schofield Revolver" }, { "weapon_revolver_lemat", "LeMat Revolver" },
            { "weapon_pistol_volcanic", "Volcanic Pistol" }, { "weapon_pistol_m1899", "M1899 Pistol" },
            { "weapon_pistol_semiauto", "Semi-Automatic Pistol" }, { "weapon_pistol_mauser", "Mauser Pistol" },
            { "weapon_repeater_carbine", "Carbine Repeater" }, { "weapon_repeater_winchester", "Lancaster Repeater" },
            { "weapon_repeater_henry", "Litchfield Repeater" }, { "weapon_repeater_evans", "Evans Repeater" },
            { "weapon_rifle_varmint", "Varmint Rifle" }, { "weapon_rifle_springfield", "Springfield Rifle" },
            { "weapon_rifle_boltaction", "Bolt Action Rifle" }, { "weapon_sniperrifle_rollingblock", "Rolling Block Rifle" },
            { "weapon_sniperrifle_carcano", "Carcano Rifle" }, { "weapon_shotgun_doublebarrel", "Double-Barreled Shotgun" },
            { "weapon_shotgun_sawedoff", "Sawed-Off Shotgun" }, { "weapon_shotgun_pump", "Pump-Action Shotgun" },
            { "weapon_shotgun_repeating", "Repeating Shotgun" }, { "weapon_shotgun_semiauto", "Semi-Auto Shotgun" },
            { "weapon_bow", "Bow" }, { "weapon_melee_knife", "Hunting Knife" }, { "weapon_melee_machete", "Machete" },
            { "weapon_melee_hatchet", "Hatchet" }, { "weapon_melee_hatchet_hunter", "Hunter Hatchet" },
            { "weapon_melee_hatchet_double_bit", "Double Bit Hatchet" }, { "weapon_melee_cleaver", "Cleaver" },
            { "weapon_thrown_tomahawk", "Tomahawk" }, { "weapon_thrown_throwing_knives", "Throwing Knives" },
            { "weapon_thrown_dynamite", "Dynamite" }, { "weapon_thrown_molotov", "Fire Bottle" },
        };

        // Ammo by type (femga ammo_types.lua): what the shops and the story's own weapons use.
        static readonly string[,] Ammo =
        {
            { "AMMO_REVOLVER", "Revolver ammo" }, { "AMMO_REVOLVER_EXPRESS", "Express revolver ammo" },
            { "AMMO_REVOLVER_HIGH_VELOCITY", "High velocity revolver ammo" }, { "AMMO_REVOLVER_SPLIT_POINT", "Split point revolver ammo" },
            { "AMMO_REVOLVER_EXPRESS_EXPLOSIVE", "Explosive revolver ammo" },
            { "AMMO_PISTOL", "Pistol ammo" }, { "AMMO_PISTOL_EXPRESS", "Express pistol ammo" },
            { "AMMO_PISTOL_HIGH_VELOCITY", "High velocity pistol ammo" }, { "AMMO_PISTOL_SPLIT_POINT", "Split point pistol ammo" },
            { "AMMO_PISTOL_EXPRESS_EXPLOSIVE", "Explosive pistol ammo" },
            { "AMMO_REPEATER", "Repeater ammo" }, { "AMMO_REPEATER_EXPRESS", "Express repeater ammo" },
            { "AMMO_REPEATER_HIGH_VELOCITY", "High velocity repeater ammo" }, { "AMMO_REPEATER_SPLIT_POINT", "Split point repeater ammo" },
            { "AMMO_REPEATER_EXPRESS_EXPLOSIVE", "Explosive repeater ammo" },
            { "AMMO_RIFLE", "Rifle ammo" }, { "AMMO_RIFLE_EXPRESS", "Express rifle ammo" },
            { "AMMO_RIFLE_HIGH_VELOCITY", "High velocity rifle ammo" }, { "AMMO_RIFLE_SPLIT_POINT", "Split point rifle ammo" },
            { "AMMO_RIFLE_EXPRESS_EXPLOSIVE", "Explosive rifle ammo" }, { "AMMO_22", "Varmint ammo" },
            { "AMMO_SHOTGUN", "Shotgun shells" }, { "AMMO_SHOTGUN_SLUG", "Shotgun slugs" },
            { "AMMO_SHOTGUN_BUCKSHOT_INCENDIARY", "Incendiary buckshot" }, { "AMMO_SHOTGUN_SLUG_EXPLOSIVE", "Explosive slugs" },
            { "AMMO_ARROW", "Arrows" }, { "AMMO_ARROW_IMPROVED", "Improved arrows" }, { "AMMO_ARROW_SMALL_GAME", "Small game arrows" },
            { "AMMO_ARROW_FIRE", "Fire arrows" }, { "AMMO_ARROW_POISON", "Poison arrows" }, { "AMMO_ARROW_DYNAMITE", "Dynamite arrows" },
            { "AMMO_DYNAMITE", "Dynamite" }, { "AMMO_DYNAMITE_VOLATILE", "Volatile dynamite" },
            { "AMMO_MOLOTOV", "Fire bottles" }, { "AMMO_MOLOTOV_VOLATILE", "Volatile fire bottles" },
            { "AMMO_THROWING_KNIVES", "Throwing knives" }, { "AMMO_THROWING_KNIVES_IMPROVED", "Improved throwing knives" },
            { "AMMO_THROWING_KNIVES_POISON", "Poison throwing knives" },
            { "AMMO_TOMAHAWK", "Tomahawks" }, { "AMMO_TOMAHAWK_IMPROVED", "Improved tomahawks" }, { "AMMO_TOMAHAWK_HOMING", "Homing tomahawks" },
            { "AMMO_HATCHET", "Hatchets" }, { "AMMO_HATCHET_HUNTER", "Hunter hatchets" }, { "AMMO_HATCHET_DOUBLE_BIT", "Double bit hatchets" },
            { "AMMO_HATCHET_CLEAVER", "Cleavers" },
        };

        // Satchel items as the 1491.50 story scripts name them (wilderness_chest, generic_single_use_item). The game side
        // also checks each is a real item that fits the satchel before moving it, so a wrong name is only skipped.
        static readonly string[] Items =
        {
            "consumable_tonic", "consumable_potent_tonic", "consumable_special_tonic_crafted", "consumable_medicine", "consumable_potent_medicine",
            "consumable_snake_oil", "consumable_potent_snake_oil", "consumable_special_snake_oil_crafted", "consumable_restorative",
            "consumable_potent_restorative", "consumable_special_restorative_crafted", "consumable_antidote", "consumable_potent_antidote",
            "consumable_ginseng_elixier", "consumable_valerian_root", "consumable_cover_scent", "consumable_herbivore_bait",
            "consumable_potent_herbivore_bait", "consumable_predator_bait", "consumable_potent_predator_bait", "consumable_horse_medicine",
            "consumable_special_horse_medicine", "consumable_special_horse_reviver_crafted", "consumable_special_horse_stimulant_crafted",
            "consumable_haycube", "consumable_sugarcube", "consumable_hair_tonic", "consumable_hair_grease", "consumable_coffee_gnds_reg",
            "consumable_oat_cakes", "consumable_chocolate_bar", "consumable_whiskey", "consumable_moonshine", "consumable_chewing_tobacco",
            "consumable_cigarette_box", "consumable_cocaine_chewing_gum",
            "consumable_herb_bay_bolete", "consumable_herb_black_berry", "consumable_herb_burdock_root", "consumable_herb_chanterelles",
            "consumable_herb_common_bulrush", "consumable_herb_creeping_thyme", "consumable_herb_currant", "consumable_herb_english_mace",
            "consumable_herb_evergreen_huckleberry", "consumable_herb_ginseng", "consumable_herb_indian_tobacco", "consumable_herb_milkweed",
            "consumable_herb_oleander_sage", "consumable_herb_oregano", "consumable_herb_parasol_mushroom", "consumable_herb_prairie_poppy",
            "consumable_herb_rams_head", "consumable_herb_red_raspberry", "consumable_herb_sage", "consumable_herb_vanilla_flower",
            "consumable_herb_violet_snowdrop", "consumable_herb_wild_carrots", "consumable_herb_wild_feverfew", "consumable_herb_wild_mint",
            "consumable_herb_wintergreen_berry", "consumable_herb_yarrow",
            "upgrade_fsh_bait_worm", "upgrade_fsh_bait_cricket", "upgrade_fsh_bait_lure_river", "upgrade_fsh_bait_lure_lake", "upgrade_fsh_bait_lure_swamp",
            "provision_bracelet_gold", "provision_bracelet_silver", "provision_earring_gold", "provision_earring_silver",
            "provision_heron_feather", "provision_spoonbill_feather", "provision_egret_plume_little", "provision_egret_plume_reddish",
            "provision_egret_plume_snowy", "provision_gator_egg",
            "provision_talisman_alligator_tooth", "provision_talisman_bear_claw", "provision_talisman_boar_tusk", "provision_talisman_buffalo_horn",
            "provision_talisman_eagle_talon", "provision_talisman_raven_claw",
            "provision_trinket_beaver_tooth", "provision_trinket_bison_horn", "provision_trinket_buck_antler", "provision_trinket_cat_eye",
            "provision_trinket_cougar_fang", "provision_trinket_coyote_fang", "provision_trinket_crow_beak", "provision_trinket_elk_antler",
            "provision_trinket_fox_claw", "provision_trinket_hawk_talon", "provision_trinket_lion_paw", "provision_trinket_moose_antler",
            "provision_trinket_owl_feather", "provision_trinket_panther_eye", "provision_trinket_pronghorn_antler", "provision_trinket_ram_horn",
            "provision_trinket_wolf_heart",
        };

        // The satchels Pearson makes (wilderness_chest maps the satchel clothing to these). Shared from the host's story only.
        static readonly string[] Satchels =
        {
            "kit_pouch_provisions", "kit_pouch_remedies", "kit_pouch_ingredients", "kit_pouch_kit", "kit_pouch_materials",
            "kit_pouch_valuables", "kit_pouch_legendary",
        };

        public static readonly List<GoodsEntry> All = Build();
        static Dictionary<long, GoodsEntry> _byKey;

        static List<GoodsEntry> Build()
        {
            var all = new List<GoodsEntry> { new GoodsEntry { Kind = GoodsKind.Money, Name = "money", Label = "Money", Hash = 0, Trade = true, Share = true } };
            for (int i = 0; i < Weapons.GetLength(0); i++)
                // Thrown weapons are traded as their ammo (sticks of dynamite, knives), not as an empty weapon.
                all.Add(new GoodsEntry { Kind = GoodsKind.Weapon, Name = Weapons[i, 0], Label = Weapons[i, 1], Hash = Joaat(Weapons[i, 0]),
                                         Trade = !Weapons[i, 0].StartsWith("weapon_thrown_", StringComparison.Ordinal), Share = true });
            for (int i = 0; i < Ammo.GetLength(0); i++)
                all.Add(new GoodsEntry { Kind = GoodsKind.Ammo, Name = Ammo[i, 0], Label = Ammo[i, 1], Hash = Joaat(Ammo[i, 0]), Trade = true, Share = true });
            foreach (var n in Items) all.Add(new GoodsEntry { Kind = GoodsKind.Item, Name = n, Label = LabelOf(n), Hash = Joaat(n), Trade = true, Share = true });
            foreach (var n in Satchels) all.Add(new GoodsEntry { Kind = GoodsKind.Satchel, Name = n, Label = LabelOf(n), Hash = Joaat(n), Trade = false, Share = true });
            return all;
        }

        public static GoodsEntry Find(GoodsKind kind, uint hash)
        {
            if (_byKey == null)
            {
                var d = new Dictionary<long, GoodsEntry>();
                foreach (var e in All) d[Key(e.Kind, e.Hash)] = e;
                _byKey = d;
            }
            return _byKey.TryGetValue(Key(kind, hash), out var x) ? x : null;
        }

        /// <summary>"consumable_herb_wild_mint" -> "Wild Mint", "kit_pouch_remedies" -> "Remedies Satchel".</summary>
        public static string LabelOf(string name)
        {
            string n = name.ToLowerInvariant(), tail = "";
            foreach (var p in new[] { "consumable_herb_", "consumable_", "provision_", "upgrade_fsh_", "kit_pouch_" })
                if (n.StartsWith(p, StringComparison.Ordinal)) { if (p == "kit_pouch_") tail = " Satchel"; n = n.Substring(p.Length); break; }
            n = n.Replace("_crafted", "").Replace("elixier", "elixir").Replace("gnds_reg", "grounds");
            var words = n.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1));
            return string.Join(" ", words) + tail;
        }

        /// <summary>Most one message may carry of this kind (0: not at all).</summary>
        public static int Cap(GoodsKind kind, bool trade)
        {
            switch (kind)
            {
                case GoodsKind.Money: return trade ? MaxMoneyTrade : MaxMoneyReward;
                case GoodsKind.Weapon: return 1;
                case GoodsKind.Ammo: return trade ? MaxAmmoTrade : MaxAmmoReward;
                case GoodsKind.Item: return trade ? MaxItemTrade : MaxItemReward;
                case GoodsKind.Satchel: return trade ? 0 : 1;
                default: return 0;
            }
        }

        /// <summary>Goods a message may carry: in the list, allowed for trades or rewards, 1..cap.</summary>
        public static bool Valid(Goods g, bool trade)
        {
            var e = Find(g.Kind, g.Hash);
            return e != null && (trade ? e.Trade : e.Share) && g.Count >= 1 && g.Count <= Cap(g.Kind, trade);
        }

        /// <summary>"$12.50", "Cattleman Revolver", "50 Revolver ammo", "3 x Tonic".</summary>
        public static string Describe(Goods g)
        {
            if (g.Kind == GoodsKind.Money) return "$" + g.Count / 100 + "." + (g.Count % 100).ToString("00", CultureInfo.InvariantCulture);
            var e = Find(g.Kind, g.Hash);
            string label = e?.Label ?? "something";
            if (g.Kind == GoodsKind.Weapon || g.Kind == GoodsKind.Satchel) return label;
            if (g.Kind == GoodsKind.Ammo) return g.Count + " " + label;
            return g.Count + " x " + label;
        }

        // ---- the line format, shared by trades and rewards ----

        public static string Hex(uint v) => v.ToString("x", CultureInfo.InvariantCulture);

        public static bool ParseHex(string s, out uint v)
        {
            v = 0;
            return s != null && s.Length >= 1 && s.Length <= 8 && uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out v);
        }

        public static bool ParseCount(string s, out int n) =>
            int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) && s.Length <= 9;

        /// <summary>"kind hash count" fields (from index at) as goods, or false.</summary>
        public static bool ParseGoods(string[] f, int at, bool trade, out Goods g)
        {
            g = default(Goods);
            if (f.Length < at + 3 || !int.TryParse(f[at], NumberStyles.None, CultureInfo.InvariantCulture, out int k) || k < 1 || k > 5
                || !ParseHex(f[at + 1], out uint hash) || !ParseCount(f[at + 2], out int n)) return false;
            g = new Goods((GoodsKind)k, hash, n);
            return Valid(g, trade);
        }

        public static string GoodsText(Goods g) => ((int)g.Kind).ToString(CultureInfo.InvariantCulture) + " " + Hex(g.Hash) + " " + g.Count.ToString(CultureInfo.InvariantCulture);
    }
}
