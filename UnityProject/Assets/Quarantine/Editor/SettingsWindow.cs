using System;
using System.Linq;
using Quarantine.Formats;
using UnityEditor;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>Quarantine > Settings...: data folder (stored in EditorPrefs, never in the repo) + Validate data.</summary>
    public sealed class SettingsWindow : EditorWindow
    {
        string path;
        string error;
        DataValidator result;
        Vector2 scroll;
        GUIStyle mono;

        [MenuItem("Quarantine/Settings...", priority = 0)]
        static void Open() => GetWindow<SettingsWindow>("Quarantine Settings");

        void OnEnable() => path = QuarantinePaths.DataPath;

        void OnGUI()
        {
            EditorGUILayout.LabelField("Game data folder (the one with SKIPIT.EXE)", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                path = EditorGUILayout.TextField(path);
                if (EditorGUI.EndChangeCheck()) Save();
                if (GUILayout.Button("Browse...", GUILayout.Width(80)))
                {
                    string p = EditorUtility.OpenFolderPanel("Quarantine data folder", path, "");
                    if (!string.IsNullOrEmpty(p)) { path = p; Save(); GUI.FocusControl(null); }
                }
            }
            EditorGUILayout.HelpBox($"Saved in EditorPrefs ({QuarantinePaths.PrefKey}) on this machine only. Empty = use %{GameData.EnvVar}% " +
                $"({Environment.GetEnvironmentVariable(GameData.EnvVar) ?? "not set"}).", MessageType.None);

            if (GUILayout.Button("Validate data", GUILayout.Height(24)))
            {
                error = null; result = null;
                try { EditorUtility.DisplayProgressBar("Quarantine", "Parsing every file...", 0.5f); result = DataValidator.Run(QuarantinePaths.DataPath); }
                catch (Exception e) { error = e.Message; }
                finally { EditorUtility.ClearProgressBar(); }
            }

            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (result == null) return;
            var t = result.Totals;
            EditorGUILayout.HelpBox($"{t.Sum()} files: {t[0]} pass, {t[1]} raw, {t[2]} skipped, {t[3]} fail.",
                result.Failures.Count == 0 ? MessageType.Info : MessageType.Warning);
            if (mono == null) mono = new GUIStyle(EditorStyles.label) { font = Font.CreateDynamicFontFromOSFont("Consolas", 12) };
            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Label(result.Table(), mono);
            EditorGUILayout.EndScrollView();
            if (GUILayout.Button("Copy table")) EditorGUIUtility.systemCopyBuffer = result.Table();
        }

        void Save()
        {
            if (string.IsNullOrWhiteSpace(path)) EditorPrefs.DeleteKey(QuarantinePaths.PrefKey);
            else EditorPrefs.SetString(QuarantinePaths.PrefKey, path.Trim());
        }
    }
}
