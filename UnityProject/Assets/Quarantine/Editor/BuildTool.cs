using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Quarantine.Editor
{
    /// <summary>
    /// Standalone build: the tracked Boot scene (no game data) is the only scene; districts are built at runtime from the
    /// player's own Quarantine folder. Batch: -executeMethod Quarantine.Editor.BuildTool.BuildBatch -out Builds/Win64/Quarantine.exe
    /// </summary>
    public sealed class BuildTool : IPreprocessBuildWithReport
    {
        public const string BootScene = "Assets/Quarantine/Scenes/Boot.unity";
        const string ForbiddenRoot = "Assets/_Imported";

        [MenuItem("Quarantine/Build/Create Boot Scene")]
        public static void CreateBootScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Loading Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = DistrictBuilder.Sky;
            var boot = new GameObject("Boot").AddComponent<QuarantineBoot>();
            boot.districtShader = Shader.Find(DistrictBuilder.ShaderName) ?? throw new InvalidOperationException("shader " + DistrictBuilder.ShaderName + " not found");
            boot.playerPrefab = PlayerSetup.LoadOrBuild();
            boot.skyShader = Shader.Find("Quarantine/SkyPanorama") ?? throw new InvalidOperationException("shader Quarantine/SkyPanorama not found");
            boot.loadingCamera = cam;
            if (!EditorSceneManager.SaveScene(scene, BootScene)) throw new IOException("could not save " + BootScene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(BootScene, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Quarantine: created " + BootScene + " and set it as the only build scene");
        }

        [MenuItem("Quarantine/Build/Play Boot Scene (runtime import)")]
        public static void PlayBoot()
        {
            if (!File.Exists(BootScene)) CreateBootScene();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(BootScene);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Quarantine/Build/Build Windows x64")]
        public static void BuildMenu() => Build(Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/Win64/Quarantine.exe")));

        public static void BuildBatch()
        {
            try
            {
                var report = Build(Path.GetFullPath(BatchArgs.Get("-out") ?? Path.Combine(Application.dataPath, "../../Builds/Win64/Quarantine.exe")));
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e) { Debug.LogError("Quarantine build failed: " + e); EditorApplication.Exit(1); }
        }

        static BuildReport Build(string exe)
        {
            if (!File.Exists(BootScene)) CreateBootScene();
            PlayerSettings.productName = "Quarantine"; // window title and PlayerPrefs key
            PlayerSettings.companyName = "Quarantine Port";
            // URP strips SSAO's shaders and resources when the feature is stored inactive (ours is, for Original), but still
            // creates it at startup: a NullReferenceException every frame and a black screen. Build with it active (in memory
            // only); PostFx.Apply sets it from the settings on every apply, Original included.
            if (!(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset urp))
                throw new BuildFailedException("Quarantine build: the default render pipeline is not URP");
            var ssao = urp.rendererDataList.ToArray().Where(d => d != null).SelectMany(d => d.rendererFeatures)
                .OfType<ScreenSpaceAmbientOcclusion>().Where(f => !f.isActive).ToList();
            ssao.ForEach(f => f.SetActive(true));
            // Same for colour grading: URP keeps the HDR-grading post variants only when the asset is set to HDR. Ours is LDR
            // (Original); Enhanced switches its runtime copy to HDR, which without them grades the whole frame far too dark.
            var grading = urp.colorGradingMode;
            urp.colorGradingMode = ColorGradingMode.HighDynamicRange;
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { BootScene },
                    locationPathName = exe,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                });
            }
            finally { ssao.ForEach(f => f.SetActive(false)); urp.colorGradingMode = grading; }
            Debug.Log($"Quarantine build: {report.summary.result}, {report.summary.totalSize / 1048576f:0.0} MB, {report.summary.totalErrors} errors → {exe}");
            return report;
        }

        // ---------- Guard: no built scene may pull in anything derived from game data ----------
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var bad = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                .Append(BootScene) // shortcut: checks Build Settings scenes + Boot, not a custom scene list passed to BuildPlayer; scan the report if other entry points appear
                .Distinct()
                .SelectMany(s => AssetDatabase.GetDependencies(s, true).Where(Forbidden).Select(d => $"{s} → {d}"))
                .ToList();
            if (bad.Count > 0)
                throw new BuildFailedException("Quarantine: built scenes reference game-derived assets under " + ForbiddenRoot + " (never ship these):\n" + string.Join("\n", bad));
            Debug.Log("Quarantine build guard: no " + ForbiddenRoot + " dependencies");
        }

        public static bool Forbidden(string assetPath) =>
            assetPath.StartsWith(ForbiddenRoot + "/", StringComparison.OrdinalIgnoreCase) || assetPath.Equals(ForbiddenRoot, StringComparison.OrdinalIgnoreCase);
    }
}
