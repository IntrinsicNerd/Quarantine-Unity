using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Quarantine.Editor
{
    /// <summary>Builds the tracked Player prefab (cab + camera + cockpit + UI; no game data) and its HovercabTuning and
    /// PanelSettings assets. Idempotent; the importer calls <see cref="LoadOrBuild"/>.
    /// Batch: -executeMethod Quarantine.Editor.PlayerSetup.BuildBatch</summary>
    public static class PlayerSetup
    {
        public const string PrefabPath = "Assets/Quarantine/Prefabs/Player.prefab";
        const string ControlsPath = "Assets/Quarantine/Input/QuarantineControls.inputactions";
        const string PanelPath = "Assets/Quarantine/UI/QuarantinePanelSettings.asset";
        const string ThemePath = "Assets/Quarantine/UI/QuarantineRuntimeTheme.tss";
        const string OverlayShader = "Assets/Quarantine/Shaders/CockpitOverlay.shader";

        [MenuItem("Quarantine/Debug/Rebuild Player Prefab")]
        public static void Rebuild() => Debug.Log("Quarantine: rebuilt " + AssetDatabase.GetAssetPath(Build()));

        public static void BuildBatch()
        {
            try { Rebuild(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("Quarantine player setup failed: " + e); EditorApplication.Exit(1); }
        }

        public static GameObject LoadOrBuild() => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ?? Build();

        public static GameObject Build()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<HovercabTuning>(HovercabTuning.AssetPath);
            if (tuning == null)
            {
                tuning = ScriptableObject.CreateInstance<HovercabTuning>();
                AssetDatabase.CreateAsset(tuning, HovercabTuning.AssetPath);
            }
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                panel.referenceResolution = new Vector2Int(1600, 900);
                panel.match = 1f;
                AssetDatabase.CreateAsset(panel, PanelPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath)
                ?? throw new System.InvalidOperationException("missing " + ThemePath);
            EditorUtility.SetDirty(panel);
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath)
                ?? throw new System.InvalidOperationException("missing " + ControlsPath);

            var root = new GameObject("Player");
            try
            {
                var cabGo = new GameObject("Hovercab");
                cabGo.transform.SetParent(root.transform, false);
                var cab = cabGo.AddComponent<HovercabController>();
                cab.tuning = tuning;

                var camGo = new GameObject("Player Camera") { tag = "MainCamera" };
                camGo.transform.SetParent(root.transform, false);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = DistrictImporter.Sky;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 10000f;
                cam.allowHDR = false;
                camGo.AddComponent<AudioListener>();
                var cockpit = camGo.AddComponent<CockpitOverlay>();
                cockpit.shader = AssetDatabase.LoadAssetAtPath<Shader>(OverlayShader);

                var rig = root.AddComponent<PlayerRig>();
                rig.controls = controls; rig.cab = cab; rig.cam = cam; rig.cockpit = cockpit;
                var traffic = root.AddComponent<TrafficSystem>();
                traffic.tuning = TileClassifierWindow.EnsureAssets(); traffic.rig = rig;
                var audio = root.AddComponent<QuarantineAudio>();
                audio.rig = rig; audio.traffic = traffic;
                root.AddComponent<MusicPlayer>().rig = rig;

                var uiGo = new GameObject("UI");
                uiGo.transform.SetParent(root.transform, false);
                uiGo.AddComponent<UIDocument>().panelSettings = panel;
                uiGo.AddComponent<PlayerUI>().rig = rig;

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
