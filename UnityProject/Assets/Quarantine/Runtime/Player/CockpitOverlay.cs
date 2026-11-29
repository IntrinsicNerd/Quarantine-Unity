using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Quarantine
{
    /// <summary>
    /// The original dashboard (CAB.IMG, a 320×200 IMAGEX shown at 4:3) drawn over the player camera. The texture is built at
    /// runtime from the game files, never stored. The windscreen is palette index <see cref="WindowIndex"/>, made transparent.
    /// A full-screen quad that the camera itself draws (Queue Overlay, ZTest Always), so screenshots and Camera.Render() include it.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CockpitOverlay : MonoBehaviour
    {
        public const string DashFile = "CAB.IMG";
        /// <summary>The windscreen of CAB.IMG: index 0, rgb(168,100,204) flat purple, 30107 of 64000 px, and the centre pixel
        /// (CockpitRenderBatch histogram; checked by eye against the reference screenshot).</summary>
        public const int WindowIndex = 0;
        /// <summary>DOS 320×200 on a 4:3 monitor.</summary>
        public const float DisplayAspect = 4f / 3f;

        public Shader shader;
        public bool stretch;
        public Color fill = Color.black;

        public Texture2D Texture { get; private set; }
        Material material;
        GameObject quad;

        public bool Loaded => Texture != null;

        /// <summary>Builds the dash texture from the game data. Returns false (with a warning) if the file is missing.</summary>
        public bool Load(GameData g)
        {
            if (!g.Has(DashFile)) { Debug.LogWarning($"Quarantine: {DashFile} not found in {g.Root}; cockpit overlay disabled."); return false; }
            var img = g.GetImg(DashFile);
            Texture = BuildTexture(img, WindowIndex);
            EnsureQuad();
            material.mainTexture = Texture;
            if (g.Has(FontFile))
            {
                glyphs = g.GetSprite(FontFile).Frames.ConvertAll(f => (f.Width, f.Height, f.Deplanarize())).ToArray();
                palette = img.Palette.ToRgba32(index0Transparent: false);
                basePx = Texture.GetPixels32();
                lastReadouts = null;
            }
            else Debug.LogWarning($"Quarantine: {FontFile} not found in {g.Root}; dash readouts disabled.");
            // Step 18: the hand with the uzi (UZISPR.SPR, linear; frames 3-5 are its muzzle flashes).
            if (g.Has(UziFile)) uziGlyphs = g.GetSprite(UziFile).Frames.ConvertAll(f => (f.Width, f.Height, f.Pixels)).ToArray();
            if (g.Has("BFONT1.SPR")) labelGlyphs = g.GetSprite("BFONT1.SPR").Frames.ConvertAll(f => (f.Width, f.Height, f.Deplanarize())).ToArray();
            Wayfinder.LoadLabels(g);
            if (g.Has("WHEELSPR.SPR")) wheelGlyphs = g.GetSprite("WHEELSPR.SPR").Frames.ConvertAll(f => (f.Width, f.Height, f.Width % 4 == 0 ? f.Deplanarize() : f.Pixels)).ToArray();
            if (g.Has("RADAR2.SPR")) radarSprites = g.GetSprite("RADAR2.SPR").Frames.ConvertAll(f => (f.Width, f.Height, f.Width % 4 == 0 ? f.Deplanarize() : f.Pixels)).ToArray();
            if (g.Has("WAVE.SPR")) waveGlyphs = g.GetSprite("WAVE.SPR").Frames.ConvertAll(f => (f.Width, f.Height, f.Width % 4 == 0 ? f.Deplanarize() : f.Pixels)).ToArray();
            if (g.Has(FareFile)) fareGlyphs =g.GetSprite(FareFile).Frames.ConvertAll(f => (f.Width, f.Height, f.Deplanarize())).ToArray();
            // 2026-11-28: the weapon screen's icons (CWICON1-4.SPR, planar, the weapons shop's WEAPKING.IMG palette) and the vidcom.
            try
            {
                var icons = new List<(int, int, byte[])>();
                for (int n = 1; n <= 4 && g.Has($"CWICON{n}.SPR"); n++) icons.AddRange(g.GetSprite($"CWICON{n}.SPR").Frames.ConvertAll(f => (f.Width, f.Height, f.Deplanarize())));
                iconGlyphs = icons.ToArray();
                iconPalette = g.Has("WEAPKING.IMG") ? g.GetImg("WEAPKING.IMG").Palette.ToRgba32(index0Transparent: false) : palette;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: no weapon icons (" + e.Message + ")"); iconGlyphs = null; }
            if (basePx != null) vidcomMask = Region(basePx, Texture.width, Texture.height, VidcomSeed);
            return true;
        }

        // ---------- Weapon screen and vidcom (2026-11-28; manual pages 5, 8 and 10) ----------
        /// <summary>The top-left weapon screen's inside (dash pixels, top-down): the selected special weapon's CWICON, drawn at half
        /// size under its ammo digits (our placement; the original's isn't decoded).</summary>
        public static readonly RectInt WeaponScreen = new RectInt(76, 10, 46, 33);
        /// <summary>A pixel inside the round vidcom monitor at the far top left (its black screen spans x 5-47, y 1-43).</summary>
        public static readonly Vector2Int VidcomSeed = new Vector2Int(19, 19);
        /// <summary>CWICON weapon frame (even frames; the odd ones are their ammo) to draw, -1 none. Set before <see cref="SetReadouts"/>.</summary>
        public int WeaponIcon = -1;
        /// <summary>The cyan digits under the integrity (272, 28): the armour's points (DECOMP_LOG follow-up 2 ▸ 7; the per-type
        /// shift table DS:7158 isn't settled, so the raw points; 0 without armour).</summary>
        public int ArmourPoints;
        /// <summary>The "TRK" digit: the CD track playing (C changes it; DECOMP_LOG follow-up 2 ▸ 7), 0 for none or your own music.</summary>
        public int CdTrack;
        /// <summary>Follow-up 3 ▸ 4 (Verified: each sprite's resting frame matches CAB.IMG there). The steering wheel: WHEELSPR frame
        /// by DS:137FC (−350..350, 7 frames, 0x2F828) at (89, 153); the armour icon: RADAR2 frame = armour type at (240, 5) (0x2F9A8;
        /// shortcut: its hit flash, frame + 4, isn't drawn); the nitro count: WAYP2 frame 0x21 + count at (66, 181), 0x22 + count on
        /// alternate frames while a nitro runs (0x2E424). Steering is the cab's −1..1 × 400 (Likely the scale).</summary>
        public int ArmourType, NitroCount = -1, Steering;
        public bool NitroBlink;
        (int w, int h, byte[] px)[] wheelGlyphs, waveGlyphs;
        /// <summary>Drowning (DECOMP_LOG follow-up 4, Verified): while DS:8A6C = 1 the renderer (0x41176) blits WAVE.SPR (3 planar frames
        /// of 160×20) at x 160 (frame t % 3) and x 0 (frame (t + 1) % 3), top y = 100 + 2 × (floor − cab z), i.e. 100 − 2 × the units
        /// sunk, while 0 &lt; y &lt; 180. t is the timer word DS:937D4 (its rate Unknown). -1 = no waves. Drawn only over the windscreen:
        /// the dash on top is Likely.</summary>
        public int WaveTop = -1, WaveTick;
        public static int WaveTopFor(float unitsSunk) { int y = 100 - Mathf.RoundToInt(2 * unitsSunk); return y > 0 && y < 180 ? y : -1; }
        public static int WheelFrame(int v) => v < -350 ? 0 : v < -210 ? 1 : v < -70 ? 2 : v < 351 ? (v < 211 ? (v > 70 ? 4 : 3) : 5) : 6;
        /// <summary>The passenger on the vidcom (portrait indices and their colours), null = empty screen.</summary>
        public (int W, int H, byte[] Px, Func<int, Color32> Colour)? Vidcom;
        public int VidcomId;
        (int w, int h, byte[] px)[] iconGlyphs;
        byte[] iconPalette;
        bool[] vidcomMask;
        RectInt vidcomRect;

        bool[] Region(Color32[] px, int w, int h, Vector2Int seed)
        {
            // Flood the colour at seed (top-down coordinates) to a mask, and its bounding box.
            var mask = new bool[w * h];
            int Idx(int x, int y) => (h - 1 - y) * w + x;
            var c = px[Idx(seed.x, seed.y)];
            var q = new Queue<Vector2Int>(); q.Enqueue(seed); mask[Idx(seed.x, seed.y)] = true;
            int x0 = seed.x, x1 = seed.x, y0 = seed.y, y1 = seed.y;
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                foreach (var d in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
                {
                    var n = p + d;
                    if (n.x < 0 || n.y < 0 || n.x >= w || n.y >= h || mask[Idx(n.x, n.y)]) continue;
                    var k = px[Idx(n.x, n.y)];
                    if (k.r != c.r || k.g != c.g || k.b != c.b) continue;
                    mask[Idx(n.x, n.y)] = true; q.Enqueue(n);
                }
            }
            vidcomRect = new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            return mask;
        }

        void DrawWeaponScreen(Color32[] px)
        {
            if (WeaponIcon < 0 || iconGlyphs == null || WeaponIcon >= iconGlyphs.Length || iconPalette == null) return;
            var (w, h, src) = iconGlyphs[WeaponIcon];
            // Top-left at (76, 18), where the original redraws it on a weapon change (DECOMP_LOG follow-up 2 ▸ 7); half size, as the
            // 84-pixel icon would otherwise run past the 46-pixel screen (Likely).
            int dw = w / 2, dh = h / 2, ox = 76, oy = 18;
            for (int y = 0; y < dh; y++)
                for (int x = 0; x < dw; x++)
                {
                    int i = src[(2 * y) * w + 2 * x];
                    if (i == 0) continue;
                    int X = ox + x, Y = oy + y;
                    if (!WeaponScreen.Contains(new Vector2Int(X, Y))) continue;
                    px[(Texture.height - 1 - Y) * Texture.width + X] = new Color32(iconPalette[i * 4], iconPalette[i * 4 + 1], iconPalette[i * 4 + 2], 255);
                }
        }

        void DrawVidcom(Color32[] px)
        {
            if (!Vidcom.HasValue || vidcomMask == null) return;
            var (w, h, src, colour) = Vidcom.Value;
            if (w <= 0 || h <= 0) return;
            // Head and shoulders: the portrait's top square, scaled to fill the monitor (our framing).
            int size = Mathf.Min(w, h);
            float scale = (float)size / Mathf.Max(vidcomRect.width, vidcomRect.height);
            for (int y = vidcomRect.yMin; y < vidcomRect.yMax; y++)
                for (int x = vidcomRect.xMin; x < vidcomRect.xMax; x++)
                {
                    int k = (Texture.height - 1 - y) * Texture.width + x;
                    if (!vidcomMask[k]) continue;
                    int sx = (int)((x - vidcomRect.xMin) * scale) + (w - size) / 2, sy = (int)((y - vidcomRect.yMin) * scale);
                    if (sx < 0 || sy < 0 || sx >= w || sy >= h) continue;
                    int i = src[sy * w + sx];
                    if (i == 0) continue;
                    // The original's vidcom is black and white (0x4F734, follow-up 3 ▸ 4, Verified): each pixel becomes grey level
                    // (R + G + B) / 6 of its 0–63 DAC colour (at most 31), drawn as palette index 79 − level.
                    var c = colour(i);
                    int level = Mathf.Min(31, (c.r / 4 + c.g / 4 + c.b / 4) / 6), gi = 79 - level;
                    px[k] = palette != null ? new Color32(palette[gi * 4], palette[gi * 4 + 1], palette[gi * 4 + 2], 255) : c;
                }
        }

        // ---------- Readouts ----------
        /// <summary>The dash digits. 4-plane VGA frames, CAB.IMG palette, index 0 transparent. Verified: every readout in the
        /// user's 8 reference shots (image000N-raw.png) matches a deplanarized frame index-for-index at the positions below.</summary>
        public const string FontFile = "CABFONT.SPR";
        const int Cyan = 0, Colon = 10, Dollar = 11, GreenSmall = 13, RedSmall = 23, Beige = 34, GreenBig = 54, YellowBig = 64, RedBig = 74, Compass = 128;

        (int w, int h, byte[] px)[] glyphs, fareGlyphs, uziGlyphs;

        /// <summary>Step 18: the cockpit uzi. UZISPR frame 0 is a hand holding an uzi; frames 3-5 overlay it at the offsets in
        /// <see cref="UziFlashAt"/> (Verified: 204-227 of their pixels match frame 0 exactly there, the rest is the flash).
        /// Where the original draws it is unknown: we put it at the bottom right of the windscreen (our design).</summary>
        public const string UziFile = "UZISPR.SPR";
        public static readonly Vector2Int UziAt = new Vector2Int(206, 72);
        static readonly Vector2Int[] UziFlashAt = { new(54, -3), new(53, -7), new(54, -4) };

        /// <summary>Step 17 fare panel (bottom right, where the shots show "FOR HIRE" / "00.00KM"). WAYP2.SPR is planar, CAB.IMG palette:
        /// 0-7 lit arrows (0 = up, clockwise), 8-15 the dim arrows already in CAB.IMG (Verified: each matches the art pixel for pixel at
        /// <see cref="ArrowPos"/>), 17 "PICK UP", 20 "DROP OFF", 21 '.', 22-31 the blue digits of "00.00" in image0001-raw (Verified by
        /// colour, index 116, and position).</summary>
        public const string FareFile = "WAYP2.SPR";
        const int FareArrow = 0, FareDropOff = 20, FareDot = 21, FareDigit0 = 22;
        static readonly Vector2Int[] ArrowPos = { new(280, 157), new(294, 163), new(302, 171), new(294, 184), new(280, 190), new(265, 184), new(257, 171), new(265, 163) };

        /// <summary>What the dash shows while a fare rides. Null = nothing (the dash stays byte-identical).</summary>
        /// <summary>label: <see cref="Wayfinder.Labels"/> index (null = DROP OFF).</summary>
        public struct FareDash { public float km; public int arrow; public bool timer; public int secondsLeft; public int? label; }
        byte[] palette;
        Color32[] basePx;
        string lastReadouts;
        PlayerRig rig;

        public bool ReadoutsLoaded => glyphs != null;

        /// <summary>Redraws the dash digits into <see cref="Texture"/> (its own 320×200 grid, so they scale with the dash).
        /// Only uploads when a shown value changed.</summary>
        /// <param name="blinkOff">Low-integrity flash phase: true hides the integrity digits.</param>
        /// <param name="radar">Step 16 radar dots (<see cref="Radar.Collect"/>); none = the dash is unchanged.</param>
        /// <param name="fare">Step 17: DROP OFF, the distance and the arrow; with the timer on, the clock shows the time left (MM:SS).</param>
        /// <param name="uziFlash">Step 18: -2 = no uzi (the dash stays byte-identical), -1 = the uzi, 3-5 = with that muzzle flash.</param>
        /// <param name="hoodAmmo">The hood guns' rounds (beige counter above the wheel; manual "bullet count"); -1 = none fitted (000).</param>
        /// <param name="specialAmmo">The selected special weapon's ammo (green digits in the top-left weapon screen); -1 = none.</param>
        /// <param name="battery">Off-road battery power (red counter left of the steering column; manual "battery power").</param>
        public void SetReadouts(float speedMs, float integrity, int money, float clockSeconds, float yawDeg, bool blinkOff, List<Radar.Dot> radar = null, FareDash? fare = null, int uziFlash = -2,
            int hoodAmmo = 250, int specialAmmo = -1, int battery = 30)
        {
            if (!ReadoutsLoaded || Texture == null) return;
            int hp = Mathf.CeilToInt(Mathf.Clamp(integrity, 0, 100)); // a scratch left must not read 0 % while the cab still drives
            int kmh = Mathf.Min(999, Mathf.RoundToInt(Mathf.Abs(speedMs) * 3.6f));
            money = Mathf.Clamp(money, 0, 99999);
            int minutes = Mathf.Min(99 * 60 + 59, (int)(Mathf.Max(0, clockSeconds) / 60f));
            int heading = Mathf.RoundToInt(Mathf.Repeat(yawDeg, 360f) / 360f * 32f) & 31;
            blinkOff &= hp < 25;
            int radarHash = 17;
            if (radar != null) foreach (var d in radar) radarHash = radarHash * 31 + d.px.x * 1000 + d.px.y * 2 + (d.ped ? 1 : 0) + (d.target ? 7 : 0);
            int centiKm = fare.HasValue ? Mathf.Clamp(Mathf.RoundToInt(fare.Value.km * 100), 0, 9999) : 0;
            int left = fare.HasValue ? Mathf.Clamp(fare.Value.secondsLeft, 0, 99 * 60 + 59) : 0;
            hoodAmmo = Mathf.Clamp(hoodAmmo, 0, 999); specialAmmo = Mathf.Clamp(specialAmmo, 0, 999); battery = Mathf.Clamp(battery, 0, 99);
            string key = $"{WaveTop} {WaveTick % 3} {ArmourType}{NitroCount} {NitroBlink} {WheelFrame(Steering)} {ArmourPoints} {CdTrack} {WeaponIcon} {(Vidcom.HasValue ? VidcomId : -1)} {hoodAmmo} {specialAmmo} {battery} {hp} {kmh} {money} {minutes} {heading} {blinkOff} {radar?.Count ?? 0} {radarHash} {fare.HasValue} {centiKm} {fare?.arrow} {fare?.timer} {fare?.label} {left} {uziFlash}";
            if (key == lastReadouts) return;
            lastReadouts = key;

            var px = (Color32[])basePx.Clone();
            if (WaveTop > 0 && waveGlyphs != null && waveGlyphs.Length >= 3)
                for (int s = 0; s < 2; s++)
                {
                    var (w, h, src) = waveGlyphs[(WaveTick + s) % 3];
                    int x0 = s == 0 ? 160 : 0;
                    for (int gy = 0; gy < h; gy++)
                        for (int gx = 0; gx < w; gx++)
                        {
                            int i = src[gy * w + gx], X = x0 + gx, Y = WaveTop + gy;
                            if (i == 0 || X >= Texture.width || Y >= Texture.height) continue;
                            int k = (Texture.height - 1 - Y) * Texture.width + X;
                            if (basePx[k].a == 0) px[k] = new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
                        }
                }
            PutFrom(radarSprites, Mathf.Clamp(ArmourType, 0, 3), 240, 5); // under the integrity digits, which sit in its screen
            void Put(int frame, int x, int y)
            {
                var (w, h, src) = glyphs[frame];
                for (int gy = 0; gy < h; gy++)
                    for (int gx = 0; gx < w; gx++)
                    {
                        int i = src[gy * w + gx];
                        if (i == 0) continue;
                        px[(Texture.height - 1 - (y + gy)) * Texture.width + x + gx] = new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
                    }
            }
            void Digits(int first, int value, int count, int x, int y, int pitch)
            {
                for (int k = count - 1; k >= 0; k--, value /= 10) Put(first + value % 10, x + k * pitch, y);
            }

            // Integrity, top right, beside the dash's own "%": "100" puts its 1 at 265, two digits at 273/282, no leading zero (shots 1-8).
            // Colours are our design: green >= 50, yellow >= 25, red below, blinking when GameSettings.flashes.
            if (!blinkOff)
            {
                int big = hp >= 50 ? GreenBig : hp >= 25 ? YellowBig : RedBig;
                if (hp == 100) Put(big + 1, 265, 6);
                if (hp >= 10) Put(big + hp / 10 % 10, 273, 6);
                Put(big + hp % 10, 282, 6);
            }
            Put(Dollar, 10, 160); Digits(Cyan, money, 5, 17, 161, 6);                       // "$00010" in the shots
            if (fare.HasValue && fare.Value.timer) { Digits(Cyan, left / 60, 2, 16, 169, 6); Put(Colon, 28, 169); Digits(Cyan, left % 60, 2, 34, 169, 6); } // fare time left MM:SS
            else { Digits(Cyan, minutes / 60, 2, 16, 169, 6); Put(Colon, 28, 169); Digits(Cyan, minutes % 60, 2, 34, 169, 6); } // "00:00"
            if (fare.HasValue && fareGlyphs != null)
            {
                void PutFare(int frame, int x, int y)
                {
                    var (w, h, src) = fareGlyphs[frame];
                    for (int gy = 0; gy < h; gy++)
                        for (int gx = 0; gx < w; gx++)
                        {
                            int i = src[gy * w + gx];
                            if (i != 0) px[(Texture.height - 1 - (y + gy)) * Texture.width + x + gx] = new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
                        }
                }
                DrawLabel(px, Wayfinder.Labels[Mathf.Clamp(fare.Value.label ?? Wayfinder.DropOff, 0, Wayfinder.Labels.Length - 1)], 270, 172); // where the shots show "FOR HIRE"
                PutFare(FareDigit0 + centiKm / 1000, 270, 178); PutFare(FareDigit0 + centiKm / 100 % 10, 274, 178);
                PutFare(FareDot, 278, 178);
                PutFare(FareDigit0 + centiKm / 10 % 10, 282, 178); PutFare(FareDigit0 + centiKm % 10, 286, 178); // "00.00" then the art's "KM"
                int a = fare.Value.arrow & 7;
                PutFare(FareArrow + a, ArrowPos[a].x, ArrowPos[a].y);
            }
            if (uziFlash >= -1 && uziGlyphs != null)
            {
                void PutUzi(int frame, int x, int y)
                {
                    var (w, h, src) = uziGlyphs[frame];
                    for (int gy = 0; gy < h; gy++)
                        for (int gx = 0; gx < w; gx++)
                        {
                            int i = src[gy * w + gx], X = x + gx, Y = y + gy;
                            if (i != 0 && X >= 0 && Y >= 0 && X < Texture.width && Y < Texture.height)
                                px[(Texture.height - 1 - Y) * Texture.width + X] = new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
                        }
                }
                PutUzi(0, UziAt.x, UziAt.y);
                if (uziFlash >= 3 && uziFlash <= 5) PutUzi(uziFlash, UziAt.x + UziFlashAt[uziFlash - 3].x, UziAt.y + UziFlashAt[uziFlash - 3].y);
            }
            Put(Compass + heading, 138, 11);                                               // 128 = N, clockwise; spawn (east) = 136 as in shot 1
            // The manual's labelled dash (pages 5 and 10): the beige counter above the wheel is the hood guns' bullet count (250 = the
            // 20 mm fitted at a new game), the red one left of the column the off-road battery (30 = the smallest battery), and the
            // green digits in the top-left weapon screen the special weapon's ammo.
            Digits(Beige, hoodAmmo, 3, 178, 144, 8);
            Digits(RedSmall, battery, 2, 126, 142, 8);
            Digits(GreenSmall, specialAmmo, 3, 104, 11, 4);
            // Constant in all 8 shots, meaning unknown: drawn as seen.
            Digits(Cyan, Mathf.Clamp(ArmourPoints, 0, 999), 3, 272, 28, 4);                 // armour points
            Put(Cyan + Mathf.Clamp(CdTrack, 0, 99) % 10, 34, 180);                         // "TRK n": the CD track
            void PutFrom((int w, int h, byte[] px)[] bank, int frame, int x, int y)
            {
                if (bank == null || frame < 0 || frame >= bank.Length) return;
                var (w, h, src) = bank[frame];
                for (int gy = 0; gy < h; gy++)
                    for (int gx = 0; gx < w; gx++)
                    {
                        int i = src[gy * w + gx], X = x + gx, Y = y + gy;
                        if (i != 0 && X < Texture.width && Y < Texture.height) px[(Texture.height - 1 - Y) * Texture.width + X] = new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
                    }
            }
            PutFrom(wheelGlyphs, WheelFrame(Steering), 89, 153);
            if (NitroCount >= 0) PutFrom(fareGlyphs, (NitroBlink ? 0x22 : 0x21) + Mathf.Clamp(NitroCount, 0, 3), 66, 181);
            if (radar != null)
            {
                // 2×2 dots, only over the radar screen's own colour (clips to its rounded corners, keeps the cab dot of the art).
                var screen = new Color32(palette[Radar.ScreenIndex * 4], palette[Radar.ScreenIndex * 4 + 1], palette[Radar.ScreenIndex * 4 + 2], 255);
                bool cb = rig != null && rig.Settings != null && rig.Settings.colourBlindRadar;
                var car = cb ? Nearest(0, 140, 252) : Nearest(252, 0, 0); var ped = Nearest(252, 252, 0); var target = Nearest(252, 252, 252);
                if (cb && car.r == screen.r && car.g == screen.g && car.b == screen.b) car = Nearest(0, 0, 252); // the district palette's nearest blue is the screen itself
                foreach (var d in radar)
                {
                    // The original's 4×4 RADAR2 dots (0x2EBEC; DECOMP_LOG follow-up 2 ▸ 7): frame 9 vehicles, 10 waiting fares; index 79
                    // is the screen. The colour-blind option and the fare destination (ours) keep the 2×2 dots.
                    int frame = d.target || cb || radarSprites == null ? -1 : d.ped ? 10 : 9;
                    int size = frame >= 0 ? 4 : 2, off = frame >= 0 ? -1 : 0;
                    for (int dy = 0; dy < size; dy++)
                        for (int dx = 0; dx < size; dx++)
                        {
                            int x = d.px.x + dx + off, y = d.px.y + dy + off;
                            if (x < 0 || y < 0 || x >= Texture.width || y >= Texture.height) continue;
                            int k = (Texture.height - 1 - y) * Texture.width + x;
                            var b = basePx[k];
                            if (b.r != screen.r || b.g != screen.g || b.b != screen.b) continue;
                            if (frame < 0) { px[k] = d.target ? target : d.ped ? ped : car; continue; }
                            var (fw, fh, src) = radarSprites[frame];
                            int i = src[dy * fw + dx];
                            if (i != 0 && i != Radar.ScreenIndex) px[k] = new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
                        }
                }
            }
            DrawWeaponScreen(px);
            DrawVidcom(px);
            Texture.SetPixels32(px);
            Texture.Apply(false, false);
        }

        Color32 Nearest(int r, int g, int b)
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 1; i < 256; i++)
            {
                int dr = palette[i * 4] - r, dg = palette[i * 4 + 1] - g, db = palette[i * 4 + 2] - b, d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = i; }
            }
            return new Color32(palette[best * 4], palette[best * 4 + 1], palette[best * 4 + 2], 255);
        }

        readonly List<Radar.Dot> radarDots = new List<Radar.Dot>();
        FareSystem fares;
        WeaponSystem weapons;
        Battery battery;
        MusicPlayer music;
        Wayfinder wayfinder;
        (int w, int h, byte[] px)[] radarSprites;
        (int w, int h, byte[] px)[] labelGlyphs;

        /// <summary>A wayfinder label: 8 characters of BFONT1 (planar 4×5 glyphs, character − 32; index 62 is its background) in the
        /// label colours of the art (index 116 on 79), as the original's 32×5 label slot.</summary>
        void DrawLabel(Color32[] px, string text, int x, int y)
        {
            if (labelGlyphs == null) return;
            Color32 C(int i) => new Color32(palette[i * 4], palette[i * 4 + 1], palette[i * 4 + 2], 255);
            Color32 ink = C(116), bg = C(79);
            for (int k = 0; k < 8; k++)
            {
                int ch = k < text.Length ? text[k] - 32 : 0;
                var (w, h, src) = ch >= 0 && ch < labelGlyphs.Length ? labelGlyphs[ch] : labelGlyphs[0];
                for (int gy = 0; gy < h; gy++)
                    for (int gx = 0; gx < w; gx++)
                    {
                        int X = x + k * 4 + gx, Y = y + gy;
                        if (X < 0 || Y < 0 || X >= Texture.width || Y >= Texture.height) continue;
                        px[(Texture.height - 1 - Y) * Texture.width + X] = src[gy * w + gx] != 62 && src[gy * w + gx] != 0 ? ink : bg;
                    }
            }
        }
        /// <summary>The dots drawn by the last <see cref="RefreshReadouts"/>.</summary>
        public IReadOnlyList<Radar.Dot> RadarDots => radarDots;

        /// <summary>Live values: speed and heading from the rig's cab, integrity from the rig's CabDamage, money from <see cref="DashReadouts"/>.
        /// Clock = play time as HH:MM (our design; it read 00:00 in every shot).</summary>
        public void RefreshReadouts()
        {
            if (rig == null) rig = GetComponentInParent<PlayerRig>();
            var cab = rig != null ? rig.cab : null;
            bool flash = rig != null && rig.Settings != null && rig.Settings.flashes && Mathf.Repeat(Time.unscaledTime * 2f, 1f) >= 0.5f; // 2 Hz
            float integrity = rig != null && rig.damage != null ? rig.damage.Integrity : 100f;
            Radar.Collect(rig, radarDots);
            if (fares == null && rig != null) fares = rig.GetComponent<FareSystem>();
            FareDash? fd = null;
            // The wayfinder (Wayfinder.Resolve): the fare / job target, a picked bay, the exit, or a waiting fare. The campaign fare
            // meter always shows the time left while riding (manual: "a certain amount of time to make your delivery").
            if (wayfinder == null && rig != null) wayfinder = rig.GetComponent<Wayfinder>();
            if (fares != null && wayfinder != null && wayfinder.Resolve(out var wayAt, out int wayLabel))
            {
                bool riding = fares.Riding;
                fd = new FareDash { km = fares.DistanceKmTo(wayAt), arrow = fares.ArrowTo(wayAt), label = wayLabel,
                    timer = riding && (CampaignState.Active || (rig.Settings != null && rig.Settings.fareTimer)), secondsLeft = Mathf.CeilToInt(fares.SecondsLeft) };
            }
            if (weapons == null && rig != null) weapons = rig.GetComponent<WeaponSystem>();
            int uzi = weapons != null && weapons.CockpitUzi(out int uziFlash) ? uziFlash : -2;
            if (battery == null && rig != null) battery = rig.GetComponent<Battery>();
            WeaponIcon = weapons != null ? weapons.SpecialIcon : -1;
            ArmourPoints = CampaignState.Active ? CampaignState.Current.repairStock[2] : 0;
            ArmourType = CampaignState.Active ? CampaignState.Current.armourType : 0;
            NitroCount = CampaignState.Active ? CampaignState.Current.repairStock[3] : -1;
            NitroBlink = cab != null && cab.NitroActive && Time.frameCount % 2 == 0;
            Steering = cab != null ? Mathf.RoundToInt(cab.steering * 400f) : 0;
            WaveTop = cab != null && rig.damage != null && rig.damage.Sinking ? WaveTopFor(cab.sinkOffset * QuarantineWorld.EngineUnitsPerMetre) : -1;
            WaveTick = Mathf.FloorToInt(Time.time * 20f); // shortcut: the timer word's rate is Unknown; 20 Hz (tuning.originalFrameRate)
            if (music == null && rig != null) music = rig.GetComponent<MusicPlayer>();
            var playing = music != null && music.Library != null ? music.Library.Current : null;
            CdTrack = playing != null && playing.Cd != null ? playing.Cd.Number : 0;
            if (fares != null && fares.Riding && fares.PortraitReady) { Vidcom = (fares.Portrait.W, fares.Portrait.H, fares.Portrait.Px, fares.PortraitColour); VidcomId = fares.Boardings; }
            else Vidcom = null;
            SetReadouts(cab != null ? cab.speed : 0, integrity, DashReadouts.Money, Time.time, cab != null ? cab.yaw : 0, flash, radarDots, fd, uzi,
                weapons != null ? weapons.HoodAmmo : -1, weapons != null ? weapons.SpecialAmmo : -1, battery != null ? Mathf.CeilToInt(battery.Power) : 30);
        }

        public static Texture2D BuildTexture(ImgFile img, int windowIndex)
        {
            int w = img.Width, h = img.Height;
            var rgb = img.Palette.ToRgba32(index0Transparent: false);
            var px = new Color32[w * h];
            for (int y = 0; y < img.ImageHeight; y++)
                for (int x = 0; x < img.ImageWidth; x++)
                {
                    int sx = x + img.Left, sy = y + img.Top;
                    if (sx >= w || sy >= h) continue;
                    int i = img.Indices[y * img.ImageWidth + x], s = i * 4;
                    px[(h - 1 - sy) * w + sx] = new Color32(rgb[s], rgb[s + 1], rgb[s + 2], (byte)(i == windowIndex ? 0 : 255));
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "CAB.IMG (runtime)", hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        void EnsureQuad()
        {
            if (quad != null) return;
            material = new Material(shader != null ? shader : Shader.Find("Quarantine/CockpitOverlay")) { hideFlags = HideFlags.DontSave };
            var mesh = new Mesh { name = "Cockpit quad", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(new[] { new Vector3(-1, -1, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0), new Vector3(1, -1, 0) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2);
            quad = new GameObject("Cockpit Overlay") { hideFlags = HideFlags.DontSave, layer = OverlayLayer };
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = Vector3.forward * 1f; // only for culling: the shader ignores the transform
            quad.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = quad.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>The quad's layer (built-in "UI"): the step 19 rear camera leaves it out, the player camera draws every layer.</summary>
        public const int OverlayLayer = 5;

        /// <summary>A rectangle in the dash's 320×200 pixels (top-down) as a camera viewport rect for a screen of this aspect.</summary>
        public Rect DashToViewport(RectInt r, float screenAspect)
        {
            float hw = BoxHalfWidth(screenAspect);
            float X(int x) => (1 + (x / 160f - 1) * hw) / 2;
            return Rect.MinMaxRect(X(r.xMin), 1 - r.yMax / 200f, X(r.xMax), 1 - r.yMin / 200f);
        }

        /// <summary>Half-width of the dash in NDC for a screen of this aspect.</summary>
        public float BoxHalfWidth(float screenAspect) => stretch ? 1f : Mathf.Min(1f, DisplayAspect / screenAspect);

        public void SetVisible(bool on) { if (quad != null) quad.SetActive(on && Loaded); }

        void LateUpdate()
        {
            UpdateBox(GetComponent<Camera>().aspect);
            if (quad != null && quad.activeSelf) RefreshReadouts();
        }

        public void UpdateBox(float aspect)
        {
            if (material == null) return;
            material.SetVector("_Box", new Vector4(BoxHalfWidth(aspect), 1, 0, 0));
            material.SetColor("_Fill", fill);
        }

        // ---------- Motion blur on the dash (2026-11-29, user: full blur made the wayfinder unreadable) ----------
        /// <summary>Redraws the dash after post-processing at (1 − Dashboard motion blur) opacity, so the blur shows through only
        /// that much. Runs before the Display filter pass (same event, enqueued first), so CRT / VGA still cover the dash.</summary>
        sealed class DashSharpPass : ScriptableRenderPass
        {
            public Material material; public Mesh mesh;
            sealed class Data { public Material m; public Mesh mesh; }
            public DashSharpPass() { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                using var b = graph.AddRasterRenderPass<Data>("Quarantine dash (sharp)", out var d);
                d.m = material; d.mesh = mesh;
                b.SetRenderAttachment(res.activeColorTexture, 0);
                b.AllowPassCulling(false);
                b.SetRenderFunc((Data data, RasterGraphContext ctx) => ctx.cmd.DrawMesh(data.mesh, Matrix4x4.identity, data.m, 0, 1));
            }
        }
        DashSharpPass sharpPass;

        void OnEnable() => RenderPipelineManager.beginCameraRendering += QueueSharp;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= QueueSharp;

        void QueueSharp(ScriptableRenderContext ctx, Camera cam)
        {
            if (quad == null || !quad.activeInHierarchy || material == null) return;
            if (rig == null) rig = GetComponentInParent<PlayerRig>();
            if (rig == null || cam != rig.cam || rig.Settings == null) return;
            var s = rig.Settings;
            if (!s.IsEnhanced || !s.enhanced.motionBlur) return; // no blur: nothing to undo
            float sharp = 1f - Mathf.Clamp01(s.enhanced.dashMotionBlur);
            if (sharp <= 0.001f) return;
            material.SetFloat("_Sharp", sharp);
            sharpPass ??= new DashSharpPass();
            sharpPass.material = material; sharpPass.mesh = quad.GetComponent<MeshFilter>().sharedMesh;
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(sharpPass);
        }

        void OnDestroy()
        {
            if (quad != null) { Destroy(quad.GetComponent<MeshFilter>().sharedMesh); Destroy(quad); }
            if (material != null) Destroy(material);
            if (Texture != null) Destroy(Texture);
        }
    }
}
