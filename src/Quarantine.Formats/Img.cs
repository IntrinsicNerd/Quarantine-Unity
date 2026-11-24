using System;
using System.Collections.Generic;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>A GIF extension block kept verbatim: label byte plus its concatenated sub-block data.</summary>
    public sealed class GifExtension
    {
        public long Offset;
        public byte Label;
        public byte[] Data = Array.Empty<byte>();
    }

    /// <summary>IMAGEX picture: GIF87a with the signature replaced by "IMAGEX" (Verified: 43 files, all 320x200, flags&amp;0x87 = 0x87).
    /// Only one image per file is supported (all retail files have one).</summary>
    public sealed class ImgFile
    {
        public const string Signature = "IMAGEX";

        /// <summary>The 13-byte header (signature, logical screen descriptor) as stored.</summary>
        public byte[] Header = Array.Empty<byte>();
        public int Width, Height;            // logical screen, 0x06 / 0x08
        public byte Flags, Background, Aspect; // 0x0A, 0x0B, 0x0C
        /// <summary>Global colour table at 0x0D (8-bit, as stored).</summary>
        public Palette Palette = null!;
        public List<GifExtension> Extensions = new List<GifExtension>();

        // Image descriptor (0x2C)
        public long ImageOffset;
        public int Left, Top, ImageWidth, ImageHeight;
        public byte ImageFlags;
        public bool Interlaced => (ImageFlags & 0x40) != 0;
        /// <summary>Local colour table if the descriptor has one (raw bytes), else null.</summary>
        public byte[]? LocalTable;
        public int MinCodeSize;
        /// <summary>ImageWidth*ImageHeight palette indices, row-major, de-interlaced.</summary>
        public byte[] Indices = Array.Empty<byte>();
        /// <summary>True if the LZW stream ended with the end-of-information code; false if the data simply ran out after the last pixel.</summary>
        public bool LzwEndCode;
        /// <summary>Bytes after the 0x3B trailer (empty if none).</summary>
        public byte[] TrailingBytes = Array.Empty<byte>();

        public static ImgFile Load(string path)
        {
            using (var f = File.OpenRead(path)) return Read(f);
        }

        /// <summary>True if the stream starts with "IMAGEX". Restores the position when the stream can seek.</summary>
        public static bool IsImagex(Stream s)
        {
            long at = s.CanSeek ? s.Position : 0;
            var b = new byte[6];
            int got = 0;
            while (got < 6) { int r = s.Read(b, got, 6 - got); if (r <= 0) break; got += r; }
            if (s.CanSeek) s.Position = at;
            return got == 6 && System.Text.Encoding.ASCII.GetString(b) == Signature;
        }

        public static ImgFile Read(Stream s)
        {
            if (!IsImagex(s)) throw FormatError.At(s, 0, "not an IMAGEX image (expected signature \"IMAGEX\"; MISSIL*.IMG are text files)");
            byte[] d = FormatError.ReadAll(s);
            int pos = 0;
            byte U8() { if (pos >= d.Length) throw FormatError.At(s, pos, "unexpected end of data"); return d[pos++]; }
            int U16() { int v = U8(); return v | (U8() << 8); }
            byte[] Bytes(int n)
            {
                if (pos + n > d.Length) throw FormatError.At(s, pos, $"unexpected end of data (wanted {n} bytes)");
                var r = new byte[n]; Buffer.BlockCopy(d, pos, r, 0, n); pos += n; return r;
            }
            byte[] SubBlocks()
            {
                var ms = new MemoryStream();
                for (int n; (n = U8()) != 0;) ms.Write(Bytes(n), 0, n);
                return ms.ToArray();
            }

            var img = new ImgFile();
            pos = 6;
            img.Width = U16(); img.Height = U16();
            img.Flags = U8(); img.Background = U8(); img.Aspect = U8();
            img.Header = new byte[13]; Buffer.BlockCopy(d, 0, img.Header, 0, 13);
            if ((img.Flags & 0x87) != 0x87) throw FormatError.At(s, 0x0A, $"flags 0x{img.Flags:X2}: expected a 256-entry global colour table (flags & 0x87 = 0x87)");
            img.Palette = Palette.FromRgb8(Bytes(768));

            bool haveImage = false;
            while (true)
            {
                long at = pos;
                byte tag = U8();
                if (tag == 0x3B) break;
                if (tag == 0x21)
                {
                    var ext = new GifExtension { Offset = at, Label = U8() };
                    ext.Data = SubBlocks();
                    img.Extensions.Add(ext);
                }
                else if (tag == 0x2C)
                {
                    if (haveImage) throw FormatError.At(s, at, "second image descriptor; only one image per file is supported");
                    haveImage = true;
                    img.ImageOffset = at;
                    img.Left = U16(); img.Top = U16(); img.ImageWidth = U16(); img.ImageHeight = U16();
                    img.ImageFlags = U8();
                    if ((img.ImageFlags & 0x80) != 0) img.LocalTable = Bytes(3 * (2 << (img.ImageFlags & 7)));
                    long lzwAt = pos;
                    img.MinCodeSize = U8();
                    byte[] lzw = SubBlocks();
                    var lin = DecodeLzw(s, lzwAt, lzw, img.MinCodeSize, img.ImageWidth * img.ImageHeight, out img.LzwEndCode);
                    img.Indices = img.Interlaced ? Deinterlace(lin, img.ImageWidth, img.ImageHeight) : lin;
                }
                else throw FormatError.At(s, at, $"block 0x{tag:X2}: expected 0x21 extension, 0x2C image or 0x3B trailer");
            }
            if (!haveImage) throw FormatError.At(s, pos - 1, "trailer reached with no image descriptor");
            img.TrailingBytes = Bytes(d.Length - pos);
            return img;
        }

        /// <summary>GIF LZW: LSB-first codes, width minCode+1 growing to 12, clear = 1&lt;&lt;minCode, end = clear+1.
        /// Throws unless exactly pixelCount indices come out. A full table (4096) is kept until the next clear (deferred clear).</summary>
        public static byte[] DecodeLzw(Stream? src, long offset, byte[] data, int minCode, int pixelCount, out bool endCode)
        {
            FormatException Err(string m) => src != null ? FormatError.At(src, offset, "LZW: " + m) : new FormatException("LZW: " + m);
            if (minCode < 2 || minCode > 8) throw Err($"min code size {minCode}; expected 2..8");
            int clear = 1 << minCode, end = clear + 1;
            var prefix = new short[4096];
            var suffix = new byte[4096];
            var first = new byte[4096]; // first byte of each code's string
            var len = new short[4096];
            for (int i = 0; i < clear; i++) { suffix[i] = (byte)i; first[i] = (byte)i; len[i] = 1; }
            var o = new byte[pixelCount];
            int written = 0, bits = minCode + 1, next = clear + 2, prev = -1;
            long bit = 0, totalBits = (long)data.Length * 8;
            endCode = false;
            while (bit + bits <= totalBits)
            {
                int code = 0;
                for (int k = 0; k < bits; k++, bit++)
                    code |= ((data[bit >> 3] >> (int)(bit & 7)) & 1) << k;
                if (code == clear) { bits = minCode + 1; next = clear + 2; prev = -1; continue; }
                if (code == end) { endCode = true; break; }
                if (prev < 0)
                {
                    if (code >= clear) throw Err($"code {code} at bit {bit - bits} before any literal; expected < {clear}");
                }
                else if (code > next || (code == next && next >= 4096)) throw Err($"code {code} at bit {bit - bits} beyond table size {next}");

                int strCode = code < next ? code : prev; // KwKwK case: string(prev) + first(prev)
                int n = code < next ? len[code] : len[prev] + 1;
                if (written + n > pixelCount) throw Err($"stream produces more than {pixelCount} pixels");
                int p = written + n - 1;
                if (code == next) o[p--] = first[prev];
                for (int c = strCode; ; c = prefix[c]) { o[p--] = suffix[c]; if (len[c] == 1) break; }
                byte firstByte = o[written];
                written += n;

                if (prev >= 0 && next < 4096)
                {
                    prefix[next] = (short)prev; suffix[next] = firstByte; first[next] = first[prev]; len[next] = (short)(len[prev] + 1);
                    next++;
                    if (next == 1 << bits && bits < 12) bits++;
                }
                prev = code;
            }
            if (written != pixelCount) throw Err($"stream ended after {written} of {pixelCount} pixels");
            return o;
        }

        static byte[] Deinterlace(byte[] src, int w, int h)
        {
            var o = new byte[src.Length];
            int row = 0;
            int[] start = { 0, 4, 2, 1 }, step = { 8, 8, 4, 2 };
            for (int pass = 0; pass < 4; pass++)
                for (int y = start[pass]; y < h; y += step[pass])
                    Buffer.BlockCopy(src, w * row++, o, w * y, w);
            return o;
        }
    }
}
