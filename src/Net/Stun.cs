// Joining without port forwarding (2 Dec 2026): STUN (RFC 8489) tells a game the public address its UDP socket has on
// the internet, and TURN (RFC 8656) relays a joiner's packets through Cloudflare when the two routers can't be punched
// through. Only what the mod needs: Binding, Allocate/Refresh with long-term credentials, CreatePermission,
// ChannelBind, Send/Data indications and ChannelData. Everything goes over the game's own socket: the caller sends
// what this builds and hands back what arrives from the STUN/TURN server.
using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace RDR2Coop.Net
{
    public static class Stun
    {
        public const uint Cookie = 0x2112A442;
        public const ushort Binding = 0x0001, Allocate = 0x0003, Refresh = 0x0004, SendInd = 0x0016, DataInd = 0x0017,
            CreatePermission = 0x0008, ChannelBind = 0x0009;
        public const ushort Success = 0x0100, Error = 0x0110;   // added to a method: its success / error response
        public const ushort AMappedAddress = 0x0001, AUsername = 0x0006, AIntegrity = 0x0008, AErrorCode = 0x0009,
            AChannel = 0x000C, ALifetime = 0x000D, AXorPeer = 0x0012, AData = 0x0013, ARealm = 0x0014, ANonce = 0x0015,
            AXorRelayed = 0x0016, ATransport = 0x0019, AXorMapped = 0x0020;

        public sealed class Message
        {
            public ushort Type;
            public byte[] Id = new byte[12];
            public readonly List<KeyValuePair<ushort, byte[]>> Attrs = new List<KeyValuePair<ushort, byte[]>>();
            public byte[] Get(ushort t) { foreach (var a in Attrs) if (a.Key == t) return a.Value; return null; }
            public Message Add(ushort t, byte[] v) { Attrs.Add(new KeyValuePair<ushort, byte[]>(t, v)); return this; }
            public int ErrorCode { get { var e = Get(AErrorCode); return e != null && e.Length >= 4 ? (e[2] & 7) * 100 + e[3] : 0; } }
        }

        static readonly RandomNumberGenerator Rng = RandomNumberGenerator.Create();
        public static byte[] NewId() { var b = new byte[12]; lock (Rng) Rng.GetBytes(b); return b; }

        // A STUN message, not game traffic or ChannelData: top two bits zero and the magic cookie in place.
        public static bool IsStun(byte[] d, int len) =>
            len >= 20 && (d[0] & 0xC0) == 0 && d[4] == 0x21 && d[5] == 0x12 && d[6] == 0xA4 && d[7] == 0x42;

        public static bool IsChannelData(byte[] d, int len) => len >= 4 && d[0] >= 0x40 && d[0] <= 0x4F;

        // The message's bytes; with key, MESSAGE-INTEGRITY (HMAC-SHA1 over the message up to it) goes last.
        public static byte[] Encode(Message m, byte[] key = null)
        {
            var body = new List<byte>();
            foreach (var a in m.Attrs) Attr(body, a.Key, a.Value);
            var head = new byte[20];
            Put16(head, 0, m.Type);
            Put32(head, 4, Cookie);
            Buffer.BlockCopy(m.Id, 0, head, 8, 12);
            if (key == null) { Put16(head, 2, (ushort)body.Count); return Concat(head, body.ToArray()); }
            Put16(head, 2, (ushort)(body.Count + 24));   // the length counts the integrity attribute
            byte[] mac;
            using (var h = new HMACSHA1(key)) mac = h.ComputeHash(Concat(head, body.ToArray()));
            Attr(body, AIntegrity, mac);
            return Concat(head, body.ToArray());
        }

        public static Message Decode(byte[] d, int len)
        {
            if (!IsStun(d, len)) return null;
            int n = (d[2] << 8) | d[3];
            if (20 + n > len || (n & 3) != 0) return null;
            var m = new Message { Type = (ushort)((d[0] << 8) | d[1]) };
            Buffer.BlockCopy(d, 8, m.Id, 0, 12);
            for (int i = 20; i + 4 <= 20 + n;)
            {
                int t = (d[i] << 8) | d[i + 1], l = (d[i + 2] << 8) | d[i + 3];
                if (i + 4 + l > 20 + n) return null;
                var v = new byte[l];
                Buffer.BlockCopy(d, i + 4, v, 0, l);
                m.Add((ushort)t, v);
                i += 4 + ((l + 3) & ~3);
            }
            return m;
        }

        // The long-term credential key: MD5(username:realm:password).
        public static byte[] Key(string user, string realm, string pass)
        {
            using (var md5 = MD5.Create()) return md5.ComputeHash(Encoding.UTF8.GetBytes(user + ":" + realm + ":" + pass));
        }

        public static byte[] XorAddress(IPEndPoint ep)
        {
            var ip = ep.Address.GetAddressBytes();
            if (ip.Length != 4) throw new ArgumentException("IPv4 only");
            var v = new byte[8];
            v[1] = 1;
            Put16(v, 2, (ushort)(ep.Port ^ (Cookie >> 16)));
            for (int i = 0; i < 4; i++) v[4 + i] = (byte)(ip[i] ^ (Cookie >> (24 - 8 * i)));
            return v;
        }

        public static IPEndPoint ReadXorAddress(byte[] v)
        {
            if (v == null || v.Length < 8 || v[1] != 1) return null;   // IPv4 only
            int port = ((v[2] << 8) | v[3]) ^ (int)(Cookie >> 16);
            var ip = new byte[4];
            for (int i = 0; i < 4; i++) ip[i] = (byte)(v[4 + i] ^ (Cookie >> (24 - 8 * i)));
            return new IPEndPoint(new IPAddress(ip), port);
        }

        public static byte[] ChannelData(ushort channel, byte[] data, int len)
        {
            var b = new byte[4 + len];
            Put16(b, 0, channel);
            Put16(b, 2, (ushort)len);
            Buffer.BlockCopy(data, 0, b, 4, len);
            return b;
        }

        public static byte[] U32(uint v) { var b = new byte[4]; Put32(b, 0, v); return b; }

        static void Attr(List<byte> body, ushort t, byte[] v)
        {
            body.Add((byte)(t >> 8)); body.Add((byte)t); body.Add((byte)(v.Length >> 8)); body.Add((byte)v.Length);
            body.AddRange(v);
            while ((body.Count & 3) != 0) body.Add(0);
        }
        static void Put16(byte[] b, int at, ushort v) { b[at] = (byte)(v >> 8); b[at + 1] = (byte)v; }
        static void Put32(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
        static byte[] Concat(byte[] a, byte[] b) { var c = new byte[a.Length + b.Length]; Buffer.BlockCopy(a, 0, c, 0, a.Length); Buffer.BlockCopy(b, 0, c, a.Length, b.Length); return c; }
    }

    // A TURN allocation for one peer (the host), driven by the caller's socket: Start, then feed Handle with every
    // datagram from the TURN server and call Tick now and then; Wrap gives what to send to reach the peer.
    // Thread-safe (the receive thread handles, the game thread wraps).
    public sealed class TurnClient
    {
        const int RetryMs = 600, Tries = 6, RefreshMs = 240_000, PermitMs = 200_000, ChannelMs = 400_000;
        public const ushort Channel = 0x4000;

        readonly Action<byte[]> _send;
        readonly Action<string> _log;
        readonly string _user, _pass;
        readonly object _lock = new object();
        readonly Dictionary<string, (Stun.Message m, bool auth, long at, int tries)> _pending = new Dictionary<string, (Stun.Message, bool, long, int)>();
        string _realm, _nonce;
        byte[] _key;
        long _refreshAt, _permitAt, _channelAt;
        bool _bound;

        public IPEndPoint Relayed { get; private set; }   // the address the host sends to, to reach us
        public IPEndPoint Mapped { get; private set; }    // our own public address, as the TURN server sees it
        public IPEndPoint Peer { get; private set; }      // the host, once its first packet came through
        public IPAddress PeerIp { get; private set; }     // who may send to us (a permission is per address)
        public bool Ready => Relayed != null;
        public string Failed { get; private set; }

        public TurnClient(string user, string pass, Action<byte[]> send, Action<string> log)
        {
            _user = user; _pass = pass; _send = send; _log = log ?? (s => { });
        }

        public void Start(long now) => Request(new Stun.Message { Type = Stun.Allocate, Id = Stun.NewId() }.Add(Stun.ATransport, new byte[] { 17, 0, 0, 0 }), false, now);

        public void Permit(IPAddress ip, long now)
        {
            lock (_lock) PeerIp = ip;
            SendPermission(now);
        }

        void SendPermission(long now) =>
            Request(new Stun.Message { Type = Stun.CreatePermission, Id = Stun.NewId() }.Add(Stun.AXorPeer, Stun.XorAddress(new IPEndPoint(PeerIp, 9))), true, now);

        void SendChannel(long now) =>
            Request(new Stun.Message { Type = Stun.ChannelBind, Id = Stun.NewId() }
                .Add(Stun.AChannel, new byte[] { Channel >> 8, Channel & 0xFF, 0, 0 }).Add(Stun.AXorPeer, Stun.XorAddress(Peer)), true, now);

        void Request(Stun.Message m, bool auth, long now)
        {
            lock (_lock)
            {
                if (auth && _key == null) return;
                _pending[Convert.ToBase64String(m.Id)] = (m, auth, now, 1);
                Transmit(m, auth);
            }
        }

        void Transmit(Stun.Message m, bool auth)
        {
            if (auth || _key != null)
            {
                m.Attrs.RemoveAll(a => a.Key == Stun.AUsername || a.Key == Stun.ARealm || a.Key == Stun.ANonce);
                m.Add(Stun.AUsername, Encoding.UTF8.GetBytes(_user)).Add(Stun.ARealm, Encoding.UTF8.GetBytes(_realm)).Add(Stun.ANonce, Encoding.UTF8.GetBytes(_nonce));
                _send(Stun.Encode(m, _key));
            }
            else _send(Stun.Encode(m));
        }

        // What to send to the TURN server so the peer gets data: ChannelData once bound, else a Send indication.
        public byte[] Wrap(byte[] data, int len, IPEndPoint peer)
        {
            lock (_lock)
            {
                if (_bound && peer.Equals(Peer)) return Stun.ChannelData(Channel, data, len);
                var payload = new byte[len];
                Buffer.BlockCopy(data, 0, payload, 0, len);
                return Stun.Encode(new Stun.Message { Type = Stun.SendInd, Id = Stun.NewId() }.Add(Stun.AXorPeer, Stun.XorAddress(peer)).Add(Stun.AData, payload));
            }
        }

        // A datagram from the TURN server: true with payload/from when it carried the peer's data.
        public bool Handle(byte[] d, int len, long now, out byte[] payload, out IPEndPoint from)
        {
            payload = null; from = null;
            if (Stun.IsChannelData(d, len))
            {
                int n = (d[2] << 8) | d[3];
                lock (_lock) { if (!_bound || 4 + n > len) return false; from = Peer; }
                payload = new byte[n];
                Buffer.BlockCopy(d, 4, payload, 0, n);
                return true;
            }
            var m = Stun.Decode(d, len);
            if (m == null) return false;
            if (m.Type == Stun.DataInd)
            {
                from = Stun.ReadXorAddress(m.Get(Stun.AXorPeer));
                payload = m.Get(Stun.AData);
                if (from == null || payload == null) return false;
                lock (_lock)
                    if (Peer == null && PeerIp != null && from.Address.Equals(PeerIp))
                    {
                        Peer = from;   // the host's address as its router maps it towards the relay
                        _log($"relay: the host's packets come from {from}; binding a channel");
                        SendChannel(now);
                    }
                return true;
            }
            lock (_lock)
            {
                var id = Convert.ToBase64String(m.Id);
                if (!_pending.TryGetValue(id, out var p)) return false;
                _pending.Remove(id);
                int method = m.Type & ~0x0110;
                if ((m.Type & 0x0110) == Stun.Error)
                {
                    int code = m.ErrorCode;
                    var nonce = m.Get(Stun.ANonce);
                    if ((code == 401 && _key == null || code == 438) && nonce != null)
                    {
                        if (code == 401) { _realm = Encoding.UTF8.GetString(m.Get(Stun.ARealm) ?? new byte[0]); _key = Stun.Key(_user, _realm, _pass); }
                        _nonce = Encoding.UTF8.GetString(nonce);
                        var again = new Stun.Message { Type = p.m.Type, Id = Stun.NewId() };
                        foreach (var a in p.m.Attrs) again.Add(a.Key, a.Value);
                        _pending[Convert.ToBase64String(again.Id)] = (again, true, now, 1);
                        Transmit(again, true);
                        return true;
                    }
                    Failed = $"the relay refused {Name(method)}: error {code}";
                    _log("relay: " + Failed);
                    return true;
                }
                if (method == Stun.Allocate)
                {
                    Relayed = Stun.ReadXorAddress(m.Get(Stun.AXorRelayed));
                    Mapped = Stun.ReadXorAddress(m.Get(Stun.AXorMapped));
                    _refreshAt = now + RefreshMs;
                    _log($"relay: allocated {Relayed} (our public address {Mapped})");
                    if (Relayed == null) Failed = "the relay gave no address";
                }
                else if (method == Stun.CreatePermission) { _permitAt = now + PermitMs; _log($"relay: {PeerIp} may send to us"); }
                else if (method == Stun.ChannelBind) { _bound = true; _channelAt = now + ChannelMs; _log("relay: channel bound"); }
                else if (method == Stun.Refresh) _refreshAt = now + RefreshMs;
                return true;
            }
        }

        // Retransmits and refreshes; call every few hundred ms.
        public void Tick(long now)
        {
            lock (_lock)
            {
                foreach (var kv in new List<KeyValuePair<string, (Stun.Message m, bool auth, long at, int tries)>>(_pending))
                {
                    var p = kv.Value;
                    if (now - p.at < RetryMs * p.tries) continue;
                    if (p.tries >= Tries) { _pending.Remove(kv.Key); Failed = $"the relay didn't answer {Name(p.m.Type)}"; _log("relay: " + Failed); continue; }
                    _pending[kv.Key] = (p.m, p.auth, now, p.tries + 1);
                    Transmit(p.m, p.auth);
                }
                if (Relayed == null) return;
                if (now >= _refreshAt) { _refreshAt = now + RefreshMs; Request(new Stun.Message { Type = Stun.Refresh, Id = Stun.NewId() }.Add(Stun.ALifetime, Stun.U32(600)), true, now); }
                if (PeerIp != null && _permitAt > 0 && now >= _permitAt) { _permitAt = now + PermitMs; SendPermission(now); }
                if (_bound && now >= _channelAt) { _channelAt = now + ChannelMs; SendChannel(now); }
            }
        }

        // Let the allocation go (lifetime 0).
        public void Release(long now)
        {
            lock (_lock) if (_key != null && Relayed != null) Transmit(new Stun.Message { Type = Stun.Refresh, Id = Stun.NewId() }.Add(Stun.ALifetime, Stun.U32(0)), true);
        }

        static string Name(int method) =>
            method == Stun.Allocate ? "the allocation" : method == Stun.CreatePermission ? "the permission" : method == Stun.ChannelBind ? "the channel" : method == Stun.Refresh ? "the refresh" : "a request";
    }
}
