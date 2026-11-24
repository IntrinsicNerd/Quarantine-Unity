using System;
using System.Numerics;

namespace Quarantine.Formats
{
    /// <summary>New-game start position (RESEARCH §3, SB README:489-498).</summary>
    public readonly struct SpawnPoint
    {
        public SpawnPoint(int district, int cellX, int cellY, Vector3 position, int headingDegrees)
        {
            District = district; CellX = cellX; CellY = cellY; Position = position; HeadingDegrees = headingDegrees;
        }
        /// <summary>Index into Textures.Districts (1 = KCITY).</summary>
        public int District { get; }
        public int CellX { get; }
        public int CellY { get; }
        /// <summary>Cab origin in engine world units. The cab origin is the supporting floor Z − CabRideHeight.</summary>
        public Vector3 Position { get; }
        /// <summary>As stored in the EXE start table (degrees). Engine heading = degrees × 16 (driving.js:25).</summary>
        public int HeadingDegrees { get; }
        public int Heading => DistrictLayout.DegreesToHeading(HeadingDegrees);
    }

    /// <summary>
    /// The one place that turns BLK-local numbers into world positions, and engine space into Unity space.
    /// Math ported from reference/seabrook-quarantine/Qwebgpu (MIT, Matt Seabrook): district-mesh.js and district-worker.js.
    ///
    /// <para><b>Engine space</b> (the numbers in the files): X = east, Y = south, Z = down (negative Z is up).
    /// This is a right-handed frame (X × Y = Z: east × south = down). Evidence: driving.js:487 moves the car by
    /// (sin h, cos h), so heading 0 is +Y and heading 90° (the KCITY spawn, "east") is +X; cab-view.js:92-104 puts
    /// screen-right at (−forward.y, forward.x), which is only an unmirrored view if the frame is right-handed with Z down;
    /// map-view.js:146 draws +Y downwards on the in-game map, so +Y is south. Engine heading therefore runs
    /// 0 = south, 90° = east, 180° = north, 270° = west (counter-clockwise seen from above).</para>
    ///
    /// <para><b>Unity space</b>: left-handed, X = east, Y = up, Z = north (Unity's usual "Z forward" with north as forward).
    /// <c>unity = (engine.X, −engine.Z, −engine.Y)</c>. No scaling: one Unity unit = one engine unit.
    /// The map is a pure axis swap/negation with determinant −1. That sign change is exactly the right-handed → left-handed
    /// change, so physical east/north/up stay east/north/up: the city is not mirrored, and no negative scale is ever needed.
    /// Because the determinant is −1, the arithmetic cross product of a triangle flips sign during conversion, so
    /// triangle order must be reversed: use <see cref="UnityFan"/> (see MeshFace for the engine-side winding rule).</para>
    /// </summary>
    public static class DistrictLayout
    {
        /// <summary>World units per MAP cell (SB README:751-752). Cell (x,y) block-local geometry is offset by (x*512, y*512).</summary>
        public const int CellSize = 512;
        /// <summary>BLK floor vertex bytes are in units of 32 world units (district-worker.js:36).</summary>
        public const int FloorVertexScale = 32;
        /// <summary>Placement origins snap down to this grid: (v &gt;&gt; 5) * 32 (district-mesh.js:381-382).</summary>
        public const int PlacementSnap = 32;
        /// <summary>Placement scale is in 1/64 units: world size = sprite pixels * scale / 64 (district-mesh.js:380).</summary>
        public const int PlacementScaleDivisor = 64;
        /// <summary>Floor textures repeat every 64 * 2^textureScale units (district-mesh.js:300).</summary>
        public const int FloorTexturePeriod = 64;
        /// <summary>Engine heading units per full turn (driving.js:9).</summary>
        public const int HeadingUnitsPerTurn = 5760;
        /// <summary>The cab origin sits this far above (more negative than) its supporting floor (SB README:853; cab-dimensions.js:2).</summary>
        public const int CabRideHeight = 20;

        /// <summary>Floor Z from the BLK height byte: 20 + 4*h (district-worker.js:36). Negative is up.</summary>
        public static int FloorZ(int heightByte) => 20 + 4 * heightByte;

        public static Vector3 CellOrigin(int cellX, int cellY) => new Vector3(cellX * CellSize, cellY * CellSize, 0);

        /// <summary>Engine (X east, Y south, Z down; right-handed) → Unity (X east, Y up, Z north; left-handed). See class remarks.</summary>
        public static Vector3 EngineToUnity(Vector3 e) => new Vector3(e.X, -e.Z, -e.Y);

        public static Vector3 UnityToEngine(Vector3 u) => new Vector3(u.X, -u.Z, -u.Y);

        /// <summary>The spawn table stores degrees; the engine multiplies by 16 (driving.js:25).</summary>
        public static int DegreesToHeading(int degrees) => degrees * 16;

        /// <summary>Unit forward vector in engine XY for an engine heading: (sin h, cos h) (driving.js:487).</summary>
        public static Vector3 HeadingForward(int heading)
        {
            double a = heading * 2 * Math.PI / HeadingUnitsPerTurn;
            return new Vector3((float)Math.Sin(a), (float)Math.Cos(a), 0);
        }

        /// <summary>Unity yaw in degrees (rotation about +Y, 0 = north/+Z, 90 = east/+X), in [0, 360).
        /// Engine heading counts counter-clockwise from south, Unity yaw clockwise from north, so yaw = 180° − heading.</summary>
        public static float HeadingToUnityYaw(int heading)
        {
            double deg = 180.0 - heading * 360.0 / HeadingUnitsPerTurn;
            deg %= 360.0;
            if (deg < 0) deg += 360.0;
            return (float)deg;
        }

        /// <summary>New game: district 1 (KCITY), cell (135,19), cell centre (69376, 9984, 0), heading 90° (RESEARCH §3).</summary>
        public static readonly SpawnPoint NewGameSpawn =
            new SpawnPoint(1, 135, 19, new Vector3(135 * CellSize + 256, 19 * CellSize + 256, 0), 90);

        /// <summary>Triangle indices for a MeshFace polygon of n vertices, in Unity's winding (clockwise from the front).
        /// Same triangles as the JS fan [0,k−1,k] (district-mesh.js:307-308), with each triangle reversed.</summary>
        public static int[] UnityFan(int vertexCount)
        {
            var r = new int[Math.Max(0, vertexCount - 2) * 3];
            for (int k = 2, i = 0; k < vertexCount; k++)
            {
                r[i++] = 0; r[i++] = k; r[i++] = k - 1;
            }
            return r;
        }
    }
}
