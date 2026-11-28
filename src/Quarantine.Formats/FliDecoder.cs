using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>
    /// Autodesk FLI/FLC frame decoder, written from the published Autodesk Animator file format (chunk types 4 COLOR_256,
    /// 7 DELTA_FLC/SS2, 11 COLOR_64, 12 DELTA_FLI/LC, 13 BLACK, 15 BYTE_RUN/BRUN, 16 FLI_COPY, 18 PSTAMP skipped).
    /// Frames are decoded in order onto one 8-bit screen; <see cref="Rgb"/> is the current palette as 8-bit RGB.
    /// Checked pixel-exact against ffmpeg's flic decoder (FliDecoderTests, docs/FORMATS.md "Cutscenes").
    /// </summary>
    public sealed class FliDecoder
    {
        public const int ColorFlc = 4, DeltaFlc = 7, Color64 = 11, DeltaFli = 12, Black = 13, Brun = 15, Copy = 16, Pstamp = 18;

        public Fli Header { get; }
        public int Width => Header.Width;
        public int Height => Header.Height;
        /// <summary>The declared frames (the ring frame that loops back to frame 1 is not played).</summary>
        public int FrameCount => Header.FrameCount;
        /// <summary>FLI speed is in 1/70 s jiffies, FLC in milliseconds.</summary>
        public double FrameSeconds => Header.Magic == Fli.MagicFli ? Header.Speed / 70.0 : Header.Speed / 1000.0;
        /// <summary>Width*Height palette indices, row-major, top row first.</summary>
        public byte[] Pixels { get; }
        /// <summary>768 bytes of 8-bit RGB (COLOR_64's 6-bit values scaled as (v&lt;&lt;2)|(v&gt;&gt;4)).</summary>
        public byte[] Rgb { get; } = new byte[768];
        public Palette Palette => Palette.FromRgb8(Rgb);
        /// <summary>The next frame <see cref="Next"/> decodes; 0 before the first.</summary>
        public int FrameIndex { get; private set; }
        /// <summary>Chunk type -> how many were decoded so far.</summary>
        public Dictionary<int, int> ChunkCounts { get; } = new Dictionary<int, int>();

        readonly byte[] b;
        readonly string name;

        public FliDecoder(byte[] file, string name = "FLI")
        {
            b = file ?? throw new ArgumentNullException(nameof(file));
            this.name = name;
            Header = Fli.Read(new MemoryStream(file));
            if (Header.Depth != 8 && Header.Depth != 0) throw new FormatException($"{name} @0xC: depth {Header.Depth}, only 8-bit is supported");
            Pixels = new byte[Width * Height];
        }

        public static FliDecoder Load(string path) => new FliDecoder(File.ReadAllBytes(path), Path.GetFileName(path));

        /// <summary>Decodes the next frame (after the last declared frame it wraps to the ring frame and on). False when none is left.</summary>
        public bool Next()
        {
            if (FrameIndex >= Header.Frames.Count) return false;
            var f = Header.Frames[FrameIndex];
            int p = f.Offset + 16, end = f.Offset + (int)f.Size;
            for (int c = 0; c < f.Chunks; c++)
            {
                if (p + 6 > end) throw Err(p, $"frame {FrameIndex} chunk {c} header runs past the frame end 0x{end:X}");
                int size = (int)U32(p), type = U16(p + 4);
                if (size < 6 || p + size > end) throw Err(p, $"frame {FrameIndex} chunk {c} (type {type}) size {size} invalid");
                Chunk(type, p + 6, p + size);
                ChunkCounts[type] = ChunkCounts.TryGetValue(type, out int n) ? n + 1 : 1;
                p += size;
            }
            FrameIndex++;
            return true;
        }

        /// <summary>Restarts at frame 0 with a black screen and palette.</summary>
        public void Rewind() { FrameIndex = 0; Array.Clear(Pixels, 0, Pixels.Length); Array.Clear(Rgb, 0, Rgb.Length); }

        void Chunk(int type, int p, int end)
        {
            switch (type)
            {
                case ColorFlc: case Color64: Colors(p, type == Color64); break;
                case Black: Array.Clear(Pixels, 0, Pixels.Length); break;
                case Copy:
                    if (end - p < Pixels.Length) throw Err(p, $"COPY chunk has {end - p} bytes, needs {Pixels.Length}");
                    Buffer.BlockCopy(b, p, Pixels, 0, Pixels.Length); break;
                case Brun: ByteRun(p); break;
                case DeltaFli: Lc(p); break;
                case DeltaFlc: Ss2(p); break;
                case Pstamp: break; // thumbnail, not shown
                default: throw Err(p - 6, $"frame {FrameIndex}: unsupported chunk type {type}");
            }
        }

        void Colors(int p, bool six)
        {
            int packets = U16(p); p += 2;
            int i = 0;
            for (int k = 0; k < packets; k++)
            {
                i += b[p++];
                int n = b[p++]; if (n == 0) n = 256;
                for (int j = 0; j < n && i < 256; j++, i++)
                    for (int c = 0; c < 3; c++)
                    {
                        int v = b[p++];
                        Rgb[i * 3 + c] = six ? (byte)((v & 63) << 2 | (v & 63) >> 4) : (byte)v;
                    }
            }
        }

        void ByteRun(int p)
        {
            for (int y = 0; y < Height; y++)
            {
                p++; // packet count: unreliable in wide files, run by width instead
                int x = 0, row = y * Width;
                while (x < Width)
                {
                    int n = (sbyte)b[p++];
                    if (n >= 0) { byte v = b[p++]; for (int j = 0; j < n && x < Width; j++) Pixels[row + x++] = v; }
                    else for (int j = 0; j < -n && x < Width; j++) Pixels[row + x++] = b[p++];
                }
            }
        }

        void Lc(int p)
        {
            int y = U16(p), lines = U16(p + 2); p += 4;
            for (int l = 0; l < lines; l++, y++)
            {
                int packets = b[p++], x = 0, row = y * Width;
                for (int k = 0; k < packets; k++)
                {
                    x += b[p++];
                    int n = (sbyte)b[p++];
                    if (n >= 0) { for (int j = 0; j < n; j++) Put(row, x++, b[p++]); }
                    else { byte v = b[p++]; for (int j = 0; j < -n; j++) Put(row, x++, v); }
                }
            }
        }

        void Ss2(int p)
        {
            int lines = U16(p); p += 2;
            int y = 0;
            for (int l = 0; l < lines; l++)
            {
                int packets;
                while (true)
                {
                    int w = U16(p); p += 2;
                    if ((w & 0xC000) == 0xC000) y += 0x10000 - w;          // skip lines
                    else if ((w & 0xC000) == 0x8000) Put(y * Width, Width - 1, (byte)w); // last pixel of the line
                    else { packets = w; break; }
                }
                int x = 0, row = y * Width;
                for (int k = 0; k < packets; k++)
                {
                    x += b[p++];
                    int n = (sbyte)b[p++];
                    if (n >= 0) { for (int j = 0; j < 2 * n; j++) Put(row, x++, b[p++]); }
                    else { byte v0 = b[p++], v1 = b[p++]; for (int j = 0; j < -n; j++) { Put(row, x++, v0); Put(row, x++, v1); } }
                }
                y++;
            }
        }

        void Put(int row, int x, byte v) { if (x >= 0 && x < Width && row + x < Pixels.Length) Pixels[row + x] = v; }

        FormatException Err(int at, string msg) => new FormatException($"{name} @0x{at:X}: {msg}");
        int U16(int p) => b[p] | b[p + 1] << 8;
        uint U32(int p) => (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    /// <summary>
    /// The intro and ending sequences as SKIPIT.EXE runs them (docs/DECOMP_LOG.md "cutscenes"): file names, still order,
    /// and the story scroll text, all read from the EXE at run time. <see cref="DrawScroll"/> is draw_story_scroll_window
    /// (0x4A104) + draw_story_glyph_mask (0x49FD0): centred FONT.SPR lines that brighten the picture under them.
    /// </summary>
    public static class StoryScript
    {
        const int DataObject = 0x7D600; // as Campaign: DS offset -> file offset
        /// <summary>scroll_intro_or_ending_text: the text pointer for intro (0) and ending (1).</summary>
        public static readonly int[] TextDs = { 0xB540, 0xBD35 };
        public const int StillNamesDs = 0x64BC, StillRangeDs = 0x64D8, CreditNamesDs = 0x3C24, Credits = 4;
        /// <summary>After the text's end comes into view the scroll goes on this many steps (intro 0x6E, ending 0x28).</summary>
        public static readonly int[] TailSteps = { 0x6E, 0x28 };
        /// <summary>13 lines of 8 px, starting 10 px down; glyph rows outside 6..0x72 are not drawn.</summary>
        public const int Lines = 13, LineHeight = 8, TopY = 10, ClipTop = 6, ClipBottom = 0x72;

        static void Check(byte[] exe) { if (exe == null || exe.Length < DataObject + 0xC000) throw new FormatException("SKIPIT.EXE: too short for the story tables (data object at 0x7D600)"); }
        static int Ptr(byte[] exe, int ds) => BitConverter.ToInt32(exe, DataObject + ds) & 0xFFFFF;
        static int Word(byte[] exe, int ds) => (short)(exe[DataObject + ds] | exe[DataObject + ds + 1] << 8);

        public static string String(byte[] exe, int ds, int max = 4096)
        {
            var sb = new StringBuilder();
            for (int i = DataObject + ds; i < exe.Length && exe[i] != 0 && sb.Length < max; i++) sb.Append((char)exe[i]);
            return sb.ToString();
        }

        /// <summary>show_story_stills(mode): the IMG files shown, from DS:64BC[start..end) with (start, end) at DS:64D8[mode].</summary>
        public static string[] Stills(byte[] exe, int mode)
        {
            Check(exe);
            int start = Word(exe, StillRangeDs + 4 * mode), end = Word(exe, StillRangeDs + 4 * mode + 2);
            if (start < 0 || end > 16 || end < start) throw new FormatException($"SKIPIT.EXE DS:{StillRangeDs + 4 * mode:X}: still range {start}..{end} invalid");
            var r = new string[end - start];
            for (int i = start; i < end; i++) r[i - start] = String(exe, Ptr(exe, StillNamesDs + 4 * i), 13).ToUpperInvariant();
            return r;
        }

        /// <summary>play_ending's CRED1..4 names from DS:3C24.</summary>
        public static string[] CreditImages(byte[] exe)
        {
            Check(exe);
            var r = new string[Credits];
            for (int i = 0; i < Credits; i++) r[i] = String(exe, Ptr(exe, CreditNamesDs + 4 * i), 13).ToUpperInvariant();
            return r;
        }

        public static string Text(byte[] exe, int mode) { Check(exe); return String(exe, TextDs[mode]); }

        /// <summary>The 4 brightening tables scroll_intro_or_ending_text builds from the screen's 6-bit DAC palette: table k
        /// maps each colour to the palette entry nearest (r,g,b)+40-11k, clamped at 63. The EXE's search
        /// (find_palette_color_in_range, tolerance argument 10) is not decoded: nearest by squared distance is Likely.</summary>
        public static byte[][] ShadeTables(Palette pal)
        {
            var v = new int[768];
            for (int i = 0; i < 768; i++) v[i] = pal.Rgb[i] >> 2; // back to the 6-bit DAC values the EXE works in
            var t = new byte[4][];
            for (int k = 0; k < 4; k++)
            {
                t[k] = new byte[256];
                for (int i = 0; i < 256; i++)
                {
                    int r = Math.Min(63, v[i * 3] + 40 - 11 * k), g = Math.Min(63, v[i * 3 + 1] + 40 - 11 * k), bl = Math.Min(63, v[i * 3 + 2] + 40 - 11 * k);
                    int best = 0, bestD = int.MaxValue;
                    for (int j = 0; j < 256; j++)
                    {
                        int dr = v[j * 3] - r, dg = v[j * 3 + 1] - g, db = v[j * 3 + 2] - bl, d = dr * dr + dg * dg + db * db;
                        if (d < bestD) { bestD = d; best = j; }
                    }
                    t[k][i] = (byte)best;
                }
            }
            return t;
        }

        /// <summary>Draws one scroll step (<paramref name="step"/> pixels scrolled) onto <paramref name="screen"/>, which holds
        /// the background. True once the text's end is in view (the caller then runs <see cref="TailSteps"/> more steps).</summary>
        public static bool DrawScroll(byte[] screen, int pitch, string text, int step, SprFile font, byte[][] shades)
        {
            var lines = text.Split('\n'); // the last segment is the one ending at the NUL
            int first = step >> 3, rows = screen.Length / pitch;
            var mask = new byte[screen.Length];
            int y = TopY - (step & 7);
            for (int row = 0; row < Lines; row++, y += LineHeight)
            {
                int li = first + row;
                if (li >= lines.Length - 1) { Apply(screen, mask, pitch, rows, shades); return true; }
                string line = lines[li];
                int x = 0;
                foreach (char c in line) x += Glyph(font, c)?.Width ?? 0;
                x = 160 - (x >> 1);
                foreach (char c in line)
                {
                    var g = Glyph(font, c);
                    if (g == null) continue;
                    for (int gy = 0; gy < g.Height; gy++)
                        for (int gx = 0; gx < g.Width; gx++)
                        {
                            int sx = x + gx, sy = y + gy;
                            // only '#' (0x23) pixels count: FONT.SPR also holds 0x25-0x2B, which the EXE's glyph test skips
                            if (g.Pixels[gy * g.Width + gx] == 0x23 && sx >= 0 && sx < pitch && sy >= 0 && sy < rows) mask[sy * pitch + sx] = 1;
                        }
                    x += g.Width;
                }
            }
            Apply(screen, mask, pitch, rows, shades);
            return false;
        }

        static SprFrame? Glyph(SprFile font, char c) => c >= 32 && c - 32 < font.Frames.Count ? font.Frames[c - 32] : null;

        static void Apply(byte[] screen, byte[] mask, int pitch, int rows, byte[][] shades)
        {
            for (int sy = ClipTop; sy <= ClipBottom && sy < rows; sy++)
            {
                // edge bands fade the text in and out: <10 / >0x6E, <14 / >0x6A, <=0x11 / >=0x67, else full
                var t = sy < 10 || sy > 0x6E ? shades[3] : sy < 14 || sy > 0x6A ? shades[2] : sy <= 0x11 || sy >= 0x67 ? shades[1] : shades[0];
                for (int i = sy * pitch, e = i + pitch; i < e; i++) if (mask[i] != 0) screen[i] = t[screen[i]];
            }
        }
    }
}
