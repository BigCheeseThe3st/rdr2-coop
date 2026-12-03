// The host's story gains for every guest (community build, [Gameplay] SharedRewards; the game side is
// src/Mod/SharedRewards.cs). The host's game counts what its player has of every good in the list (src/Net/Goods.cs:
// cash, shop weapons, ammo by type, satchel items, satchels) every few seconds while nothing else holds the player (no
// story mission, cutscene, table, restore, death); a count that rose since the last such count is a gain, sent to each
// guest in the mission party, who gets the same. Counts across a mission are compared from before it to after it, so
// a mission's rewards are gains; cash isn't (MissionParty already shares the money a mission pays), only cash made
// outside one. Not gains: what the mod itself moved (trades, money gifts, the mod's tables), what was spent (only rises
// count), and a jump of many goods at once (a save loaded: the count starts again).
//
// On the Trade notice (shared with trading, whose lines never start with "reward"; older builds ignore the kind),
// first word the verb:
//   reward <id> <kind> <hash> <count>   host -> guest: the host gained this (again every 3 s until answered, for 2 min)
//   rewarded <id>                       guest -> host: taken (sent again for every repeat)
// A guest takes an id from its host once, and at most a budget of each kind an hour, whatever the host sends.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RDR2Coop.Net
{
    public static class RewardWire
    {
        public static bool IsReward(string text) => text != null && text.StartsWith("reward", StringComparison.Ordinal);
    }

    /// <summary>Host: what its player gained between counts.</summary>
    public sealed class RewardTracker
    {
        public const int MaxRises = 12;   // more goods than this rising at once: a save loaded, not a reward
        Dictionary<long, int> _last;
        bool _gap;   // something held the player since the last count
        readonly Dictionary<long, int> _ignore = new Dictionary<long, int>();

        /// <summary>The mod itself moved n of these into our game (a trade, a gift back): not a gain.</summary>
        public void Ignore(GoodsKind kind, uint hash, int n)
        {
            if (n <= 0) return;
            long k = GoodsCatalog.Key(kind, hash);
            _ignore[k] = (_ignore.TryGetValue(k, out int was) ? was : 0) + n;
        }

        /// <summary>Forget the last count: the next one only starts again.</summary>
        public void Reset() { _last = null; _ignore.Clear(); _gap = false; }

        public bool Started => _last != null;

        /// <summary>The counts now (key: GoodsCatalog.Key). settled false: something holds the player, nothing counted.
        /// The gains since the last settled count, each capped at one reward's most; why is set when the count started
        /// again instead.</summary>
        public List<Goods> Scan(IDictionary<long, int> counts, bool settled, out string why)
        {
            why = null;
            var gains = new List<Goods>();
            if (!settled) { if (_last != null) _gap = true; return gains; }
            if (_last == null) { _last = new Dictionary<long, int>(counts); _ignore.Clear(); _gap = false; return gains; }
            foreach (var kv in counts)
            {
                int was = _last.TryGetValue(kv.Key, out int w) ? w : kv.Value;   // a good not counted before starts from now
                int rise = kv.Value - was;
                if (_ignore.TryGetValue(kv.Key, out int ig)) rise -= ig;
                var kind = (GoodsKind)(kv.Key >> 32);
                if (kind == GoodsKind.Money && _gap) continue;   // a mission's money: MissionParty shares it
                if (rise <= 0) continue;
                var g = new Goods(kind, (uint)(kv.Key & 0xFFFFFFFF), Math.Min(rise, GoodsCatalog.Cap(kind, false)));
                if (GoodsCatalog.Valid(g, false)) gains.Add(g);
            }
            _last = new Dictionary<long, int>(counts);
            _ignore.Clear();
            _gap = false;
            if (gains.Count > MaxRises) { why = gains.Count + " goods rose at once (a save loaded?)"; gains.Clear(); }
            return gains;
        }
    }

    /// <summary>Host: rewards on their way to each guest, sent again until answered.</summary>
    public sealed class RewardOutbox
    {
        public const int ResendMs = 3000, GiveUpMs = 120000, MaxWaiting = 64, LinesPerTick = 8;
        sealed class Out { public uint Id; public byte To; public Goods Goods; public long Ms, SentMs; }
        readonly Dictionary<uint, Out> _out = new Dictionary<uint, Out>();
        readonly Random _rng;

        public RewardOutbox(Random rng = null) { _rng = rng ?? new Random(); }

        public int Waiting => _out.Count;

        /// <summary>A gain for one guest; false when too many wait already (the oldest are kept).</summary>
        public bool Add(byte to, Goods g, long now)
        {
            if (!GoodsCatalog.Valid(g, false) || _out.Count >= MaxWaiting) return false;
            uint id;
            do id = (uint)_rng.Next(1, int.MaxValue); while (_out.ContainsKey(id));
            _out[id] = new Out { Id = id, To = to, Goods = g, Ms = now, SentMs = long.MinValue / 2 };
            return true;
        }

        /// <summary>Lines to send now. Given up (unanswered 2 min, or the guest left): dropped, listed in gaveUp.</summary>
        public List<(byte to, string text)> Due(long now, Func<byte, bool> present, List<(byte to, Goods g)> gaveUp = null)
        {
            var lines = new List<(byte, string)>();
            foreach (var o in _out.Values.OrderBy(o => o.Ms).ToList())
            {
                if (now - o.Ms >= GiveUpMs || !present(o.To)) { _out.Remove(o.Id); gaveUp?.Add((o.To, o.Goods)); continue; }
                if (now - o.SentMs < ResendMs || lines.Count >= LinesPerTick) continue;
                o.SentMs = now;
                lines.Add((o.To, "reward " + GoodsCatalog.Hex(o.Id) + " " + GoodsCatalog.GoodsText(o.Goods)));
            }
            return lines;
        }

        /// <summary>A rewarded line: that one is settled. The goods, or null when it isn't ours to settle.</summary>
        public Goods? Hear(byte from, string text)
        {
            var f = (text ?? "").Split(' ');
            if (f.Length != 2 || f[0] != "rewarded" || !GoodsCatalog.ParseHex(f[1], out uint id)) return null;
            if (!_out.TryGetValue(id, out var o) || o.To != from) return null;
            _out.Remove(id);
            return o.Goods;
        }

        public void Clear() => _out.Clear();
    }

    /// <summary>Guest: the host's rewards, each once, within an hourly budget per kind.</summary>
    public sealed class RewardInbox
    {
        public const int HourMs = 3600000, PerSecond = 10;
        // An hour's most of each, whatever the host sends: a story pays far less (a hostile or broken host can't flood us).
        public static int Budget(GoodsKind k)
        {
            switch (k)
            {
                case GoodsKind.Money: return 5_000_00;
                case GoodsKind.Weapon: return 20;
                case GoodsKind.Ammo: return 2000;
                case GoodsKind.Item: return 300;
                case GoodsKind.Satchel: return 7;
                default: return 0;
            }
        }

        readonly Dictionary<long, long> _seen = new Dictionary<long, long>();   // (host << 32) | id -> when
        readonly List<(long ms, GoodsKind kind, int n)> _taken = new List<(long, GoodsKind, int)>();
        (long since, int n) _rate;

        /// <summary>A reward line. reply (when not null) goes back to the sender; take is the goods to add now (null:
        /// none: a repeat, not from our host, over the budget: why says which).</summary>
        public (string reply, Goods? take, string why) Hear(byte from, byte host, string text, long now)
        {
            if (from != host) return (null, null, "not from the host");
            _rate = now - _rate.since < 1000 ? (_rate.since, _rate.n + 1) : (now, 1);
            if (_rate.n > PerSecond) return (null, null, "too many at once");
            var f = (text ?? "").Split(' ');
            if (f.Length != 5 || f[0] != "reward" || !GoodsCatalog.ParseHex(f[1], out uint id) || id == 0) return (null, null, "not a reward line");
            if (!GoodsCatalog.ParseGoods(f, 2, false, out var g)) return ("rewarded " + f[1], null, "not something shared");   // answered, so it isn't sent again
            foreach (var old in _seen.Where(kv => now - kv.Value >= HourMs).Select(kv => kv.Key).ToList()) _seen.Remove(old);
            long key = ((long)from << 32) | id;
            string reply = "rewarded " + GoodsCatalog.Hex(id);
            if (_seen.ContainsKey(key)) return (reply, null, "a repeat");
            _seen[key] = now;
            _taken.RemoveAll(t => now - t.ms >= HourMs);
            int used = _taken.Where(t => t.kind == g.Kind).Sum(t => t.n), left = Budget(g.Kind) - used;
            if (left <= 0) return (reply, null, "this hour's most of that kind reached");
            if (g.Count > left) g = g.With(left);
            _taken.Add((now, g.Kind, g.Count));
            return (reply, g, null);
        }

        public void Clear() { _seen.Clear(); _taken.Clear(); _rate = (0, 0); }
    }
}
