using System;
using System.Collections.Generic;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>The six quoted lines of a FARE*.ENC block, in file order. Roles read from the decoded text (Likely); the step 11
    /// decomp names the story-job ones offer, refusal, briefing, contents, success, failure (from decomp, unverified).</summary>
    public enum FareLine { Offer = 0, Refused = 1, Accepted = 2, Hurry = 3, Thanks = 4, Late = 5 }

    /// <summary>One <c>/ NAME</c> block of a FARE*.ENC file: the header and its quoted lines. The text is only ever held in memory,
    /// loaded from the player's own files at runtime.</summary>
    public sealed class FareSpeaker
    {
        public string File = "";
        public int Block;                          // 0-based block number in its file
        public int HeaderLine;                     // index into EncFile.Lines
        public string Name = "";
        public List<int> LineIndex = new List<int>(); // EncFile.Lines index of each quoted line
        public List<string> Lines = new List<string>();
        /// <summary>The offer line starts with two hex digits (job kind + MISSIL record): a story/mission fare.</summary>
        public bool IsJob => Lines.Count > 0 && FareText.IsJobCode(Lines[0]);
    }

    /// <summary>FARE.ENC / FARE0-4.ENC blocks (docs/FORMATS.md "ENC"). Verified on the CD files: FARE.ENC is 80 blocks × 6 lines and
    /// no offer line starts with a hex job code; every one of the 84 FARE0-4 blocks does (e.g. 70, 31, B3, 5A). So the ambient
    /// (Free Roam) fares are exactly the FARE.ENC blocks without a job code.</summary>
    public static class FareText
    {
        public const string AmbientFile = "FARE.ENC";

        public static bool IsJobCode(string s) => s.Length >= 2 && IsHex(s[0]) && IsHex(s[1]);
        static bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F');

        /// <summary>A quoted line without its quotes, trailing comma and padding: <c>  "TEXT",  </c> → <c>TEXT</c>.</summary>
        public static string Unquote(string raw)
        {
            var s = raw.Trim();
            if (s.EndsWith(",")) s = s.Substring(0, s.Length - 1).TrimEnd();
            if (s.StartsWith("\"")) s = s.Substring(1);
            if (s.EndsWith("\"")) s = s.Substring(0, s.Length - 1);
            return s.Trim();
        }

        public static List<FareSpeaker> Blocks(EncFile e, string file)
        {
            if (e.Kind != EncKind.FareText) throw new ArgumentException($"{file} is not a FARE text file");
            var r = new List<FareSpeaker>();
            FareSpeaker? cur = null;
            for (int i = 0; i < e.Lines.Count; i++)
            {
                var t = e.Lines[i].Trim();
                if (t.StartsWith("/")) { cur = new FareSpeaker { File = file, Block = r.Count, HeaderLine = i, Name = t.Substring(1).Trim() }; r.Add(cur); }
                else if (t.StartsWith("\"") && cur != null) { cur.LineIndex.Add(i); cur.Lines.Add(Unquote(t)); }
            }
            return r;
        }

        /// <summary>The ambient fares: FARE.ENC blocks with all 6 lines and no job code.</summary>
        public static List<FareSpeaker> Ambient(GameData g) =>
            Blocks((EncFile)g.Parse(AmbientFile), AmbientFile).FindAll(b => b.Lines.Count == 6 && !b.IsJob);
    }

    /// <summary>Per-district fare constants from GAME.ENC (366 bytes = 183 plain u16; words 173-177 and 178-182 Verified in the
    /// bytes as 20/15/15/30/40 and 70/140/55/90/100). How the game uses them (price = rate × cells ± 3 %, time limit) is
    /// from the step 11 decomp (`0x52FEC`, `DS:38E8`, `DS:3500`): from decomp, unverified.</summary>
    public sealed class FareRules
    {
        public const int Words = 183;
        public int StartCash;                 // word 0
        public int[] RatePerCell = new int[5]; // words 173-177, districts 0-4 (SCITY has no fares)
        public int[] TimeFactor = new int[5];  // words 178-182

        public static FareRules Read(byte[] gameEnc)
        {
            if (gameEnc.Length != Words * 2) throw new FormatException($"GAME.ENC: expected {Words * 2} bytes, got {gameEnc.Length}");
            int W(int i) => gameEnc[2 * i] | gameEnc[2 * i + 1] << 8;
            var r = new FareRules { StartCash = W(0) };
            for (int d = 0; d < 5; d++) { r.RatePerCell[d] = W(173 + d); r.TimeFactor[d] = W(178 + d); }
            return r;
        }

        /// <summary>base = rate × cells; price = base + base·(rand16 − 7)/256 (rand16 in 0..15). From decomp, unverified.</summary>
        public int Price(int district, int cells, int rand16)
        {
            int b = RatePerCell[district] * cells;
            return b + b * (rand16 - 7) / 256;
        }

        /// <summary>30 + rand10 s, plus time factor × (cells·11/10) / 100 s. From decomp, unverified.</summary>
        public int LimitSeconds(int district, int cells, int rand10) => 30 + rand10 + TimeFactor[district] * (cells * 11 / 10) / 100;

        // ---------- Campaign (step 25; docs/DECOMP_LOG.md "fares", Verified unless noted) ----------
        public const int Wharf = 4;
        /// <summary>The Campaign limit: <see cref="LimitSeconds"/>, except in WCITY while the fare gate DS:38DC is under 20, where it
        /// is the elapsed time + 600 s.</summary>
        public int CampaignLimitSeconds(int district, int cells, int rand10, int fareGate, int elapsed) =>
            district == Wharf && fareGate < 20 ? elapsed + 600 : LimitSeconds(district, cells, rand10);

        /// <summary>fare_timer_tick_late_penalty 0x53108: once the limit has passed, the fare drops by 10 each second, down to 0.</summary>
        public static int LateFare(int fare, int elapsedSeconds, int limitSeconds) =>
            elapsedSeconds <= limitSeconds ? fare : Math.Max(0, fare - 10 * (elapsedSeconds - limitSeconds));

        /// <summary>The payout counts into the cash 5 per frame, 1 per frame below 5: the amount for this frame.</summary>
        public static int PayStep(int remaining) => remaining >= 5 ? 5 : Math.Max(0, Math.Min(1, remaining));
    }

    /// <summary>
    /// pick_fare_destination_marker_cell 0x52FEC: walks the MAP from a cursor that persists between calls, stops at a cell whose
    /// marker is 60–63 when rand &lt; 20 (of 256, about 8 %), and keeps going until that cell is 8–49 cells from the cab (straight
    /// line) and not the cab's own cell. Verified (DECOMP_LOG "fares"); the rand range is 0–255 (Likely).
    /// </summary>
    public sealed class FareDestinationScan
    {
        public const int MinCells = 8, MaxCells = 49, StopBelow = 20;
        /// <summary>The persistent MAP cursor (cell index, row-major).</summary>
        public int Cursor;

        public static bool IsFareMarker(int marker) => marker >= 60 && marker <= 63;

        /// <summary>Straight-line distance in cells between cell offsets, in 8..49 and not zero.</summary>
        public static bool Accept(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return false;
            double d = Math.Sqrt(dx * dx + dy * dy);
            return d >= MinCells && d <= MaxCells;
        }

        /// <summary>The next destination for a cab in cell (cabX, cabY). <paramref name="rand256"/> returns 0..255. False when no
        /// fare cell in range turns up within <paramref name="maxPasses"/> walks of the map (the original would loop forever).</summary>
        public bool Pick(MapFile map, int cabX, int cabY, Func<int> rand256, out int x, out int y, int maxPasses = 64)
        {
            int n = map.Width * map.Height;
            for (long budget = (long)n * maxPasses; budget > 0; budget--)
            {
                Cursor = (Cursor + 1) % n;
                int cx = Cursor % map.Width, cy = Cursor / map.Width;
                if (!IsFareMarker(map[cx, cy].Marker) || rand256() >= StopBelow) continue;
                if (Accept(cx - cabX, cy - cabY)) { x = cx; y = cy; return true; }
            }
            x = y = -1;
            return false;
        }
    }

    /// <summary>The passenger figure: 7 BODA layers, all drawn at the same top-left with the same frame (= body type). Verified from
    /// the asm: <c>select_traffic_vehicle_sprite_parts</c> 0x44D40 picks body rand%4 and the layers, and 0x44EE0 draws
    /// <c>boda%d</c> through <c>blit_transparent_map_sprite</c> 0x23361 with one (x, y) for every layer. The "sassy" variants
    /// (flag DS:29150) are not used. BODA*.SPR are planar.</summary>
    public sealed class BodaFigure
    {
        public static readonly (int First, int Count)[] Layers = { (1, 1), (2, 16), (18, 45), (63, 14), (77, 6), (83, 13), (96, 7) };
        public int Body;
        public int[] Files = new int[Layers.Length];

        /// <summary>The rand calls in the EXE's order: body %4, then %16, %45, %14, %6, %13, %7.</summary>
        public static BodaFigure Random(Random r)
        {
            var f = new BodaFigure { Body = r.Next(4) };
            f.Files[0] = 1;
            for (int i = 1; i < Layers.Length; i++) f.Files[i] = Layers[i].First + r.Next(Layers[i].Count);
            return f;
        }

        /// <summary>Composes the layers (index 0 transparent) into one image the size of the largest layer frame.</summary>
        public (int W, int H, byte[] Px) Compose(Func<int, SprFile> boda)
        {
            var frames = Array.ConvertAll(Files, n => boda(n).Frames[Body]);
            int w = 0, h = 0;
            foreach (var fr in frames) { w = Math.Max(w, fr.Width); h = Math.Max(h, fr.Height); }
            var o = new byte[w * h];
            foreach (var fr in frames)
            {
                var px = fr.Deplanarize();
                for (int y = 0; y < fr.Height; y++)
                    for (int x = 0; x < fr.Width; x++)
                    {
                        byte v = px[y * fr.Width + x];
                        if (v != 0) o[y * w + x] = v;
                    }
            }
            return (w, h, o);
        }
    }

    /// <summary>FONT.SPR: 96 proportional glyphs for chars 32-127, linear byte masks (non-zero = ink), 7 rows; the glyph width is
    /// the advance. Read as mattseabrook/Quarantine (MIT) Qwebgpu/intro.js readMaskFont does.</summary>
    public sealed class MaskFont
    {
        public const int Height = 7;
        readonly SprFrame[] glyphs;

        public MaskFont(SprFile font)
        {
            if (font.Frames.Count != 96) throw new FormatException($"FONT.SPR: expected 96 glyphs, got {font.Frames.Count}");
            glyphs = font.Frames.ToArray();
        }

        SprFrame? Glyph(char c) => c >= 32 && c < 128 ? glyphs[c - 32] : null;

        public int Width(string s) { int w = 0; foreach (char c in s) w += Glyph(c)?.Width ?? 0; return w; }

        /// <summary>Greedy word wrap to <paramref name="maxWidth"/> pixels (a single over-long word stays on its own line).</summary>
        public List<string> Wrap(string text, int maxWidth)
        {
            var lines = new List<string>();
            var cur = new StringBuilder();
            foreach (var word in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string tryLine = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length == 0 || Width(tryLine) <= maxWidth) { cur.Clear().Append(tryLine); continue; }
                lines.Add(cur.ToString());
                cur.Clear().Append(word);
            }
            if (cur.Length > 0) lines.Add(cur.ToString());
            return lines;
        }

        /// <summary>Draws <paramref name="s"/> with its top-left at (x, y), every mask pixel as <paramref name="ink"/>, clipped.</summary>
        public void Draw(byte[] dst, int pitch, int rows, string s, int x, int y, byte ink)
        {
            foreach (char c in s)
            {
                var g = Glyph(c);
                if (g == null) continue;
                for (int gy = 0; gy < g.Height; gy++)
                    for (int gx = 0; gx < g.Width; gx++)
                    {
                        int px = x + gx, py = y + gy;
                        if (g.Pixels[gy * g.Width + gx] != 0 && px >= 0 && py >= 0 && px < pitch && py < rows) dst[py * pitch + px] = ink;
                    }
                x += g.Width;
            }
        }
    }
}
