using System;
using System.IO;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// S10-T06: the upscaled surface loader. Writes two hand-made 768×768 PNGs (3 × 3 tiles; the centre tile solid red / green with a
    /// blue corner pixel) into a temp folder, builds KCITY's surface array from it, and checks: 256×256 layers, the centre thirds
    /// were used (with the corner in the right place), a missing file falls back to the original scaled ×4. No downloads, no game
    /// data written. -executeMethod Quarantine.Editor.UpscaleTest.RunBatch -dataPath dir. Prints UPSCALE TEST PASS.
    /// </summary>
    public static class UpscaleTest
    {
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass;
            string root = Path.Combine(Path.GetTempPath(), "QuarantineUpscaleTest");
            try
            {
                var g = TrafficTest.Data();
                var d = Array.Find(Textures.Districts, x => x.Stem == "KCITY");
                string dir = Path.Combine(root, d.Stem);
                if (Directory.Exists(root)) Directory.Delete(root, true);
                Directory.CreateDirectory(dir);
                void Make(string file, Color32 c)
                {
                    var t = new Texture2D(768, 768, TextureFormat.RGBA32, false);
                    var px = new Color32[768 * 768];
                    for (int y = 0; y < 768; y++)
                        for (int x = 0; x < 768; x++)
                            px[y * 768 + x] = x >= 256 && x < 512 && y >= 256 && y < 512 ? c : new Color32(0, 0, 0, 255);
                    px[(511) * 768 + 256] = new Color32(0, 0, 255, 255); // the centre tile's top-left pixel (Unity rows bottom-up)
                    t.SetPixels32(px); t.Apply();
                    File.WriteAllBytes(Path.Combine(dir, file), t.EncodeToPNG());
                    Object.DestroyImmediate(t);
                }
                Make("f00.png", new Color32(255, 0, 0, 255));
                Make("b00_000.png", new Color32(0, 255, 0, 255));
                DistrictBuilder.UpscaledRoot = root;
                var rgba = g.GetPalette(d).ToRgba32(index0Transparent: true);
                var arr = DistrictBuilder.BuildUpscaledSurfaceArray(g, d, rgba, false, out var layers, out int magenta);
                var floor0 = arr.GetPixels32(layers[(-1, 0)], 0);
                var wall0 = arr.GetPixels32(layers[(0, 0)], 0);
                var floor1 = arr.GetPixels32(layers[(-1, 1)], 0);
                const int U = DistrictBuilder.UpscaledSize;
                bool size = arr.width == U && arr.height == U;
                bool red = floor0[U * U / 2 + U / 2].r == 255 && floor0[U * U / 2 + U / 2].g == 0;
                bool corner = floor0[(U - 1) * U].b == 255;
                bool green = wall0[U * U / 2 + U / 2].g == 255 && wall0[U * U / 2 + U / 2].r == 0;
                bool blocks = true; // the fallback: the original ×4, so every 4 × 4 block is one colour
                for (int y = 0; y < U && blocks; y += 4) for (int x = 0; x < U && blocks; x += 4) { var c = floor1[y * U + x]; blocks = floor1[(y + 3) * U + x + 3].Equals(c); }
                pass = size && red && corner && green && blocks && layers.Count == magenta;
                log.AppendLine($"{arr.width}x{arr.height}, {arr.depth} layers; floor 0 from its PNG {red} (corner {corner}), wall 0 {green}, missing file = original ×4 {blocks}");
                Object.DestroyImmediate(arr);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally { DistrictBuilder.UpscaledRoot = null; try { Directory.Delete(root, true); } catch { } }
            log.AppendLine(pass ? "UPSCALE TEST PASS" : "UPSCALE TEST FAIL");
            TrafficTest.Finish(log, pass);
        }
    }
}
