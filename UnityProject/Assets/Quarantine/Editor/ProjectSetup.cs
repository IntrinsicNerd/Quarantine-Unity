using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Quarantine.Editor
{
    /// <summary>One-time project setup: URP asset + renderer assigned everywhere, QuarantineSettings asset. Idempotent.
    /// Batch: Unity.exe -batchmode -quit -projectPath UnityProject -executeMethod Quarantine.Editor.ProjectSetup.Run</summary>
    public static class ProjectSetup
    {
        const string Dir = "Assets/Quarantine/Settings";
        const string PipelinePath = Dir + "/URP.asset";
        const string RendererPath = Dir + "/URP_Renderer.asset";

        [MenuItem("Quarantine/Debug/Re-run Project Setup")]
        public static void Run()
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (urp == null)
            {
                // Same steps as URP's own "Create > Rendering > URP Asset (with Universal Renderer)"
                // (com.unity.render-pipelines.universal 17.0.4, UniversalRenderPipelineAsset.CreateRendererAsset).
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    Path.Combine(UniversalRenderPipelineAsset.packagePath, "Runtime/Data/PostProcessData.asset"));
                AssetDatabase.CreateAsset(renderer, RendererPath);
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
                urp = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(urp, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = urp;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
            }
            QualitySettings.SetQualityLevel(current, false);

            if (AssetDatabase.LoadAssetAtPath<QuarantineSettings>(QuarantineSettings.AssetPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<QuarantineSettings>(), QuarantineSettings.AssetPath);

            AssetDatabase.SaveAssets();
            Debug.Log($"Quarantine setup: URP assigned to GraphicsSettings + {QualitySettings.names.Length} quality levels.");
        }
    }
}
