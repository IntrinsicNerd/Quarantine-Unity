using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>The 640×400 KEMO city map: KEMOMAP1–4.ZZZ as quadrants (1 top-left, 2 top-right, 3 bottom-left, 4 bottom-right).
    /// Rows 0–39 of the left half are the fixed bottom panel of the map screen, not map (docs/MAP.md).</summary>
    /// <remarks>Quadrant order and the KEMOMAP4 palette follow mattseabrook/Quarantine (MIT) Qwebgpu/map-view.js loadMap.</remarks>
    public sealed class CityMap
    {
        public const int Width = 640, Height = 400, PanelHeight = 40;
        public static readonly string[] Files = { "KEMOMAP1.ZZZ", "KEMOMAP2.ZZZ", "KEMOMAP3.ZZZ", "KEMOMAP4.ZZZ" };

        public byte[] Pixels = Array.Empty<byte>();     // 256,000 palette indices, row-major
        public byte[] Palette6 = Array.Empty<byte>();   // 768 bytes, 6-bit, as stored in KEMOMAP4

        public static CityMap Assemble(Zzz[] q)
        {
            if (q.Length != 4) throw new ArgumentException($"need 4 ZZZ quadrants, got {q.Length}");
            var m = new CityMap { Pixels = new byte[Width * Height], Palette6 = (byte[])q[3].Palette6.Clone() };
            for (int i = 0; i < 4; i++)
                for (int y = 0; y < Zzz.Height; y++)
                    Buffer.BlockCopy(q[i].Pixels, y * Zzz.Width, m.Pixels, ((i >> 1) * Zzz.Height + y) * Width + (i & 1) * Zzz.Width, Zzz.Width);
            return m;
        }

        public static CityMap Load(GameData g) => Assemble(Array.ConvertAll(Files, f => (Zzz)g.Parse(f)));

        /// <summary>The map palette with district <paramref name="highlight"/>'s colour range swapped for the EXE's bright set
        /// (how the original marks the current district), as 8-bit RGB.</summary>
        public Palette PaletteFor(MapDisplay d, int highlight)
        {
            var p = (byte[])Palette6.Clone();
            if (highlight >= 0 && highlight < d.Highlight.Length)
            {
                var (first, end) = d.Highlight[highlight];
                Buffer.BlockCopy(d.HighlightColors, 0, p, first * 3, Math.Min(d.HighlightColors.Length, (end - first) * 3));
            }
            return Formats.Palette.FromVga6(p);
        }
    }

    /// <summary>The 320×200 map screen as palette indices: a 320×160 window on the map (scaled by an integer zoom) over the
    /// 320×40 panel. Drawing follows mattseabrook/Quarantine (MIT) Qwebgpu/map-view.js createMapView/loadMap: bay icons are
    /// MAPICONS 127+type, cab icons MAPICONS HeadingIcons[octant], text MAPICONS (char−32) with a 4-pixel advance at x 52.</summary>
    public sealed class MapView
    {
        public const int ScreenW = 320, ScreenH = 200, ViewH = 160, TargetIcon = 135;
        readonly CityMap map;
        readonly MapDisplay md;
        readonly (int W, int H, byte[] Px)[] icons;
        public readonly int District;
        public readonly byte[] Background;   // the map with this district's bays stamped in (the original loads only the current BAY file)
        public readonly Palette Palette;

        public MapView(CityMap map, MapDisplay md, SprFile mapIcons, int district, BayDat? bays)
        {
            this.map = map; this.md = md; District = district;
            icons = mapIcons.Frames.ConvertAll(f => (f.Width, f.Height, f.Deplanarize())).ToArray();
            Background = (byte[])map.Pixels.Clone();
            Palette = map.PaletteFor(md, district);
            if (bays != null && district < MapDisplay.RoadFit.Length)
                foreach (var b in bays.Records)
                    if (b.Type >= 0 && b.Type < 5) // EXE draws at x/256 + 2; shifted by this district's RoadFit beyond the common (4,4)
                        Stamp(Background, CityMap.Width, CityMap.Height, 127 + b.Type,
                            (int)Math.Floor((double)b.X * md.ScaleX / md.DivisorX) + MapDisplay.RoadFit[district].X - 2,
                            (int)Math.Floor((double)b.Y * md.ScaleY / md.DivisorY) + MapDisplay.RoadFit[district].Y - 2, false);
        }

        /// <summary>The window's top-left on the map for a view centred on (cx, cy) map pixels, clamped like the original
        /// (left 0..640−w, top 40..400−h: the first 40 rows of the left half are the panel).</summary>
        public static (int Left, int Top) Window(double cx, double cy, int zoom)
        {
            int w = ScreenW / zoom, h = ViewH / zoom;
            return (Clamp((int)Math.Round(cx - w / 2.0), 0, CityMap.Width - w), Clamp((int)Math.Round(cy - h / 2.0), CityMap.PanelHeight, CityMap.Height - h));
        }

        /// <summary>Composes the screen. <paramref name="cab"/> is the cab in fitted map pixels (null = not on the map) and
        /// <paramref name="engineHeadingDeg"/> its heading (engine degrees: 0 south, 90 east). Up to 3 text lines go in the panel.</summary>
        /// <param name="target">Step 17: a fare destination in fitted map pixels, drawn as MAPICONS <see cref="TargetMark"/> (our pick).</param>
        /// <param name="fareBox">Step 17: up to 3 values for the panel's DIST / FARE / TIME box.</param>
        public byte[] Compose(int left, int top, int zoom, (double X, double Y)? cab, double engineHeadingDeg, string[] lines, string money,
            (double X, double Y)? target = null, string[]? fareBox = null)
        {
            var o = new byte[ScreenW * ScreenH];
            for (int y = 0; y < ViewH; y++)
                for (int x = 0; x < ScreenW; x++)
                    o[y * ScreenW + x] = Background[(top + y / zoom) * CityMap.Width + left + x / zoom];
            CabScreen = null;
            if (target.HasValue)
            {
                var (tw, th, _) = icons[TargetMark];
                StampClip(o, TargetMark, (int)Math.Floor((target.Value.X - left) * zoom) - tw / 2, (int)Math.Floor((target.Value.Y - top) * zoom) - th / 2, ViewH);
            }
            if (cab.HasValue)
            {
                int oct = (int)Math.Floor((((engineHeadingDeg + 22) % 360 + 360) % 360) / 45) & 7;
                int icon = md.HeadingIcons[oct];
                int fx = (int)Math.Floor((cab.Value.X - left) * zoom), fy = (int)Math.Floor((cab.Value.Y - top) * zoom);
                // As the EXE: the arrow's top-left 4 px up-left of the road position (RoadFit), the diamond of image0007 3 px further.
                StampClip(o, TargetIcon, fx - 7, fy - 7, ViewH);
                StampClip(o, icon, fx - 4, fy - 4, ViewH);
                CabScreen = (fx, fy);
            }
            for (int y = 0; y < CityMap.PanelHeight; y++) Buffer.BlockCopy(map.Pixels, y * CityMap.Width, o, (ViewH + y) * ScreenW, ScreenW);
            for (int i = 0; i < lines.Length && i < 3; i++) Text(o, lines[i], 52, ViewH + 5 + 8 * i);
            Text(o, money, 9, ViewH + 20);
            if (fareBox != null) for (int i = 0; i < fareBox.Length && i < 3; i++) Text(o, fareBox[i], FareBoxX, FareBoxY + 7 * i);
            return o;
        }

        /// <summary>MAPICONS frame for a fare destination: the 8×5 cross (our pick; what the original marks it with is unknown).</summary>
        public const int TargetMark = 118;
        /// <summary>The panel's DIST/FARE/TIME value box (black x 240-273) and the label rows 170/177/184, measured on image0007-raw.</summary>
        public const int FareBoxX = 242, FareBoxY = ViewH + 10;
        /// <summary>The panel's big black box (x 48-210, rows 163-195 of the screen, image0007-raw) and the wrap width inside it.</summary>
        public const int DialogueX = 51, DialogueY = ViewH + 4, DialogueWidth = 158, DialogueLines = 4;

        /// <summary>The cab marker's position on the last composed screen (null if it was not on the map).</summary>
        public (int X, int Y)? CabScreen { get; private set; }

        /// <summary>The map's own text colour: the commonest ink of MAPICONS 'A' (char − 32).</summary>
        public byte TextInk
        {
            get
            {
                var n = new int[256];
                foreach (var v in icons['A' - 32].Px) if (v != 0) n[v]++;
                return (byte)Array.IndexOf(n, n.Max());
            }
        }

        /// <summary>Step 17 passenger screen, drawn over a composed map screen with an empty location text: the BODA figure with its
        /// top-left 90 px right of and 90 px above the cab marker (as show_city_map passes x+0x5A, y−0x5A at 0x50D80; Likely),
        /// kept inside the 320×160 view, and the dialogue in FONT.SPR, wrapped into the panel's big box (at most 4 lines).
        /// Returns the lines drawn and the figure's rect.</summary>
        public (List<string> Lines, int X, int Y) DrawPassenger(byte[] screen, (int W, int H, byte[] Px) figure, MaskFont font, string text)
        {
            var c = CabScreen ?? (ScreenW / 2, ViewH / 2);
            int x = Clamp(c.X + 90, 0, ScreenW - figure.W), y = Clamp(c.Y - 90, 0, Math.Max(0, ViewH - figure.H));
            for (int fy = 0; fy < figure.H; fy++)
                for (int fx = 0; fx < figure.W; fx++)
                {
                    byte v = figure.Px[fy * figure.W + fx];
                    if (v != 0 && y + fy < ViewH) screen[(y + fy) * ScreenW + x + fx] = v;
                }
            var lines = font.Wrap(text, DialogueWidth);
            if (lines.Count > DialogueLines) lines.RemoveRange(DialogueLines, lines.Count - DialogueLines);
            byte ink = TextInk;
            for (int i = 0; i < lines.Count; i++) font.Draw(screen, ScreenW, ScreenH, lines[i], DialogueX, DialogueY + 8 * i, ink);
            return (lines, x, y);
        }

        void Text(byte[] o, string s, int x, int y)
        {
            foreach (char ch in s.ToUpperInvariant())
            {
                int f = ch - 32;
                if (f > 0 && f < 118) StampClip(o, f, x, y, ScreenH);
                x += 4;
            }
        }

        void StampClip(byte[] o, int frame, int left, int top, int maxY) => Stamp(o, ScreenW, maxY, frame, left, top, true);

        void Stamp(byte[] dst, int pitch, int rows, int frame, int left, int top, bool transparent)
        {
            if (frame < 0 || frame >= icons.Length) return;
            var (w, h, px) = icons[frame];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int cx = left + x, cy = top + y;
                    if (cx < 0 || cy < 0 || cx >= pitch || cy >= rows) continue;
                    byte ink = px[y * w + x];
                    if (!transparent || ink != 0) dst[cy * pitch + cx] = ink;
                }
        }

        static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>Map-screen constants from SKIPIT.EXE (Sept 1994 CD build). Table addresses from mattseabrook/Quarantine (MIT)
    /// Qwebgpu/dos-assets.js mapDisplay; values read from the bytes (docs/FORMATS.md "City map").</summary>
    public sealed class MapDisplay
    {
        public int ScaleX, ScaleY, DivisorX, DivisorY;         // DS:C700..C70C, i32: 1, 1, 256, 256
        public (int X, int Y)[] Offsets = new (int, int)[6];  // DS:C710 + 4d, i16 pairs: district origin on the map, in map pixels
        public (int First, int End)[] Highlight = new (int, int)[5]; // DS:C730 + 4d, districts 0-4 (SCITY is not on the map): palette range
        public byte[] HighlightColors = new byte[18];         // DS:C744, 18 × u16: 6-bit RGB that replaces the current district's range
        public int[] HeadingIcons = new int[8];               // DS:C768, MAPICONS frame = 120 + value, by heading octant
        public string CurrentLocation = "";                    // DS:3734

        public static MapDisplay ReadFromExe(byte[] exe)
        {
            if (exe.Length != Textures.ExeLength) throw new FormatException($"SKIPIT.EXE: expected the Sept 1994 CD build ({Textures.ExeLength} bytes), got {exe.Length}");
            int I32(int ds) => BitConverter.ToInt32(exe, Textures.DataObject + ds);
            int I16(int ds) => BitConverter.ToInt16(exe, Textures.DataObject + ds);
            var m = new MapDisplay { ScaleX = I32(0xC700), ScaleY = I32(0xC704), DivisorX = I32(0xC708), DivisorY = I32(0xC70C) };
            for (int d = 0; d < 6; d++)
            {
                m.Offsets[d] = (I16(0xC710 + 4 * d), I16(0xC712 + 4 * d));
                if (d < 5) m.Highlight[d] = (I16(0xC730 + 4 * d), I16(0xC732 + 4 * d));
            }
            for (int i = 0; i < 18; i++) m.HighlightColors[i] = (byte)I16(0xC744 + 2 * i);
            for (int i = 0; i < 8; i++) m.HeadingIcons[i] = 120 + I16(0xC768 + 2 * i);
            int s = Textures.DataObject + 0x3734, e = Array.IndexOf(exe, (byte)0, s);
            m.CurrentLocation = Encoding.ASCII.GetString(exe, s, e - s);
            if (m.ScaleX <= 0 || m.ScaleY <= 0 || m.DivisorX <= 0 || m.DivisorY <= 0) throw new FormatException("SKIPIT.EXE @DS:0xC700: map scale/divisor not positive");
            return m;
        }

        /// <summary>District-local engine position (units) → city map pixel: x·scale/divisor + district offset (EXE 0x520EA path, map-view.js createMapView).</summary>
        public (double X, double Y) ToMap(int district, double x, double y) =>
            (x * ScaleX / DivisorX + Offsets[district].X, y * ScaleY / DivisorY + Offsets[district].Y);

        /// <summary>Where the map art actually draws a district's roads, relative to <see cref="ToMap"/>: fitted by sliding each district's
        /// COLLDAT road cells over the map's black road pixels (MapTests.RoadFit re-derives it). The EXE draws its 8×5 cab icon with
        /// its top-left at ToMap, so (4,4) puts that icon's centre on the road; JCITY and WCITY are off by a further pixel or two.</summary>
        public static readonly (int X, int Y)[] RoadFit = { (4, 4), (4, 4), (4, 4), (6, 3), (3, 4) };

        /// <summary>District-local engine position → the map pixel its road is drawn at (ToMap + RoadFit). Districts 0-4 only.</summary>
        public (double X, double Y) ToMapFitted(int district, double x, double y)
        {
            var (px, py) = ToMap(district, x, y);
            return (px + RoadFit[district].X, py + RoadFit[district].Y);
        }

        /// <summary>City-wide BAY%d.DAT position → district-local engine units (inverse of BAY = local + offset·divisor/scale).</summary>
        public (double X, double Y) BayToLocal(int district, int x, int y) =>
            ((double)x - (double)Offsets[district].X * DivisorX / ScaleX, (double)y - (double)Offsets[district].Y * DivisorY / ScaleY);
    }
}
