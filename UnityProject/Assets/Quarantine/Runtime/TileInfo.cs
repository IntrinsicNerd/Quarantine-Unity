using UnityEngine;

namespace Quarantine
{
    /// <summary>Debug (uncombined) import only: the raw data of one MAP cell, shown in the inspector.</summary>
    public sealed class TileInfo : MonoBehaviour
    {
        public int x, y;
        public string rawWord;
        public int blockId, variant, marker;
        public bool latch;
        public int slot;
        [Tooltip("BLK slot counts: floors, walls, material pairs, placements")]
        public int n0, n1, n2, n3;
    }
}
