// The game side of HorseComesAlong (rules: src/Net/HorseAlongRules.cs): after co-op moves us on foot, our own saddle
// horse, left far behind, is put just behind us on the ground.
using System;
using RDR2;
using RDR2.Native;
using RDR2.Math;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    static class HorseAlong
    {
        /// <summary>Call right after a move of ours has landed (collision loaded around us). why: for the log.</summary>
        public static unsafe void Follow(string why)
        {
            if (!Sync.HorseAlong) return;
            try
            {
                var me = Game.Player.Character;
                if (me == null || !me.Exists()) return;
                int meH = me.Handle;
                int horse = PLAYER._GET_SADDLE_HORSE_FOR_PLAYER(PLAYER.PLAYER_ID());   // our own horse only: never a partner's stand-in or a stranger's
                bool exists = horse != 0 && Peds.Exists(horse);
                var at = Peds.Position(meH);
                float distance = exists ? Peds.Position(horse).DistanceTo(at) : 0f;
                bool bring = HorseAlongRules.ShouldBring(true, me.IsOnMount, exists,
                    exists && ENTITY.IS_ENTITY_DEAD(horse), exists && PED._GET_RIDER_OF_MOUNT(horse, true) != 0,
                    exists && ENTITY.IS_ENTITY_ATTACHED(horse), distance);
                if (!bring) return;
                float heading = ENTITY.GET_ENTITY_HEADING(meH);
                var (dx, dy) = HorseAlongRules.Spot(heading);
                var spot = new Vector3(at.X + dx, at.Y + dy, at.Z);
                STREAMING.REQUEST_COLLISION_AT_COORD(spot);
                float gz = 0f;
                if (MISC.GET_GROUND_Z_FOR_3D_COORD(spot.X, spot.Y, spot.Z + 5f, &gz, false) && Math.Abs(gz - at.Z) < 5f) spot = new Vector3(spot.X, spot.Y, gz + 0.3f);
                else spot = new Vector3(at.X, at.Y, at.Z);   // no ground there (a wall, a slope): our own spot, it steps off
                ENTITY.SET_ENTITY_COORDS(horse, spot, false, false, false, false);
                ENTITY.SET_ENTITY_HEADING(horse, heading);
                CoopScript.Log($"horse: brought ours along from {distance:0} m away ({why})");
            }
            catch (Exception e) { CoopScript.Log("horse: couldn't bring ours along: " + e.Message); }
        }
    }
}
