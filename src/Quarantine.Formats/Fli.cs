using System;
using System.Collections.Generic;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>Autodesk FLI/FLC header and frame list only; chunks are not decoded (ffmpeg converts these). RESEARCH §12.</summary>
    /// <remarks>Field offsets as in reference/seabrook-quarantine/Qwebgpu/fli.js (MIT): magic @4, frames @6, w/h/depth @8/10/12,
    /// speed @16, first frame @0x80 (FLC: u32 @0x50). Frames are walked while a 0xF1FA header fits, including any beyond the
    /// declared count (FLI files usually carry a "ring" frame that loops back to frame 1).</remarks>
    public sealed class Fli
    {
        public const ushort MagicFli = 0xAF11, MagicFlc = 0xAF12, FrameMagic = 0xF1FA;

        public sealed class Frame
        {
            public int Offset;
            public uint Size;
            public ushort Chunks;
        }

        public uint Size;          // u32 @0, declared file size
        public ushort Magic;
        public ushort FrameCount;  // declared, excludes the ring frame
        public ushort Width, Height, Depth, Flags;
        public uint Speed;         // u16 @0x10 for FLI (1/70 s units), u32 for FLC (ms)
        public int FirstFrameOffset;
        public byte[] Header = Array.Empty<byte>(); // the 128 header bytes, raw
        public List<Frame> Frames = new List<Frame>(); // every 0xF1FA frame found, declared + extra
        public int FileLength;
        public int TrailingOffset; // first byte not covered by a frame header walk
        public int TrailingBytes => FileLength - TrailingOffset;

        public static Fli Read(Stream s)
        {
            string name = FormatError.SourceName(s);
            byte[] b = FormatError.ReadAll(s);
            if (b.Length < 128) throw new FormatException($"{name} @0x0: expected 128-byte FLI header, file is {b.Length} bytes");
            var f = new Fli
            {
                Size = U32(b, 0), Magic = U16(b, 4), FrameCount = U16(b, 6), Width = U16(b, 8), Height = U16(b, 10),
                Depth = U16(b, 12), Flags = U16(b, 14), Header = b.AsSpan(0, 128).ToArray(), FileLength = b.Length,
            };
            if (f.Magic != MagicFli && f.Magic != MagicFlc) throw new FormatException($"{name} @0x4: expected FLI magic 0xAF11/0xAF12, got 0x{f.Magic:X4}");
            f.Speed = f.Magic == MagicFli ? U16(b, 16) : U32(b, 16);
            f.FirstFrameOffset = f.Magic == MagicFlc && U32(b, 0x50) != 0 ? (int)U32(b, 0x50) : 128;
            int p = f.FirstFrameOffset;
            while (p + 16 <= b.Length && U16(b, p + 4) == FrameMagic)
            {
                uint size = U32(b, p);
                if (size < 16 || p + size > b.Length) throw new FormatException($"{name} @0x{p:X}: frame {f.Frames.Count} size {size} invalid (file is {b.Length} bytes)");
                f.Frames.Add(new Frame { Offset = p, Size = size, Chunks = U16(b, p + 6) });
                p += (int)size;
            }
            if (f.Frames.Count < f.FrameCount) throw new FormatException($"{name} @0x{p:X}: found {f.Frames.Count} frames, header declares {f.FrameCount}");
            f.TrailingOffset = p;
            return f;
        }

        public static Fli Load(string path) { using var fs = File.OpenRead(path); return Read(fs); }

        static ushort U16(byte[] b, int p) => (ushort)(b[p] | b[p + 1] << 8);
        static uint U32(byte[] b, int p) => (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }
}
