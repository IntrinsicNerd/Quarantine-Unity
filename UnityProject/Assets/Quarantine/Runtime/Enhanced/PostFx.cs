using System;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Quarantine
{
    /// <summary>
    /// Step 10b post-processing and display filter, driven by <see cref="GameSettings.Applied"/>. Original: camera post off,
    /// HDR off, volume off, SSAO feature inactive, so the frame is what it was before 10b. Enhanced: a global runtime Volume
    /// (profile built in code, nothing saved) + the SSAO renderer feature. The display filter (<see cref="RetroFeature"/>)
    /// works in either mode.
    /// </summary>
    public static class PostFx
    {
        static Volume volume;
        static VolumeProfile profile;
        static Tonemapping tonemapping; static ColorAdjustments adjust; static LiftGammaGain lgg; static SplitToning split;
        static WhiteBalance white; static Bloom bloom; static Vignette vignette; static FilmGrain grain; static MotionBlur blur;
        static ChromaticAberration chroma;
        static string paletteStem;
        static Texture3D paletteLut;
        static bool quitHooked;

        public static Volume Volume => volume;

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Init() { GameSettings.Applied -= OnApplied; GameSettings.Applied += OnApplied; }

        static void OnApplied(GameSettings s, Camera cam)
        {
            bool on = s.IsEnhanced;
            var e = s.enhanced;
            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                // Post AA runs in URP's post stack, so it needs camera post on; in Original the volume stays off (neutral grading).
                data.renderPostProcessing = on || s.postAA != PostAA.Off;
                data.antialiasing = s.postAA switch
                {
                    PostAA.FXAA => AntialiasingMode.FastApproximateAntialiasing,
                    PostAA.SMAALow or PostAA.SMAAMedium or PostAA.SMAAHigh => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                    PostAA.TAA => AntialiasingMode.TemporalAntiAliasing,
                    _ => AntialiasingMode.None,
                };
                data.antialiasingQuality = s.postAA == PostAA.SMAALow ? AntialiasingQuality.Low : s.postAA == PostAA.SMAAMedium ? AntialiasingQuality.Medium : AntialiasingQuality.High;
                if (s.postAA == PostAA.TAA) data.taaSettings.quality = TemporalAAQuality.VeryHigh;
                cam.allowHDR = on; // the Player prefab camera is LDR; bloom needs > 1 values
            }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                // Only touch the runtime copy GameSettings.Apply makes, never the tracked asset.
                if (urp.name.EndsWith("(runtime)"))
                {
                    urp.colorGradingMode = on ? ColorGradingMode.HighDynamicRange : ColorGradingMode.LowDynamicRange; // LDR grading has no tonemapping
                    urp.upscalingFilter = on && e.upscaler && s.renderScale < 0.999f ? UpscalingFilterSelection.STP : UpscalingFilterSelection.Auto;
                }
                SetSsao(urp, on && e.ssao);
            }

            EnsureVolume();
            volume.enabled = on;
            tonemapping.mode.Override(e.tonemap == Tonemap.ACES ? TonemappingMode.ACES : TonemappingMode.Neutral);
            Grade(e.grade);
            if (e.tonemap == Tonemap.ACES) adjust.postExposure.Override(adjust.postExposure.value + 0.45f); // ACES is darker than Neutral on LDR art
            bloom.active = e.bloom;
            vignette.active = e.vignette;
            grain.active = e.filmGrain;
            blur.active = e.motionBlur;
            chroma.active = e.chromaticAberration;

            RetroFeature.Filter = s.display;
            if (s.display == DisplayFilter.VGA) LoadPalette();
        }

        /// <summary>SSAO is a renderer feature (URP has no SSAO volume override). Its stored state is inactive; this flips it in
        /// memory only and puts it back when play mode / the app ends.</summary>
        static void SetSsao(UniversalRenderPipelineAsset urp, bool active)
        {
            foreach (var rd in urp.rendererDataList)
                if (rd != null)
                    foreach (var f in rd.rendererFeatures)
                        if (f is ScreenSpaceAmbientOcclusion) f.SetActive(active);
            if (!quitHooked) { quitHooked = true; Application.quitting += () => { SetSsao(urp, false); quitHooked = false; }; }
        }

        static T Add<T>(bool active = true) where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.active = active;
            return c;
        }

        static void EnsureVolume()
        {
            if (volume != null) return;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Enhanced (runtime)"; profile.hideFlags = HideFlags.DontSave;
            tonemapping = Add<Tonemapping>();
            adjust = Add<ColorAdjustments>(); lgg = Add<LiftGammaGain>(); split = Add<SplitToning>(); white = Add<WhiteBalance>();
            // The art tops out at 1.0 and the camera is HDR in Enhanced: a threshold above 1 keeps bloom to emissive pixels.
            bloom = Add<Bloom>(); bloom.threshold.Override(1.05f); bloom.intensity.Override(0.8f); bloom.scatter.Override(0.65f);
            vignette = Add<Vignette>(); vignette.intensity.Override(0.3f); vignette.smoothness.Override(0.45f);
            grain = Add<FilmGrain>(); grain.type.Override(FilmGrainLookup.Medium3); grain.intensity.Override(0.35f); grain.response.Override(0.8f);
            blur = Add<MotionBlur>(); blur.intensity.Override(0.35f); blur.quality.Override(MotionBlurQuality.Medium);
            chroma = Add<ChromaticAberration>(); chroma.intensity.Override(0.25f);
            var go = new GameObject("Enhanced Volume (runtime)") { hideFlags = HideFlags.HideAndDontSave };
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            volume.sharedProfile = profile;
        }

        /// <summary>Three looks with URP's grading overrides (no LUT files). Original-ish only offsets the Neutral tonemapper's
        /// darkening so the art reads as painted.</summary>
        static void Grade(ColorGrade g)
        {
            adjust.postExposure.Override(0); adjust.contrast.Override(0); adjust.saturation.Override(0); adjust.colorFilter.Override(Color.white);
            lgg.lift.Override(new Vector4(1, 1, 1, 0)); lgg.gamma.Override(new Vector4(1, 1, 1, 0)); lgg.gain.Override(new Vector4(1, 1, 1, 0));
            split.shadows.Override(Color.grey); split.highlights.Override(Color.grey); split.balance.Override(0);
            white.temperature.Override(0); white.tint.Override(0);
            switch (g)
            {
                case ColorGrade.OriginalIsh:
                    adjust.postExposure.Override(0.35f); adjust.saturation.Override(5);
                    break;
                case ColorGrade.NeonNoir:
                    adjust.postExposure.Override(0.3f); adjust.contrast.Override(15); adjust.saturation.Override(20);
                    split.shadows.Override(new Color(0.42f, 0.5f, 0.62f)); split.highlights.Override(new Color(0.6f, 0.48f, 0.58f)); split.balance.Override(-10);
                    break;
                case ColorGrade.Smog:
                    adjust.postExposure.Override(0.35f); adjust.contrast.Override(-10); adjust.saturation.Override(-25);
                    adjust.colorFilter.Override(new Color(1f, 0.96f, 0.86f));
                    white.temperature.Override(15); white.tint.Override(5);
                    lgg.lift.Override(new Vector4(1.03f, 1.0f, 0.95f, 0.03f));
                    break;
            }
        }

        public const int LutSize = 64; // VGA DACs are 6-bit: 64 levels per channel

        /// <summary>Nearest-palette-colour lookup (64³, point sampled) so the VGA pass is one texture fetch per pixel. Built from
        /// the palette at runtime, never saved. Distance weights match the eye roughly (green > red > blue).</summary>
        public static Texture3D BuildPaletteLut(byte[] rgb)
        {
            int n = rgb.Length / 3, N = LutSize;
            var px = new Color32[N * N * N];
            for (int b = 0; b < N; b++)
                for (int g = 0; g < N; g++)
                    for (int r = 0; r < N; r++)
                    {
                        int R = r * 255 / (N - 1), G = g * 255 / (N - 1), B = b * 255 / (N - 1), best = 0, bestD = int.MaxValue;
                        for (int k = 0; k < n; k++)
                        {
                            int dr = rgb[k * 3] - R, dg = rgb[k * 3 + 1] - G, db = rgb[k * 3 + 2] - B;
                            int d = 3 * dr * dr + 4 * dg * dg + 2 * db * db;
                            if (d < bestD) { bestD = d; best = k; }
                        }
                        px[(b * N + g) * N + r] = new Color32(rgb[best * 3], rgb[best * 3 + 1], rgb[best * 3 + 2], 255);
                    }
            var t = new Texture3D(N, N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "VGA palette LUT (runtime)", hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }

        /// <summary>The active district's palette for the VGA filter, read from the game data at runtime (never saved).</summary>
        static void LoadPalette()
        {
            var root = UnityEngine.Object.FindAnyObjectByType<DistrictRoot>();
            string stem = root != null ? root.stem : null;
            if (stem == null || stem == paletteStem) return;
            try
            {
                var d = Textures.ForStem(stem) ?? throw new InvalidOperationException("unknown district " + stem);
                var p = QuarantinePaths.Open().GetPalette(d);
                CoreUtils.Destroy(paletteLut);
                paletteLut = BuildPaletteLut(p.Rgb);
                Shader.SetGlobalTexture(RetroFeature.PaletteProperty, paletteLut);
                Shader.SetGlobalFloat(RetroFeature.PaletteCountProperty, Palette.Count);
                paletteStem = stem;
            }
            catch (Exception ex)
            {
                Shader.SetGlobalFloat(RetroFeature.PaletteCountProperty, 0); // pixelate only
                Debug.LogWarning("Quarantine: VGA filter has no palette (" + ex.Message + "); showing 320x200 without quantizing.");
            }
        }
    }
}
