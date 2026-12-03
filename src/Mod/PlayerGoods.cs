// Our player's goods for trading and shared rewards (community build; the list: src/Net/Goods.cs). Counts,
// takes and adds cash, weapons, ammo by type and satchel items through the natives the game's own 1491.50 scripts use:
// items the way wilderness_chest's give-item function does (the character's guid, then INVENTORY_ADD_ITEM_WITH_GUID into
// the satchel slot), weapons with GIVE/REMOVE_WEAPON_FROM_PED and HAS_PED_GOT_WEAPON, ammo by type. Every move is
// checked by counting again: what's reported moved is what the count says. Nothing moves while something else holds the
// player (a story mission, whose inventory may be a mission one, a cutscene, a table, the host-world restore, death).
// Raw native hashes, so the net48 build (ScriptHookRDR2DotNet's own native names) compiles the same.
using System;
using System.Collections.Generic;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class PlayerGoods
    {
        const ulong CountWithItemId = 0xE787F05DFC977BDE, RemoveWithItemId = 0xB4158C8C9A3B5DCE, GuidFromItemId = 0x886DFD3E185C8A89,
                    AddWithGuid = 0xCB5D11F9508A928D, SlotMaxCount = 0xE80E50BEE276A54A, FitsSlot = 0x780C5B9AE2819807, UseSpBackup = 0x7C7E4AB748EA3B07,
                    KeyValid = 0x6D5D51B188333FD1, DefaultSlot = 0x6452B1D357D81742, AmmoByType = 0x39D22031557946C1, AddAmmoByType = 0x106A811C6D3035F3,
                    RemoveAmmoByType = 0xB6CFEC32E3742779, RemoveWeapon = 0x4899CB088EDF59B8, HasWeapon = 0x8DECB02F88F428BC, AmmoValid = 0x1F7977C9101F807F;
        const uint AddReason = 0x2CD419DC, RemoveReason = 0xAD5377D4;   // ADD_REASON_DEFAULT, REMOVE_REASON_GIVEN
        static readonly uint Character = GoodsCatalog.Joaat("character"), SlotNone = GoodsCatalog.Joaat("SLOTID_NONE"),
                             SlotSatchel = GoodsCatalog.Joaat("SLOTID_SATCHEL"), SlotUpgrade = GoodsCatalog.Joaat("SLOTID_UPGRADE");
        const int MissionRunning = 1572887 + 12;   // -1 outside a story mission: the scripts then use the player's own inventory (1)
        static readonly Dictionary<long, bool> _usable = new Dictionary<long, bool>();

        /// <summary>Nothing else holds the player: goods may be counted and moved.</summary>
        public static bool Settled
        {
            get
            {
                if (MissionProbe.StoryMission || MissionProbe.InMissionScene || Cutscenes.Playing || Activities.Busy || HostWorld.Swapping) return false;
                if (MissionProbe.GlobalsOk && MissionProbe.GInt(MissionRunning) != -1) return false;
                var me = Game.Player.Character;
                return me.Exists() && !ENTITY.IS_ENTITY_DEAD(me.Handle) && !CAM.IS_SCREEN_FADED_OUT() && !CAM.IS_SCREEN_FADING_OUT();
            }
        }

        // As the scripts pick it outside a mission (wilderness_chest func_149): the player's inventory, or its backup copy.
        static int Inventory => Function.Call<bool>(UseSpBackup) ? 5 : 1;
        static int Ped => PLAYER.PLAYER_PED_ID();

        /// <summary>A good this game knows and can hold (items: one that fits the satchel). Asked once per good.</summary>
        public static bool Usable(GoodsEntry e)
        {
            if (e.Kind == GoodsKind.Money) return true;
            long k = GoodsCatalog.Key(e.Kind, e.Hash);
            if (_usable.TryGetValue(k, out bool ok)) return ok;
            switch (e.Kind)
            {
                case GoodsKind.Weapon: ok = WEAPON.IS_WEAPON_VALID(e.Hash); break;
                case GoodsKind.Ammo: ok = Function.Call<bool>(KeyValid, e.Hash, 0) || Function.Call<bool>(AmmoValid, e.Hash); break;
                case GoodsKind.Item: ok = Function.Call<bool>(KeyValid, e.Hash, 0) && Function.Call<bool>(FitsSlot, e.Hash, SlotSatchel); break;
                case GoodsKind.Satchel: ok = Function.Call<bool>(KeyValid, e.Hash, 0); break;
            }
            _usable[k] = ok;
            if (!ok) CoopScript.Log($"goods: {e.Name} isn't something this game can move: left out");
            return ok;
        }

        public static int Count(GoodsKind kind, uint hash)
        {
            switch (kind)
            {
                case GoodsKind.Money: return Money.Cents;
                case GoodsKind.Weapon: return Function.Call<bool>(HasWeapon, Ped, hash, 0, false) ? 1 : 0;
                case GoodsKind.Ammo: return Math.Max(0, Function.Call<int>(AmmoByType, Ped, hash));
                default: return Math.Max(0, Function.Call<int>(CountWithItemId, Inventory, hash, false));
            }
        }

        /// <summary>All of it out of our game, or nothing: the count taken.</summary>
        public static int Take(Goods g)
        {
            var e = GoodsCatalog.Find(g.Kind, g.Hash);
            if (e == null || g.Count <= 0 || !Settled || !Usable(e)) return 0;
            if (g.Kind == GoodsKind.Money) return Money.Take(g.Count) ? g.Count : 0;
            int before = Count(g.Kind, g.Hash);
            if (before < g.Count) return 0;
            switch (g.Kind)
            {
                case GoodsKind.Weapon: Function.Call(RemoveWeapon, Ped, g.Hash, true, RemoveReason); break;
                case GoodsKind.Ammo: Function.Call(RemoveAmmoByType, Ped, g.Hash, g.Count, RemoveReason); break;
                case GoodsKind.Item: Function.Call<bool>(RemoveWithItemId, Inventory, g.Hash, g.Count, RemoveReason); break;
                default: return 0;
            }
            return Math.Max(0, before - Count(g.Kind, g.Hash));
        }

        /// <summary>Told n of g that the mod itself put into our game (a trade, our own goods back): shared rewards leave
        /// them out of the host's story gains.</summary>
        public static event Action<Goods, int> Moved;

        /// <summary>Into our game, what fits: the count added. force: even while something holds the player (the mod
        /// stopping with our own goods still out: now or never).</summary>
        public static int Put(Goods g, bool force = false)
        {
            int n = PutNow(g, force);
            if (n > 0) Moved?.Invoke(g, n);
            return n;
        }

        static int PutNow(Goods g, bool force)
        {
            var e = GoodsCatalog.Find(g.Kind, g.Hash);
            if (e == null || g.Count <= 0 || !(force ? Game.Player.Character.Exists() : Settled) || !Usable(e)) return 0;
            if (g.Kind == GoodsKind.Money) return Money.Give(Math.Min(g.Count, Money.MaxCents)) ? Math.Min(g.Count, Money.MaxCents) : 0;
            int before = Count(g.Kind, g.Hash);
            switch (g.Kind)
            {
                case GoodsKind.Weapon:
                    if (before > 0) return 0;   // one of each: a second copy would only be a duplicate in the wheel
                    // No ammo with it (ammo is its own good), not in the hand, clean; unlocks ignored as the story's own gifts are.
                    WEAPON.GIVE_WEAPON_TO_PED(Ped, g.Hash, 0, false, false, 0, false, 0.5f, 1f, AddReason, true, 0f, false);
                    break;
                case GoodsKind.Ammo: Function.Call(AddAmmoByType, Ped, g.Hash, g.Count, AddReason); break;
                case GoodsKind.Item: AddItem(g.Hash, g.Count, SlotSatchel, before); break;
                case GoodsKind.Satchel:
                    if (before > 0) return 0;
                    uint slot = Function.Call<bool>(FitsSlot, g.Hash, SlotUpgrade) ? SlotUpgrade
                              : Function.Call<bool>(FitsSlot, g.Hash, SlotSatchel) ? SlotSatchel : Function.Call<uint>(DefaultSlot, g.Hash, Character);
                    if (slot != 0) AddItem(g.Hash, 1, slot, before);
                    break;
            }
            return Math.Max(0, Count(g.Kind, g.Hash) - before);
        }

        // The scripts' give-item (wilderness_chest func_131 / func_252): the character's guid as the parent with the slot,
        // the item's own guid if we hold some already, then the add; never past the slot's most (func_161's check).
        static unsafe void AddItem(uint item, int n, uint slot, int have)
        {
            int max = Function.Call<int>(SlotMaxCount, item, slot);
            if (max == 0) return;
            if (max > 0) n = Math.Min(n, max - have);
            if (n <= 0) return;
            int inv = Inventory;
            ulong* root = stackalloc ulong[16], parent = stackalloc ulong[16], guid = stackalloc ulong[16];
            for (int i = 0; i < 16; i++) { root[i] = 0; parent[i] = 0; guid[i] = 0; }
            if (!Function.Call<bool>(GuidFromItemId, inv, new InputArgument((ulong)(long)root), Character, SlotNone, new InputArgument((ulong)(long)parent))) return;
            parent[4] = slot;   // the parent struct's f_4: the slot the item goes in
            Function.Call<bool>(GuidFromItemId, inv, new InputArgument((ulong)(long)parent), item, slot, new InputArgument((ulong)(long)guid));
            Function.Call<bool>(AddWithGuid, inv, new InputArgument((ulong)(long)guid), new InputArgument((ulong)(long)parent), item, slot, n, AddReason);
        }

        /// <summary>The counts of every shared good this game can hold (key: GoodsCatalog.Key).</summary>
        public static Dictionary<long, int> Snapshot()
        {
            var d = new Dictionary<long, int>();
            foreach (var e in GoodsCatalog.All)
                if (e.Share && Usable(e)) d[GoodsCatalog.Key(e.Kind, e.Hash)] = Count(e.Kind, e.Hash);
            return d;
        }
    }
}
