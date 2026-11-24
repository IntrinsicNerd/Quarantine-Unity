using System;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>KEMOMAP*.ZZZ: 768-byte 6-bit palette + LZSS stream → 320×200 indexed pixels (RESEARCH §15).</summary>
    /// <remarks>Layout from reference/seabrook-quarantine/Qwebgpu/map-view.js (readOverlay, MIT). The LZSS stream runs to EOF,
    /// so every input byte is consumed; the output must be exactly 64,000 bytes.</remarks>
    public sealed class Zzz
    {
        public const int Width = 320, Height = 200, PixelCount = Width * Height, PaletteSize = 768;

        public byte[] Palette6 = Array.Empty<byte>();   // 256 × RGB, 0..63, kept raw
        public byte[] Pixels = Array.Empty<byte>();     // 64,000 palette indices, row-major
        public int CompressedBytes;                     // file length − 768 (all consumed; no trailing data possible)

        public static Zzz Read(Stream s)
        {
            string name = FormatError.SourceName(s);
            byte[] b = FormatError.ReadAll(s);
            if (b.Length <= PaletteSize) throw new FormatException($"{name} @0x0: expected 768-byte palette plus LZSS data, file is {b.Length} bytes");
            var z = new Zzz
            {
                Palette6 = b.AsSpan(0, PaletteSize).ToArray(),
                Pixels = Lzss.Decode(b, PaletteSize, b.Length, name, PixelCount),
                CompressedBytes = b.Length - PaletteSize,
            };
            if (z.Pixels.Length != PixelCount) throw new FormatException($"{name} @0x{b.Length:X}: LZSS decoded {z.Pixels.Length} bytes, expected {PixelCount}");
            return z;
        }

        public static Zzz Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }
}
