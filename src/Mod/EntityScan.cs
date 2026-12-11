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

        // Every native crash on beta.30-33 (27 of 28) ended in "scan: volumes". The scan now checks the volume and the
        // itemset were really made (a full pool hands back an invalid one) and traces each call, to name it if it recurs.
        static void InVolume(Vector3 centre, float radius, int type, HashSet<int> into)
        {
            float d = radius * 2f;   // volume scale is the full size, not the radius
            CoopScript.Trace("scan: volume create");
            int volume = VOLUME.CREATE_VOLUME_SPHERE(centre, new Vector3(0f, 0f, 0f), new Vector3(d, d, d));
            CoopScript.Trace("scan: itemset create");
            int set = ITEMSET.CREATE_ITEMSET(true);
            try
            {
                if (volume == 0 || !VOLUME.DOES_VOLUME_EXIST(volume) || !ITEMSET.IS_ITEMSET_VALID(set))
                {
                    if (!_warned) { _warned = true; CoopScript.Log($"scan: the game gave no volume or itemset (volume {volume}, set {set}): using the pool list only for now"); }
                    return;
                }
                CoopScript.Trace("scan: entities in volume");
                ENTITY._GET_ENTITIES_IN_VOLUME(volume, set, type);
                CoopScript.Trace("scan: itemset read");
                int n = ITEMSET.GET_ITEMSET_SIZE(set);
                for (int i = 0; i < n; i++) into.Add(ITEMSET.GET_INDEXED_ITEM_IN_ITEMSET(i, set));
            }
            finally
            {
                CoopScript.Trace("scan: volume delete");
                if (ITEMSET.IS_ITEMSET_VALID(set)) ITEMSET.DESTROY_ITEMSET(set);
                if (volume != 0 && VOLUME.DOES_VOLUME_EXIST(volume)) VOLUME.DELETE_VOLUME(volume);
            }
        }
    }
}
