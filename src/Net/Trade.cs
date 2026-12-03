// Trading between players (community build, [Gameplay] Trading; the game side is src/Mod/Trading.cs, the list of goods
// and their line format src/Net/Goods.cs).
//
// One NoticeKind.Trade line per message (older builds ignore the kind), the first word the verb, ids 1-8 hex digits
// chosen by the giver, hashes as 1-8 hex digits, kind 1 money (cents, hash 0), 2 weapon, 3 ammo, 4 item, 5 satchel:
//   offer <id> <kind> <hash> <count>   giver -> receiver: nothing moves yet; the receiver is asked Y/N (30 s)
//   yes <id> / no <id>                 receiver -> giver: the answer (yes sent again every 2 s until the goods come)
//   gone <id>                          giver -> receiver: on yes, the giver no longer had it all: nothing moves
//   cancel <id>                        giver -> receiver: nobody answered in 30 s: the offer is off
//   give <id> <count>                  giver -> receiver: taken from the giver's game (the goods are in escrow), again
//                                      every 2 s until answered
//   got <id> <count>                   receiver -> giver: that many added (sent again for every repeat give); fewer than
//                                      given (a full satchel, ammo at its most) or 0 (never accepted, not known): the
//                                      giver gets the rest back
// The receiver adds goods once per id (a repeat give is only answered), and never for an offer it didn't accept. The
// giver takes once per id (a repeat yes resends the give). Goods in escrow go back to the giver when no got comes in
// 2 minutes, the receiver leaves, or the session ends: a receiver that added them and lost every answer and the link
// in the same moment is the one way to end with both (UDP; no reliable channel), the far rarer case than a lost item.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RDR2Coop.Net
{
    public enum TradeNote
    {
        Offered,     // receiver: a partner offers us goods (ask Y/N)
        Withdrawn,   // receiver: their offer is off (cancelled, or they no longer have it)
        Received,    // receiver: Count added to our game
        Accepted,    // giver: they said yes: Count taken from our game and on its way
        Declined,    // giver: they said no (or didn't answer)
        Gone,        // giver: they said yes, but we no longer have it all: nothing moved
        Delivered,   // giver: they took Count
        Refunded,    // giver: Count back in our game (their game took less, or nothing answered)
        Expired,     // giver: nobody answered our offer in time
        Missed,      // receiver: we didn't answer in time (counts as no)
    }

    public struct TradeEvent
    {
        public TradeNote Note;
        public byte Who;
        public uint Id;
        public Goods Goods;   // Count: how many this event is about
        public string Why;
    }

    /// <summary>What a trade does to a player's game: Take removes all of it or nothing (the count removed); Put adds
    /// what fits (the count added), both 0 when the game can't now (in a mission, a cutscene...); Return gives our own
    /// goods back from escrow (the game side keeps them until it can, so none are lost to a busy moment).</summary>
    public interface ITradeGame
    {
        int Take(Goods g);
        int Put(Goods g);
        void Return(Goods g);
    }

    public sealed class TradeBook
    {
        public const int AnswerMs = 30000, ResendMs = 2000, DeliverMs = 120000, ForgetMs = 600000, MaxIncoming = 3, PerSecond = 10;

        enum OutState { Offered, Sent }
        sealed class Out { public uint Id; public byte To; public Goods Goods; public OutState State; public int Sent; public long Ms, SentMs; }
        enum InState { Pending, Accepted, Declined, Received, Closed }
        sealed class In { public uint Id; public byte From; public Goods Goods; public InState State; public int Added; public long Ms, SentMs; }

        readonly Dictionary<uint, Out> _out = new Dictionary<uint, Out>();
        readonly Dictionary<long, In> _in = new Dictionary<long, In>();   // (from << 32) | id
        readonly Dictionary<byte, (long since, int n)> _rate = new Dictionary<byte, (long, int)>();
        readonly Random _rng;

        public TradeBook(Random rng = null) { _rng = rng ?? new Random(); }

        public List<(byte to, string text)> Send { get; } = new List<(byte, string)>();
        public List<TradeEvent> Events { get; } = new List<TradeEvent>();

        public int Outgoing => _out.Count;
        public bool Busy(byte to) => _out.Values.Any(o => o.To == to);

        /// <summary>The offer waiting for our Y/N (the oldest), or null.</summary>
        public (byte from, uint id, Goods goods)? Asking
        {
            get
            {
                In first = null;
                foreach (var i in _in.Values) if (i.State == InState.Pending && (first == null || i.Ms < first.Ms)) first = i;
                return first == null ? ((byte, uint, Goods)?)null : (first.From, first.Id, first.Goods);
            }
        }

        /// <summary>Offer goods to `to` (nothing taken yet). False when they aren't tradable or one of ours to them waits.</summary>
        public bool Offer(byte to, Goods g, long now)
        {
            if (!GoodsCatalog.Valid(g, true) || Busy(to)) return false;
            uint id;
            do id = (uint)_rng.Next(1, int.MaxValue); while (_out.ContainsKey(id));
            _out[id] = new Out { Id = id, To = to, Goods = g, State = OutState.Offered, Ms = now };
            Send.Add((to, "offer " + GoodsCatalog.Hex(id) + " " + GoodsCatalog.GoodsText(g)));
            return true;
        }

        /// <summary>Our Y or N to the offer we're asked about. False when there's none.</summary>
        public bool Answer(bool yes, long now)
        {
            var a = Asking;
            if (a == null) return false;
            var i = _in[InKey(a.Value.from, a.Value.id)];
            i.State = yes ? InState.Accepted : InState.Declined;
            i.Ms = now; i.SentMs = now;
            Reply(i.From, (yes ? "yes " : "no ") + GoodsCatalog.Hex(i.Id));
            return true;
        }

        /// <summary>A Trade line from a player in the roster.</summary>
        public void Hear(byte from, string text, long now, ITradeGame game)
        {
            (long since, int n) r = _rate.TryGetValue(from, out var x) && now - x.since < 1000 ? x : (now, 0);
            _rate[from] = (r.since, r.n + 1);
            if (r.n >= PerSecond || text == null || text.Length > 80) return;
            var f = text.Split(' ');
            if (f.Length < 2 || !GoodsCatalog.ParseHex(f[1], out uint id) || id == 0) return;
            switch (f[0])
            {
                case "offer": HearOffer(from, id, f, now); break;
                case "yes": HearYes(from, id, now, game); break;
                case "no": if (_out.TryGetValue(id, out var o) && o.To == from && o.State == OutState.Offered) { _out.Remove(id); Note(TradeNote.Declined, o, o.Goods.Count); } break;
                case "got": if (f.Length >= 3 && GoodsCatalog.ParseCount(f[2], out int took)) HearGot(from, id, took, game); break;
                case "give": if (f.Length >= 3 && GoodsCatalog.ParseCount(f[2], out int n)) HearGive(from, id, n, now, game); break;
                case "gone":
                case "cancel":
                    if (_in.TryGetValue(InKey(from, id), out var i) && (i.State == InState.Pending || i.State == InState.Accepted))
                    {
                        i.State = InState.Closed;
                        Events.Add(new TradeEvent { Note = TradeNote.Withdrawn, Who = from, Id = id, Goods = i.Goods, Why = f[0] });
                    }
                    break;
            }
        }

        void HearOffer(byte from, uint id, string[] f, long now)
        {
            if (_in.TryGetValue(InKey(from, id), out var known))
            {
                if (known.State == InState.Accepted) Reply(from, "yes " + GoodsCatalog.Hex(id));   // our yes got lost
                else if (known.State == InState.Declined || known.State == InState.Closed) Reply(from, "no " + GoodsCatalog.Hex(id));
                return;
            }
            if (!GoodsCatalog.ParseGoods(f, 2, true, out var g)) { Reply(from, "no " + GoodsCatalog.Hex(id)); return; }
            // One open offer per partner, a few at all: anything more is a no (a flood can't stack prompts).
            bool open = _in.Values.Any(i => i.From == from && (i.State == InState.Pending || i.State == InState.Accepted));
            if (open || _in.Values.Count(i => i.State == InState.Pending) >= MaxIncoming) { Reply(from, "no " + GoodsCatalog.Hex(id)); return; }
            _in[InKey(from, id)] = new In { Id = id, From = from, Goods = g, State = InState.Pending, Ms = now };
            Events.Add(new TradeEvent { Note = TradeNote.Offered, Who = from, Id = id, Goods = g });
        }

        void HearYes(byte from, uint id, long now, ITradeGame game)
        {
            if (!_out.TryGetValue(id, out var o) || o.To != from) return;
            if (o.State == OutState.Sent) { Give(o, now); return; }   // their yes again: the give got lost
            int taken = game.Take(o.Goods);
            if (taken <= 0)
            {
                _out.Remove(id);
                Send.Add((from, "gone " + GoodsCatalog.Hex(id)));
                Note(TradeNote.Gone, o, o.Goods.Count);
                return;
            }
            o.State = OutState.Sent; o.Sent = Math.Min(taken, o.Goods.Count); o.Ms = now;
            Give(o, now);
            Note(TradeNote.Accepted, o, o.Sent);
        }

        void Give(Out o, long now) { o.SentMs = now; Send.Add((o.To, "give " + GoodsCatalog.Hex(o.Id) + " " + o.Sent.ToString(CultureInfo.InvariantCulture))); }

        void HearGot(byte from, uint id, int took, ITradeGame game)
        {
            if (!_out.TryGetValue(id, out var o) || o.To != from || o.State != OutState.Sent) return;   // late repeat: settled already
            _out.Remove(id);
            took = Math.Max(0, Math.Min(took, o.Sent));
            if (took > 0) Note(TradeNote.Delivered, o, took);
            if (o.Sent - took > 0) Back(o, o.Sent - took, "their game took " + took, game);
        }

        void HearGive(byte from, uint id, int n, long now, ITradeGame game)
        {
            string hid = GoodsCatalog.Hex(id);
            if (!_in.TryGetValue(InKey(from, id), out var i) || i.State == InState.Pending || i.State == InState.Declined || i.State == InState.Closed)
            {
                Reply(from, "got " + hid + " 0");   // never accepted (or forgotten): nothing added, they keep theirs
                if (i != null && i.State == InState.Pending) { i.State = InState.Closed; Events.Add(new TradeEvent { Note = TradeNote.Withdrawn, Who = from, Id = id, Goods = i.Goods, Why = "sent before we answered" }); }
                return;
            }
            if (i.State == InState.Accepted)
            {
                int want = Math.Max(0, Math.Min(n, i.Goods.Count));
                i.Added = want > 0 ? Math.Max(0, Math.Min(want, game.Put(i.Goods.With(want)))) : 0;
                i.State = InState.Received; i.Ms = now;
                Events.Add(new TradeEvent { Note = TradeNote.Received, Who = from, Id = id, Goods = i.Goods.With(i.Added), Why = want > i.Added ? "only " + i.Added + " of " + want + " fitted" : null });
            }
            Reply(from, "got " + hid + " " + i.Added.ToString(CultureInfo.InvariantCulture));   // a repeat give: the same answer, nothing added
        }

        /// <summary>Every tick: resends, offers nobody answered, goods in escrow nobody took (back to us). present: in the roster.</summary>
        public void Tick(long now, Func<byte, bool> present, ITradeGame game)
        {
            foreach (var o in _out.Values.ToList())
            {
                if (o.State == OutState.Offered)
                {
                    if (now - o.Ms >= AnswerMs || !present(o.To))
                    {
                        _out.Remove(o.Id);
                        if (present(o.To)) Send.Add((o.To, "cancel " + GoodsCatalog.Hex(o.Id)));
                        Note(TradeNote.Expired, o, o.Goods.Count);
                    }
                    continue;
                }
                if (now - o.Ms >= DeliverMs || !present(o.To)) { _out.Remove(o.Id); Back(o, o.Sent, present(o.To) ? "no answer" : "they left", game); continue; }
                if (now - o.SentMs >= ResendMs) Give(o, now);
            }
            foreach (var kv in _in.ToList())
            {
                var i = kv.Value;
                if (i.State == InState.Pending && (now - i.Ms >= AnswerMs || !present(i.From)))
                {
                    i.State = InState.Declined; i.Ms = now;
                    if (present(i.From)) Reply(i.From, "no " + GoodsCatalog.Hex(i.Id));
                    Events.Add(new TradeEvent { Note = TradeNote.Missed, Who = i.From, Id = i.Id, Goods = i.Goods });
                }
                else if (i.State == InState.Accepted)
                {
                    // Our yes again until the goods come; after that a late give is answered with 0 (they keep theirs).
                    if (now - i.Ms >= AnswerMs) i.State = InState.Closed;
                    else if (now - i.SentMs >= ResendMs) { i.SentMs = now; Reply(i.From, "yes " + GoodsCatalog.Hex(i.Id)); }
                }
                else if (now - i.Ms >= ForgetMs) _in.Remove(kv.Key);
            }
        }

        /// <summary>The session is over: offers are off, goods in escrow come back to us, what we heard is forgotten.</summary>
        public void Clear(ITradeGame game)
        {
            foreach (var o in _out.Values.ToList()) if (o.State == OutState.Sent) Back(o, o.Sent, "the session ended", game);
            _out.Clear(); _in.Clear(); _rate.Clear();
        }

        void Back(Out o, int n, string why, ITradeGame game)
        {
            if (n <= 0) return;
            game.Return(o.Goods.With(n));
            Events.Add(new TradeEvent { Note = TradeNote.Refunded, Who = o.To, Id = o.Id, Goods = o.Goods.With(n), Why = why });
        }

        void Note(TradeNote note, Out o, int n) => Events.Add(new TradeEvent { Note = note, Who = o.To, Id = o.Id, Goods = o.Goods.With(n) });
        void Reply(byte to, string text) => Send.Add((to, text));
        static long InKey(byte from, uint id) => ((long)from << 32) | id;
    }
}
