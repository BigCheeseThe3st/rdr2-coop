// One game's link to the relay server (server/relay.py). Receiving happens on
// a background thread; everything else (joining, keepalive, timeouts, events)
// runs when the game calls Poll() from its tick, so game code never sees
// other threads. The one exception: while the tick is stalled (pause menu,
// alt-tab, loading screen: ScriptHookRDR2DotNet doesn't tick then) the
// receiver thread sends the keepalive Hello itself, so the server never times
// a living game out, and it drops the packets that would be stale anyway; it
// also sends the pause notice the tick left ready (StallNotice).
// That thread may only touch sockets, Protocol bytes, Environment.TickCount
// and this class's locked fields: never natives, Game.*, Say, events or Drop
// (a native from a foreign thread deadlocks or aborts the script).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace RDR2Coop.Net
{
    public enum LinkState { Connecting, Connected, Closed }

    public sealed class ServerLink : IDisposable
    {
        public const int DefaultPort = 27460;
        public const int TimeoutMs = 5000;
        const int HelloEveryMs = 1000;      // while joining
        const int KeepaliveEveryMs = 2000;  // once in: the server answers with Welcome
        const int StallMs = 1000;           // no Poll for this long: the game isn't ticking

        public LinkState State { get; private set; } = LinkState.Connecting;
        public string Name { get; }
        public string Build { get; set; } = "";   // the mod version and build, told to the server at login (its join log)
        public byte MyId { get; private set; }
        public byte HostId { get; private set; }
        public bool IAmHost => MyId != 0 && MyId == HostId;
        public List<RosterEntry> Roster { get; private set; } = new List<RosterEntry>();
        public int LocalPort => ((IPEndPoint)_udp.Client.LocalEndPoint).Port;

        public event Action Joined;
        public event Action<string> Disconnected;
        public event Action RosterChanged;
        public event Action<byte, PlayerState, long> StateReceived;
        public event Action<byte, WorldSnapshot, long> WorldReceived;
        public event Action<byte, Hit> HitReceived;
        public event Action<byte, PartyMsg> PartyReceived;
        public event Action<byte, Appearance> AppearanceReceived;
        public event Action<byte, List<Objective>> ObjectivesReceived;
        public event Action<byte, GuestAction> ActionReceived;
        public event Action<byte, NoticeMsg> NoticeReceived;
        public event Action<byte, ushort, Appearance> EntityLookReceived;

        readonly UdpClient _udp;
        volatile IPEndPoint _server;   // the host; moves to its real address (or the relay's view of it) when the rendezvous finds it
        volatile bool _heard;          // anything from the server yet
        volatile IPEndPoint _stunEp, _turnEp;
        volatile TurnClient _turn;     // set: everything goes through the Cloudflare relay
        public string Route { get; private set; } = "direct";
        public static bool ForceRelay;   // [Testing] JoinVia=relay: straight to the relay (tests, and players whose direct way misbehaves)
        readonly string _password;
        readonly bool _preferHost;
        readonly ConcurrentQueue<(IPEndPoint from, byte[] data)> _inbox = new ConcurrentQueue<(IPEndPoint, byte[])>();
        readonly Thread _receiver;
        volatile bool _running = true;
        long _lastHeardMs, _connectedMs;
        // One Hello clock for both threads: two Hellos less than a second apart would
        // leave two challenges open, and the Auth to the first is "wrong password".
        readonly object _helloLock = new object();
        int _lastHelloTick = Environment.TickCount - HelloEveryMs;
        volatile int _lastPollTick = Environment.TickCount;
        uint _hitSeq;
        readonly HashSet<(byte, uint)> _seenHits = new HashSet<(byte, uint)>();
        readonly Queue<(byte, uint)> _seenOrder = new Queue<(byte, uint)>();
        readonly WorldAssembler _assembler = new WorldAssembler();

        public ServerLink(string name, bool preferHost, string password, string serverHost, int port = DefaultPort, string rendezvous = null, Action<string> log = null)
        {
            Name = name ?? "";
            _preferHost = preferHost;
            _password = password ?? "";
            var all = Dns.GetHostAddresses(serverHost);
            var ip = Array.Find(all, a => a.AddressFamily == AddressFamily.InterNetwork) ?? all[0];
            _server = new IPEndPoint(ip, port);
            _udp = new UdpClient(0, ip.AddressFamily) { Client = { ReceiveTimeout = 1000 } };   // the receiver wakes once a second even when nothing arrives
            IgnoreConnectionResets(_udp);
            _receiver = new Thread(ReceiveLoop) { IsBackground = true, Name = "RDR2Coop.Receive" };
            _receiver.Start();
            if (!string.IsNullOrEmpty(rendezvous) && IsPublic(ip))
                new Thread(() => Rendezvous(rendezvous.TrimEnd('/'), ip, port, log ?? (s => { }))) { IsBackground = true, Name = "RDR2Coop.Join" }.Start();
        }

        // Settings typos (Port=220044, Server=0) used to stop the whole mod at start: refuse them here, the caller falls back.
        public static bool UsablePort(int port) => port > 0 && port <= 65535;
        public static bool UsableServer(string host) =>
            !string.IsNullOrWhiteSpace(host) && !(IPAddress.TryParse(host.Trim(), out var a) && (a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)));

        static bool IsPublic(IPAddress ip)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 127 || b[0] == 0 || b[0] >= 224 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) ||
                     (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] < 128));
        }

        // Joining without port forwarding (2 Dec 2026; the host's half is HostRendezvous): learn our public address,
        // ask the room list to have the host open its router to us, go to the host's real address; if nothing answers
        // in a few seconds, go through a Cloudflare TURN relay. A host that isn't waiting (an older version, a dedicated
        // server) gets the plain join, as before.
        void Rendezvous(string list, IPAddress ip, int port, Action<string> log)
        {
            try
            {
                var started = Environment.TickCount;
                _stunEp = new IPEndPoint(Array.Find(Dns.GetHostAddresses(HostRendezvous.StunHost), a => a.AddressFamily == AddressFamily.InterNetwork), HostRendezvous.StunPort);
                for (int i = 0; i < 8 && _mapped == null && _running; i++) { Raw(Stun.Encode(new Stun.Message { Type = Stun.Binding, Id = Stun.NewId() }), _stunEp); Thread.Sleep(250); }
                if (_mapped == null) { log("join: no answer from the STUN server: plain join"); return; }
                if (_heard && !ForceRelay) { log($"join: the host answered directly ({_server})"); return; }
                string reply = PostJson(list + "/v1/join", "{\"ip\":\"" + ip + "\",\"port\":" + port + ",\"me\":\"" + _mapped + "\"}", out int status);
                if (status != 200) { log($"join: the room list has no line to {ip}:{port} ({status}: {RoomList.ErrorText(reply)}): plain join"); return; }
                var host = Field(reply, "host");
                var lan = Field(reply, "lan");
                var to = Endpoint(lan) ?? Endpoint(host);
                if (to == null) { log("join: odd answer from the room list: " + reply); return; }
                if (!ForceRelay)
                {
                    if (!_heard) { _server = to; Route = lan != null ? "same network" : "direct (punched)"; }
                    log($"join: our address {_mapped}, the host's {host}{(lan != null ? ", same network: " + lan : "")}; going to {to}");
                    for (int i = 0; i < 16 && !_heard && _running; i++) Thread.Sleep(250);
                    if (_heard || !_running) { log($"join: {Route}, {unchecked(Environment.TickCount - started)} ms"); return; }
                }

                log("join: no answer through the routers: trying the relay");
                string creds = PostJson(list + "/v1/turn", "{}", out status);
                if (status != 200) { log($"join: no relay ({status}: {RoomList.ErrorText(creds)})"); return; }
                var hp = System.Text.RegularExpressions.Regex.Match(creds, "turn:([^:\"?]+):(\\d+)");
                if (!hp.Success) { log("join: the relay's address is missing"); return; }
                var turnIp = Array.Find(Dns.GetHostAddresses(hp.Groups[1].Value), a => a.AddressFamily == AddressFamily.InterNetwork);
                _turnEp = new IPEndPoint(turnIp, int.Parse(hp.Groups[2].Value));
                var hostEp = Endpoint(host);
                var turn = new TurnClient(Field(creds, "username"), Field(creds, "credential"), d => Raw(d, _turnEp), log);
                _turnReady = turn;
                turn.Start(Environment.TickCount);
                for (int i = 0; i < 40 && !turn.Ready && turn.Failed == null && _running; i++) { Thread.Sleep(150); turn.Tick(Environment.TickCount); }
                if (!turn.Ready) { log("join: the relay didn't give us an address: " + (turn.Failed ?? "no answer")); return; }
                turn.Permit(hostEp.Address, Environment.TickCount);
                _server = hostEp;
                _turn = turn;   // from here every packet goes through the relay
                Route = "relay";
                reply = PostJson(list + "/v1/join", "{\"ip\":\"" + ip + "\",\"port\":" + port + ",\"me\":\"" + turn.Relayed + "\"}", out status);
                log($"join: through the relay {turn.Relayed}, the host asked to send there ({status})");
                while (_running)   // keep the allocation, the permission and the channel alive; follow the host's real address
                {
                    Thread.Sleep(250);
                    turn.Tick(Environment.TickCount);
                    if (turn.Peer != null && !turn.Peer.Equals(_server)) { _server = turn.Peer; log($"join: the host comes through the relay from {turn.Peer}"); }
                    if (turn.Failed != null && !_heard) { log("join: relay failed: " + turn.Failed); return; }
                }
                turn.Release(Environment.TickCount);
            }
            catch (Exception e) { log("join: " + RoomList.Why(e) + ": plain join"); }
        }

        volatile IPEndPoint _mapped;
        volatile TurnClient _turnReady;   // the relay while it's being set up (its answers come in before _turn is set)

        static IPEndPoint Endpoint(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", "^(\\d{1,3}(?:\\.\\d{1,3}){3}):(\\d{1,5})$");
            return m.Success && IPAddress.TryParse(m.Groups[1].Value, out var a) && int.TryParse(m.Groups[2].Value, out var p) && p > 0 && p < 65536 ? new IPEndPoint(a, p) : null;
        }

        static string Field(string json, string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json ?? "", "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string PostJson(string url, string body, out int status)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = req.ReadWriteTimeout = 6000;
            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var r = new System.IO.StreamReader(resp.GetResponseStream())) { status = (int)resp.StatusCode; return r.ReadToEnd(); }
            }
            catch (WebException e) when (e.Response is HttpWebResponse hr)
            {
                status = (int)hr.StatusCode;
                using (var r = new System.IO.StreamReader(hr.GetResponseStream())) return r.ReadToEnd();
            }
        }

        void Raw(byte[] data, IPEndPoint to)
        {
            try { _udp.Send(data, data.Length, to); }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        // Call once per game tick with a steady millisecond clock.
        public void Poll(long nowMs)
        {
            if (State == LinkState.Closed) return;
            _lastPollTick = Environment.TickCount;

            while (_inbox.TryDequeue(out var msg))
                if (msg.from.Equals(_server)) { _heard = true; Handle(msg.data, nowMs); }

            HelloIfDue(State == LinkState.Connected ? KeepaliveEveryMs : HelloEveryMs);

            if (State == LinkState.Connected && nowMs - _lastHeardMs > TimeoutMs)
                Drop("server not answering", nowMs);
        }

        void HelloIfDue(int everyMs)
        {
            lock (_helloLock)
            {
                if (unchecked(Environment.TickCount - _lastHelloTick) < everyMs) return;
                _lastHelloTick = Environment.TickCount;
            }
            Send(Protocol.Hello(Name, _preferHost, Build));
        }

        bool Stalled => unchecked(Environment.TickCount - _lastPollTick) > StallMs;

        // The shared pause (src/Mod/SlowMo.cs): the pause menu stops our tick, so the tick can't keep saying "paused"
        // (every second, or partners play on after 3 s). The tick leaves the notice here (null: say nothing, e.g. on a
        // loading screen) and the receiver sends it while the tick is stopped, every StallNoticeEveryMs from
        // StallNoticeMs in; once back, the tick hears from TakeStallSaid that it was said, and says "running" itself.
        public volatile byte[] StallNotice;
        public const int StallNoticeMs = 1500, StallNoticeEveryMs = 1000;
        volatile bool _stallSaid;
        int _stallSaidTick;

        internal static bool StallNoticeDue(int sincePoll, bool said, int sinceSaid) =>
            sincePoll > StallNoticeMs && (!said || sinceSaid >= StallNoticeEveryMs);

        public bool TakeStallSaid()
        {
            if (!_stallSaid) return false;
            _stallSaid = false;
            return true;
        }

        void SayStall()
        {
            var notice = StallNotice;
            if (notice == null || !StallNoticeDue(unchecked(Environment.TickCount - _lastPollTick), _stallSaid, unchecked(Environment.TickCount - _stallSaidTick))) return;
            _stallSaidTick = Environment.TickCount;
            _stallSaid = true;
            Send(notice);
        }

        // What the receiver keeps while the tick is stalled: positions, snapshots and
        // challenges are stale by the time the game is back (and a minute of them is
        // thousands of packets), and so are hits on us (the game was frozen: it took
        // none). Hits on our NPCs and actions (a hogtie, which the follower never
        // resends) are few and wait for the first tick back, like Welcome, Roster,
        // Reject, Notice and the rest. A packet too short to have a type is left for
        // Handle to reject.
        internal static bool KeepWhileStalled(byte[] d)
        {
            if (d.Length < 5) return true;
            switch ((PacketType)d[4])
            {
                case PacketType.State: case PacketType.World: case PacketType.Challenge: return false;
                case PacketType.Hit: return d.Length >= 13 && (d[11] | d[12]) != 0;   // EntityId after magic, type, from, to, seq: 0 = us
                default: return true;
            }
        }

        public void SendState(PlayerState s) { if (State == LinkState.Connected) Send(Protocol.State(s)); }

        public void SendWorld(WorldSnapshot w)
        {
            if (State != LinkState.Connected) return;
            foreach (var packet in Protocol.World(w)) Send(packet);
        }

        // Hits matter more than positions: send each one twice, the receiver
        // drops the repeat by (sender, sequence).
        public void SendHit(byte to, ushort entityId, short damage, int bone, uint weapon = 0)
        {
            if (State != LinkState.Connected || to == 0 || to == MyId) return;
            var data = Protocol.HitPacket(new Hit { Seq = ++_hitSeq, EntityId = entityId, Damage = damage, Bone = bone, Weapon = weapon }, to);
            Send(data);
            Send(data);
        }

        public void SendParty(PartyMsg m) { if (State == LinkState.Connected) Send(Protocol.PartyPacket(m)); }

        public void SendAppearance(Appearance a) { if (State == LinkState.Connected) Send(Protocol.AppearancePacket(a)); }

        public void SendEntityLook(ushort id, Appearance a) { if (State == LinkState.Connected) Send(Protocol.EntityLookPacket(id, a)); }

        public void SendObjectives(List<Objective> o) { if (State == LinkState.Connected) Send(Protocol.ObjectivesPacket(o)); }

        public void SendNotice(byte to, NoticeKind kind, string text)
        {
            if (State == LinkState.Connected && to != MyId) Send(Protocol.NoticePacket(new NoticeMsg { Kind = kind, Text = text }, to));
        }

        // Like hits: twice, deduplicated by (sender, sequence) on arrival.
        // Extra is kind-specific payload (e.g. a migration grant carries the
        // new owner's entity id so the owner can bind its mirror).
        public void SendAction(byte to, ActionKind kind, ushort entityId, ushort extra = 0)
        {
            if (State != LinkState.Connected || to == 0 || to == MyId) return;
            var data = Protocol.ActionPacket(new GuestAction { Seq = ++_hitSeq, Kind = kind, EntityId = entityId, Extra = extra }, to);
            Send(data);
            Send(data);
        }

        public string NameOf(byte id) => Roster.Find(e => e.Id == id).Name ?? "?";

        void Handle(byte[] data, long nowMs)
        {
            var p = Protocol.Read(data, data.Length);
            if (p == null) return;
            _lastHeardMs = nowMs;

            switch (p.Type)
            {
                case PacketType.Challenge:
                    // The server only challenges an address it doesn't know: it dropped us (a dead
                    // link, a restart). Start again cleanly instead of rejoining with stale puppets,
                    // copies and area owner. Not in the first seconds: a late challenge from joining.
                    if (State == LinkState.Connected && nowMs - _connectedMs > TimeoutMs) Drop("the server forgot us", nowMs);
                    lock (_helloLock) _lastHelloTick = Environment.TickCount;   // this Auth answers it: no second Hello for a second
                    Send(Protocol.Auth(p.Nonce, _password));
                    return;
                case PacketType.Welcome:
                    if (p.ProtocolVersion != Protocol.Version) return;
                    bool fresh = State != LinkState.Connected || MyId != p.MyId;
                    MyId = p.MyId;
                    HostId = p.HostId;
                    if (fresh)
                    {
                        _seenHits.Clear();
                        _seenOrder.Clear();
                        State = LinkState.Connected;
                        _connectedMs = nowMs;
                        Joined?.Invoke();
                    }
                    return;
                case PacketType.Reject:
                    State = LinkState.Closed;
                    Disconnected?.Invoke("refused: " + p.Reason);
                    return;
                case PacketType.Roster:
                    foreach (var gone in Roster.Where(o => !p.Roster.Exists(n => n.Id == o.Id))) _assembler.Forget(gone.Id);
                    Roster = p.Roster;
                    var host = p.Roster.Find(e => e.Role == PlayerRole.Host);
                    HostId = host.Id;
                    RosterChanged?.Invoke();
                    return;
            }

            if (State != LinkState.Connected || p.From == 0 || p.From == MyId) return;
            if (p.Type == PacketType.State) StateReceived?.Invoke(p.From, p.State, nowMs);
            else if (p.Type == PacketType.World && _assembler.Add(p.From, p.World, out var whole)) WorldReceived?.Invoke(p.From, whole, nowMs);
            else if (p.Type == PacketType.Hit && FirstTime(p.From, p.Hit.Seq)) HitReceived?.Invoke(p.From, p.Hit);
            else if (p.Type == PacketType.Party) PartyReceived?.Invoke(p.From, p.Party);
            else if (p.Type == PacketType.Appearance) AppearanceReceived?.Invoke(p.From, p.Appearance);
            else if (p.Type == PacketType.Objectives) ObjectivesReceived?.Invoke(p.From, p.Objectives);
            else if (p.Type == PacketType.Action && FirstTime(p.From, p.Action.Seq)) ActionReceived?.Invoke(p.From, p.Action);
            else if (p.Type == PacketType.Notice) NoticeReceived?.Invoke(p.From, p.Notice);
            else if (p.Type == PacketType.EntityLook) EntityLookReceived?.Invoke(p.From, p.LookId, p.Appearance);
        }

        bool FirstTime(byte from, uint seq)
        {
            if (!_seenHits.Add((from, seq))) return false;
            _seenOrder.Enqueue((from, seq));
            if (_seenOrder.Count > 512) _seenHits.Remove(_seenOrder.Dequeue());
            return true;
        }

        void Drop(string reason, long nowMs)
        {
            State = LinkState.Connecting;
            MyId = 0;
            HostId = 0;
            Roster = new List<RosterEntry>();
            Disconnected?.Invoke(reason);
        }

        void Send(byte[] data)
        {
            var turn = _turn;
            if (turn != null) { Raw(turn.Wrap(data, data.Length, _server), _turnEp); return; }
            try { _udp.Send(data, data.Length, _server); }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        // The rendezvous' STUN answer and the relay's traffic; true when the datagram was theirs.
        bool Rendezvous(byte[] data, IPEndPoint from)
        {
            if (_stunEp != null && from.Equals(_stunEp))
            {
                var m = Stun.Decode(data, data.Length);
                if (m != null && m.Type == (Stun.Binding | Stun.Success) && _mapped == null) _mapped = Stun.ReadXorAddress(m.Get(Stun.AXorMapped));
                return true;
            }
            var turn = _turnReady;
            if (turn != null && _turnEp != null && from.Equals(_turnEp))
            {
                if (turn.Handle(data, data.Length, Environment.TickCount, out var payload, out var peer) && payload != null && peer != null)
                {
                    if (!_server.Equals(peer) && turn.Peer != null) _server = turn.Peer;
                    if (!Stalled || KeepWhileStalled(payload)) _inbox.Enqueue((peer, payload));
                }
                return true;
            }
            return false;
        }

        void ReceiveLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var from = any;
                    var data = _udp.Receive(ref from);
                    if (Rendezvous(data, from)) continue;
                    if (!Stalled || KeepWhileStalled(data)) _inbox.Enqueue((from, data));
                }
                catch (SocketException) { }   // the 1 s receive timeout, or a reset we couldn't switch off
                catch (ObjectDisposedException) { return; }
                // The game isn't ticking: keep our seat on the server from here (sockets only).
                if (State == LinkState.Connected && Stalled) { HelloIfDue(HelloEveryMs); SayStall(); }
            }
        }

        // Windows (and Wine) report an ICMP "port unreachable" as an error on
        // the next Receive; SIO_UDP_CONNRESET turns that off.
        internal static void IgnoreConnectionResets(UdpClient udp)
        {
            try { udp.Client.IOControl(unchecked((int)0x9800000C), new byte[] { 0, 0, 0, 0 }, null); }
            catch (Exception) { }
        }

        public void Dispose()
        {
            if (State == LinkState.Connected) Send(Protocol.Bye());
            State = LinkState.Closed;
            _running = false;
            _udp.Close();
        }
    }
}
