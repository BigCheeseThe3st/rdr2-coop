// RunServer=Yes: this game runs the co-op server (Net/Relay.cs) and, with
// UPnP=Yes, asks the router to open its port so friends can join over the
// internet; with Public=Yes it also lists the room in the online server
// browser. Router and list talk happen on a background thread; the game picks
// up what to tell the player with TakeNote() from its tick.
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class BuiltInServer : IDisposable
    {
        const int RenewMs = 30 * 60 * 1000, AnnounceMs = 60 * 1000;

        readonly RelayHost _host;
        readonly int _port;
        readonly string _roomName, _listServer;   // _listServer null: not listed online
        readonly ManualResetEvent _stop = new ManualResetEvent(false);
        volatile Upnp _upnp;
        readonly HostRendezvous _rendezvous;   // joining without port forwarding
        volatile string _note;

        string _status;
        public string Code => _rendezvous?.Code;   // our join code, once the room list gave it
        public string Status { get => _status + (_rendezvous?.Code is string c ? $", join code {RoomList.ShowCode(c)}" : ""); private set => _status = value; }
        public string ListedAs { get; private set; }   // our address in the online list, once listed
        public int Port => _port;

        BuiltInServer(RelayHost host, int port, bool upnp, string roomName, string listServer, string rendezvous, string password)
        {
            _host = host;
            if (!string.IsNullOrEmpty(rendezvous))
            {
                _rendezvous = new HostRendezvous(rendezvous, port, host.SendRaw, CoopScript.Log, Note, password);
                host.Intercept = _rendezvous.OnDatagram;
            }
            _port = port;
            _roomName = roomName;
            _listServer = listServer;
            Status = $"server '{roomName}' on UDP {port}";
            if (!upnp) Note(_rendezvous != null ? $"Co-op server running (UDP {port}): friends join over the internet without port forwarding." : $"Co-op server running (UDP {port}). UPnP is off: forward UDP {port} to this PC for friends over the internet.");
            if (upnp || listServer != null) new Thread(() => Background(upnp)) { IsBackground = true, Name = "RDR2Coop.ServerNet" }.Start();
        }

        // null (and a note saying why) when it can't run.
        public static BuiltInServer Start(int port, string password, bool upnp, string roomName, string listServer, string rendezvous, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(password)) { why = "Co-op: set a Password in RDR2Coop.ini to run the server"; return null; }
            try { return new BuiltInServer(new RelayHost(port, password, l => CoopScript.Log("server: " + l), roomName), port, upnp, roomName, listServer, rendezvous, password); }
            catch (SocketException e)
            {
                why = $"Co-op: can't run the server, UDP {port} is in use ({e.SocketErrorCode}); joining whatever runs there";
                return null;
            }
        }

        public string TakeNote() => Interlocked.Exchange(ref _note, null);

        void Note(string text)
        {
            CoopScript.Log(text);
            _note = text;
        }

        void Background(bool upnp)
        {
            try
            {
                if (upnp) OpenPort();
                long nextRenew = Environment.TickCount + RenewMs;
                string lastError = "";
                do
                {
                    bool joinable = _rendezvous != null || !(_upnp != null && Shared(_upnp.PublicIp));   // a shared (CGNAT) address is joined through the rendezvous only
                    if (_listServer != null && joinable)
                    {
                        string ipv4 = _rendezvous?.Mapped?.Address.ToString() ?? (Upnp.KnownAddress(_upnp?.PublicIp) ? _upnp.PublicIp : null);   // the public one (never 0.0.0.0), for a host reaching the list over IPv6
                        string err = RoomList.Announce(_listServer, _roomName, _port, _host.PlayerCount, 4, ipv4, out string listedAs);
                        if (listedAs != null) ListedAs = listedAs;
                        if (err != null && err != lastError) Note("Co-op: your room couldn't be listed online: " + err);
                        else if (err == null && lastError != null) CoopScript.Log("listed online as '" + _roomName + "'");
                        lastError = err;
                    }
                    if (_upnp != null && Environment.TickCount - nextRenew >= 0) { _upnp.Open(_port); nextRenew = Environment.TickCount + RenewMs; }   // keep the lease alive
                }
                while (!_stop.WaitOne(_listServer != null ? AnnounceMs : RenewMs));
            }
            catch (Exception e) { CoopScript.Log("server network: " + e.Message); }
        }

        void OpenPort()
        {
            var u = Upnp.Find();
            CoopScript.Log(Upnp.LastSearch);
            if (u == null)
            {
                Status += ", no UPnP router";
                Note(_rendezvous != null ? "Co-op server running: friends join over the internet without port forwarding (no UPnP router answered, so the mod connects them)."
                    : $"Co-op server running. No UPnP router answered: forward UDP {_port} to this PC for friends over the internet (same network: they use this PC's address).");
                return;
            }
            string err = u.Open(_port);
            if (err != null)
            {
                Status += ", UPnP refused";
                Note(_rendezvous != null ? $"Co-op server running: friends join over the internet without port forwarding (the router refused UPnP: {err})."
                    : $"Co-op server running. The router refused to open UDP {_port} ({err}): forward it to {u.LocalIp} by hand.");
                return;
            }
            _upnp = u;
            if (!Upnp.KnownAddress(u.PublicIp))
            {
                Status += ", port open, internet address unknown";
                CoopScript.Log($"UPnP: UDP {_port} open on the router, but it gave no internet address ('{u.PublicIp}')");
                Note(_rendezvous != null ? "Co-op server running: friends join over the internet without port forwarding (your router didn't say its internet address)."
                    : $"Co-op server running, UDP {_port} open, but the router didn't say your internet address (often a second router in front of it): friends join your internet address (your router's status page shows it) port {_port}, or start a free dedicated server in the Discord's #find-a-partner.");
            }
            else if (Shared(u.PublicIp))
            {
                Status += $", port open but {u.PublicIp} is shared";
                Note(_rendezvous != null ? "Co-op server running: your provider shares your internet address (CGNAT), so friends join through the mod's connection help (no port forwarding)."
                    : $"Co-op server running, but your internet address ({u.PublicIp}) is shared by your provider (CGNAT), so friends can't reach it and it isn't listed online. Start a free dedicated server in the Discord's #find-a-partner, or use Tailscale or ZeroTier.");
            }
            else
            {
                Status += $", friends join {u.PublicIp}:{_port}";
                Note($"Co-op server open to the internet: friends join {u.PublicIp} port {_port}");
            }
        }

        static bool Shared(string ip)
        {
            if (!IPAddress.TryParse(ip ?? "", out var a) || a.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = a.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] >= 64 && b[1] < 128);
        }

        public void Dispose()
        {
            _stop.Set();
            _rendezvous?.Dispose();
            _host.Dispose();
            try { _upnp?.Close(_port); } catch (Exception) { }
            if (_listServer != null) RoomList.Remove(_listServer, _port);
        }
    }
}
