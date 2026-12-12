// Finds the people and vehicles near some points. ScriptHookRDR2's pool
// lists (World.GetAllPeds/GetAllVehicles) fail at random and then return
// nothing for long stretches, so this asks the game itself: a sphere volume
// around each point and the entities inside it, merged with the pool list
// whenever that does work.
using System.Collections.Generic;
using RDR2;
using RDR2.Math;
using RDR2.Native;

namespace RDR2Coop.Mod
{
    static class EntityScan
    {
        // _GET_ENTITIES_IN_VOLUME entity types.
        public const int PedType = 1, VehicleType = 2;

        public static List<int> Peds(IEnumerable<Vector3> points, float radius) => Scan(points, radius, PedType);
        public static List<int> Vehicles(IEnumerable<Vector3> points, float radius) => Scan(points, radius, VehicleType);

        static List<int> Scan(IEnumerable<Vector3> points, float radius, int type)
        {
            var found = new HashSet<int>();
            CoopScript.Trace("scan: volumes");
            foreach (var p in points) InVolume(p, radius, type, found);
            // Whatever the pool list adds (when it works) is welcome too.
            CoopScript.Trace("scan: pool list");
            if (type == PedType) foreach (var x in World.GetAllPeds()) found.Add(x.Handle);
            else foreach (var x in World.GetAllVehicles()) found.Add(x.Handle);
            found.Remove(0);
            return new List<int>(found);
        }

        // People within `radius` of `at`, from one scan around us per frame: adoption asked for a 5 m scan per copied
        // person (dozens per tick in a busy scene, each making a volume and an itemset) right before most crashes.
        const float AroundRadius = 200f;
        static int _aroundFrame = -1;
        static List<int> _around;
        public static List<int> PedsNear(Vector3 at, float radius)
        {
            var me = RDR2Coop.Mod.Peds.Position(PLAYER.PLAYER_PED_ID());
            if (me.DistanceTo(at) + radius > AroundRadius) return Peds(new[] { at }, radius);
            int frame = MISC.GET_FRAME_COUNT();
            if (frame != _aroundFrame || _around == null) { _aroundFrame = frame; _around = Scan(new[] { me }, AroundRadius, PedType); }
            var near = new List<int>();
            foreach (int h in _around)
                if (RDR2Coop.Mod.Peds.Exists(h) && RDR2Coop.Mod.Peds.Position(h).DistanceTo(at) <= radius) near.Add(h);
            return near;
        }

        static bool _warned;
        static int _volume, _set, _made;
        static bool _reuse = true;

        // The crashes left on beta.35/36 end inside CREATE_VOLUME_SPHERE or CREATE_ITEMSET themselves, 20-50 minutes
        // into busy sessions that made several of each per tick. So one volume and one itemset are kept and moved to
        // each search; they're made again only when the game dropped them (loading a save).
        static void InVolume(Vector3 centre, float radius, int type, HashSet<int> into)
        {
            float d = radius * 2f;   // volume scale is the full size, not the radius
            var size = new Vector3(d, d, d);
            try
            {
                if (!Ready(centre, size))
                {
                    if (!_warned) { _warned = true; CoopScript.Log($"scan: the game gave no volume or itemset (volume {_volume}, set {_set}): using the pool list only for now"); }
                    Drop();
                    return;
                }
                CoopScript.Trace("scan: entities in volume");
                ENTITY._GET_ENTITIES_IN_VOLUME(_volume, _set, type);
                CoopScript.Trace("scan: itemset read");
                int n = ITEMSET.GET_ITEMSET_SIZE(_set);
                for (int i = 0; i < n; i++) into.Add(ITEMSET.GET_INDEXED_ITEM_IN_ITEMSET(i, _set));
            }
            finally { if (!_reuse) Drop(); }
        }

        // Our volume at `centre` and our itemset empty; false when the game gives none.
        static bool Ready(Vector3 centre, Vector3 size)
        {
            CoopScript.Trace("scan: volume move");
            if (_volume != 0 && VOLUME.DOES_VOLUME_EXIST(_volume) && ITEMSET.IS_ITEMSET_VALID(_set))
            {
                VOLUME.SET_VOLUME_COORDS(_volume, centre);
                VOLUME.SET_VOLUME_SCALE(_volume, size);
                ITEMSET._CLEAR_ITEMSET(_set);
                var at = VOLUME.GET_VOLUME_COORDS(_volume);
                var scale = VOLUME.GET_VOLUME_SCALE(_volume);
                int left = ITEMSET.GET_ITEMSET_SIZE(_set);
                if (at.DistanceTo(centre) < 0.5f && scale.DistanceTo(size) < 0.5f && left == 0) return true;
                _reuse = false;
                CoopScript.Log($"scan: the game didn't move our volume or empty our itemset (at {at}, wanted {centre}; size {scale.X:0.#}, wanted {size.X:0.#}; {left} left): a new one for every search, as before");
            }
            Drop();
            CoopScript.Trace("scan: volume create");
            _volume = VOLUME.CREATE_VOLUME_SPHERE(centre, new Vector3(0f, 0f, 0f), size);
            CoopScript.Trace("scan: itemset create");
            _set = ITEMSET.CREATE_ITEMSET(true);
            if (_volume == 0 || !VOLUME.DOES_VOLUME_EXIST(_volume) || !ITEMSET.IS_ITEMSET_VALID(_set)) return false;
            if (_reuse && (++_made <= 20 || _made % 100 == 0)) CoopScript.Log($"scan: made volume {_volume} and itemset {_set} for the nearby searches (time {_made} since the mod started)");
            return true;
        }

        /// <summary>Gives our volume and itemset back to the game (also when the mod stops).</summary>
        public static void Drop()
        {
            CoopScript.Trace("scan: volume delete");
            if (_set != 0 && ITEMSET.IS_ITEMSET_VALID(_set)) ITEMSET.DESTROY_ITEMSET(_set);
            if (_volume != 0 && VOLUME.DOES_VOLUME_EXIST(_volume)) VOLUME.DELETE_VOLUME(_volume);
            _set = _volume = 0;
        }
    }
}
