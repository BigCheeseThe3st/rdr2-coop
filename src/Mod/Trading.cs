// Trading with a partner (community build, [Gameplay] Trading; the messages and their rules: src/Net/Trade.cs, the
// list of goods: src/Net/Goods.cs, the goods themselves: PlayerGoods). The co-op menu's "Trade with a partner" picks who, then money, a weapon, ammo or a
// satchel item and how many; nothing moves yet. Their screen asks "<name> offers you ...: Y accept / N decline" (30 s,
// no answer is no). On Y our game takes it (only if we still have it all) and theirs adds it and says how many it took;
// what didn't fit, or anything nobody answered for, comes back to us. Not in a story mission, a cutscene, at a table or
// while dead (either side). A traded weapon arrives as a plain one: engravings and upgrades stay with the old one.
using System;
using System.Collections.Generic;
using System.Linq;
using RDR2Coop.Net;
using Keys = System.Windows.Forms.Keys;

namespace RDR2Coop.Mod
{
    sealed class Trading
    {
        readonly TradeBook _book = new TradeBook();
        public readonly TradeGame Game = new TradeGame();
        long _now, _lastAskSay;
        uint _askingId;

        public string MenuLabel(ServerLink link) =>
            Sync.Trading && link != null && link.State == LinkState.Connected && link.Roster.Count > 1 ? "Trade with a partner" : null;

        public void MenuAct(ServerLink link)
        {
            if (!Sync.Trading || link == null) return;
            if (!PlayerGoods.Settled) { Say("Co-op: no trading in a story mission, a cutscene or while you play"); return; }
            var rows = link.Roster.Where(e => e.Id != link.MyId)
                                  .Select(e => (label: Plain(e.Name), act: (Action)(() => PickWhat(link, e.Id, Plain(e.Name))))).ToList();
            PickList.Open("Trade with", rows, null, "They're asked first; nothing leaves you unless they say yes");
        }

        void PickWhat(ServerLink link, byte to, string name)
        {
            if (_book.Busy(to)) { Say($"Co-op: your last offer to {name} is still waiting"); return; }
            var rows = new List<(string, Action)>
            {
                ("Money (you have " + Money.Dollars(Money.Cents) + ")", () => AskCount(link, to, name, new Goods(GoodsKind.Money, 0, 0))),
                ("A weapon", () => PickOf(link, to, name, GoodsKind.Weapon, "Give which weapon?")),
                ("Ammo", () => PickOf(link, to, name, GoodsKind.Ammo, "Give which ammo?")),
                ("Satchel items", () => PickOf(link, to, name, GoodsKind.Item, "Give which item?")),
            };
            PickList.Open("Offer " + name, rows);
        }

        // What we have of that kind (the game's own count), one row each.
        void PickOf(ServerLink link, byte to, string name, GoodsKind kind, string title)
        {
            var rows = new List<(string, Action)>();
            foreach (var e in GoodsCatalog.All.Where(x => x.Kind == kind && x.Trade && PlayerGoods.Usable(x)))
            {
                int have = PlayerGoods.Count(e.Kind, e.Hash);
                if (have <= 0) continue;
                var g = new Goods(e.Kind, e.Hash, 1);
                if (kind == GoodsKind.Weapon) rows.Add((e.Label, () => Offer(link, to, name, g)));
                else rows.Add((e.Label + " (" + have + ")", () => AskCount(link, to, name, g)));
            }
            if (rows.Count == 0) { Say("Co-op: you have nothing of that to give"); return; }
            PickList.Open(title, rows, null, kind == GoodsKind.Weapon ? "They get a plain one: engravings and upgrades stay with yours" : null);
        }

        void AskCount(ServerLink link, byte to, string name, Goods g)
        {
            bool money = g.Kind == GoodsKind.Money;
            int cap = GoodsCatalog.Cap(g.Kind, true), have = PlayerGoods.Count(g.Kind, g.Hash);
            string what = money ? "dollars" : GoodsCatalog.Find(g.Kind, g.Hash)?.Label ?? "of it";
            string hint = money ? $"You have {Money.Dollars(have)}; $10,000 at most. Type it, then Enter (Esc: none)"
                                : $"You have {have}; {cap} at most. Type it, then Enter (Esc: none)";
            PickList.AskFor($"Offer {name} how many {what}?", hint, true, money ? 8 : 4, text =>
            {
                if (text == null) return;
                int n = money ? PickList.Cents(text) : int.TryParse(text.Trim(), out int c) ? c : -1;
                if (n <= 0) { Say("Co-op: that isn't an amount"); return; }
                if (n > cap) { Say($"Co-op: {(money ? Money.Dollars(cap) : cap.ToString())} at most"); return; }
                Offer(link, to, name, g.With(n));
            });
        }

        void Offer(ServerLink link, byte to, string name, Goods g)
        {
            if (link.State != LinkState.Connected || !link.Roster.Exists(e => e.Id == to)) { Say($"Co-op: {name} isn't here any more"); return; }
            if (!PlayerGoods.Settled) { Say("Co-op: no trading in a story mission, a cutscene or while you play"); return; }
            if (PlayerGoods.Count(g.Kind, g.Hash) < g.Count) { Say($"Co-op: you don't have {GoodsCatalog.Describe(g)}"); return; }
            if (!_book.Offer(to, g, _now)) { Say($"Co-op: your last offer to {name} is still waiting"); return; }
            Flush(link);
            Say($"Co-op: offered {name} {GoodsCatalog.Describe(g)}; waiting for their answer");
            CoopScript.Log($"trade: offered {name} {GoodsCatalog.Describe(g)}");
        }

        /// <summary>Y or N while a partner's offer is asked. True when the key was ours.</summary>
        public bool OnKey(Keys key, ServerLink link)
        {
            if (key != Keys.Y && key != Keys.N || link == null || _book.Asking == null) return false;
            if (key == Keys.Y && !PlayerGoods.Settled) { Say("Co-op: finish what you're doing first, then Y"); return true; }
            _book.Answer(key == Keys.Y, _now);
            _askingId = 0;
            Flush(link);
            return true;
        }

        /// <summary>A Trade notice that isn't a shared reward.</summary>
        public void OnNotice(byte from, string text, ServerLink link, long now)
        {
            _now = now;
            if (from == link.MyId || !link.Roster.Exists(e => e.Id == from)) return;
            if (!Sync.Trading)
            {
                // Switched off here: a clear no, so their offer doesn't wait 30 s.
                var f = (text ?? "").Split(' ');
                if (f.Length >= 2 && f[0] == "offer") link.SendNotice(from, NoticeKind.Trade, "no " + f[1]);
                return;
            }
            _book.Hear(from, text, now, Game);
            Flush(link);
        }

        /// <summary>Every tick while connected.</summary>
        public void Tick(ServerLink link, long now)
        {
            _now = now;
            if (!Sync.Trading) return;
            _book.Tick(now, id => link.Roster.Exists(e => e.Id == id), Game);
            Flush(link);
            var a = _book.Asking;
            if (a == null) return;
            if (a.Value.id != _askingId) { _askingId = a.Value.id; _lastAskSay = 0; }
            if (now - _lastAskSay < 3000) return;   // keep the question on screen: other subtitles would replace it
            _lastAskSay = now;
            Say($"Co-op: {Plain(link.NameOf(a.Value.from))} offers you {GoodsCatalog.Describe(a.Value.goods)}: Y accept / N decline");
        }

        /// <summary>The session is over or the mod stops: offers are off, our goods in escrow come back.</summary>
        public void Clear(bool stopping = false)
        {
            _book.Clear(Game);
            Report(null);
            Game.Flush(stopping);
            _askingId = 0;
        }

        void Flush(ServerLink link)
        {
            foreach (var (to, text) in _book.Send) link.SendNotice(to, NoticeKind.Trade, text);
            _book.Send.Clear();
            Report(link);
        }

        void Report(ServerLink link)
        {
            foreach (var ev in _book.Events)
            {
                string who = link != null ? Plain(link.NameOf(ev.Who)) : "your partner", what = GoodsCatalog.Describe(ev.Goods);
                string line = null;
                switch (ev.Note)
                {
                    case TradeNote.Offered: _lastAskSay = 0; break;   // asked on the next tick
                    case TradeNote.Withdrawn: line = $"{who}'s offer of {what} is off"; break;
                    case TradeNote.Missed: line = $"you didn't answer {who}'s offer: declined"; break;
                    case TradeNote.Received:
                        line = ev.Goods.Count > 0 ? $"{who} gave you {what}" + (ev.Why != null ? $" ({ev.Why})" : "")
                                                  : $"{who}'s goods didn't fit: they go back to {who}";
                        break;
                    case TradeNote.Accepted: line = $"{who} said yes: giving them {what}..."; break;
                    case TradeNote.Declined: line = $"{who} declined {what}"; break;
                    case TradeNote.Gone: line = $"you no longer have {what}: nothing given"; break;
                    case TradeNote.Delivered: line = $"{who} got {what}"; break;
                    case TradeNote.Expired: line = $"{who} didn't answer your offer of {what}"; break;
                    case TradeNote.Refunded: break;   // the return itself says it (TradeGame.Flush)
                }
                CoopScript.Log($"trade {GoodsCatalog.Hex(ev.Id)}: {ev.Note} {who} {what}" + (ev.Why != null ? " (" + ev.Why + ")" : ""));
                if (line != null) Say("Co-op: " + line);
            }
            _book.Events.Clear();
        }

        static string Plain(string s) => new string((s ?? "").Where(c => c != '~' && c != '<' && c != '>').ToArray());   // names come from strangers
        static void Say(string text) { if (!TableGames.Hold(text)) RDR2.UI.Screen.DisplaySubtitle(text); }
    }

    /// <summary>Trades' view of our game: escrow that comes back while we're busy waits until we aren't.</summary>
    sealed class TradeGame : ITradeGame
    {
        readonly List<Goods> _owed = new List<Goods>();

        public int Take(Goods g) => PlayerGoods.Take(g);

        public int Put(Goods g) => PlayerGoods.Put(g);

        public void Return(Goods g) { _owed.Add(g); Flush(); }

        /// <summary>Every tick, connected or not: what we owe ourselves goes back once we're free (what doesn't fit is
        /// logged, not retried forever). force: the mod is stopping, now or never.</summary>
        public void Flush(bool force = false)
        {
            if (_owed.Count == 0 || !force && !PlayerGoods.Settled) return;
            foreach (var g in _owed.ToArray())
            {
                _owed.Remove(g);
                int n = PlayerGoods.Put(g, force);
                CoopScript.Log($"trade: {GoodsCatalog.Describe(g)} back with us" + (n < g.Count ? $" (only {n} of {g.Count} fitted)" : ""));
                if (n > 0) CoopScript.Say($"Co-op: {GoodsCatalog.Describe(g.With(n))} back with you");
            }
        }
    }
}
