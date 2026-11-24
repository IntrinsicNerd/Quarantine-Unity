using System;
using System.Collections.Generic;
using System.IO;

namespace Quarantine.Formats
{
    public enum SprLayout { Linear, Planar }

    /// <summary>One SPR entry. <see cref="Pixels"/> are palette indices exactly as stored (w*h bytes).</summary>
    public sealed class SprFrame
    {
        public int Width { get; }
        public int Height { get; }
        public byte[] Pixels { get; }

        public SprFrame(int width, int height, byte[] pixels)
        {
            if (pixels.Length != width * height) throw new ArgumentException($"pixels must be {width}x{height}={width * height} bytes, got {pixels.Length}.");
            Width = width; Height = height; Pixels = pixels;
        }

        /// <summary>Converts a 4-plane VGA frame to row-major. Stored order is plane 0..3, each plane h rows of w/4 bytes;
        /// plane p, row y, byte i is pixel (4*i + p, y).</summary>
        /// <remarks>Ported from mattseabrook/Quarantine (MIT) Qwebgpu/map-view.js stamp(): source[((x&amp;3)*height+y)*stride+(x&gt;&gt;2)].</remarks>
        public byte[] Deplanarize()
        {
            if (Width % 4 != 0) throw new InvalidOperationException($"planar frame width must be a multiple of 4, got {Width}.");
            int stride = Width / 4;
            var o = new byte[Pixels.Length];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    o[y * Width + x] = Pixels[((x & 3) * Height + y) * stride + (x >> 2)];
            return o;
        }
    }

    /// <summary>SPR image bank: u8 count, count (w,h) u8 pairs, then w*h index bytes per entry back to back (Verified, all 366 files).</summary>
    public sealed class SprFile
    {
        public List<SprFrame> Frames { get; } = new List<SprFrame>();

        public static SprFile Load(string path)
        {
            using (var f = File.OpenRead(path)) return Read(f);
        }

        public static SprFile Read(Stream s)
        {
            byte[] d = FormatError.ReadAll(s);
            if (d.Length < 1) throw FormatError.At(s, 0, "empty file; expected SPR entry count");
            int n = d[0];
            int pos = 1 + 2 * n;
            if (d.Length < pos) throw FormatError.At(s, d.Length, $"directory of {n} entries needs {pos} bytes, file has {d.Length}");
            var spr = new SprFile();
            for (int i = 0; i < n; i++)
            {
                int w = d[1 + 2 * i], h = d[2 + 2 * i];
                if (pos + w * h > d.Length) throw FormatError.At(s, pos, $"entry {i} ({w}x{h}) needs {w * h} pixel bytes, only {d.Length - pos} left");
                var px = new byte[w * h];
                Buffer.BlockCopy(d, pos, px, 0, px.Length);
                spr.Frames.Add(new SprFrame(w, h, px));
                pos += px.Length;
            }
            if (pos != d.Length) throw FormatError.At(s, pos, $"{d.Length - pos} bytes left after {n} entries; expected end of file");
            return spr;
        }

        /// <summary>Pixel order per mattseabrook/Quarantine (MIT) Qwebgpu, or null when no reference says.
        /// There is no heuristic: the file does not record its layout.</summary>
        /// <remarks>Planar (readSpriteBank default planar:true, drawn by drawSprite/stamp): COPYFONT, SAVEFONT, ASKFONT, OPTIONC,
        /// WAYP2, MAPICONS, WHEELSPR (main.js, menu.js, map-view.js, district-worker.js:224).
        /// Linear (planar:false or row-major reader): the district wall banks named by the EXE table at DS:0x64E8 (district-worker.js:248;
        /// all *WALL*.SPR and *OBJECTS.SPR seen there), CITYOBJ, BLAMMOG, CITYGUN, ETRACERS (district-worker.js:265-267),
        /// and FONT.SPR (row-major byte masks, intro.js:1). Everything else is unknown.</remarks>
        public static SprLayout? KnownLayout(string fileName)
        {
            string n = Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant();
            switch (n)
            {
                case "COPYFONT": case "SAVEFONT": case "ASKFONT": case "OPTIONC": case "WAYP2": case "MAPICONS": case "WHEELSPR":
                    return SprLayout.Planar;
                case "CITYOBJ": case "BLAMMOG": case "CITYGUN": case "ETRACERS": case "FONT":
                    return SprLayout.Linear;
            }
            if (n.Contains("WALL") || n.EndsWith("OBJECTS")) return SprLayout.Linear;
            return null;
        }
    }
}
