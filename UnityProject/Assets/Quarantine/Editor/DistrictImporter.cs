using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine.Editor
{
    /// <summary>
    /// MAP + BLK → Unity scenes. All geometry comes from <see cref="DistrictMesh"/> / <see cref="DistrictLayout"/>; the only math
    /// added here is the metre scale in <see cref="QuarantineWorld"/>. Rendering decisions mirror src/Quarantine.Explorer/WorldRenderer.cs.
    /// Everything generated goes under Assets/_Imported (gitignored: it is derived from copyrighted game data).
    /// </summary>
    public static partial class DistrictImporter
    {
        public const string ImportRoot = "Assets/_Imported";
        public const string SceneDir = ImportRoot + "/Scenes";
        public const string ShaderName = DistrictBuilder.ShaderName;
        public const string SpawnName = "Spawn";
        public static readonly Color32 Sky = DistrictBuilder.Sky;

        public static string ScenePath(string stem) => $"{SceneDir}/District_{stem}.unity";

        // ---------- Menus ----------
        [MenuItem("Quarantine/Import/All Districts", priority = 0)] static void MenuAll() => ImportMenu(null);
        [MenuItem("Quarantine/Import/CITY (Old Kemo)", priority = 20)] static void MenuCity() => ImportMenu("CITY");
        [MenuItem("Quarantine/Import/KCITY (Downtown Core)", priority = 21)] static void MenuKcity() => ImportMenu("KCITY");
        [MenuItem("Quarantine/Import/PCITY (The Parklands)", priority = 22)] static void MenuPcity() => ImportMenu("PCITY");
        [MenuItem("Quarantine/Import/JCITY (The Projects)", priority = 23)] static void MenuJcity() => ImportMenu("JCITY");
        [MenuItem("Quarantine/Import/WCITY (The Wharf)", priority = 24)] static void MenuWcity() => ImportMenu("WCITY");
        [MenuItem("Quarantine/Import/SCITY (The Underground)", priority = 25)] static void MenuScity() => ImportMenu("SCITY");
        [MenuItem("Quarantine/Import/Import Settings", priority = 40)] static void MenuSettings() => Selection.activeObject = ImportSettings.Load();

        static void ImportMenu(string stem)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            GameData g = null;
            while (g == null)
            {
                try { g = QuarantinePaths.Open(); }
                catch (Exception e)
                {
                    if (!EditorUtility.DisplayDialog("Quarantine", $"Game data not found:\n{e.Message}\n\nPick the folder with SKIPIT.EXE?", "Browse...", "Cancel")) return;
                    string p = EditorUtility.OpenFolderPanel("Quarantine data folder", QuarantinePaths.DataPath, "");
                    if (string.IsNullOrEmpty(p)) return;
                    EditorPrefs.SetString(QuarantinePaths.PrefKey, p);
                }
            }
            try { Debug.Log(Import(g, stem, ImportSettings.Load())); }
            catch (Exception e) { Debug.LogException(e); EditorUtility.DisplayDialog("Quarantine import failed", e.Message, "OK"); }
            finally { EditorUtility.ClearProgressBar(); }
            if (File.Exists(ScenePath(stem ?? "KCITY"))) EditorSceneManager.OpenScene(ScenePath(stem ?? "KCITY"));
        }

        // ---------- Batch ----------
        /// <summary>-executeMethod Quarantine.Editor.DistrictImporter.ImportAllBatch [-dataPath dir] [-district STEM] [-uncombined] [-nomips]</summary>
        public static void ImportAllBatch()
        {
            try
            {
                var g = new GameData(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);
                var s = ScriptableObject.Instantiate(ImportSettings.Load()); // batch overrides never touch the asset
                if (Environment.GetCommandLineArgs().Contains("-uncombined")) s.uncombinedDebugTiles = true;
                if (Environment.GetCommandLineArgs().Contains("-nomips")) s.mipmaps = false;
                Debug.Log(Import(g, BatchArgs.Get("-district"), s));
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("Quarantine import failed: " + e); EditorApplication.Exit(1); }
        }


        // ---------- Import ----------
        public static DistrictBuilder.Options Options(ImportSettings s) => new DistrictBuilder.Options
        {
            mipmaps = s.mipmaps, uncombinedDebugTiles = s.uncombinedDebugTiles, placementColliders = s.placementColliders, chunkSize = s.chunkSize, roofFill = s.roofFill, animatedWalls = s.animatedWalls,
        };

        public static string Import(GameData g, string stem, ImportSettings s)
        {
            var districts = g.GetDistricts().Where(d => stem == null || string.Equals(d.Stem, stem, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (districts.Length == 0) throw new ArgumentException($"no district '{stem}' in {g.Root}");
            float far = DistrictBuilder.FarClip(g);
            var report = new StringBuilder($"Quarantine import ({(s.uncombinedDebugTiles ? "uncombined debug tiles" : $"{s.chunkSize}x{s.chunkSize} chunks")}, mipmaps {(s.mipmaps ? "on" : "off")}, far clip {far:0} m):\n");
            var total = Stopwatch.StartNew();
            for (int i = 0; i < districts.Length; i++)
                report.AppendLine(ImportDistrict(g, districts[i], s, far, i / (float)districts.Length, 1f / districts.Length));
            report.Append($"Total {total.Elapsed.TotalSeconds:0.0} s");
            return report.ToString();
        }

        static void Progress(string text, float p)
        {
            if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("Quarantine import", text, p);
        }

        /// <summary>Builds with <see cref="DistrictBuilder"/> (same code as the runtime loader), then saves it all as assets + a scene.</summary>
        static string ImportDistrict(GameData g, DistrictInfo d, ImportSettings s, float far, float p0, float pw)
        {
            var sw = Stopwatch.StartNew();
            string dir = $"{ImportRoot}/{d.Stem}", scenePath = ScenePath(d.Stem);
            Progress($"{d.Stem}: cleaning", p0);
            AssetDatabase.DeleteAsset(dir);
            AssetDatabase.DeleteAsset(scenePath);
            EnsureFolder(dir + "/Meshes");
            EnsureFolder(SceneDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var shader = Shader.Find(DistrictBuilder.ShaderName) ?? throw new InvalidOperationException($"shader {DistrictBuilder.ShaderName} not found");
            var r = new DistrictBuilder.Result();
            var build = DistrictBuilder.Build(g, d, Options(s), shader, r, (t, p) => Progress(t, p0 + pw * 0.9f * p),
                Shader.Find("Quarantine/SkyPanorama") ?? throw new InvalidOperationException("shader Quarantine/SkyPanorama not found"));
            while (build.MoveNext()) { }
            double tBuild = sw.Elapsed.TotalSeconds;

            Progress($"{d.Stem}: saving", p0 + pw * 0.92f);
            AssetDatabase.CreateAsset(r.Surfaces, $"{dir}/{d.Stem}_Surfaces.asset");
            AssetDatabase.CreateAsset(r.Billboards, $"{dir}/{d.Stem}_Billboards.asset");
            AssetDatabase.CreateAsset(r.SurfaceMat, $"{dir}/{d.Stem}_Surfaces.mat");
            AssetDatabase.CreateAsset(r.BillboardMat, $"{dir}/{d.Stem}_Billboards.mat");
            if (r.SkyTexture != null) AssetDatabase.CreateAsset(r.SkyTexture, $"{dir}/{d.Stem}_Sky.asset");
            if (r.SkyMaterial != null) AssetDatabase.CreateAsset(r.SkyMaterial, $"{dir}/{d.Stem}_Sky.mat");
            // Combined mode: meshes are assets (one file per chunk). Debug tiles: meshes are embedded in the scene.
            if (!s.uncombinedDebugTiles)
                foreach (var (name, meshes) in r.Groups)
                {
                    string path = $"{dir}/Meshes/{name}.asset";
                    AssetDatabase.CreateAsset(meshes[0], path);
                    for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], path);
                }

            var spawn = new GameObject(SpawnName);
            spawn.transform.SetPositionAndRotation(r.SpawnPosition, r.SpawnRotation);
            // The tracked Player prefab (cab, camera, cockpit, UI) at the spawn; it brings the MainCamera.
            var player = (GameObject)PrefabUtility.InstantiatePrefab(PlayerSetup.LoadOrBuild(), scene);
            player.transform.SetPositionAndRotation(r.SpawnPosition, r.SpawnRotation);
            player.GetComponentInChildren<Camera>().farClipPlane = far;
            new GameObject("Render Settings", typeof(QuarantineRenderSettings));

            if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new IOException("could not save " + scenePath);
            if (!s.uncombinedDebugTiles) PrefabUtility.SaveAsPrefabAssetAndConnect(r.Root, $"{dir}/District_{d.Stem}.prefab", InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            int files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Count(f => !f.EndsWith(".meta"));
            return $"  {r.Report}; {(s.uncombinedDebugTiles ? 0 : r.Groups.Count)} mesh assets, {files} files; save {sw.Elapsed.TotalSeconds - tBuild:0.0} s";
        }

        public static Camera CreateCamera(string name, float far)
        {
            var cam = new GameObject(name).AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = far;
            cam.allowMSAA = true;
            cam.allowHDR = false;
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, QuarantineWorld.GameAspect);
            return cam;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
