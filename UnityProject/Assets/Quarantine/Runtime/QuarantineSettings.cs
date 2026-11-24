using UnityEngine;

namespace Quarantine
{
    /// <summary>Project-wide Quarantine settings. The data path is deliberately NOT serialized here: it lives in
    /// EditorPrefs / the environment (see <see cref="QuarantinePaths"/>) so it never gets committed.</summary>
    [CreateAssetMenu(menuName = "Quarantine/Settings", fileName = "QuarantineSettings")]
    public sealed class QuarantineSettings : ScriptableObject
    {
        public const string AssetPath = "Assets/Quarantine/Settings/QuarantineSettings.asset";

        public string DataPath => QuarantinePaths.DataPath;
    }
}
