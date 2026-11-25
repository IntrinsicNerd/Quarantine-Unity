using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>A multi-view sprite set built at runtime from game data (never serialized): one Texture2DArray with
    /// layer = colour * Frames + frame, every frame bottom-centred in a MaxW×MaxH layer.</summary>
    public sealed class SpriteBank
    {
        public string Name;
        public Texture2DArray Texture;
        public int Frames, Colours;
        /// <summary>Layer size in metres (pixels × scale).</summary>
        public Vector2 Size;
        /// <summary>Optional per-side (0..15) frame override, drawn unmirrored; -1 = the standard 9-view mirror rule.</summary>
        public int[] SideFrames;
        public float Weight = 1;
        public bool IsCab;
        /// <summary>Pedestrian bank: 8 unmirrored views a full turn round (PedSprites.View) instead of the 9-view mirror rule.</summary>
        public bool EightWay;
    }

    /// <summary>Vehicle banks (docs/TRAFFIC.md "Vehicle sprites") and the body recolour.</summary>
    public static class VehicleSprites
    {
        public sealed class Def
        {
            public string Name; public string[] Files; public int Frames = 9; public int[] SideFrames; public bool Cab, Air;
        }

        public static readonly Def[] Types =
        {
            new Def { Name = "CAB1SPR", Files = new[] { "CAB1SPR" }, Cab = true },
            new Def { Name = "JITNSPR", Files = new[] { "JITNSPR" } },
            // 4X4SPR1 frames 9–11 are the left rear-¾, side and front-¾ views (nose left), so sides 10/12/14 use them unmirrored.
            new Def { Name = "4X4SPR1", Files = new[] { "4X4SPR1" }, Frames = 12, SideFrames = new[] { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, 9, -1, 10, -1, 11, -1 } },
            new Def { Name = "FALCSPR", Files = new[] { "FALCSPR" } },
            new Def { Name = "PUMTFR1", Files = new[] { "PUMTFR1" } },
            new Def { Name = "NOMTSPR", Files = new[] { "NOMTSPR" } },
            new Def { Name = "RMBKSPR", Files = new[] { "RMBKSPR" } },
            new Def { Name = "YZBKSPR", Files = new[] { "YZBKSPR" } },
            new Def { Name = "CYCTSPR", Files = new[] { "CYCTSPR" } },
            new Def { Name = "MONSTSPR", Files = new[] { "MONSTSPR" } },
            new Def { Name = "CHOPSPR1", Files = new[] { "CHOPSPR1" } },
            new Def { Name = "TARGSPR1", Files = new[] { "TARGSPR1" } },
            new Def { Name = "CUBVSPR", Files = new[] { "CUBVSPR1", "CUBVSPR2" } },
            new Def { Name = "BTANKER", Files = new[] { "BTANKER1", "BTANKER2" } },
            new Def { Name = "SPINSPR", Files = new[] { "SPINSPR1", "SPINSPR2" } }, // SPINSPR2 frame 0 only (the rest is debris)
            new Def { Name = "BLIMSPR", Files = new[] { "BLIMSPR1", "BLIMSPR2" }, Air = true },
        };

        /// <summary>The teal body ramp every vehicle sprite is drawn in (palette 144–159, bright → dark; found from CAB1SPR's
        /// pixel histogram: ~10k of its ~17k opaque pixels; identical in all six district palettes).</summary>
        public const int TealFirst = 144;

        // OUR DESIGN, not the original's: the game recolours this ramp per vehicle with a table we have not found
        // (TRAFFIC.md "Colour"). We substitute existing 16-step palette ramps, bright → dark:
        public static readonly int[][] Ramps =
        {
            Ramp(i => 1 + (i * 14 + 7) / 15), // 0 yellow 1–15 (the closest hue to a taxi; cabs only)
            Ramp(i => 144 + i),               // 1 teal (unchanged)
            Ramp(i => 96 + i),                // 2 red
            Ramp(i => 112 + i),               // 3 blue
            Ramp(i => 160 + i),               // 4 cream → orange → brown
            Ramp(i => 48 + 2 * i),            // 5 white → grey → black
            Ramp(i => 128 + i),               // 6 tan → brown
        };
        static int[] Ramp(Func<int, int> f) { var r = new int[16]; for (int i = 0; i < 16; i++) r[i] = f(i); return r; }

        public static List<SprFrame> JoinedFrames(GameData g, Def def)
        {
            var frames = new List<SprFrame>();
            foreach (var f in def.Files) frames.AddRange(g.GetSprite(f + ".SPR").Frames);
            if (frames.Count < def.Frames) throw new InvalidOperationException($"{def.Name}: {frames.Count} frames, need {def.Frames}");
            return frames.GetRange(0, def.Frames);
        }

        /// <summary>Builds the bank: cabs in yellow only, everything else in ramps 1..6. CPU remap, point filter, no mips.</summary>
        public static SpriteBank Build(GameData g, Def def, Palette palette, float metresPerPixel)
        {
            var bank = Build(def.Name, JoinedFrames(g, def), def.Cab ? new[] { 0 } : new[] { 1, 2, 3, 4, 5, 6 }, palette, metresPerPixel);
            bank.SideFrames = def.SideFrames; bank.IsCab = def.Cab;
            return bank;
        }

        /// <summary>Builds a bank from any frames, one copy per colour ramp (index into <see cref="Ramps"/>) of the teal ramp.</summary>
        public static SpriteBank Build(string name, List<SprFrame> frames, int[] colours, Palette palette, float metresPerPixel)
        {
            int w = 1, h = 1;
            foreach (var f in frames) { w = Math.Max(w, f.Width); h = Math.Max(h, f.Height); }
            byte[] pal = palette.ToRgba32(index0Transparent: true);
            var arr = new Texture2DArray(w, h, frames.Count * colours.Length, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0, name = name, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            var map = new int[256];
            for (int c = 0; c < colours.Length; c++)
            {
                for (int i = 0; i < 256; i++) map[i] = i;
                for (int i = 0; i < 16; i++) map[TealFirst + i] = Ramps[colours[c]][i];
                for (int fi = 0; fi < frames.Count; fi++)
                {
                    var f = frames[fi];
                    Array.Clear(px, 0, px.Length);
                    int x0 = (w - f.Width) / 2;
                    for (int y = 0; y < f.Height; y++)          // image row y (top-down) → Unity row f.Height-1-y (bottom-aligned)
                        for (int x = 0; x < f.Width; x++)
                        {
                            int s = map[f.Pixels[y * f.Width + x]] * 4;
                            px[(f.Height - 1 - y) * w + x0 + x] = new Color32(pal[s], pal[s + 1], pal[s + 2], pal[s + 3]);
                        }
                    arr.SetPixels32(px, c * frames.Count + fi, 0);
                }
            }
            arr.Apply(false, true);
            return new SpriteBank
            {
                Name = name, Texture = arr, Frames = frames.Count, Colours = colours.Length, Size = new Vector2(w, h) * metresPerPixel,
            };
        }

        /// <summary>The 16-direction rule (TRAFFIC.md): side = round(rel/22.5) mod 16 with rel measured clockwise seen from above
        /// from the vehicle's nose to the camera; frame = min(side, 16 − side), mirrored when side &gt; 8.</summary>
        public static void Pick(float relDeg, int[] sideFrames, out int frame, out bool flip)
        {
            int side = ((int)Mathf.Round(Mathf.Repeat(relDeg, 360f) / 22.5f)) & 15;
            if (sideFrames != null && sideFrames[side] >= 0) { frame = sideFrames[side]; flip = false; return; }
            frame = Math.Min(side, 16 - side);
            flip = side > 8;
        }
    }
}
