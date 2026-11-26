using System;
using System.IO;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Where the original game data lives. Never stored in an asset (the path is per-machine and the data is copyrighted).</summary>
    public static class QuarantinePaths
    {
        public const string PrefKey = "Quarantine.DataPath";
        public const string BuildPathFile = "quarantine_data_path.txt";

        /// <summary>Editor: EditorPrefs[Quarantine.DataPath], else %QUARANTINE_DOS_DIR%.
        /// Builds: PlayerPrefs[Quarantine.DataPath] (the Boot screen), else a one-line <see cref="BuildPathFile"/> next to the exe, else %QUARANTINE_DOS_DIR%.</summary>
        public static string DataPath
        {
            get
            {
#if UNITY_EDITOR
                string p = UnityEditor.EditorPrefs.GetString(PrefKey, "");
                if (!string.IsNullOrWhiteSpace(p)) return p.Trim();
#else
                string pref = PlayerPrefs.GetString(PrefKey, ""); // set by the Boot folder screen
                if (!string.IsNullOrWhiteSpace(pref)) return pref.Trim();
                string f = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", BuildPathFile);
                if (File.Exists(f)) { string t = File.ReadAllText(f).Trim(); if (t.Length > 0) return t; }
#endif
                return Environment.GetEnvironmentVariable(GameData.EnvVar) ?? "";
            }
        }

        /// <summary>Opens the data folder; throws with a readable message if it's unset or not a Quarantine install.</summary>
        public static GameData Open() => new GameData(DataPath);

        /// <summary>Remembers the folder the user picked (EditorPrefs in the editor, PlayerPrefs in builds).</summary>
        public static void Save(string path)
        {
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.SetString(PrefKey, path);
#else
            PlayerPrefs.SetString(PrefKey, path);
            PlayerPrefs.Save();
#endif
        }
    }
}
