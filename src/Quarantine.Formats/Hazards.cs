using System;

namespace Quarantine.Formats
{
    /// <summary>Mine and wall-gun tables decoded from SKIPIT.EXE (docs/TRAFFIC.md "Hazards (step 15)").
    /// Table addresses and the gun edge offsets follow reference/seabrook-quarantine/Qwebgpu/dos-assets.js:48-56 and
    /// district-hazards.js:31-41 (MIT, see THIRD_PARTY_NOTICES.md); the values are read from our EXE, not copied.</summary>
    public sealed class HazardTables
    {
        /// <summary>[district][slot] wall-gun block ids (DS:60E8 + 20·district, 4 × i16). The slot picks the edge.</summary>
        public int[][] GunBlocks = Array.Empty<int[]>();
        /// <summary>Lane selector for markers 1, 2, 3 (the i16 at DS:5D64 + 12·marker + 4).</summary>
        public int[] MineSelectors = Array.Empty<int>();
        /// <summary>Init callback (u32) for markers 1–3; all three are 0x3C758 in the CD build.</summary>
        public uint[] MineCallbacks = Array.Empty<uint>();
        /// <summary>DS:614C, 6 × (i16 x, i16 y) cell-local lane positions, indexed 2·class + selector − 1.</summary>
        public (int X, int Y)[] Lanes = Array.Empty<(int, int)>();

        /// <summary>Cell-local position and facing heading (degrees, 0 = south) of a gun in edge slot 0–3
        /// (district-hazards.js:33: west, east, north, south edge). Not a DS table; constants in the EXE code.</summary>
        public static readonly (int X, int Y, int Heading)[] GunEdges = { (32, 256, 90), (480, 256, 270), (256, 32, 0), (256, 480, 180) };

        const int ExeLength = 572501, DataObject = 0x7D600;

        public static HazardTables ReadFromExe(byte[] exe)
        {
            if (exe.Length != ExeLength || exe[0] != 'M' || exe[1] != 'Z')
                throw new FormatException($"SKIPIT.EXE: expected the Sept 1994 CD build ({ExeLength} bytes, MZ), got {exe.Length} bytes");
            int I16(int ds) => BitConverter.ToInt16(exe, DataObject + ds);
            var t = new HazardTables { GunBlocks = new int[6][], MineSelectors = new int[3], MineCallbacks = new uint[3], Lanes = new (int, int)[6] };
            for (int d = 0; d < 6; d++)
            {
                t.GunBlocks[d] = new int[4];
                for (int i = 0; i < 4; i++) t.GunBlocks[d][i] = I16(0x60E8 + 20 * d + 2 * i);
            }
            for (int m = 1; m <= 3; m++)
            {
                t.MineCallbacks[m - 1] = BitConverter.ToUInt32(exe, DataObject + 0x5D64 + 12 * m);
                t.MineSelectors[m - 1] = I16(0x5D64 + 12 * m + 4);
            }
            for (int i = 0; i < 6; i++) t.Lanes[i] = (I16(0x614C + 4 * i), I16(0x614E + 4 * i));
            return t;
        }

        /// <summary>Gun edge slot (0–3) for a block id in this district, or −1.</summary>
        public int GunSlot(int district, int blockId) => blockId == 0 ? -1 : Array.IndexOf(GunBlocks[district], blockId);

        /// <summary>Cell-local mine position for a marker 1–3. laneClass is the COLLDAT class; anything but 1/2 uses randomBit (0/1) + 1.</summary>
        public (int X, int Y) MinePosition(int marker, int laneClass, int randomBit)
        {
            int sel = MineSelectors[marker - 1];
            if (sel == 0) return (256, 256);
            if (laneClass != 1 && laneClass != 2) laneClass = 1 + (randomBit & 1);
            return Lanes[2 * laneClass + sel - 1];
        }

        /// <summary>Mine damage for a district: ENEMY.ENC word 198 + 10·district (district-worker.js:238).</summary>
        public static int MineDamage(EncFile enemy, int district) => (short)enemy.Words[198 + 10 * district];
    }
}
