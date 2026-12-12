// The server browser's two sources: co-op servers on the home network (a
// broadcast query, answered by Relay and relay.py) and the online room list
// (list-server/, hosts with Public=Yes announce themselves there).
// Everything here blocks: call it from a background thread.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace RDR2Coop.Net
{
    [DataContract]
    public sealed class Room
    {
        [DataMember(Name = "name")] public string Name = "";
        [DataMember(Name = "address")] public string Address = "";
        [DataMember(Name = "port")] public int Port;
        [DataMember(Name = "players")] public int Players;
        [DataMember(Name = "max")] public int Max;
        [DataMember(Name = "version")] public int Version;
        public bool Lan;
        public bool HostHere;   // the browser's "host your own game" row, not a server
        public bool Party;      // the browser's mission party row (host only)
        public bool Update;     // the browser's "Update to x" row
        public int Extra = -1;  // a row a feature added (its index in ServerBrowser.Extras), else -1
        public bool Browse, Direct, StopHost, Paste;   // Paste: join with the code (or address) on the clipboard   // the Session tab's own rows: go to the Games tab, type an address, stop hosting

        // The online list is read with DataContractJsonSerializer, which skips field initialisers:
        // without this every online room had Extra 0 and Enter on it ran the first feature row
        // (the scoreboard) instead of asking for the password (0.8.0-beta.2.5 to 2.7).
        [OnDeserializing] void BeforeRead(StreamingContext context) { Extra = -1; }
    }

    public static class RoomList
    {
        [DataContract] sealed class Rooms { [DataMember(Name = "rooms")] public List<Room> List = new List<Room>(); }
        [DataContract] sealed class Listed { [DataMember(Name = "address")] public string Address = null; }

        [DataContract]
        sealed class Announcement
        {
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "port")] public int Port;
            [DataMember(Name = "players")] public int Players;
            [DataMember(Name = "max")] public int Max;
            [DataMember(Name = "version")] public int Version;
            [DataMember(Name = "ipv4", EmitDefaultValue = false)] public string Ipv4;
        }

        static RoomList()
        {
            // The game's runtime may default to old TLS versions, which the list's host refuses.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        // Servers on this network: broadcast on the co-op port, collect answers for waitMs.
        // The browser's search: rooms whose name contains the text, any case. The menu rows always show.
        public static List<Room> Filter(List<Room> rooms, string text)
        {
            if (string.IsNullOrEmpty(text)) return rooms;
            return rooms.Where(r => r.HostHere || r.Party || r.Update || r.Browse || r.Direct || r.Paste || r.StopHost || r.Extra >= 0 || (r.Name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        // Server= in the ini holding a room's name instead of an address (players type the name they see in the
        // browser): the room called exactly that, any case, else the only one whose name contains it; null otherwise.
        public static Room FindByName(IEnumerable<Room> rooms, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length < 2) return null;
            var real = rooms.Where(r => r != null && !r.HostHere && !r.Party && !r.Update && r.Extra < 0).ToList();
            var exact = real.FirstOrDefault(r => string.Equals((r.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var some = real.Where(r => (r.Name ?? "").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return some.Count == 1 ? some[0] : null;
        }

        // What was typed into the search: no game formatting codes or control characters, trimmed, capped.
        // "host" or "host:port" typed for Direct join; null when it isn't usable.
        public static (string Host, int Port)? ParseAddress(string text, int defaultPort)
        {
            var t = CleanSearch(text, 80).Replace(" ", "");
            if (t.Length == 0) return null;
            int port = defaultPort, colon = t.LastIndexOf(':');
            if (colon > 0 && t.IndexOf(':') == colon)   // one colon: host:port (IPv6 addresses aren't offered here)
            {
                if (!int.TryParse(t.Substring(colon + 1), out port)) return null;
                t = t.Substring(0, colon);
            }
            return ServerLink.UsableServer(t) && ServerLink.UsablePort(port) && t.IndexOf(':') < 0 ? (t, port) : ((string, int)?)null;
        }

        const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public const int CodeLength = 16;

        /// <summary>A typed join code (16 of the code letters; case, spaces and dashes ignored), else null. Addresses have dots.</summary>
        public static string AsJoinCode(string text)
        {
            var t = new string((text ?? "").ToUpperInvariant().Where(c => c != ' ' && c != '-').ToArray());
            return t.Length == CodeLength && t.All(c => CodeLetters.IndexOf(c) >= 0) ? t : null;
        }

        /// <summary>A join code as people read it: groups of 4 (K7QX-2MRT-9PLA-B3CD).</summary>
        public static string ShowCode(string code) =>
            string.Join("-", Enumerable.Range(0, (code.Length + 3) / 4).Select(i => code.Substring(i * 4, Math.Min(4, code.Length - i * 4))));

        /// <summary>The address and room port the room list has for a join code. Throws with the list's words when it has none.</summary>
        public static (string Host, int Port, string Password) LookUpCode(string listServer, string code)
        {
            string url = ListAddress.Map(listServer.TrimEnd('/') + "/v1/code?c=" + code);
            try { return Get(url); }
            catch (Exception e) when (!(e is WebException w && w.Response != null) && ListAddress.GiveUp(url, e)) { return Get(ListAddress.Map(url)); }

            (string, int, string) Get(string u)
            {
                var req = (HttpWebRequest)WebRequest.Create(u);
                req.Timeout = req.ReadWriteTimeout = 5000;
                string body;
                try { using (var resp = req.GetResponse()) using (var r = new StreamReader(resp.GetResponseStream())) body = r.ReadToEnd(); }
                catch (WebException e) when (e.Response != null)
                {
                    using (var r = new StreamReader(e.Response.GetResponseStream())) body = r.ReadToEnd();
                    var why = Regex.Match(body, "\"error\"\\s*:\\s*\"([^\"]*)\"");
                    throw new Exception(why.Success ? why.Groups[1].Value : e.Message);
                }
                var ip = Regex.Match(body, "\"ip\"\\s*:\\s*\"([0-9.]+)\"");
                var port = Regex.Match(body, "\"port\"\\s*:\\s*(\\d+)");
                if (!ip.Success || !port.Success) throw new Exception("the room list's answer made no sense");
                var pw = Regex.Match(body, "\"pw\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                return (ip.Groups[1].Value, int.Parse(port.Groups[1].Value), pw.Success ? Regex.Unescape(pw.Groups[1].Value) : null);
            }
        }

        public static string CleanSearch(string text, int max)
        {
            var t = new string((text ?? "").Where(c => c != '~' && !char.IsControl(c)).ToArray()).Trim();
            return t.Length > max ? t.Substring(0, max) : t;
        }

        public static List<Room> QueryLan(int port, int waitMs = 800)
        {
            var found = new List<Room>();
            using (var udp = new UdpClient(0) { EnableBroadcast = true })
            {
                ServerLink.IgnoreConnectionResets(udp);
                var query = Relay.QueryMagic.Concat(new byte[Relay.QuerySize - Relay.QueryMagic.Length]).ToArray();
                try { udp.Send(query, query.Length, new IPEndPoint(IPAddress.Broadcast, port)); } catch (SocketException) { }
                try { udp.Send(query, query.Length, new IPEndPoint(IPAddress.Loopback, port)); } catch (SocketException) { }   // a server on this PC
                var until = DateTime.UtcNow.AddMilliseconds(waitMs);
                while (DateTime.UtcNow < until)
                {
                    udp.Client.ReceiveTimeout = Math.Max(1, (int)(until - DateTime.UtcNow).TotalMilliseconds);
                    try
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var a = udp.Receive(ref from);
                        if (a.Length < 11 || a[0] != 'R' || a[1] != 'D' || a[2] != 'C' || a[3] != 'A' || 11 + a[10] > a.Length) continue;
                        var room = new Room { Address = from.Address.ToString(), Port = from.Port, Version = BitConverter.ToInt32(a, 4),
                                              Players = a[8], Max = a[9], Name = Encoding.UTF8.GetString(a, 11, a[10]), Lan = true };
                        if (!found.Any(r => r.Port == room.Port && r.Name == room.Name && r.Players == room.Players))   // the same server via loopback and the LAN
                            found.Add(room);
                    }
                    catch (SocketException) { break; }
                }
            }
            return found;
        }

        /// <summary>The list server's JSON as rooms (its own fields only; the browser's row flags stay at their defaults).</summary>
        public static List<Room> ReadRooms(Stream s) =>
            ((Rooms)new DataContractJsonSerializer(typeof(Rooms)).ReadObject(s))?.List ?? new List<Room>();

        /// <summary>The online list's address from the ListServer= setting: "" = off, a web address as given, anything
        /// else (an IP address, "Yes": a player's guess) the default, with why in note.</summary>
        public static string ListServerFrom(string setting, string fallback, out string note)
        {
            note = null;
            string s = (setting ?? "").Trim();
            if (s.Length == 0) return fallback;
            if (s.Equals("off", StringComparison.OrdinalIgnoreCase)) return "";
            if (Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)) return s;
            note = $"ListServer={s} in RDR2Coop.ini isn't a web address (it's the online room list, not your server): using the mod's own list";
            return fallback;
        }

        // The online list; throws on network errors (the browser says so).
        public static List<Room> FetchOnline(string listServer)
        {
            try { return FetchOnce(listServer); }
            catch (WebException e) when (e.Response == null) { System.Threading.Thread.Sleep(1000); return FetchOnce(listServer); }   // a dropped connection: once more
        }

        // What went wrong, in words: .NET's own message is often "see inner exception". A secure-connection failure
        // (seen 2 Dec 2026 on a few Windows 11 PCs, now and then) is usually antivirus HTTPS scanning or a network that
        // interferes with Cloudflare, not the list.
        public static string Why(Exception e)
        {
            var inner = e.GetBaseException().Message;
            var msg = inner == e.Message ? inner : e.Message.Replace(", see inner exception", "").TrimEnd('.') + ": " + inner;
            bool tls = e.GetBaseException() is System.Security.Authentication.AuthenticationException || e.Message.Contains("SSL") || e.Message.Contains("TLS");
            return tls ? msg + " (an antivirus scanning HTTPS, or a network that blocks Cloudflare, can cause this; try again)" : msg;
        }

        static List<Room> FetchOnce(string listServer)
        {
            string url = ListAddress.Map(listServer.TrimEnd('/') + "/v1/rooms");
            try { return Get(url); }
            catch (Exception e) when (!(e is WebException w && w.Response != null) && ListAddress.GiveUp(url, e)) { return Get(ListAddress.Map(url)); }

            List<Room> Get(string u)
            {
                var req = (HttpWebRequest)WebRequest.Create(u);
                req.Timeout = req.ReadWriteTimeout = 5000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                    return ReadRooms(s);
            }
        }

        // List (or refresh) a room; null when done (listedAs: the address the
        // list shows it under), else why not.
        public static string Announce(string listServer, string name, int port, int players, int max, string ipv4, out string listedAs)
        {
            listedAs = null;
            var body = new Announcement { Name = name, Port = port, Players = players, Max = max, Version = Protocol.Version, Ipv4 = ipv4 };
            string err = Post(listServer, "/v1/announce", body, out string reply);
            if (err == null)
                try { listedAs = ((Listed)new DataContractJsonSerializer(typeof(Listed)).ReadObject(new MemoryStream(Encoding.UTF8.GetBytes(reply ?? "{}")))).Address; }
                catch (SerializationException) { }
            return err;
        }

        [DataContract] sealed class ErrorReply { [DataMember(Name = "error")] public string Error = null; }   // set by the deserializer

        /// <summary>The list server's refusal as its sentence ({"error": "..."}), or the reply as it came.</summary>
        public static string ErrorText(string reply)
        {
            try { return ((ErrorReply)new DataContractJsonSerializer(typeof(ErrorReply)).ReadObject(new MemoryStream(Encoding.UTF8.GetBytes(reply ?? "")))).Error ?? reply; }
            catch (SerializationException) { return reply; }
        }

        public static void Remove(string listServer, int port) => Post(listServer, "/v1/remove", new Announcement { Port = port, Name = "" }, out _, 1500);

        static string Post(string listServer, string path, Announcement body, out string reply, int timeoutMs = 5000)
        {
            reply = null;
            string url = ListAddress.Map(listServer.TrimEnd('/') + path);
            for (int attempt = 0; ; attempt++)
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Timeout = req.ReadWriteTimeout = timeoutMs;
                try
                {
                    using (var s = req.GetRequestStream()) new DataContractJsonSerializer(typeof(Announcement)).WriteObject(s, body);
                    using (var resp = req.GetResponse())
                    using (var r = new StreamReader(resp.GetResponseStream())) reply = r.ReadToEnd();
                    return null;
                }
                catch (WebException e) when (e.Response != null)
                {
                    using (var r = new StreamReader(e.Response.GetResponseStream())) return ErrorText(r.ReadToEnd());
                }
                catch (Exception e) when (attempt == 0 && ListAddress.GiveUp(url, e)) { url = ListAddress.Map(url); }   // the domain is blocked here
                catch (Exception e) { return Why(e); }
            }
        }
    }
}
