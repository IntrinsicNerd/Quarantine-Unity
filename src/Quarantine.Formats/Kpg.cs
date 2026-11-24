using System;
using System.Collections.Generic;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>BAY*.KPG garage animations: u16 1, u16 33, then repeated (u16 length + LZSS bytes) blocks (RESEARCH §14).</summary>
    /// <remarks>Decompressed blocks are kept as bytes; the span-word meaning (SB README:972-987) is not interpreted here.</remarks>
    public sealed class Kpg
    {
        public sealed class Block
        {
            public int Offset;          // file offset of the u16 length
            public int CompressedLength;
            public byte[] Data = Array.Empty<byte>(); // decompressed
        }

        public ushort Version;          // 1
        public ushort FrameLimit;       // 33
        public List<Block> Blocks = new List<Block>();
        public byte[] Trailing = Array.Empty<byte>(); // 0 or 1 byte after the last block (too short for a length word); an overrunning length throws

        public static Kpg Read(Stream s)
        {
            string name = FormatError.SourceName(s);
            byte[] b = FormatError.ReadAll(s);
            if (b.Length < 4) throw new FormatException($"{name} @0x0: expected 4-byte KPG header, file is {b.Length} bytes");
            var k = new Kpg { Version = U16(b, 0), FrameLimit = U16(b, 2) };
            if (k.Version != 1 || k.FrameLimit != 33) throw new FormatException($"{name} @0x0: expected KPG header u16 1, u16 33, got {k.Version}, {k.FrameLimit}");
            int p = 4;
            while (p + 2 <= b.Length)
            {
                int len = U16(b, p);
                if (p + 2 + len > b.Length) throw new FormatException($"{name} @0x{p:X}: block length {len} runs past end of file ({b.Length} bytes)");
                k.Blocks.Add(new Block { Offset = p, CompressedLength = len, Data = Lzss.Decode(b, p + 2, p + 2 + len, name) });
                p += 2 + len;
            }
            k.Trailing = b.AsSpan(p).ToArray();
            return k;
        }

        public static Kpg Load(string path) { using var f = File.OpenRead(path); return Read(f); }

        static ushort U16(byte[] b, int p) => (ushort)(b[p] | b[p + 1] << 8);
    }
}
