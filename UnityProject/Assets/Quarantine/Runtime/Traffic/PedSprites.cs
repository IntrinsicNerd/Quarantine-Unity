using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Pedestrian banks (docs/TRAFFIC.md "Pedestrians"). A series (H, K or L: wardrobe variants of the same poses) is the
    /// three files PEDx1+PEDx2+PEDx3 read as one 97-frame list. From it we keep two walkers: each walk set is 2 phases of 8
    /// views (frame = phase·8 + view, view 0 = facing the camera, turning clockwise seen from above), plus its front-only waving pair
    /// (idle peds stand in walk phase 0, which keeps all 8 views; the hands-on-hips pose PEDx1 32 is front-only). The teal ramp (clothes) is recoloured like the vehicles: our design, not the original's.
    /// </summary>
    public static class PedSprites
    {
        public static readonly string[] Series = { "H", "K", "L" };

        /// <summary>Indices into the joined 97-frame list, in bank order.</summary>
        static readonly int[] Pick =
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,         // 0-15  walker A (hooded man): PEDx1 0-15
            50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, // 16-31 walker B (teal shirt): PEDx2 16-30 + PEDx3 0
            68, 69,                                                       // 32-33 A waving, front (PEDx3 3-4)
            66, 67,                                                       // 34-35 B waving, front (PEDx3 1-2)
            18, 19, 20, 21,                                               // 36-39 A shot/blown down to a corpse, front (step 14)
            23,                                                           // 40    A startled, arms out, front (step 14 shove; cower 24 read as a corpse)
            77, 78, 79, 80, 81, 82,                                       // 41-46 gib burst and debris (PEDx3 12-17, step 14)
        };

        public const int Walkers = 2;
        public static int WalkBase(int walker) => walker * 16;
        public static int Wave(int walker, int phase) => (walker == 0 ? 32 : 34) + (phase & 1);
        // Step 14. The action frames exist for walker A only, so walker B borrows them (our design).
        public const int Death = 36, DeathFrames = 4, Corpse = 39, Cower = 40, Gib = 41, GibFrames = 6;

        /// <summary>PEDH4: the 10-frame body explosion (blood and bones), front-only. Only the H series has a file 4.</summary>
        public static SpriteBank BuildExplosion(GameData g, Palette palette, float metresPerPixel)
        {
            if (!g.Has("PEDH4.SPR")) return null;
            return VehicleSprites.Build("PEDH4", g.GetSprite("PEDH4.SPR").Frames, new[] { 1 }, palette, metresPerPixel);
        }

        /// <summary>View 0..7 for <paramref name="relDeg"/> = clockwise angle (from above) from the ped's facing to the camera.</summary>
        public static int View(float relDeg) => (int)Mathf.Round(Mathf.Repeat(relDeg, 360f) / 45f) & 7;

        public static SpriteBank Build(GameData g, string series, Palette palette, float metresPerPixel)
        {
            var all = new List<SprFrame>();
            for (int i = 1; i <= 3; i++) all.AddRange(g.GetSprite($"PED{series}{i}.SPR").Frames);
            var frames = new List<SprFrame>(Pick.Length);
            foreach (int i in Pick) frames.Add(all[i]);
            var bank = VehicleSprites.Build("PED" + series, frames, new[] { 1, 2, 3, 4, 5, 6 }, palette, metresPerPixel);
            bank.EightWay = true;
            return bank;
        }

        /// <summary>Height in pixels of walker A's front walk frame (the figure plus its 2-3 px ground shadow).</summary>
        public static int StandingPixels(GameData g, string series) => g.GetSprite($"PED{series}1.SPR").Frames[0].Height;
    }
}
