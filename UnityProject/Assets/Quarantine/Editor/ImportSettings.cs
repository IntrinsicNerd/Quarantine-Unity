using UnityEditor;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>District importer options. The asset holds no game data, so it is tracked.</summary>
    public sealed class ImportSettings : ScriptableObject
    {
        public const string AssetPath = "Assets/Quarantine/Settings/QuarantineImportSettings.asset";

        [Tooltip("Mipmaps keep distant point-filtered surfaces from shimmering. Off = purist look.")]
        public bool mipmaps = true;
        [Tooltip("Debug: one GameObject per MAP cell (Tile_x_y_Block_N with TileInfo) instead of combined chunks. Meshes are embedded in the scene.")]
        public bool uncombinedDebugTiles;
        [Tooltip("Cells per chunk side in combined mode.")]
        [Range(1, 32)] public int chunkSize = 8;
        [Tooltip("Box colliders for placements with blocking OBJ contact classes (4–8), triggers for class 9 (trees, slow down).")]
        public bool placementColliders = true;
        [Tooltip("Step 20: roofs on enclosed buildings (built into 'Roofs' children; the Roof fill setting hides them live).")]
        public bool roofFill = true;
        [Tooltip("Step 20: animated wall textures (ANIM%d.DAT).")]
        public bool animatedWalls = true;

        public static ImportSettings Load()
        {
            var s = AssetDatabase.LoadAssetAtPath<ImportSettings>(AssetPath);
            if (s != null) return s;
            s = CreateInstance<ImportSettings>();
            AssetDatabase.CreateAsset(s, AssetPath);
            AssetDatabase.SaveAssets();
            return s;
        }
    }
}
