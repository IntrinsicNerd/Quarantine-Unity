using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 10b lighting-lane evidence: Original vs Enhanced-with-only-one-effect pairs (KCITY spawn and an oblique view), and the
    /// frame time of each effect at 2560×1440 (same method as <see cref="DistrictImporter.BenchmarkBatch"/>). Post-processing stays
    /// off (this calls <see cref="LightingRig"/> directly, not <see cref="GameSettings.Apply"/>), so each pair isolates one effect.
    /// -executeMethod Quarantine.Editor.EnhancedLightingShots.RunBatch -outDir dir -dataPath dir [-frames 60] [-only effect,effect]
    /// </summary>
    public static class EnhancedLightingShots
    {
        const int W = 1600, H = 1000, BW = 2560, BH = 1440;

        /// <summary>Name, settings change on top of "Enhanced, Night, every lighting-lane effect off".</summary>
        static readonly (string Name, Action<EnhancedSettings> Set)[] Effects =
        {
            ("lit_night", e => { }),
            ("day", e => e.timeOfDay = TimeOfDay.Day),
            ("dusk", e => e.timeOfDay = TimeOfDay.Dusk),
            ("emissive", e => e.emissive = true),
            ("normals", e => { e.normalStrength = 1f; e.timeOfDay = TimeOfDay.Day; }),
            ("streetlights_roughness", e => { e.roughness = true; e.streetLights = true; }), // specular needs a light to reflect: compare with "streetlights"
            ("streetlights", e => e.streetLights = true),
            ("headlights", e => e.headlights = true),
            ("shadows", e => { e.shadows = true; e.timeOfDay = TimeOfDay.Day; }),
            ("fog", e => e.fog = true),
            ("rain", e => { e.rain = true; e.streetLights = true; }),
            ("all_night", e => { e.emissive = true; e.normalStrength = 0.5f; e.roughness = true; e.streetLights = true; e.headlights = true; e.shadows = true; e.fog = true; }),
        };

        static GameSettings Base()
        {
            var s = new GameSettings { prefix = "QuarantineTest.", lighting = LightingPreset.Enhanced };
            var e = s.enhanced;
            e.bloom = e.ssao = e.vignette = e.filmGrain = e.motionBlur = e.chromaticAberration = false;
            e.emissive = e.roughness = e.streetLights = e.headlights = e.shadows = e.fog = e.rain = e.volumetrics = false;
            e.normalStrength = 0;
            e.timeOfDay = TimeOfDay.Night;
            return s;
        }

        public static void RunBatch()
        {
            var log = new StringBuilder();
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                int frames = int.Parse(BatchArgs.Get("-frames") ?? "60");
                var only = BatchArgs.Get("-only")?.Split(',');
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                MaterialsFx.DataOverride = g;
                var traffic = TrafficTest.Open("KCITY", g, out var playerRig);
                var dt = 1f / traffic.tuning.tickRate;
                for (int k = 0; k < 20 * traffic.tuning.tickRate; k++) traffic.Tick(dt, playerRig.cam); // spread the cars out
                traffic.SyncTransforms();
                playerRig.cam.enabled = false;
                var spawn = GameObject.Find(DistrictImporter.SpawnName).transform;
                var cam = DistrictImporter.CreateCamera("Shot Camera", 10000);
                var fwd = spawn.forward;
                var poses = new (string Name, Vector3 Pos, Quaternion Rot)[]
                {
                    ("spawn", spawn.position, spawn.rotation),
                    ("oblique", spawn.position - fwd * 35 + Vector3.up * 28, Quaternion.LookRotation(spawn.position + fwd * 70 - (spawn.position - fwd * 35 + Vector3.up * 28))),
                };
                log.AppendLine($"Quarantine enhanced lighting shots {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName}, renderer {RenderingPath()}");

                var original = new GameSettings { prefix = "QuarantineTest." };
                var originals = new Dictionary<string, Texture2D>();
                foreach (var p in poses)
                {
                    Pose(cam, p.Pos, p.Rot, traffic);
                    Use(original, cam);
                    originals[p.Name] = Render(cam, W, H);
                    File.WriteAllBytes(Path.Combine(outDir, $"original_{p.Name}.png"), originals[p.Name].EncodeToPNG());
                }
                var timing = new List<(string, double)>();
                Pose(cam, poses[0].Pos, poses[0].Rot, traffic);
                Use(original, cam);
                Time(cam, frames); // warm-up: the first timed view runs at idle GPU clocks
                timing.Add(("original", Time(cam, frames)));

                foreach (var (name, set) in Effects)
                {
                    if (only != null && Array.IndexOf(only, name) < 0) continue;
                    var s = Base();
                    set(s.enhanced);
                    foreach (var p in poses)
                    {
                        Pose(cam, p.Pos, p.Rot, traffic);
                        Use(s, cam);
                        var img = Render(cam, W, H);
                        File.WriteAllBytes(Path.Combine(outDir, $"enh_{name}_{p.Name}.png"), img.EncodeToPNG());
                        File.WriteAllBytes(Path.Combine(outDir, $"pair_{name}_{p.Name}.png"), SideBySide(originals[p.Name], img).EncodeToPNG());
                    }
                    Pose(cam, poses[0].Pos, poses[0].Rot, traffic);
                    Use(s, cam);
                    timing.Add((name, Time(cam, frames)));
                    var rig = LightingRig.Instance;
                    log.AppendLine($"{name}: street lights {rig.ActiveStreetLights}/{rig.LampPlacements} placements; maps {MaterialsFx.Status}");
                }
                Use(original, cam);
                timing.Add(("original again", Time(cam, frames))); // GPU clocks drift; this brackets the run

                log.AppendLine($"Frame time at {BW}x{BH} MSAA 4x, spawn view, {frames} frames (Render + 1x1 blit + readback, GPU-synced):");
                foreach (var (n, ms) in timing) log.AppendLine($"  {n,-15} {ms,6:0.00} ms  ({1000 / ms,5:0} fps)");
                File.WriteAllText(Path.Combine(outDir, "lighting_shots.txt"), log.ToString());
                Debug.Log(log.ToString());
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("Quarantine enhanced lighting shots failed: " + e + "\n" + log); EditorApplication.Exit(1); }
        }

        static string RenderingPath()
        {
            var data = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRendererData>("Assets/Quarantine/Settings/URP_Renderer.asset");
            return data != null ? data.renderingMode.ToString() : "?";
        }

        static void Pose(Camera cam, Vector3 pos, Quaternion rot, TrafficSystem traffic)
        {
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, W / (float)H);
            traffic.FaceAll(pos);
        }

        /// <summary>What <see cref="GameSettings.Apply"/> does for this lane (keyword, mip bias, the Applied handler), minus post.</summary>
        static void Use(GameSettings s, Camera cam)
        {
            if (s.IsEnhanced) Shader.EnableKeyword(GameSettings.EnhancedKeyword); else Shader.DisableKeyword(GameSettings.EnhancedKeyword);
            Shader.SetGlobalFloat(GameSettings.MipBiasProperty, 0f);
            cam.backgroundColor = DistrictImporter.Sky;
            if (s.IsEnhanced || LightingRig.Instance != null) LightingRig.Ensure().Apply(s, cam);
            if (LightingRig.Instance != null)
            {
                LightingRig.Instance.Tick(cam, true);
                LightingRig.Instance.PrewarmRain(2f);
            }
        }

        static Texture2D Render(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            return tex;
        }

        static Texture2D SideBySide(Texture2D a, Texture2D b)
        {
            var t = new Texture2D(a.width + b.width + 8, a.height, TextureFormat.RGB24, false);
            var gap = new Color32[8 * a.height];
            for (int i = 0; i < gap.Length; i++) gap[i] = new Color32(255, 255, 255, 255);
            t.SetPixels32(0, 0, a.width, a.height, a.GetPixels32());
            t.SetPixels32(a.width, 0, 8, a.height, gap);
            t.SetPixels32(a.width + 8, 0, b.width, b.height, b.GetPixels32());
            t.Apply();
            return t;
        }

        static double Time(Camera cam, int frames)
        {
            var rt = new RenderTexture(BW, BH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tiny = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, BW / (float)BH);
            double sum = 0;
            for (int f = -20; f < frames; f++)
            {
                var sw = Stopwatch.StartNew();
                cam.Render();
                Graphics.Blit(rt, tiny);
                AsyncGPUReadback.Request(tiny).WaitForCompletion();
                if (f >= 0) sum += sw.Elapsed.TotalMilliseconds;
            }
            cam.targetTexture = null;
            RenderTexture.active = null;
            rt.Release(); tiny.Release();
            return sum / frames;
        }
    }
}
