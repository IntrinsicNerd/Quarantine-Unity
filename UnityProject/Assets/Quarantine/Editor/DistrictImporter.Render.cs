using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Quarantine.Editor
{
    /// <summary>Batch renders of imported scenes. Run WITHOUT -nographics so the GPU renders. Needs no game data (reads the scenes).</summary>
    public static partial class DistrictImporter
    {
        /// <summary>-executeMethod Quarantine.Editor.DistrictImporter.RenderSpawnBatch -out file.png [-width 1600 -height 1000]</summary>
        public static void RenderSpawnBatch()
        {
            try
            {
                string outPath = BatchArgs.Get("-out") ?? throw new ArgumentException("pass -out <file.png>");
                int w = int.Parse(BatchArgs.Get("-width") ?? "1600"), h = int.Parse(BatchArgs.Get("-height") ?? "1000");
                string stem = Formats.Textures.Districts[Formats.DistrictLayout.NewGameSpawn.District].Stem;
                EditorSceneManager.OpenScene(ScenePath(stem), OpenSceneMode.Single);
                var spawn = GameObject.Find(SpawnName) ?? throw new InvalidOperationException($"no '{SpawnName}' object in {ScenePath(stem)}; re-import");
                var main = Camera.main;
                var cam = CreateCamera("Render Camera", main != null ? main.farClipPlane : 10000);
                cam.transform.SetPositionAndRotation(spawn.transform.position, spawn.transform.rotation);
                // 64° horizontal at the 320×200 aspect; the image aspect is w/h (1600×1000 = the same 1.6).
                cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, w / (float)h);
                var png = RenderPng(cam, w, h);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
                File.WriteAllBytes(outPath, png);
                Debug.Log($"Quarantine spawn render: {stem} pos {spawn.transform.position} yaw {spawn.transform.eulerAngles.y:0.#} vfov {cam.fieldOfView:0.##} → {outPath}");
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("Quarantine spawn render failed: " + e); EditorApplication.Exit(1); }
        }

        static byte[] RenderPng(Camera cam, int w, int h)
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
            return tex.EncodeToPNG();
        }

        /// <summary>-executeMethod Quarantine.Editor.DistrictImporter.BenchmarkBatch -out file.txt [-frames 120] [-pngDir dir]</summary>
        public static void BenchmarkBatch()
        {
            try
            {
                string outPath = BatchArgs.Get("-out") ?? throw new ArgumentException("pass -out <file.txt>");
                string pngDir = BatchArgs.Get("-pngDir");
                int frames = int.Parse(BatchArgs.Get("-frames") ?? "120");
                const int W = 2560, H = 1440;
                var sb = new StringBuilder();
                sb.AppendLine($"Quarantine benchmark {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), {W}x{H} MSAA 4x, {frames} frames per view");
                sb.AppendLine("Method: per frame Camera.Render() into a 4x MSAA RT, then Blit to a 1x1 RT + AsyncGPUReadback.WaitForCompletion (GPU-synced CPU wall time).");
                sb.AppendLine("Draw calls = renderers whose bounds are in the frustum (1 submesh each, no batching). Tris = triangles of those renderers.");
                sb.AppendLine($"{"district",-7} {"view",-8} {"ms avg",7} {"ms max",7} {"fps",6} {"draws",6} {"tris vis",9} | {"tris all",9} {"renderers",9} {"tex MB",7} {"mesh MB",7}");
                foreach (var scenePath in Directory.GetFiles(SceneDir, "District_*.unity").Select(p => p.Replace('\\', '/')).OrderBy(p => p))
                {
                    EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                    string stem = Path.GetFileNameWithoutExtension(scenePath).Substring("District_".Length);
                    var renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
                    var filters = renderers.Select(r => r.GetComponent<MeshFilter>()).ToArray();
                    var bounds = renderers.Select(r => r.bounds).ToArray();
                    var all = bounds.Aggregate((a, b) => { a.Encapsulate(b); return a; });
                    long allTris = filters.Sum(f => (long)f.sharedMesh.GetIndexCount(0) / 3);
                    var meshes = new HashSet<Mesh>(filters.Select(f => f.sharedMesh));
                    foreach (var mc in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)) meshes.Add(mc.sharedMesh);
                    var texs = new HashSet<Texture>(renderers.Select(r => r.sharedMaterial.GetTexture("_MainArr")));
                    double texMb = texs.Sum(t => Profiler.GetRuntimeMemorySizeLong(t)) / 1048576.0;
                    double meshMb = meshes.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)) / 1048576.0;

                    var spawn = GameObject.Find(SpawnName);
                    var main = Camera.main;
                    var views = new List<(string Name, Vector3 Pos, Quaternion Rot)>();
                    if (spawn != null) views.Add(("spawn", spawn.transform.position, spawn.transform.rotation));
                    else if (main != null) views.Add(("centre", main.transform.position, main.transform.rotation));
                    var e = all.extents;
                    var oblique = all.center + new Vector3(-e.x * 0.5f, 150, -e.z * 0.5f);
                    views.Add(("oblique", oblique, Quaternion.LookRotation(all.center - oblique)));
                    var cam = CreateCamera("Bench Camera", 10000);
                    float vfov = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, W / (float)H);
                    float dist = e.magnitude / Mathf.Sin(Mathf.Min(vfov, QuarantineWorld.GameHorizontalFov) * 0.5f * Mathf.Deg2Rad);
                    var wideRot = Quaternion.Euler(55, 0, 0);
                    views.Add(("district", all.center - wideRot * Vector3.forward * dist, wideRot));

                    var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                    var tiny = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32);
                    cam.targetTexture = rt;
                    cam.fieldOfView = vfov;
                    foreach (var (name, pos, rot) in views)
                    {
                        cam.transform.SetPositionAndRotation(pos, rot);
                        cam.farClipPlane = Mathf.Max(main != null ? main.farClipPlane : 0, dist + 2 * e.magnitude);
                        var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                        int draws = 0; long visTris = 0;
                        for (int i = 0; i < renderers.Length; i++)
                            if (GeometryUtility.TestPlanesAABB(planes, bounds[i])) { draws++; visTris += filters[i].sharedMesh.GetIndexCount(0) / 3; }
                        double sum = 0, max = 0;
                        for (int f = -5; f < frames; f++)
                        {
                            var sw = Stopwatch.StartNew();
                            cam.Render();
                            Graphics.Blit(rt, tiny);
                            AsyncGPUReadback.Request(tiny).WaitForCompletion();
                            double ms = sw.Elapsed.TotalMilliseconds;
                            if (f >= 0) { sum += ms; max = Math.Max(max, ms); }
                        }
                        double avg = sum / frames;
                        sb.AppendLine($"{stem,-7} {name,-8} {avg,7:0.00} {max,7:0.00} {1000 / avg,6:0} {draws,6} {visTris,9} | {allTris,9} {renderers.Length,9} {texMb,7:0.0} {meshMb,7:0.0}");
                        if (!string.IsNullOrEmpty(pngDir))
                        {
                            Directory.CreateDirectory(pngDir);
                            cam.targetTexture = null;
                            File.WriteAllBytes(Path.Combine(pngDir, $"bench_{stem}_{name}.png"), RenderPng(cam, 1280, 720));
                            cam.targetTexture = rt;
                        }
                    }
                    cam.targetTexture = null;
                    rt.Release(); tiny.Release();
                }
                File.WriteAllText(outPath, sb.ToString());
                Debug.Log(sb.ToString());
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("Quarantine benchmark failed: " + e); EditorApplication.Exit(1); }
        }
    }
}
