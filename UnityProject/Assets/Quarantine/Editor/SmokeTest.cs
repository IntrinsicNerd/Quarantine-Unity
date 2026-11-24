using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Quarantine.Editor
{
    /// <summary>Proves DLL + palette + texture conversion: WALL1.SPR frame 0 with the FLOOR.IMG palette on a quad.</summary>
    public static class SmokeTest
    {
        const string ScenePath = "Assets/Quarantine/Scenes/SmokeTest.unity";
        // Holds no game data: SpriteQuad feeds the texture in at runtime.
        const string MaterialPath = "Assets/Quarantine/Scenes/SmokeTest_Unlit.mat";

        [MenuItem("Quarantine/Debug/Load Palette + One Sprite")]
        public static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene();
        }

        static void BuildScene()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) throw new InvalidOperationException("URP Unlit shader not found; is URP installed?");
                mat = new Material(shader);
                mat.SetFloat("_AlphaClip", 1);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            cam.transform.position = new Vector3(0, 0, -1.6f);
            var c = cam.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.25f, 0.25f, 0.3f);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "WALL1.SPR frame 0";
            quad.GetComponent<MeshRenderer>().sharedMaterial = mat;
            UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.AddComponent<SpriteQuad>(); // defaults: WALL1.SPR, frame 0, district 0 (FLOOR.IMG palette)

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = quad;
        }

        /// <summary>Batch: -executeMethod Quarantine.Editor.SmokeTest.RunBatch -smokeOut file.png [-dataPath dir]. Exit 0 ok, 1 failed.</summary>
        public static void RunBatch()
        {
            try
            {
                string outPath = BatchArgs.Get("-smokeOut");
                if (string.IsNullOrEmpty(outPath)) throw new ArgumentException("pass -smokeOut <file.png>");
                var data = new Formats.GameData(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);
                var tex = SpriteQuad.Build(data, "WALL1.SPR", 0, 0);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                Debug.Log($"Quarantine smoke test: {tex.width}x{tex.height} {tex.format} filter={tex.filterMode} mips={tex.mipmapCount} -> {outPath}");
                BuildScene();
                Debug.Log("Quarantine smoke test: scene saved to " + ScenePath);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("Quarantine smoke test failed: " + e); EditorApplication.Exit(1); }
        }
    }
}
