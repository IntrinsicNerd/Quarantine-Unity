using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>Creative Voice File (RESEARCH §11). Every block is kept; unknown types stay raw.</summary>
    /// <remarks>Type-1 handling follows reference/seabrook-quarantine/Qwebgpu/dos-assets.js readVoice (MIT):
    /// rate = 1e6/(256 − tc), codec 0 = unsigned 8-bit mono. Block framing is the standard VOC layout:
    /// type byte, then (except type 0) a u24 LE body length.</remarks>
    public sealed class Voc
    {
        public const string Magic = "Creative Voice File\x1A";

        public sealed class Block
        {
            public int Offset;  // file offset of the type byte
            public byte Type;   // 0 end, 1 sound, 2 continuation, 3 silence, 4 marker, 5 text, 6 repeat, 7 end repeat, 8 extended, 9 new format
            public byte[] Body = Array.Empty<byte>(); // everything after the u24 length (empty for type 0)
        }

        public ushort DataOffset;    // u16 @0x14, normally 0x1A
        public ushort Version;       // u16 @0x16
        public ushort VersionCheck;  // u16 @0x18, should be ~Version + 0x1234
        public byte[] HeaderExtra = Array.Empty<byte>(); // bytes between 0x1A and DataOffset, if any
        public List<Block> Blocks = new List<Block>();
        public bool HasTerminator;   // a type-0 block was found (otherwise blocks ran to EOF)
        public byte[] Trailing = Array.Empty<byte>(); // bytes after the type-0 block

        public int SampleRate;       // from the first type-1 block (0 if none)
        public byte[] Pcm8Unsigned = Array.Empty<byte>(); // concatenated type-1 samples and type-2 continuations

        public static Voc Read(Stream s)
        {
            string name = FormatError.SourceName(s);
            byte[] b = FormatError.ReadAll(s);
            if (b.Length < 0x1A || Encoding.ASCII.GetString(b, 0, 20) != Magic) throw new FormatException($"{name} @0x0: expected \"Creative Voice File\\x1A\" magic");
            var v = new Voc { DataOffset = U16(b, 0x14), Version = U16(b, 0x16), VersionCheck = U16(b, 0x18) };
            if (v.DataOffset < 0x1A || v.DataOffset > b.Length) throw new FormatException($"{name} @0x14: data offset 0x{v.DataOffset:X} outside 0x1A..file length 0x{b.Length:X}");
            v.HeaderExtra = b.AsSpan(0x1A, v.DataOffset - 0x1A).ToArray();

            var pcm = new MemoryStream();
            int p = v.DataOffset;
            while (p < b.Length)
            {
                var blk = new Block { Offset = p, Type = b[p] };
                if (blk.Type == 0) { v.Blocks.Add(blk); v.HasTerminator = true; p++; break; }
                if (p + 4 > b.Length) throw new FormatException($"{name} @0x{p:X}: block type {blk.Type} header cut off (need 4 bytes)");
                int len = b[p + 1] | b[p + 2] << 8 | b[p + 3] << 16;
                if (p + 4 + len > b.Length) throw new FormatException($"{name} @0x{p:X}: block type {blk.Type} length {len} runs past end of file ({b.Length} bytes)");
                blk.Body = b.AsSpan(p + 4, len).ToArray();
                if (blk.Type == 1)
                {
                    if (len < 2) throw new FormatException($"{name} @0x{p:X}: sound block shorter than its 2-byte header");
                    if (blk.Body[1] != 0) throw new FormatException($"{name} @0x{p + 5:X}: codec {blk.Body[1]} unsupported, expected 0 (8-bit unsigned PCM)");
                    if (v.SampleRate == 0) v.SampleRate = (int)Math.Round(1e6 / (256 - blk.Body[0]));
                    pcm.Write(blk.Body, 2, len - 2);
                }
                else if (blk.Type == 2) pcm.Write(blk.Body, 0, len);
                v.Blocks.Add(blk);
                p += 4 + len;
            }
            v.Trailing = b.AsSpan(p).ToArray();
            v.Pcm8Unsigned = pcm.ToArray();
            return v;
        }

        public static Voc Load(string path) { using var f = File.OpenRead(path); return Read(f); }

        static ushort U16(byte[] b, int p) => (ushort)(b[p] | b[p + 1] << 8);
    }
}
