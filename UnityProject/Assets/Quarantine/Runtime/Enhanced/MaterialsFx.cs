using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 10b derived material maps, built in memory (never saved) the first time Enhanced needs them, so the editor-imported scenes
    /// and the Boot scene's runtime build get the same maps. For each District material it builds <c>_FxArr</c>, an array with the
    /// same layers as <c>_MainArr</c>: rg = Sobel gradient of the texel luminance (normal map), b = emissive mask (texels whose
    /// colour is one of the configured palette indices, Settings/Resources/EmissivePalette.json). The material is cloned (the
    /// imported .mat assets stay untouched) and the clone gets the map; the clone renders exactly like the original in Original mode.
    /// </summary>
    public static class MaterialsFx
    {
        public const string DistrictShader = "Quarantine/District";

        [Serializable] public sealed class EmissiveSet { public string district = "*"; public int[] indices = Array.Empty<int>(); }
        [Serializable] public sealed class EmissiveConfig { public EmissiveSet[] sets = Array.Empty<EmissiveSet>(); }

        static readonly Dictionary<Texture2DArray, Texture2DArray> fxByMain = new Dictionary<Texture2DArray, Texture2DArray>();
        static readonly HashSet<Material> clones = new HashSet<Material>();
        static readonly Dictionary<Material, Material> cloneOf = new Dictionary<Material, Material>();
        static EmissiveConfig config;

        public static string Status { get; private set; } = "not built";
        /// <summary>Game data for the palette when <see cref="QuarantinePaths"/> can't find it (batch renders pass -dataPath).</summary>
        public static GameData DataOverride;

        public static EmissiveConfig Config
        {
            get
            {
                if (config != null) return config;
                var ta = Resources.Load<TextAsset>("EmissivePalette");
                config = ta != null ? JsonUtility.FromJson<EmissiveConfig>(ta.text) : new EmissiveConfig();
                return config;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() { UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnUnloaded; UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnUnloaded; }
        static void OnUnloaded(UnityEngine.SceneManagement.Scene _) => Release();

        /// <summary>Destroys every derived array and material clone (a district switch unloads the renderers that used them).</summary>
        public static void Release()
        {
            foreach (var fx in fxByMain.Values) UnityEngine.Rendering.CoreUtils.Destroy(fx); // Destroy in play mode, DestroyImmediate in edit mode
            foreach (var m in clones) UnityEngine.Rendering.CoreUtils.Destroy(m);
            fxByMain.Clear(); clones.Clear(); cloneOf.Clear();
            Status = "not built";
        }

        /// <summary>Glowing palette indices of a district: its own set, else the "*" default.</summary>
        public static int[] Indices(string stem)
        {
            EmissiveSet def = null;
            foreach (var s in Config.sets) { if (s.district == stem) return s.indices; if (s.district == "*") def = s; }
            return def?.indices ?? Array.Empty<int>();
        }

        /// <summary>Gives every District renderer in the loaded scenes a material with <c>_FxArr</c>. Cheap when already done.</summary>
        public static void Ensure()
        {
            GameData g = null;
            int built = 0, swapped = 0;
            foreach (var root in UnityEngine.Object.FindObjectsByType<DistrictRoot>())
            {
                HashSet<int> glow = null;
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mat = r.sharedMaterial;
                    if (mat == null || clones.Contains(mat) || mat.shader == null || mat.shader.name != DistrictShader) continue;
                    if (!cloneOf.TryGetValue(mat, out var clone))
                    {
                        if (!(mat.GetTexture("_MainArr") is Texture2DArray main)) continue;
                        if (!fxByMain.TryGetValue(main, out var fx))
                        {
                            if (glow == null)
                            {
                                try { g = g ?? DataOverride ?? QuarantinePaths.Open(); }
                                catch (Exception e) { Status = "no game data for the emissive palette: " + e.Message; Debug.LogWarning("Quarantine enhanced: " + Status); return; }
                                glow = GlowColours(g, root.stem);
                            }
                            fx = Build(main, glow);
                            if (fx == null) continue;
                            fxByMain[main] = fx;
                            built++;
                        }
                        clone = new Material(mat) { name = mat.name + " (enhanced)", hideFlags = HideFlags.DontSave };
                        clone.SetTexture("_FxArr", fx);
                        clone.SetFloat("_FxOn", 1);
                        cloneOf[mat] = clone;
                        clones.Add(clone);
                    }
                    r.sharedMaterial = clone;
                    swapped++;
                }
            }
            if (built > 0 || swapped > 0) Status = $"built {built} map arrays, {swapped} renderers ({fxByMain.Count} arrays total)";
        }

        /// <summary>The RGB of each glowing index (the arrays hold palette colours, not indices; an unlisted index with the very same
        /// colour glows too).</summary>
        static HashSet<int> GlowColours(GameData g, string stem)
        {
            var set = new HashSet<int>();
            var d = Textures.ForStem(stem);
            if (d == null) return set;
            var pal = g.GetPalette(d);
            foreach (int i in Indices(stem))
                if (i > 0 && i < 256) set.Add(pal.R(i) << 16 | pal.G(i) << 8 | pal.B(i));
            return set;
        }

        /// <summary>Derived array for one surface/billboard array, or null when the source is not CPU-readable.</summary>
        public static Texture2DArray Build(Texture2DArray main, HashSet<int> glow)
        {
            if (!main.isReadable) { Debug.LogWarning($"Quarantine enhanced: {main.name} is not readable; no normal/emissive maps for it"); return null; }
            int w = main.width, h = main.height, n = main.depth;
            bool wrap = main.wrapModeU == TextureWrapMode.Repeat;
            bool mips = main.mipmapCount > 1;
            var fx = new Texture2DArray(w, h, n, TextureFormat.RGBA32, mips)
            {
                filterMode = main.filterMode, wrapMode = main.wrapMode, anisoLevel = 0, name = main.name + "_Fx", hideFlags = HideFlags.DontSave,
            };
            var lum = new float[w * h];
            var outPx = new Color32[w * h];
            for (int l = 0; l < n; l++)
            {
                var px = main.GetPixels32(l, 0);
                for (int i = 0; i < px.Length; i++) lum[i] = px[i].a == 0 ? 0 : (px[i].r * 0.299f + px[i].g * 0.587f + px[i].b * 0.114f) / 255f;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float L(int dx, int dy)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (wrap) { xx = (xx + w) % w; yy = (yy + h) % h; }
                            else { xx = Mathf.Clamp(xx, 0, w - 1); yy = Mathf.Clamp(yy, 0, h - 1); }
                            return lum[yy * w + xx];
                        }
                        // Sobel, normalised to [-1, 1]; rows are bottom-up so +y is +v.
                        float gx = (L(1, -1) + 2 * L(1, 0) + L(1, 1) - L(-1, -1) - 2 * L(-1, 0) - L(-1, 1)) / 4f;
                        float gy = (L(-1, 1) + 2 * L(0, 1) + L(1, 1) - L(-1, -1) - 2 * L(0, -1) - L(1, -1)) / 4f;
                        var c = px[y * w + x];
                        bool e = c.a != 0 && glow.Contains(c.r << 16 | c.g << 8 | c.b);
                        outPx[y * w + x] = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(127.5f + 127.5f * gx), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(127.5f + 127.5f * gy), 0, 255), e ? (byte)255 : (byte)0, 255);
                    }
                fx.SetPixels32(outPx, l, 0);
            }
            fx.Apply(mips, true);
            return fx;
        }
    }
}
