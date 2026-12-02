# Room list for the server browser

A Cloudflare Worker (free plan) holding the rooms of hosts who chose
`Public=Yes`. Nothing is stored on disk: one Durable Object keeps the list in
memory, rooms re-announce every minute and drop off 3 minutes after they stop.

    npx wrangler dev        # local test on http://localhost:8787
    npx wrangler deploy     # publish (the mod's DefaultListServer and relay.py's DEFAULT_LIST_SERVER point at it)

Live at https://rdr2coop-rooms.beese.workers.dev since 23 Oct 2026.

Abuse limits: a room is always listed under the address it announced from
(private and shared addresses are refused), at most 3 rooms per address,
1000 in total, names cut to 32 printable characters. The dedicated-server
machine's relays announce with a secret key (`X-Announce-Key` header, the
ANNOUNCE_KEY worker secret) that lifts the per-address limit: all its rooms
come from its one address.
