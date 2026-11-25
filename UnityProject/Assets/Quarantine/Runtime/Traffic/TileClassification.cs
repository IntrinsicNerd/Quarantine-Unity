using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Hand corrections to the COLLDAT auto-classification of one district: BlockId → tag / N-E-S-W mask.
    /// Derived data only (no art, text or geometry), so these assets are tracked (user-approved).</summary>
    [CreateAssetMenu(menuName = "Quarantine/Tile Classification", fileName = "TileClassification")]
    public sealed class TileClassification : ScriptableObject
    {
        public const string Folder = "Assets/Quarantine/Traffic/Classification";

        [Serializable]
        public struct Entry
        {
            public int blockId;
            public RoadTag tag;
            [Tooltip("TrafficMap.N|E|S|W bits; -1 = derive from the road neighbours.")] public int mask;
        }

        public string stem;
        public List<Entry> overrides = new List<Entry>();

        public Dictionary<int, RoadOverride> ToOverrides()
        {
            var d = new Dictionary<int, RoadOverride>();
            foreach (var e in overrides) d[e.blockId] = new RoadOverride(e.tag, e.mask);
            return d;
        }

        public int Find(int blockId) => overrides.FindIndex(e => e.blockId == blockId);
    }
}
