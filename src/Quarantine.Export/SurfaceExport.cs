using Quarantine.Formats;

namespace Quarantine.Export;

/// <summary>
/// The texture-upscaling input (S10-T06): every 64×64 surface the 3D world uses (the floor atlas's 15 tiles and the 64×64 frames
/// of the 16 wall/object banks), per district, as PNG. Each image is the tile repeated 3 × 3 (192×192), so an upscaler sees the
/// wrap-around and the centre tile of its output joins up when the walls repeat it; the runtime keeps only that centre third.
/// Names match DistrictBuilder's surface layers: f{tile:00}.png and b{bank:00}_{frame:000}.png in a folder per district stem.
/// Written only to folders outside the repo (they are derived from the game data).
/// </summary>
public static class SurfaceExport
{
    public const int Size = 64, Tiles = 3;

    public static int Write(GameData g, string outDir, Action<string>? log = null)
    {
        int n = 0;
        foreach (var d in Textures.Districts)
        {
            if (!g.Has(d.FloorImg)) continue;
            string dir = Path.Combine(outDir, d.Stem);
            Directory.CreateDirectory(dir);
            var rgba = g.GetPalette(d).ToRgba32(index0Transparent: true);
            var floor = g.GetImg(d.FloorImg);
            for (int t = 0; t < 15; t++)
            {
                var px = new byte[Size * Size];
                for (int row = 0; row < Size; row++)
                    Buffer.BlockCopy(floor.Indices, (t / 5 * Size + row) * floor.ImageWidth + t % 5 * Size, px, row * Size, Size);
                Png.Write(Path.Combine(dir, $"f{t:00}.png"), Size * Tiles, Size * Tiles, Tiled(px, rgba)); n++;
            }
            for (int b = 0; b < d.Banks.Length; b++)
            {
                if (!g.Has(d.Banks[b])) continue;
                var frames = g.GetSprite(d.Banks[b]).Frames;
                for (int i = 0; i < frames.Count; i++)
                {
                    if (frames[i].Width != Size || frames[i].Height != Size) continue; // DistrictBuilder only layers 64×64 frames
                    Png.Write(Path.Combine(dir, $"b{b:00}_{i:000}.png"), Size * Tiles, Size * Tiles, Tiled(frames[i].Pixels, rgba)); n++;
                }
            }
            log?.Invoke($"{d.Stem}: surfaces written");
        }
        return n;
    }

    /// <summary>A 64×64 indexed tile as RGBA, repeated 3 × 3.</summary>
    public static byte[] Tiled(byte[] indices, byte[] rgba)
    {
        int w = Size * Tiles;
        var o = new byte[w * w * 4];
        for (int y = 0; y < w; y++)
            for (int x = 0; x < w; x++)
            {
                int i = indices[(y % Size) * Size + x % Size] * 4, k = (y * w + x) * 4;
                o[k] = rgba[i]; o[k + 1] = rgba[i + 1]; o[k + 2] = rgba[i + 2]; o[k + 3] = rgba[i + 3];
            }
        return o;
    }
}
