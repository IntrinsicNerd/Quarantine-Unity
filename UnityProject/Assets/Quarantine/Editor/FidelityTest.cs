using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 20 before|after pairs for the user to approve, effect by effect, in Original mode (Visual Mode Original, no filter).
    /// -executeMethod Quarantine.Editor.FidelityTest.ShotsBatch -outDir dir [-items roofs,...] [-districts KCITY,...] (with graphics).
    /// Reads the imported district scenes; images show game art, so write them outside the repo (or to gitignored docs/screenshots).
    /// </summary>
    public static class FidelityTest
    {
        const int W = 960, H = 600;

        /// <summary>Each item: settings for "before" (off) and "after" (on).</summary>
        static readonly Dictionary<string, (Action<GameSettings> Off, Action<GameSettings> On)> Items = new Dictionary<string, (Action<GameSettings>, Action<GameSettings>)>
        {
            ["roofs"] = (s => s.roofFill = false, s => s.roofFill = true),
            ["depthshade"] = (s => s.depthShade = false, s => s.depthShade = true),
            ["reach_unlimited_vs_off"] = (s => s.depthShade = false, s => s.depthShadeReach = GameSettings.UnlimitedShadeReach), // must be 0% changed
            ["sky"] =(s => s.skyPanorama = false, s => s.skyPanorama = true),
            ["all"] = (s => { s.roofFill = false; s.depthShade = false; s.skyPanorama = false; }, s => { }),
            // Frame 0 vs 16 phase steps later (1.4 s of the DOS clock); motion itself needs play mode.
            ["anim"] = (s => Object.FindAnyObjectByType<WallAnimator>()?.SetAnimate(false), s => Object.FindAnyObjectByType<WallAnimator>()?.Advance(16)),
        };

        public static void ShotsBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var items = (BatchArgs.Get("-items") ?? string.Join(",", Items.Keys)).Split(',');
                var stems = (BatchArgs.Get("-districts") ?? "KCITY,CITY,PCITY,JCITY,WCITY,SCITY").Split(',');
                foreach (var stem in stems)
                {
                    EditorSceneManager.OpenScene(DistrictImporter.ScenePath(stem), OpenSceneMode.Single);
                    var spawn = GameObject.Find(DistrictImporter.SpawnName)?.transform ?? throw new InvalidOperationException("no Spawn in " + stem);
                    foreach (var p in Object.FindObjectsByType<PlayerRig>()) p.gameObject.SetActive(false); // our own camera, no cockpit
                    var cam = DistrictImporter.CreateCamera("Fidelity Camera", 10000);
                    var dr = Object.FindAnyObjectByType<DistrictRoot>();
                    var skyR = dr != null && dr.sky != null ? dr.sky.GetComponent<MeshRenderer>() : null;
                    log.AppendLine($"{stem}: sky {(skyR == null ? "missing" : $"active {dr.sky.activeInHierarchy}, shader {skyR.sharedMaterial?.shader?.name} supported {skyR.sharedMaterial?.shader?.isSupported}, tex {skyR.sharedMaterial?.GetTexture("_MainTex")?.name}, useTex {skyR.sharedMaterial?.GetFloat("_UseTex")}")}; roofs {dr?.roofs.Length}; shade bands {dr?.shadeBands.Length}; animated wall slots {dr?.GetComponent<WallAnimator>()?.masks.Length}");
                    cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, W / (float)H);
                    foreach (var (view, pos, rot) in Views(spawn))
                        foreach (var item in items)
                        {
                            var (off, on) = Items[item];
                            var before = Shot(cam, pos, rot, off);
                            var after = Shot(cam, pos, rot, on);
                            var t = new Texture2D(W * 2 + 4, H, TextureFormat.RGB24, false);
                            t.SetPixels(0, 0, W * 2 + 4, H, Enumerable.Repeat(Color.white, (W * 2 + 4) * H).ToArray());
                            t.SetPixels(0, 0, W, H, before.GetPixels()); t.SetPixels(W + 4, 0, W, H, after.GetPixels());
                            string path = Path.Combine(outDir, $"{item}_{stem}_{view}.png");
                            File.WriteAllBytes(path, t.EncodeToPNG());
                            int changed = before.GetPixels32().Zip(after.GetPixels32(), (a, b) => a.r != b.r || a.g != b.g || a.b != b.b ? 1 : 0).Sum();
                            log.AppendLine($"{item} {stem} {view}: {100.0 * changed / (W * H):0.0}% pixels changed → {path}");
                        }
                    Object.DestroyImmediate(cam.gameObject);
                }
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            TrafficTest.Finish(log, pass);
        }

        /// <summary>street = the spawn pose; high = 60 m over the spawn looking 25° down; oblique = 200 m up, back 250 m, 35° down.</summary>
        static IEnumerable<(string, Vector3, Quaternion)> Views(Transform spawn)
        {
            float yaw = spawn.eulerAngles.y;
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            yield return ("street", spawn.position, spawn.rotation);
            yield return ("high", spawn.position + Vector3.up * 60, Quaternion.Euler(25, yaw, 0));
            yield return ("oblique", spawn.position - fwd * 250 + Vector3.up * 200, Quaternion.Euler(35, yaw, 0));
        }

        static Texture2D Shot(Camera cam, Vector3 pos, Quaternion rot, Action<GameSettings> set)
        {
            var s = new GameSettings { prefix = "QuarantineTest.", lighting = LightingPreset.Original, display = DisplayFilter.None, hud = HudMode.Clean };
            set(s);
            s.Apply(cam);
            cam.transform.SetPositionAndRotation(pos, rot);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            return tex;
        }
    }
}
