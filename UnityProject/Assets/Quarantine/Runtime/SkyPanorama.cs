using UnityEngine;
using UnityEngine.Rendering;

namespace Quarantine
{
    /// <summary>Step 20: keeps the sky sphere (Quarantine/SkyPanorama, drawn first, no depth) centred on whichever camera is rendering,
    /// so the rear-view inset and the main view both see it. Child of the district root; GameSettings.skyPanorama switches it.</summary>
    [ExecuteAlways] // edit mode too: batch renders and the Scene view
    public sealed class SkyPanorama : MonoBehaviour
    {
        void OnEnable() => RenderPipelineManager.beginCameraRendering += Follow;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Follow;
        void Follow(ScriptableRenderContext _, Camera cam) => transform.position = cam.transform.position;

        /// <summary>Upper 320×100 of the sky IMG through the gameplay palette (DOS shows the panorama indices with the floor palette;
        /// Seabrook README "Sky color and street lighting"), rows flipped to Unity's bottom-up order. Point filtered, wraps in u.</summary>
        public static Texture2D BuildTexture(Quarantine.Formats.ImgFile sky, byte[] rgba)
        {
            const int W = 320, H = 100;
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int s = sky.Indices[y * sky.ImageWidth + x] * 4;
                    px[(H - 1 - y) * W + x] = new Color32(rgba[s], rgba[s + 1], rgba[s + 2], 255);
                }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, name = "SkyPanorama" };
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }

        /// <summary>The palette entry nearest the depth-shade colour, as SKIPIT does for districts without a panorama (DS:13953).</summary>
        public static Color32 FlatColour(byte[] rgba, byte[] shadeRgb6)
        {
            int best = 0; long err = long.MaxValue;
            for (int i = 0; i < 256; i++)
            {
                long dr = (rgba[i * 4] >> 2) - shadeRgb6[0], dg = (rgba[i * 4 + 1] >> 2) - shadeRgb6[1], db = (rgba[i * 4 + 2] >> 2) - shadeRgb6[2];
                long e = dr * dr + dg * dg + db * db;
                if (e < err) { err = e; best = i; }
            }
            return new Color32(rgba[best * 4], rgba[best * 4 + 1], rgba[best * 4 + 2], 255);
        }
    }
}
