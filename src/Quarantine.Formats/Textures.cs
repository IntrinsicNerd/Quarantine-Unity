using System;
using System.IO;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>Per-district file names. District index is the engine's (also the %d of TEXTURE%d.DAT, DATA%d, ANIM%d, OBJ%d, FLOOR%d).</summary>
    public sealed class DistrictInfo
    {
        public DistrictInfo(int index, string stem, string name, string floorImg, string skyImg, string[] banks)
        {
            Index = index; Stem = stem; Name = name; FloorImg = floorImg; SkyImg = skyImg; Banks = banks;
        }

        public int Index { get; }
        /// <summary>E.g. "KCITY"; MAP/BLK/BSP are Stem + extension (identical to the EXE tables DS:66B0/ADAC/ADC4).</summary>
        public string Stem { get; }
        /// <summary>In-game district name (EXE table DS:C7DC).</summary>
        public string Name { get; }
        public string MapFile => Stem + ".MAP";
        public string BlkFile => Stem + ".BLK";
        public string BspFile => Stem + ".BSP";
        /// <summary>Floor atlas: 320×200 IMAGEX, 5×3 tiles of 64×64; floor material Image = tile index (0–14).
        /// Its palette is the district palette.</summary>
        public string FloorImg { get; }
        public string SkyImg { get; }
        /// <summary>The 16 SPR banks a material/placement bank number indexes (EXE table DS:64E8 + district*64).
        /// Wall materials use banks 0–14 (wall SPRs, 12 × 64×64). Bank 15 is the object bank for placements.
        /// District 2 (PCITY) differs: banks 0–5 are walls, 6–14 are POBJECT1–9, 15 repeats POBJECT9.</summary>
        public string[] Banks { get; }

        /// <summary>Bank index a placement draws from: 6 + Placement.Bank in district 2, else 15
        /// (reference/seabrook-quarantine/Qwebgpu/district-mesh.js:376-377, EXE 0x40A17).</summary>
        public int PlacementBankIndex(Placement p) => Index == 2 ? 6 + p.Bank : 15;

        public string TextureDat => $"TEXTURE{Index}.DAT";
    }

    public static class Textures
    {
        // Decoded from SKIPIT.EXE (Sept 1994 CD build, 572,501 bytes, LE data object at file 0x7D600) by ReadDistrictsFromExe.
        // DS tables: MAP 0x66B0, BLK 0xADAC, BSP 0xADC4, floor 0x6680, sky 0x6698, names 0xC7DC (u32 string pointers
        // per district), wall banks 0x64E8 + district*64 (16 pointers). Table addresses from
        // reference/seabrook-quarantine/Qwebgpu/dos-assets.js:34-35,64,79. The EXE stores lower/mixed case; DOS is case-blind.
        public static readonly DistrictInfo[] Districts =
        {
            new DistrictInfo(0, "CITY", "OLD KEMO", "FLOOR.IMG", "SKY.IMG", Seq("WALL", 1, 15, "OBJECTS.SPR")),
            new DistrictInfo(1, "KCITY", "DOWNTOWN CORE", "KFLOOR.IMG", "KSKY.IMG", Seq("KWALL", 1, 15, "KOBJECTS.SPR")),
            new DistrictInfo(2, "PCITY", "THE PARKLANDS", "PFLOOR.IMG", "PSKY.IMG", Concat(Seq("PWALL", 1, 6), Seq("POBJECT", 1, 9, "POBJECT9.SPR"))),
            new DistrictInfo(3, "JCITY", "THE PROJECTS", "JFLOOR.IMG", "JSKY.IMG", Seq("JWALL", 1, 15, "JOBJECTS.SPR")),
            new DistrictInfo(4, "WCITY", "THE WHARF", "WFLOOR.IMG", "WSKY.IMG", Seq("WWALL", 1, 15, "WOBJECTS.SPR")),
            // SCITY reuses CITY's sky (same pointer in the EXE); its panorama flag DS:97AA[5] is 0 (flat sky colour).
            new DistrictInfo(5, "SCITY", "THE UNDERGROUND", "SFLOOR.IMG", "SKY.IMG", Seq("SWALL", 1, 15, "SOBJECTS.SPR")),
        };

        public static DistrictInfo? ForStem(string stem) =>
            Array.Find(Districts, d => d.Stem.Equals(stem, StringComparison.OrdinalIgnoreCase));

        static string[] Seq(string prefix, int first, int last, params string[] tail)
        {
            var r = new string[last - first + 1 + tail.Length];
            for (int i = first; i <= last; i++) r[i - first] = $"{prefix}{i}.SPR";
            tail.CopyTo(r, last - first + 1);
            return r;
        }

        static string[] Concat(string[] a, string[] b) { var r = new string[a.Length + b.Length]; a.CopyTo(r, 0); b.CopyTo(r, a.Length); return r; }

        internal const int ExeLength = 572501, DataObject = 0x7D600;

        /// <summary>Re-derives the table from SKIPIT.EXE (only the Sept 1994 CD build is supported). Used to check Districts.</summary>
        public static DistrictInfo[] ReadDistrictsFromExe(byte[] exe)
        {
            if (exe.Length != ExeLength || exe[0] != 'M' || exe[1] != 'Z')
                throw new FormatException($"SKIPIT.EXE: expected the Sept 1994 CD build ({ExeLength} bytes, MZ), got {exe.Length} bytes");
            string At(int ds)
            {
                long o = DataObject + (long)BitConverter.ToUInt32(exe, DataObject + ds);
                int end = Array.IndexOf(exe, (byte)0, (int)o);
                if (o >= exe.Length || end < 0 || end - o > 64) throw new FormatException($"SKIPIT.EXE @DS:0x{ds:X}: string pointer to 0x{o:X} is not a short C string");
                return Encoding.ASCII.GetString(exe, (int)o, end - (int)o).ToUpperInvariant();
            }
            var r = new DistrictInfo[6];
            for (int d = 0; d < 6; d++)
            {
                var banks = new string[16];
                for (int i = 0; i < 16; i++) banks[i] = At(0x64E8 + d * 64 + i * 4);
                var stem = Path.GetFileNameWithoutExtension(At(0x66B0 + d * 4));
                // DistrictInfo derives BLK/BSP names from the stem; make sure the EXE agrees.
                if (At(0xADAC + d * 4) != stem + ".BLK" || At(0xADC4 + d * 4) != stem + ".BSP")
                    throw new FormatException($"SKIPIT.EXE district {d}: BLK/BSP names don't match MAP stem {stem}");
                r[d] = new DistrictInfo(d, stem, At(0xC7DC + d * 4), At(0x6680 + d * 4), At(0x6698 + d * 4), banks);
            }
            return r;
        }
    }
}
