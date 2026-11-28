using UnityEngine;

namespace Quarantine
{
    /// <summary>On the root of an imported district: the raw MAP words and BLK slot counts, so debug tools can explain any tile.
    /// Lives only in scenes under Assets/_Imported (gitignored).</summary>
    public sealed class DistrictRoot : MonoBehaviour
    {
        public string stem;
        public int districtIndex;
        public int width, height;
        public int chunkSize;
        public bool uncombined;
        [HideInInspector] public int[] mapWords;
        /// <summary>4 per BLK slot: n0 floors, n1 walls, n2 material pairs, n3 placements.</summary>
        [HideInInspector] public int[] slotCounts;
        /// <summary>Step 20 roof fill: the per-chunk "Roofs" children, switched by <see cref="GameSettings.roofFill"/>.</summary>
        [HideInInspector] public GameObject[] roofs = new GameObject[0];
        /// <summary>Step 20 DOS depth shading (Formats DistrictRender): DATA%d.DAT colour and the blend per depth band (empty = unknown).</summary>
        public Color shadeColor;
        [HideInInspector] public float[] shadeBands = new float[0];
        /// <summary>Step 20: the district draws the *SKY.IMG panorama (false = SCITY's flat sky).</summary>
        public bool panorama = true;
        /// <summary>Step 20 sky sphere (null when built without a sky shader); GameSettings.skyPanorama switches it.</summary>
        public GameObject sky;

        public int Word(int x, int y) => mapWords[x + y * width];
        public int SlotCount(int slot, int i) => slot >= 0 && slot * 4 + i < slotCounts.Length ? slotCounts[slot * 4 + i] : 0;
    }
}
