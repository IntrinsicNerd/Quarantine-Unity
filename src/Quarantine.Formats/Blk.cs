using System.IO;

namespace Quarantine.Formats
{
    // Layouts per reference/seabrook-quarantine/Qwebgpu/district-worker.js:16-74 (readBlocks) and RESEARCH §5.
    // Every record keeps its full on-disk bytes in Raw; the properties only decode them.

    /// <summary>Group 0: floor polygon, 18 bytes.</summary>
    public sealed class FloorRecord
    {
        public const int Size = 18;
        public FloorRecord(byte[] raw) { Raw = raw; }
        public byte[] Raw { get; }

        /// <summary>+0: 1 doubles the 64-unit repeat period (period = 64 * 2^scale).</summary>
        public sbyte TextureScale => (sbyte)Raw[0];
        public byte Unknown0x01 => Raw[1];
        /// <summary>+2 full byte; the engine uses only the low 2 bits (see TextureOrientation).</summary>
        public byte OrientationByte => Raw[2];
        /// <summary>Quarter turns 0–3.</summary>
        public int TextureOrientation => Raw[2] & 3;
        /// <summary>+3: Z = 20 + 4*HeightByte (negative Z is up).</summary>
        public sbyte HeightByte => (sbyte)Raw[3];
        public int Z => 20 + 4 * HeightByte;
        /// <summary>+4 as stored; the engine uses at most 4 (see UsedVertexCount).</summary>
        public sbyte VertexCount => (sbyte)Raw[4];
        public int UsedVertexCount => VertexCount < 0 ? 0 : VertexCount > 4 ? 4 : VertexCount;
        public byte Unknown0x05 => Raw[5];
        /// <summary>Vertex k (0–3) at +6+3k: X, Y in units of 32 world units.</summary>
        public sbyte VertexX(int k) => (sbyte)Raw[6 + 3 * k];
        public sbyte VertexY(int k) => (sbyte)Raw[7 + 3 * k];
        /// <summary>Third byte of vertex k; unused by Seabrook's renderer.</summary>
        public byte VertexUnknown(int k) => Raw[8 + 3 * k];
    }

    /// <summary>Group 1: wall run, 18 bytes on disk (the DOS loader inserts 2 runtime bytes after byte 0).</summary>
    public sealed class WallRecord
    {
        public const int Size = 18;
        public WallRecord(byte[] raw) { Raw = raw; }
        public byte[] Raw { get; }

        short I16(int o) => (short)(Raw[o] | Raw[o + 1] << 8);
        public sbyte Repeats => (sbyte)Raw[0];
        public byte Unknown0x01 => Raw[1];
        public short Dx => I16(2);
        public short Dy => I16(4);
        /// <summary>Height span; top Z = BaseZ − Span.</summary>
        public short Span => I16(6);
        public short StartX => I16(8);
        public short StartY => I16(10);
        public short BaseZ => I16(12);
        /// <summary>Negative = sectioned: one material per repeat; otherwise one material for the whole run.</summary>
        public short Selector => I16(14);
        public ushort Unknown0x10 => (ushort)(Raw[16] | Raw[17] << 8);
        public bool Sectioned => Selector < 0;
        /// <summary>Materials this run consumes from the slot's material list (district-worker.js:45,59).</summary>
        public int MaterialCount => Sectioned ? Repeats : 1;
    }

    /// <summary>Group 2: one material reference.</summary>
    public readonly struct MaterialPair
    {
        public MaterialPair(byte bank, byte image) { Bank = bank; Image = image; }
        /// <summary>Wall: bank 0–15 into DistrictInfo.Banks. Floor: unused by the renderer (Image is the atlas tile).</summary>
        public byte Bank { get; }
        public byte Image { get; }
        public override string ToString() => $"{Bank}:{Image}";
    }

    /// <summary>Group 3: camera-facing sprite placement, 12 bytes.</summary>
    public sealed class Placement
    {
        public const int Size = 12;
        public Placement(byte[] raw) { Raw = raw; }
        public byte[] Raw { get; }

        short I16(int o) => (short)(Raw[o] | Raw[o + 1] << 8);
        public short X => I16(0);
        public short Y => I16(2);
        /// <summary>Bottom Z.</summary>
        public short Z => I16(4);
        /// <summary>Only district 2 uses it (bank index 6+Bank); others always use bank 15. See DistrictInfo.PlacementBankIndex.</summary>
        public short Bank => I16(6);
        public byte Image => Raw[8];
        public byte Unknown0x09 => Raw[9];
        /// <summary>1/64 units: world height = spriteHeight*Scale/64.</summary>
        public short Scale => I16(10);
    }

    public sealed class BlkSlot
    {
        public int Index { get; internal set; }
        /// <summary>Offset of this slot's payload in the file.</summary>
        public long Offset { get; internal set; }
        public FloorRecord[] Floors { get; internal set; } = new FloorRecord[0];
        public WallRecord[] Walls { get; internal set; } = new WallRecord[0];
        /// <summary>All n2 pairs as stored. Only the first quarter is used (see Material).</summary>
        public MaterialPair[] Materials { get; internal set; } = new MaterialPair[0];
        public Placement[] Placements { get; internal set; } = new Placement[0];

        public bool IsEmpty => Floors.Length == 0 && Walls.Length == 0 && Materials.Length == 0 && Placements.Length == 0;
        /// <summary>Materials per variant = n2/16. Materials are numbered floors first (one each), then walls (MaterialCount each).</summary>
        public int VariantStride => Materials.Length / 16;
        /// <summary>Variant v (0–3), material m (0..VariantStride−1). district-mesh.js:55-57.</summary>
        public MaterialPair Material(int variant, int m) => Materials[variant * VariantStride + m];
    }

    /// <summary>District block library. Header u16 version (=1), u16 slot count, then 4×u16 counts per slot, then payloads.</summary>
    public sealed class BlkFile
    {
        public int Version { get; }
        public BlkSlot[] Slots { get; }

        public BlkFile(int version, BlkSlot[] slots) { Version = version; Slots = slots; }

        /// <summary>MAP block ID → slot index. Matches the EXE table DS:ABA8 for all 128 IDs (checked against SKIPIT.EXE).
        /// Verified against data for 5 of 6 districts; SCITY ID 19 maps to an empty slot (docs/FORMATS.md open question 1).
        /// Returns −1 for ID 0 (empty cell).</summary>
        public static int SlotForBlockId(int id) => id - 1;

        public static BlkFile Load(string path) { using var f = File.OpenRead(path); return Read(f); }

        public static BlkFile Read(Stream s)
        {
            var b = FormatError.ReadAll(s);
            int U16(long o)
            {
                if (o + 2 > b.Length) throw FormatError.At(s, o, $"u16, but file ends at 0x{b.Length:X}");
                return b[o] | b[o + 1] << 8;
            }
            int version = U16(0);
            if (version != 1) throw FormatError.At(s, 0, $"BLK version 1, found {version}");
            int count = U16(2);
            if (count == 0) throw FormatError.At(s, 2, "non-zero BLK slot count");
            long at = 4 + 8L * count;
            if (at > b.Length) throw FormatError.At(s, 4, $"{count}-slot directory ({at} bytes), file is {b.Length} bytes");

            byte[] Take(int n)
            {
                if (at + n > b.Length) throw FormatError.At(s, at, $"{n}-byte record, but file ends at 0x{b.Length:X}");
                var r = new byte[n];
                System.Array.Copy(b, at, r, 0, n);
                at += n;
                return r;
            }

            var slots = new BlkSlot[count];
            for (int i = 0; i < count; i++)
            {
                long e = 4 + 8L * i;
                int n0 = U16(e), n1 = U16(e + 2), n2 = U16(e + 4), n3 = U16(e + 6);
                if (n2 % 16 != 0) throw FormatError.At(s, e + 4, $"slot {i}: material pair count divisible by 16, found {n2}");
                var slot = new BlkSlot { Index = i, Offset = at };
                slot.Floors = new FloorRecord[n0];
                for (int j = 0; j < n0; j++) slot.Floors[j] = new FloorRecord(Take(FloorRecord.Size));
                slot.Walls = new WallRecord[n1];
                for (int j = 0; j < n1; j++) slot.Walls[j] = new WallRecord(Take(WallRecord.Size));
                var pairs = Take(2 * n2);
                slot.Materials = new MaterialPair[n2];
                for (int j = 0; j < n2; j++) slot.Materials[j] = new MaterialPair(pairs[2 * j], pairs[2 * j + 1]);
                slot.Placements = new Placement[n3];
                for (int j = 0; j < n3; j++) slot.Placements[j] = new Placement(Take(Placement.Size));
                slots[i] = slot;
            }
            if (at != b.Length) throw FormatError.At(s, at, $"end of file after slot payloads, but {b.Length - at} bytes remain");
            return new BlkFile(version, slots);
        }
    }
}
