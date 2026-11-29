// Per-entity ownership for the bubbles mode (0.9.0-beta.8.6, [Gameplay] EntityMigration).
// An ambient person a follower brawls with is simulated by the follower's game instead of the
// owner's: punches, grabs and knockouts resolve locally there, and the owner drives its real ped
// after the follower's stream until the follower lets go. Mission entities never migrate (the
// mission's scripts own them; MissionRoles knows which those are), nor anything but an alive,
// human, on-foot ambient ped.
// The wire is Action packets: the owner Grants an entity id, the follower answers Taken with its
// own id for it (GuestAction.Extra), either side Returns it. The granted entity stays in the
// owner's stream until the Taken arrives: the follower's copy of it is what gets promoted, so it
// must not vanish meanwhile (a world packet that dropped it could pass the Grant on the wire).
// Pure rules; the game is in Mod/OwnedWorld.cs (owner) and Mod/MirrorWorld.cs (follower).
using System.Collections.Generic;
using System.Linq;

namespace RDR2Coop.Net
{
    public static class Migration
    {
        public const float ClaimRange = 4f;    // a follower this close to an ambient person owns the brawl
        public const float OwnerMargin = 2f;   // ... but only when the owner stands at least this much further off
        public const int CooldownMs = 5000;    // per entity after a handback, and after a grant nobody took
        public const int GrantTtlMs = 3000;    // a grant the follower never answered: the owner resumes as before
        public const int MaxOut = 4;           // per owner, all followers together (grants still waiting count)

        // Only an alive, human, on-foot ambient ped (not the mission map's, not a mission entity).
        public static bool Migratable(bool human, bool dead, bool ridingOrSeated, bool mission) =>
            human && !dead && !ridingOrSeated && !mission;
    }

    // The owner's side: which of its entity ids are out on loan, which grants still wait for a
    // Taken, and the cooldowns that keep a returned entity from bouncing straight back out.
    public sealed class MigrationTable
    {
        readonly Dictionary<ushort, byte> _out = new Dictionary<ushort, byte>();          // entity id -> the follower simulating it
        readonly Dictionary<ushort, long> _grantSent = new Dictionary<ushort, long>();    // granted, no Taken yet: when it lapses
        readonly Dictionary<ushort, long> _cooldown = new Dictionary<ushort, long>();     // handed back: hands off until then

        // Confirmed out only: while a grant waits for its Taken the owner still streams the entity,
        // so the follower's copy (which its OnGrant promotes) stays put.
        public bool IsOut(ushort id) => _out.ContainsKey(id);
        public byte HolderOf(ushort id) => _out.TryGetValue(id, out var g) ? g : (byte)0;
        public int OutCount => _out.Count;
        public int BusyCount => _out.Count + _grantSent.Count;

        // One grant per call (a snapshot round), or null. `migratable`: the entities that qualify
        // with where they are; `followers`: the linked players' positions by id; `myPos`: the owner's.
        public (ushort id, byte guest)? Evaluate(IReadOnlyList<KeyValuePair<ushort, Vec3>> migratable,
                                                 IReadOnlyDictionary<byte, Vec3> followers, Vec3 myPos, long now)
        {
            if (BusyCount >= Migration.MaxOut) return null;
            foreach (var e in migratable)
            {
                if (_out.ContainsKey(e.Key) || _grantSent.ContainsKey(e.Key)) continue;
                if (_cooldown.TryGetValue(e.Key, out var until) && until > now) continue;
                byte best = 0;
                float bestD = Migration.ClaimRange;
                foreach (var f in followers)
                {
                    float d = Vec3.Distance(e.Value, f.Value);
                    if (d <= bestD) { best = f.Key; bestD = d; }
                }
                if (best == 0) continue;
                if (Vec3.Distance(e.Value, myPos) < bestD + Migration.OwnerMargin) continue;   // the owner is in the brawl itself
                _grantSent[e.Key] = now + Migration.GrantTtlMs;
                return (e.Key, best);
            }
            return null;
        }

        // The follower answered: out on loan from now on (the owner stops streaming it). A Return, a
        // dropped guest or the follower going silent ends it.
        public void Taken(ushort id, byte guest, long now)
        {
            _grantSent.Remove(id);
            _cooldown.Remove(id);
            _out[id] = guest;
        }

        // Back with the owner (or a grant that lapsed): a cooldown before the same entity can go out again.
        public void Returned(ushort id, long now)
        {
            _out.Remove(id);
            _grantSent.Remove(id);
            _cooldown[id] = now + Migration.CooldownMs;
        }

        // Grants nobody took in time (both packets lost): the owner keeps streaming the entity anyway.
        public List<ushort> Expired(long now)
        {
            var lapsed = _grantSent.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList();
            foreach (var id in lapsed) Returned(id, now);
            return lapsed;
        }

        // A follower left or went silent: everything it held comes back.
        public List<ushort> DropGuest(byte guest, long now)
        {
            var back = _out.Where(kv => kv.Value == guest).Select(kv => kv.Key).ToList();
            foreach (var id in back) Returned(id, now);
            return back;
        }

        public void Clear()
        {
            _out.Clear();
            _grantSent.Clear();
            _cooldown.Clear();
        }
    }
}
