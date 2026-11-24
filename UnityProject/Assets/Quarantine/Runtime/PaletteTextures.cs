using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Palette-indexed pixels -> Unity textures.</summary>
    public static class PaletteTextures
    {
        /// <summary>RGBA32, point filter, no mips, uncompressed. Rows are flipped because Unity textures start at the bottom.</summary>
        public static Texture2D FromIndexed(byte[] indices, int width, int height, Palette palette, bool index0Transparent = true)
        {
            byte[] pal = palette.ToRgba32(index0Transparent);
            var px = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int src = indices[y * width + x] * 4;
                    int dst = ((height - 1 - y) * width + x) * 4;
                    px[dst] = pal[src]; px[dst + 1] = pal[src + 1]; px[dst + 2] = pal[src + 2]; px[dst + 3] = pal[src + 3];
                }
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.LoadRawTextureData(px);
            tex.Apply(false);
            return tex;
        }

        public static Texture2D FromFrame(SprFrame frame, Palette palette, bool index0Transparent = true) =>
            FromIndexed(frame.Pixels, frame.Width, frame.Height, palette, index0Transparent);
    }
}
