using System;

namespace Quarantine.Formats
{
    /// <summary>256-colour palette. <see cref="Raw"/> keeps the 768 stored bytes; <see cref="Rgb"/> is always 8-bit per component.</summary>
    /// <remarks>IMAGEX tables are 8-bit as stored (Verified, docs/FORMATS.md "Palette"). ZZZ palettes are 6-bit VGA DAC values.</remarks>
    public sealed class Palette
    {
        public const int Count = 256;

        /// <summary>The 768 bytes exactly as stored on disk.</summary>
        public byte[] Raw { get; }
        /// <summary>True when <see cref="Raw"/> holds 6-bit VGA values (0..63) that were scaled up into <see cref="Rgb"/>.</summary>
        public bool IsVga6 { get; }
        /// <summary>768 bytes, r,g,b per entry, 8-bit.</summary>
        public byte[] Rgb { get; }

        Palette(byte[] raw, bool vga6, byte[] rgb) { Raw = raw; IsVga6 = vga6; Rgb = rgb; }

        /// <summary>The global colour table of an IMAGEX image (offset 0x0D), used as 8-bit as stored.</summary>
        public static Palette FromImg(ImgFile img) => img.Palette;

        /// <summary>768 bytes of 8-bit RGB, used as stored.</summary>
        public static Palette FromRgb8(byte[] raw768)
        {
            Check(raw768);
            return new Palette((byte[])raw768.Clone(), false, (byte[])raw768.Clone());
        }

        /// <summary>768 bytes of 6-bit VGA DAC values (ZZZ files). Scales with (v&lt;&lt;2)|(v&gt;&gt;4) so 63 maps to 255.</summary>
        public static Palette FromVga6(byte[] raw768)
        {
            Check(raw768);
            var rgb = new byte[768];
            for (int i = 0; i < 768; i++)
            {
                int v = raw768[i];
                if (v > 63) throw new FormatException($"6-bit palette byte {i} (entry {i / 3}) is {v}; expected 0..63.");
                rgb[i] = (byte)((v << 2) | (v >> 4));
            }
            return new Palette((byte[])raw768.Clone(), true, rgb);
        }

        static void Check(byte[] raw)
        {
            if (raw == null) throw new ArgumentNullException(nameof(raw));
            if (raw.Length != 768) throw new FormatException($"palette must be 768 bytes, got {raw.Length}.");
        }

        public byte R(int index) => Rgb[index * 3];
        public byte G(int index) => Rgb[index * 3 + 1];
        public byte B(int index) => Rgb[index * 3 + 2];

        /// <summary>1024 bytes, r,g,b,a per entry (Unity Color32 / RGBA32 order). Alpha is 255, or 0 for index 0 when asked.</summary>
        public byte[] ToRgba32(bool index0Transparent)
        {
            var o = new byte[1024];
            for (int i = 0; i < Count; i++)
            {
                o[i * 4] = Rgb[i * 3];
                o[i * 4 + 1] = Rgb[i * 3 + 1];
                o[i * 4 + 2] = Rgb[i * 3 + 2];
                o[i * 4 + 3] = (byte)(index0Transparent && i == 0 ? 0 : 255);
            }
            return o;
        }
    }
}
