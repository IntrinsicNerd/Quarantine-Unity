using System.IO;

namespace Quarantine.Formats
{
    /// <summary>One MAP tile word, decoded. Bit layout per docs/FORMATS.md "Tile-word bits" (RESEARCH §4).</summary>
    public readonly struct MapCell
    {
        public MapCell(ushort raw) { Raw = raw; }

        public ushort Raw { get; }
        /// <summary>Bits 0–6. 0 = empty cell; otherwise BLK slot BlockId−1 (see BlkFile.SlotForBlockId).</summary>
        public int BlockId => Raw & 0x7F;
        /// <summary>Bit 7: actor-scanner latch. Never set in shipped MAPs.</summary>
        public bool Latch => (Raw & 0x80) != 0;
        /// <summary>Bits 8–9: material variant 0–3.</summary>
        public int Variant => (Raw >> 8) & 3;
        /// <summary>Bits 10–15: map-marker actor type (1–3 = mines in KCITY; other values unknown).</summary>
        public int Marker => Raw >> 10;

        public override string ToString() => $"0x{Raw:X4} (block {BlockId}, var {Variant}, marker {Marker}{(Latch ? ", latch" : "")})";
    }

    /// <summary>District tile grid: u16 width, u16 height, then width×height u16 words, row-major.
    /// Layout per reference/seabrook-quarantine/Qwebgpu/district-worker.js:5-14.</summary>
    public sealed class MapFile
    {
        public int Width { get; }
        public int Height { get; }
        /// <summary>Raw tile words, row-major: cell (x,y) is Words[x + y*Width].</summary>
        public ushort[] Words { get; }

        public MapFile(int width, int height, ushort[] words) { Width = width; Height = height; Words = words; }

        public MapCell this[int x, int y] => new MapCell(Words[x + y * Width]);

        public static MapFile Load(string path) { using var f = File.OpenRead(path); return Read(f); }

        public static MapFile Read(Stream s)
        {
            var b = FormatError.ReadAll(s);
            if (b.Length < 4) throw FormatError.At(s, 0, $"MAP header (4 bytes), file is {b.Length} bytes");
            int w = b[0] | b[1] << 8, h = b[2] | b[3] << 8;
            long expected = 4 + 2L * w * h;
            if (w == 0 || h == 0 || b.Length != expected)
                throw FormatError.At(s, 0, $"MAP size 4+2*{w}*{h} = {expected} bytes, file is {b.Length} bytes");
            var words = new ushort[w * h];
            for (int i = 0; i < words.Length; i++) words[i] = (ushort)(b[4 + 2 * i] | b[5 + 2 * i] << 8);
            return new MapFile(w, h, words);
        }
    }
}
