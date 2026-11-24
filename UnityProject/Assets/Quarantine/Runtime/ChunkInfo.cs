using System;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Which source face each triangle of a chunk's meshes came from, so the Tile Inspector can explain a click
    /// in combined mode. Faces are stored in triangle order; <see cref="FaceRef.firstTriangle"/> is ascending.</summary>
    public sealed class ChunkInfo : MonoBehaviour
    {
        [Serializable]
        public struct FaceRef
        {
            public int firstTriangle;
            public short cellX, cellY;
            public byte kind;      // Quarantine.Formats.FaceKind
            public short slot, record;
            public short bank;     // -1 for floors
            public short image;    // floor atlas tile for floors
            public short layer;    // texture-array layer
            public short contactClass; // OBJ%d.DAT class for placements, -1 otherwise
            public byte flags;     // FlagTransparent | ...
        }

        public const byte FlagTransparent = 1, FlagDoubleSided = 2, FlagBackFace = 4, FlagUnresolved = 8, FlagAnimated = 16, FlagCeiling = 32;

        public int chunkX, chunkY;
        public MeshFilter surfaces, billboards;
        [HideInInspector] public FaceRef[] surfaceFaces = Array.Empty<FaceRef>();
        [HideInInspector] public FaceRef[] billboardFaces = Array.Empty<FaceRef>();

        public static int Find(FaceRef[] faces, int triangle)
        {
            int lo = 0, hi = faces.Length - 1, best = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (faces[mid].firstTriangle <= triangle) { best = mid; lo = mid + 1; } else hi = mid - 1;
            }
            return best;
        }
    }
}
