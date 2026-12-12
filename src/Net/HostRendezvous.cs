// The host's half of joining without port forwarding (2 Dec 2026). The host's server socket asks a STUN server for
// its public address every 25 s (which also keeps the router's mapping open), and the host keeps a WebSocket to the
// room list (list-server /v1/host) under that address and its room port. When a player wants in, the list sends
// {"punch": "ip:port"} here and the server socket sends a few small packets there: that opens the host's router to
// the joiner (their own address, or their Cloudflare relay address), whose Hello then gets through.
using System;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RDR2Coop.Net
{
    public sealed class HostRendezvous : IDisposable
    {
        public const string StunHost = "stun.cloudflare.com";
        public const int StunPort = 3478, StunEveryMs = 25_000;
        public static readonly byte[] PunchPacket = Encoding.ASCII.GetBytes("RDZP");   // not a game packet: the joiner drops it

        readonly string _listServer;
        readonly int _port;
        readonly Action<byte[], IPEndPoint> _send;
        readonly Action<string> _log, _tell;
        readonly ManualResetEvent _stop = new ManualResetEvent(false);
        volatile IPEndPoint _stun, _mapped;
        byte[] _stunId = new byte[12];
        int _punches;

        public IPEndPoint Mapped => _mapped;
        public string Code { get; private set; }
        public readonly string Password;   // given to the room list with our address: a join code lets a friend in without typing it   // friends type this in Direct join instead of our address (beta.38 lists)
        public bool Waiting { get; private set; }   // the list knows us: players can join without port forwarding
        public int Punches => _punches;

        public HostRendezvous(string listServer, int port, Action<byte[], IPEndPoint> send, Action<string> log, Action<string> tell = null, string password = null)
        {
            Password = password;
            _tell = tell ?? log;
            _listServer = listServer.TrimEnd('/');
            _port = port;
            _send = send;
            _log = log;
            new Thread(Run) { IsBackground = true, Name = "RDR2Coop.Rendezvous" }.Start();
        }

        // From the server socket's receive loop: true when it was the STUN answer (not for the relay).
        public bool OnDatagram(byte[] d, int len, IPEndPoint from)
        {
            var stun = _stun;
            if (stun == null || !from.Equals(stun) || !Stun.IsStun(d, len)) return false;
            var m = Stun.Decode(d, len);
            if (m == null || m.Type != (Stun.Binding | Stun.Success)) return true;
            var mapped = Stun.ReadXorAddress(m.Get(Stun.AXorMapped));
            if (mapped != null && !mapped.Equals(_mapped)) { _log($"rendezvous: our public address is {mapped} (room port {_port})"); _mapped = mapped; }
            return true;
        }

        void Run()
        {
            int wait = 5000;
            while (!_stop.WaitOne(0))
            {
                try
                {
                    _stun = new IPEndPoint(Array.Find(Dns.GetHostAddresses(StunHost), a => a.AddressFamily == AddressFamily.InterNetwork), StunPort);
                    for (int i = 0; i < 10 && _mapped == null && !_stop.WaitOne(i == 0 ? 0 : 500); i++) AskStun();
                    if (_mapped == null) { _log("rendezvous: no answer from the STUN server: joining needs the port open as before"); return; }
                    if (Listen())
                    {
                        // Two hosts behind one internet address on the same port (two PCs at home, or an old copy of
                        // the mod still running) took the line from each other every few seconds: leave it to the other.
                        _log($"rendezvous: another game with our internet address and room port {_port} took the line: leaving it to that one (joins without port forwarding reach it, not us)");
                        _tell($"Co-op: another game on your network hosts on port {_port} too, so friends joining without port forwarding reach that one. To host both, give one a different Port in scripts\\RDR2Coop.ini (e.g. {_port + 1}), then Insert.");
                        Waiting = false;
                        return;
                    }
                    wait = 5000;
                }
                catch (Exception e) { _log("rendezvous: " + RoomList.Why(e) + $", again in {wait / 1000} s"); }
                Waiting = false;
                if (_stop.WaitOne(wait)) return;
                wait = Math.Min(wait * 2, 120_000);
            }
        }

        void AskStun()
        {
            _stunId = Stun.NewId();
            _send(Stun.Encode(new Stun.Message { Type = Stun.Binding, Id = _stunId }), _stun);
        }

        /// <summary>The list closed our line because another host with the same internet address and room port connected.</summary>
        public static bool TakenOver(string closeDescription) => closeDescription == "replaced";

        // One WebSocket session: until it drops or we stop (false), or another host took our line (true). The STUN refresh runs alongside.
        bool Listen()
        {
            using (var ws = new ClientWebSocket())
            {
                var http = ListAddress.Map(_listServer.TrimEnd('/') + $"/v1/host?port={_port}&mapped={_mapped}" + (LanIp() is string lan ? "&lan=" + lan : ""));
                var url = http.Replace("https://", "wss://").Replace("http://", "ws://");
                try { ws.ConnectAsync(new Uri(url), CancellationToken.None).Wait(15_000); }
                catch (Exception e) { ListAddress.GiveUp(http, e); throw; }   // blocked here: the next try uses workers.dev
                if (ws.State != WebSocketState.Open) { var e = new Exception("the room list didn't take our line"); ListAddress.GiveUp(http, e); throw e; }
                Waiting = true;
                _log("rendezvous: waiting for players (no port forwarding needed)");
                IPEndPoint told = null;   // say our address once right away: the list answers with our join code
                var buf = new ArraySegment<byte>(new byte[2048]);
                var receive = ws.ReceiveAsync(buf, CancellationToken.None);
                long nextStun = Environment.TickCount + StunEveryMs;
                while (ws.State == WebSocketState.Open)
                {
                    if (_stop.WaitOne(0)) { try { ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).Wait(2000); } catch (Exception) { } return false; }
                    if (receive.Wait(500))
                    {
                        var r = receive.Result;
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        OnMessage(Encoding.UTF8.GetString(buf.Array, 0, r.Count));
                        receive = ws.ReceiveAsync(buf, CancellationToken.None);
                    }
                    if (unchecked(Environment.TickCount - nextStun) >= 0) { nextStun = Environment.TickCount + StunEveryMs; AskStun(); }
                    var now = _mapped;
                    if (now != null && !now.Equals(told))   // the router gave us a new address: say so
                    {
                        told = now;
                        ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(Hello(now, Password))), WebSocketMessageType.Text, true, CancellationToken.None).Wait(5000);
                    }
                }
                _log("rendezvous: the room list's line dropped (" + (ws.CloseStatusDescription ?? ws.State.ToString()) + ")");
                return TakenOver(ws.CloseStatusDescription);
            }
        }

        /// <summary>Our address (and room password) for the room list, as JSON.</summary>
        public static string Hello(IPEndPoint mapped, string password)
        {
            var pw = (password ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "{\"mapped\":\"" + mapped + "\"" + (pw.Length > 0 ? ",\"pw\":\"" + pw + "\"" : "") + "}";
        }

        static readonly Regex CodeRx = new Regex("\"code\"\\s*:\\s*\"([A-Z0-9]{16})\"");

        /// <summary>The join code in a room-list message, else null.</summary>
        public static string ParseCode(string json) { var m = CodeRx.Match(json ?? ""); return m.Success ? m.Groups[1].Value : null; }

        static readonly Regex PunchRx = new Regex("\"punch\"\\s*:\\s*\"(\\d{1,3}(?:\\.\\d{1,3}){3}):(\\d{1,5})\"");

        public static IPEndPoint ParsePunch(string json)
        {
            var m = PunchRx.Match(json ?? "");
            return m.Success && IPAddress.TryParse(m.Groups[1].Value, out var ip) && int.TryParse(m.Groups[2].Value, out var port) && port > 0 && port < 65536
                ? new IPEndPoint(ip, port) : null;
        }

        void OnMessage(string text)
        {
            if (ParseCode(text) is string code)
            {
                if (code != Code) { Code = code; _tell($"Co-op: friends join you with the code {RoomList.ShowCode(code)} (F10 twice > Session > Direct join). No port forwarding or IP needed."); }
                return;
            }
            var to = ParsePunch(text);
            if (to == null) return;
            Interlocked.Increment(ref _punches);
            _log($"rendezvous: a player wants in from {to}: opening the way");
            new Thread(() =>   // a few packets over two seconds: one of them lands after the joiner's own opened their side
            {
                for (int i = 0; i < 5 && !_stop.WaitOne(i == 0 ? 0 : 400); i++) _send(PunchPacket, to);
            }) { IsBackground = true }.Start();
        }

        // This PC's address on its own network, for a joiner behind the same router.
        static string LanIp()
        {
            try
            {
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("192.0.2.1", 9);   // no packet is sent: just picks the outward interface
                    return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
                }
            }
            catch (Exception) { return null; }
        }

        public void Dispose() => _stop.Set();
    }
}
