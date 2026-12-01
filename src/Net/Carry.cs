// What a partner carries, as their game sends it (0.8.0, [Visuals] Carrying): PlayerState.Carrying is
// the model (for a pelt stowed on a horse, the pelt's item hash) and CarryKind says where it is.
// These rules decide where our copy of it goes; pure, so they're tested without the game.
using System.Collections.Generic;
using System.Globalization;

namespace RDR2Coop.Net
{
    public enum HorseStowKind : byte { Pelt = 1, Dead = 2, Hogtied = 3, Object = 4 }

    // Sent directly to a horse's owner when a partner stows a pelt, carcass, or NPC on their
    // stand-in horse ("stow <seq> <hashHex> <kind>"). Pure .NET so it can be unit-tested.
    public struct HorseStowMsg
    {
        public uint Seq;
        public uint Hash;
        public HorseStowKind Kind;

        public const float MaxFromHorse = 25f;   // sender must be near the recipient's horse

        public static string Write(uint seq, uint hash, HorseStowKind kind) =>
            string.Format(CultureInfo.InvariantCulture, "stow {0} {1:X8} {2}", seq, hash, (byte)kind);

        public static bool Read(string text, out HorseStowMsg msg)
        {
            msg = default(HorseStowMsg);
            var f = (text ?? "").Trim().Split(' ');
            if (f.Length != 4 || f[0] != "stow") return false;
            if (!uint.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint seq) || seq == 0) return false;
            if (!uint.TryParse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hash) || hash == 0) return false;
            if (!byte.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out byte k)) return false;
            if (k < (byte)HorseStowKind.Pelt || k > (byte)HorseStowKind.Object) return false;
            msg = new HorseStowMsg { Seq = seq, Hash = hash, Kind = (HorseStowKind)k };
            return true;
        }

        public static bool WithinRange(Vec3 senderPos, Vec3 horsePos) =>
            Vec3.Distance(senderPos, horsePos) <= MaxFromHorse;
    }

    public static class Carry
    {
        public const byte Nothing = 0, Shoulder = 1, Horse = 2;   // CarryKind values

        // On the shoulder only on foot (not riding, behind a rider, in a vehicle, down or dead). A horse's load stays on
        // their horse, ridden or waiting for them ([Visuals] Horses); with no horse of theirs here it shows
        // nowhere. Players on 0.7.x send 0 and a bad packet anything at all: both mean nothing.
        public static byte Where(PlayerState s)
        {
            if (s.Carrying == 0) return Nothing;
            if (s.CarryKind == Horse) return Horse;
            bool onFoot = !s.Mounted && s.RidingWith == 0 && s.VehicleId == 0 && (s.Flags & (StateFlags.Downed | StateFlags.Dead)) == 0;
            return s.CarryKind == Shoulder && onFoot ? Shoulder : Nothing;
        }

        // Which of the things a horse carries is the biggest (by size); -1 when there are none.
        public static int Biggest(IList<float> sizes)
        {
            int best = -1;
            float most = 0f;
            for (int i = 0; i < sizes.Count; i++)
            {
                float v = float.IsNaN(sizes[i]) ? -1f : sizes[i];   // a bad size still counts, but loses
                if (best < 0 || v > most) { best = i; most = v; }
            }
            return best;
        }
    }
}
