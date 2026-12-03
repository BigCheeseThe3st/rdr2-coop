// The last game we joined as a guest (community build), for the co-op menu's "Rejoin <host>'s game" row. Joining
// saved Server/Port/Password, but hosting your own game overwrites them, so going back to a friend meant asking for
// their join code again. Kept in RDR2Coop.ini [Coop] as LastJoinServer, LastJoinPort, LastJoinPassword (the room
// password, as Password= is) and LastJoinHost (the host's name, for the row). Pure: tested.
namespace RDR2Coop.Net
{
    public sealed class LastGame
    {
        public string Server { get; private set; } = "";
        public int Port { get; private set; }
        public string Password { get; private set; } = "";
        public string Host { get; private set; } = "";

        public bool Known => Server.Length > 0 && Port > 0 && Port <= 65535 && !IsLocal(Server);

        /// <summary>From the ini: the saved last game, or (an ini from before this) the Server= a guest joins.</summary>
        public static LastGame Load(string lastServer, int lastPort, string lastPassword, string lastHost, bool runServer, string server, int port, string password)
        {
            var g = new LastGame();
            if (!string.IsNullOrWhiteSpace(lastServer)) g.Set(lastServer, lastPort, lastPassword, lastHost);
            else if (!runServer) g.Set(server, port, password, "");
            return g;
        }

        /// <summary>We joined this game. True when it's a different one (the host's name starts unknown).</summary>
        public bool Joined(string server, int port, string password)
        {
            if (IsLocal(server ?? "")) return false;   // our own server: not a game to rejoin
            bool other = !Same(server, port);
            Set(server, port, password, other ? "" : Host);
            return other;
        }

        /// <summary>The host's name as we saw it in that game. True when it changed (to save).</summary>
        public bool SawHost(string name)
        {
            name = Clean(name);
            if (name.Length == 0 || name == "?" || name == Host) return false;
            Host = name;
            return true;
        }

        public bool Same(string server, int port) => Server == (server ?? "").Trim() && Port == port;

        /// <summary>The menu row (null: none). linkTo/linkPort: the game our link is for; linkUp: in it or still trying.</summary>
        public string MenuLabel(bool hosting, string linkTo, int linkPort, bool linkUp)
        {
            if (!Known) return null;
            if (!hosting && linkUp && Same(linkTo, linkPort)) return null;   // in it now, or reconnecting to it by itself
            return "Rejoin " + (Host.Length > 0 ? Host + "'s game" : "your last game");
        }

        void Set(string server, int port, string password, string host)
        {
            Server = (server ?? "").Trim(); Port = port; Password = password ?? ""; Host = Clean(host);
        }

        static bool IsLocal(string s) => s == "127.0.0.1" || s == "::1" || s.Equals("localhost", System.StringComparison.OrdinalIgnoreCase);

        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var t = new System.Text.StringBuilder();
            foreach (char c in s) if (!char.IsControl(c) && c != '=' && t.Length < 32) t.Append(c);
            return t.ToString().Trim();
        }
    }
}
