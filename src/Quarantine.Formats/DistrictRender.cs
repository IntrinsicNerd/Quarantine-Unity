using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Quarantine.Formats
{
    /// <summary>
    /// Per-district render parameters the DOS renderer uses besides the textures (step 20):
    /// depth shading (DATA%d.DAT shade RGB + the 16 remap weights and 64 depth bands from SKIPIT.EXE, built at 0x34094) and
    /// the sky panorama flag. EXE offsets from Seabrook Qwebgpu/dos-assets.js:59-61 (MIT): data object 3 at file 0x7D600,
    /// weights DS:8C5A (16 × i16), bands DS:8C7A (64 bytes), panorama flags DS:97AA (one byte per district).
    /// Verified on the retail CD SKIPIT.EXE: weights 0..15, bands 0..15 non-decreasing, panorama 1,1,1,1,1,0.
    /// </summary>
    public sealed class DistrictRender
    {
        const int DataObject = 0x7D600, WeightsAt = 0x8C5A, BandsAt = 0x8C7A, PanoramaAt = 0x97AA;
        /// <summary>DOS band from view depth (engine units): min(4·depth/110, 63). Floors use divisor 110 (Seabrook cab-view.js:118,235).</summary>
        public const float BandDivisor = 110f;

        /// <summary>Shade target as 6-bit DAC values (0..63): DATA%d.DAT line 1, fractions × 63, truncated.</summary>
        public byte[] ShadeRgb6 { get; private set; } = new byte[3];
        /// <summary>Remap weights in sixteenths: remap k mixes weight[k]/16 of the way to the shade colour.</summary>
        public short[] Weights { get; private set; } = new short[16];
        /// <summary>Depth band (0..63) → remap index (0..15).</summary>
        public byte[] Bands { get; private set; } = new byte[64];
        /// <summary>True when the district draws the *SKY.IMG panorama; false = flat shade-colour sky (SCITY).</summary>
        public bool Panorama { get; private set; }

        /// <summary>Blend fraction toward the shade colour for each of the 64 depth bands.</summary>
        public float[] BandBlend => Bands.Select(b => Weights[b] / 16f).ToArray();

        public static DistrictRender Load(GameData g, DistrictInfo d)
        {
            var r = new DistrictRender();
            string data = $"DATA{d.Index}.DAT";
            string line = File.ReadAllText(g.PathOf(data)).Split('\n')[0].Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0];
            var parts = line.Split(':').Skip(1).Select(p => (int)Math.Truncate(63 * double.Parse(p, CultureInfo.InvariantCulture))).ToArray();
            if (parts.Length != 3 || parts.Any(v => v < 0 || v > 63)) throw new FormatException($"{data}: bad depth shade RGB line '{line}'");
            r.ShadeRgb6 = parts.Select(v => (byte)v).ToArray();

            var exe = File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
            if (exe.Length < DataObject + PanoramaAt + Textures.Districts.Length) throw new FormatException("SKIPIT.EXE too small for the render tables");
            for (int i = 0; i < 16; i++) r.Weights[i] = BitConverter.ToInt16(exe, DataObject + WeightsAt + 2 * i);
            Array.Copy(exe, DataObject + BandsAt, r.Bands, 0, 64);
            r.Panorama = exe[DataObject + PanoramaAt + d.Index] != 0;
            // Another EXE build would put other bytes here: fail loudly rather than shade with garbage.
            bool ok = r.Weights.All(w => w >= 0 && w <= 16) && r.Bands.All(b => b < 16) && r.Bands.Zip(r.Bands.Skip(1), (a, b) => a <= b).All(x => x);
            if (!ok) throw new FormatException("SKIPIT.EXE: depth-shade tables not where the retail CD build has them (different EXE build?)");
            return r;
        }

        /// <summary>DOS depth band for a view depth in engine units.</summary>
        public static int Band(float depthUnits) => (int)Math.Min(63, Math.Max(0, 4 * depthUnits / BandDivisor));
    }
}
