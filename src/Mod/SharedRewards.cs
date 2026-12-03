// The host's story gains for the guests (community build, [Gameplay] SharedRewards; the rules and messages:
// src/Net/Rewards.cs, the list of goods: src/Net/Goods.cs, the goods: PlayerGoods). Host: every 5 s while nothing
// holds its player, counts its goods; what rose (a mission's weapon, ammo, items, a satchel; cash made outside a
// mission) goes to every guest in the mission party. Guest: adds each reward once, within an hourly budget, as soon as
// nothing holds its own player.
//
// A guest in the host's story (HostWorld) keeps their own player, and cash, weapons, ammo and satchel items live in the
// game's own player data rather than the story globals HostWorld swaps: what's added here is in the live game, so the
// restore that takes the guest's own story back keeps it, and the autosave after it writes it to their own save, as with
// anything they buy in the host's story. Nothing is added while that restore runs (PlayerGoods.Settled), and SaveGuard is
// never touched. Like a purchase there, a crash before leaving loses it (own-world.bin only keeps story globals).
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class SharedRewards
    {
        const int ScanEveryMs = 5000;
        readonly RewardTracker _tracker = new RewardTracker();
        readonly RewardOutbox _outbox = new RewardOutbox();
        readonly RewardInbox _inbox = new RewardInbox();
        readonly List<Goods> _ready = new List<Goods>();   // guest: rewards to add once nothing holds our player
        readonly List<(byte to, Goods g)> _gaveUp = new List<(byte, Goods)>();
        long _lastScan, _givenSeen = -1;
        string _fromName = "the host";

        public SharedRewards() { PlayerGoods.Moved += Ignore; }   // what the mod itself put into our game

        /// <summary>The mod itself put n of these into our game (a trade, our own escrow back): not the story's.</summary>
        // Not cash: that went through Money.Give, which Money.GivenTotal already counts.
        void Ignore(Goods g, int n) { if (g.Kind != GoodsKind.Money) _tracker.Ignore(g.Kind, g.Hash, n); }

        /// <summary>Every tick while connected.</summary>
        public void Tick(ServerLink link, MissionParty party, long now)
        {
            if (!Sync.SharedRewards) return;
            if (link.IAmHost) HostTick(link, party, now);
            else { if (_tracker.Started) _tracker.Reset(); _outbox.Clear(); }
        }

        void HostTick(ServerLink link, MissionParty party, long now)
        {
            if (now - _lastScan >= ScanEveryMs)
            {
                _lastScan = now;
                // Cash the mod paid us (gifts, the mod's tables, contests) isn't the story's.
                long given = Money.GivenTotal;
                if (_givenSeen >= 0 && given > _givenSeen) _tracker.Ignore(GoodsKind.Money, 0, (int)Math.Min(int.MaxValue, given - _givenSeen));
                _givenSeen = given;
                bool settled = PlayerGoods.Settled;
                var gains = _tracker.Scan(settled ? PlayerGoods.Snapshot() : new Dictionary<long, int>(), settled, out string why);
                if (why != null) CoopScript.Log("shared rewards: " + why + ": counting from here");
                var guests = party.IsHosting ? party.Members.Where(id => id != link.MyId && link.Roster.Exists(e => e.Id == id)).ToList() : new List<byte>();
                foreach (var g in gains)
                {
                    CoopScript.Log($"shared rewards: we gained {GoodsCatalog.Describe(g)}" + (guests.Count > 0 ? ": for " + string.Join(", ", guests.Select(id => link.NameOf(id))) : " (no guest in the party)"));
                    foreach (byte id in guests) if (!_outbox.Add(id, g, now)) CoopScript.Log($"shared rewards: too many waiting for {link.NameOf(id)}: {GoodsCatalog.Describe(g)} dropped");
                }
            }
            if (_outbox.Waiting == 0) return;
            _gaveUp.Clear();
            foreach (var (to, text) in _outbox.Due(now, id => link.Roster.Exists(e => e.Id == id), _gaveUp)) link.SendNotice(to, NoticeKind.Trade, text);
            foreach (var (to, g) in _gaveUp) CoopScript.Log($"shared rewards: {link.NameOf(to)} never answered for {GoodsCatalog.Describe(g)} (left, or an older build): given up");
        }

        /// <summary>Every tick, connected or not (guest): rewards taken go in once nothing holds our player.</summary>
        public void Apply()
        {
            if (_ready.Count == 0 || !PlayerGoods.Settled) return;
            var got = new List<string>();
            foreach (var g in _ready.ToList())
            {
                _ready.Remove(g);
                int n = PlayerGoods.Put(g);
                CoopScript.Log($"shared rewards: {GoodsCatalog.Describe(g)} from the host's story: " + (n > 0 ? $"{n} added" : "nothing added (already have it, or it doesn't fit)"));
                if (n > 0) got.Add(GoodsCatalog.Describe(g.With(n)));
            }
            if (got.Count > 0) Say($"Co-op: like {_fromName}, you got " + string.Join(", ", got.Take(4)) + (got.Count > 4 ? $" and {got.Count - 4} more" : ""));
        }

        /// <summary>A Trade notice that is a shared reward or its answer.</summary>
        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            if (from == link.MyId || !link.Roster.Exists(e => e.Id == from)) return;
            if (text.StartsWith("rewarded ", StringComparison.Ordinal))
            {
                if (link.IAmHost) _outbox.Hear(from, text);
                return;
            }
            var f = text.Split(' ');
            if (!Sync.SharedRewards)
            {
                // Switched off here: answered, so the host stops sending it; nothing added.
                if (f.Length >= 2 && from == link.HostId && GoodsCatalog.ParseHex(f[1], out _)) link.SendNotice(from, NoticeKind.Trade, "rewarded " + f[1]);
                return;
            }
            if (link.IAmHost) return;
            var (reply, take, why) = _inbox.Hear(from, link.HostId, text, now);
            if (reply != null) link.SendNotice(from, NoticeKind.Trade, reply);
            if (take != null) { _ready.Add(take.Value); _fromName = Plain(link.NameOf(from)); }
            else if (why != null && why != "a repeat") CoopScript.Log($"shared rewards: from {link.NameOf(from)} not taken ({why}): {text}");
        }

        /// <summary>The session is over: nothing more is sent; rewards already taken are still added.</summary>
        public void Clear()
        {
            _outbox.Clear();
            _tracker.Reset();
            _inbox.Clear();
            _givenSeen = -1;
        }

        static string Plain(string s) => new string((s ?? "").Where(c => c != '~' && c != '<' && c != '>').ToArray());
        static void Say(string text) { if (!TableGames.Hold(text)) RDR2.UI.Screen.DisplaySubtitle(text); }
    }
}
