using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>One click (or a command-line -executeMethod) from launch to driving at the new-game spawn.</summary>
    public static class PlayLauncher
    {
        const string KcityScene = "Assets/_Imported/Scenes/District_KCITY.unity";

        [MenuItem("Quarantine/Play KCITY")]
        public static void PlayKcity()
        {
            if (!System.IO.File.Exists(KcityScene))
            {
                EditorUtility.DisplayDialog("Quarantine", "District scenes aren't imported yet. Run Quarantine ▸ Import ▸ All Districts first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(KcityScene);
            EditorApplication.isPlaying = true;
        }
    }
}
