// RDR2 Co-op room list: hosts who choose to be listed (Public=Yes) announce
// their room every minute; the in-game browser reads the list. Rooms that stop
// announcing drop off after TTL. The list lives in one Durable Object: kept in
// its storage (the object is shut down seconds after each request on the free
// plan, losing memory) and cached in memory while it runs.
//
//   POST /v1/announce {name, port, players, max, version, ipv4?}
//   POST /v1/remove   {port}
//   GET  /v1/rooms    -> {rooms: [{name, address, port, players, max, version}]}
//
// Joining without port forwarding (2 Dec 2026): a host keeps a WebSocket open (GET /v1/host?port=&mapped=&lan=,
// mapped = its game socket's public address from a STUN server), so a joiner can reach it through the host's router:
//   POST /v1/join {ip, port, me}  -> {host, lan?}   the host is told to send to `me` (opening its router), the joiner
//                                                   gets the host's mapped address (and LAN address on the same network)
//   POST /v1/turn                 -> {urls, username, credential}   short-lived Cloudflare TURN credentials, for a
//                                                   joiner whose router can't be punched through (TURN_KEY_ID + TURN_KEY_TOKEN secrets)
//
// A room's address is the address the announcement came from, so nobody can
// list someone else's machine. shortcut: a host announcing over IPv6 sends its
// IPv4 (from its router) and that can't be checked; the worst a fake entry does
// is send a few small join packets somewhere when a player picks it. Upgrade:
// an IPv4-only hostname for announcements.

const TTL_MS = 180_000;
const MAX_ROOMS = 1000;
const MAX_PER_ADDRESS = 3;

export default {
  async fetch(request, env) {
    // Joining has its own object: the list's is busy every second, and never restarts onto new code by itself.
    const joining = ["/v1/host", "/v1/join", "/v1/turn"].includes(new URL(request.url).pathname);
    const stub = env.ROOMS.get(env.ROOMS.idFromName(joining ? "rendezvous" : "rooms"));
    return stub.fetch(request);
  },
};

const json = (body, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json", "cache-control": "no-store" } });

const isIpv4 = (s) => typeof s === "string" && /^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/.test(s) && s.split(".").every((n) => +n <= 255);

export const endpoint = (s) => {
  const m = /^(\d{1,3}(?:\.\d{1,3}){3}):(\d{1,5})$/.exec(typeof s === "string" ? s : "");
  return m && isIpv4(m[1]) && +m[2] >= 1 && +m[2] <= 65535 ? `${m[1]}:${+m[2]}` : null;
};
const isPrivateIpv4 = (s) => isIpv4(s) && /^(10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)/.test(s);

// A few calls per address per minute; kept in memory (an evicted object just starts counting again).
export class Limiter {
  constructor(max, windowMs) { this.max = max; this.windowMs = windowMs; this.hits = new Map(); }
  allow(key, now) {
    const h = (this.hits.get(key) || []).filter((t) => now - t < this.windowMs);
    if (h.length >= this.max) { this.hits.set(key, h); return false; }
    h.push(now); this.hits.set(key, h);
    if (this.hits.size > 10000) this.hits.clear();
    return true;
  }
}

const isShared = (s) => isIpv4(s) && +s.split(".")[0] === 100 && +s.split(".")[1] >= 64 && +s.split(".")[1] < 128;

// Why a room can't be listed, in words a player can act on (the mod shows it as is).
export function notListable(from, ipv4) {
  if (isShared(ipv4)) return "your internet provider shares your internet address with other customers (CGNAT), so nobody can join a room hosted on your PC. Start a free dedicated server in the Discord's #find-a-partner instead, or use Tailscale or ZeroTier.";
  if (!isIpv4(from) && !ipv4) return "your PC reached the room list over IPv6 only and your router didn't say its IPv4 address (no UPnP), so the room can't be listed. Friends can still join with your address, or start a free dedicated server in the Discord's #find-a-partner.";
  return "your PC's internet address can't be reached by other players (" + (isIpv4(from) ? from.split(".")[0] + ".x" : "a private address") + "), so the room can't be listed. Start a free dedicated server in the Discord's #find-a-partner instead.";
}

// Private, shared (CGNAT), loopback and link-local addresses can't be joined over the internet.
export function isPublicIpv4(s) {
  if (!isIpv4(s)) return false;
  const [a, b] = s.split(".").map(Number);
  return !(a === 10 || a === 127 || a === 0 || a >= 224 || (a === 172 && b >= 16 && b < 32) || (a === 192 && b === 168) ||
           (a === 169 && b === 254) || (a === 100 && b >= 64 && b < 128));
}

// The one word kept out of room names (the author: "bad-word filter for the N word please but nothing else"),
// seen through spaces, punctuation and 1/3/4/@ for i/e/a.
const slur = (s) => /nigg+(?:e+r|a|u+h|a+h|a+z)/.test(String(s ?? "").toLowerCase().replace(/[1!|]/g, "i").replace(/3/g, "e").replace(/[4@]/g, "a").replace(/[^a-z]/g, ""));
const cleanName = (s) => { const n = typeof s === "string" ? s.replace(/[\p{C}]/gu, "").trim().slice(0, 32) : ""; return slur(n) ? "Co-op room" : n; };
const int = (v, lo, hi) => (Number.isInteger(v) && v >= lo && v <= hi ? v : null);

export class RoomList {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
    this.joins = new Limiter(30, 60_000);
    this.turns = new Limiter(6, 600_000);
    this.storage = ctx.storage;
    this.rooms = new Map(); // "address:port" -> room
    ctx.blockConcurrencyWhile(async () => {
      for (const [k, r] of await this.storage.list()) this.rooms.set(k, r);
    });
  }

  async sweep(now) {
    const gone = [...this.rooms].filter(([, r]) => now - r.seen > TTL_MS).map(([k]) => k);
    for (const k of gone) this.rooms.delete(k);
    for (let i = 0; i < gone.length; i += 128) await this.storage.delete(gone.slice(i, i + 128));
  }

  async fetch(request) {
    const url = new URL(request.url);
    const now = Date.now();
    await this.sweep(now);

    if (request.method === "GET" && url.pathname === "/v1/rooms") {
      const rooms = [...this.rooms.values()]
        .sort((a, b) => b.players - a.players || a.name.localeCompare(b.name))
        .slice(0, 200)
        .map(({ name, address, port, players, max, version }) => ({ name, address, port, players, max, version }));
      return json({ rooms });
    }

    const from0 = request.headers.get("CF-Connecting-IP") || "";
    if (url.pathname === "/v1/host") return this.host(request, url, from0);
    if (request.method === "POST" && url.pathname === "/v1/join") return this.join(request, from0, now);
    if (request.method === "POST" && url.pathname === "/v1/turn") return this.turn(from0, now);

    if (request.method !== "POST" || !["/v1/announce", "/v1/remove"].includes(url.pathname)) return json({ error: "not found" }, 404);
    const body = await request.json().catch(() => null);
    if (!body || typeof body !== "object") return json({ error: "bad request" }, 400);

    const from = request.headers.get("CF-Connecting-IP") || "";
    const address = isIpv4(from) ? from : body.ipv4;
    if (!isPublicIpv4(address)) return json({ error: notListable(from, body.ipv4) }, 400);
    const port = int(body.port, 1024, 65535);
    if (port === null) return json({ error: "bad port" }, 400);
    const key = `${address}:${port}`;

    if (url.pathname === "/v1/remove") {
      this.rooms.delete(key);
      await this.storage.delete(key);
      return json({ ok: true });
    }

    const max = int(body.max, 1, 4), players = int(body.players, 0, 4), version = int(body.version, 1, 100000);
    const name = cleanName(body.name);
    if (max === null || players === null || players > max || version === null || !name) return json({ error: "bad room" }, 400);
    if (!this.rooms.has(key)) {
      if (this.rooms.size >= MAX_ROOMS) return json({ error: "the list is full, try again later" }, 503);
      // The dedicated-server machine's rooms all announce from its one address: it holds a
      // secret (ANNOUNCE_KEY) that lifts the per-address abuse limit for it alone.
      const trusted = this.env.ANNOUNCE_KEY && request.headers.get("x-announce-key") === this.env.ANNOUNCE_KEY;
      if (!trusted) {
        let mine = 0;
        for (const r of this.rooms.values()) if (r.address === address) mine++;
        if (mine >= MAX_PER_ADDRESS) return json({ error: "too many rooms from this address" }, 429);
      }
    }
    const room = { name, address, port, players, max, version, seen: now };
    this.rooms.set(key, room);
    await this.storage.put(key, room);
    return json({ ok: true, address, ttl: TTL_MS / 1000 });
  }

  // A host's line for join requests. Keyed by its public IPv4 and room port, as joiners know it. shortcut: a host
  // reaching us over IPv6 is keyed by the IPv4 its STUN answer gave, unchecked; the worst a fake one learns is the
  // public address of players who chose to join that address anyway. Upgrade: an IPv4-only hostname.
  host(request, url, from) {
    if (request.headers.get("Upgrade") !== "websocket") return json({ error: "websocket only" }, 426);
    const port = int(+url.searchParams.get("port"), 1024, 65535), mapped = endpoint(url.searchParams.get("mapped"));
    const lan = isPrivateIpv4(url.searchParams.get("lan")) ? url.searchParams.get("lan") : null;
    if (port === null || !mapped) return json({ error: "bad host" }, 400);
    const ip = isIpv4(from) ? from : mapped.split(":")[0];
    if (!isPublicIpv4(ip)) return json({ error: "no public address" }, 400);
    const key = `${ip}:${port}`;
    for (const old of this.ctx.getWebSockets(key)) { try { old.close(1000, "replaced"); } catch {} }
    if (this.ctx.getWebSockets().length >= 20000) return json({ error: "busy, try again later" }, 503);
    const [client, server] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(server, [key]);
    server.serializeAttachment({ key, mapped, lan });
    return new Response(null, { status: 101, webSocket: client });
  }

  // The host sends {"mapped": "ip:port"} when its public address changes; anything else is ignored.
  webSocketMessage(ws, message) {
    try {
      const m = endpoint(JSON.parse(message).mapped);
      if (m) ws.serializeAttachment({ ...ws.deserializeAttachment(), mapped: m });
    } catch {}
  }
  webSocketClose(ws) { try { ws.close(); } catch {} }
  webSocketError() {}

  async join(request, from, now) {
    if (!this.joins.allow(from, now)) return json({ error: "too many joins, wait a minute" }, 429);
    const body = await request.json().catch(() => null);
    const port = int(body?.port, 1, 65535), me = endpoint(body?.me);
    if (!body || !isIpv4(body.ip) || port === null || !me) return json({ error: "bad request" }, 400);
    const ws = this.ctx.getWebSockets(`${body.ip}:${port}`)[0];
    if (!ws) return json({ error: "that host isn't waiting for joins (an older version, or not hosting)" }, 404);
    const a = ws.deserializeAttachment();
    try { ws.send(JSON.stringify({ punch: me })); } catch { return json({ error: "the host's line dropped" }, 404); }
    const joiner = isIpv4(from) ? from : me.split(":")[0];   // over IPv6: the IPv4 its STUN answer gave
    return json(joiner === body.ip && a.lan ? { host: a.mapped, lan: `${a.lan}:${port}` } : { host: a.mapped });
  }

  async turn(from, now) {
    if (!this.env.TURN_KEY_ID || !this.env.TURN_KEY_TOKEN) return json({ error: "no relay set up" }, 503);
    if (!this.turns.allow(from, now)) return json({ error: "too many relay requests, wait a few minutes" }, 429);
    const r = await fetch(`https://rtc.live.cloudflare.com/v1/turn/keys/${this.env.TURN_KEY_ID}/credentials/generate-ice-servers`, {
      method: "POST", headers: { Authorization: `Bearer ${this.env.TURN_KEY_TOKEN}`, "Content-Type": "application/json" },
      body: JSON.stringify({ ttl: 4 * 3600 }),
    });
    if (!r.ok) return json({ error: "the relay didn't answer" }, 502);
    const servers = (await r.json()).iceServers;
    const s = (Array.isArray(servers) ? servers : [servers]).find((x) => x?.username) || {};
    const urls = [].concat(s.urls || []).filter((u) => /^turn:[^?]+(\?transport=udp)?$/.test(u));
    if (!urls.length) return json({ error: "the relay sent no UDP address" }, 502);
    return json({ urls, username: s.username, credential: s.credential });
  }
}
