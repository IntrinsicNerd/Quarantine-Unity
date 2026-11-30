using System;
using System.Collections.Generic;

namespace Quarantine.Formats
{
    /// <summary>Road class of a map cell, from its COLLDAT road-piece value (docs/TRAFFIC.md "Lane and road data").</summary>
    public enum RoadTag { None, Road, Intersection, Corner, Junction, Open, Building }

    /// <summary>Lane turn relative to the entry heading. UTurn only happens at dead ends.</summary>
    public enum TurnKind { Straight, Right, UTurn, Left }

    /// <summary>Hand-corrected classification for one block id. Mask -1 keeps the neighbour-derived mask.</summary>
    public sealed class RoadOverride
    {
        public RoadOverride(RoadTag tag, int mask = -1) { Tag = tag; Mask = mask; }
        public RoadTag Tag { get; }
        public int Mask { get; }
    }

    /// <summary>Per-cell road tags and N/E/S/W connectivity masks. Engine axes: X east, Y south, so N is -Y.</summary>
    public sealed class TrafficMap
    {
        public const int N = 1, E = 2, S = 4, W = 8;
        /// <summary>Side index 0..3 = N, E, S, W (clockwise seen from above, so +1 is a right turn).</summary>
        public static readonly int[] Dx = { 0, 1, 0, -1 }, Dy = { -1, 0, 1, 0 };

        public int Width { get; }
        public int Height { get; }
        /// <summary>False for a district with no COLLDAT page (SCITY): every cell is None, mask 0.</summary>
        public bool HasTraffic { get; }
        public RoadTag[] Tags { get; }
        /// <summary>Raw COLLDAT value per cell (0 when there is no page).</summary>
        public int[] Pieces { get; }
        public byte[] Masks { get; }
        /// <summary>MAP block id per cell (word &amp; 0x7F), filled even without a COLLDAT page.</summary>
        public byte[] Blocks { get; }

        TrafficMap(int w, int h, bool has)
        {
            Width = w; Height = h; HasTraffic = has;
            Tags = new RoadTag[w * h]; Pieces = new int[w * h]; Masks = new byte[w * h]; Blocks = new byte[w * h];
        }

        public RoadTag Tag(int x, int y) => Tags[x + y * Width];
        public int Mask(int x, int y) => Masks[x + y * Width];
        public bool IsRoad(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && IsRoadTag(Tags[x + y * Width]);
        public static bool IsRoadTag(RoadTag t) => t >= RoadTag.Road && t <= RoadTag.Junction;
        /// <summary>Open ground pedestrians walk: plazas (Open, COLLDAT 12) and parkland 14 and 17, which the original's walker
        /// class switches treat like 12 (DECOMP_LOG follow-up 4). The tags stay apart so the map still draws parks as parks.</summary>
        public bool IsOpenGround(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
            int i = x + y * Width;
            return Tags[i] == RoadTag.Open || Pieces[i] == 14 || Pieces[i] == 17;
        }

        public static RoadTag TagOf(int piece)
        {
            if (piece == 1 || piece == 2) return RoadTag.Road;
            if (piece == 3) return RoadTag.Intersection;
            if (piece >= 4 && piece <= 7) return RoadTag.Corner;
            if (piece >= 8 && piece <= 11) return RoadTag.Junction;
            if (piece == 12) return RoadTag.Open;
            if (piece == 13) return RoadTag.Building;
            // 0 is off-map, 16 water. 14/15 are parkland (battery drain) and 17 PCITY's block 113 (fast recharge). The original's class
            // switches treat 14 and 17 as open areas like 12 for cars and walkers, and 15 like 13 for cars (DECOMP_LOG follow-up 4).
            // Left untagged for the map and cars; pedestrians walk 14 and 17 as open ground (IsOpenGround).
            return RoadTag.None;
        }

        /// <summary>COLLDAT page for a district, or null when the file has none (SCITY, district 5).</summary>
        public static int[]? CollPage(CollDat coll, int district) => district >= 0 && district < coll.DistrictCount ? coll.Page(district) : null;

        /// <summary>Tags each cell from collPage[blockId] and derives its mask from which 4-neighbours are road;
        /// a side links when either cell asks for it (straights 1/2 ask only along their axis). A null page gives a map with HasTraffic false. Overrides replace the tag (and optionally the mask) per block id.</summary>
        public static TrafficMap Classify(MapFile map, int[]? collPage, IDictionary<int, RoadOverride>? overrides = null)
        {
            var t = new TrafficMap(map.Width, map.Height, collPage != null);
            for (int i = 0; i < map.Words.Length; i++) t.Blocks[i] = (byte)(map.Words[i] & 0x7F);
            if (collPage == null) return t;
            for (int i = 0; i < map.Words.Length; i++)
            {
                int block = map.Words[i] & 0x7F;
                t.Pieces[i] = block < collPage.Length ? collPage[block] : 0;
                t.Tags[i] = overrides != null && overrides.TryGetValue(block, out var o) ? o.Tag : TagOf(t.Pieces[i]);
            }
            // want: the sides a cell asks for (straights only along their decoded axis); hard: an override mask that must be obeyed.
            var want = new byte[map.Words.Length];
            var hard = new bool[map.Words.Length];
            for (int i = 0; i < map.Words.Length; i++)
            {
                if (overrides != null && overrides.TryGetValue(map.Words[i] & 0x7F, out var o)) { hard[i] = o.Mask >= 0; want[i] = (byte)(hard[i] ? o.Mask & 15 : 15); }
                else want[i] = (byte)(t.Pieces[i] == 1 ? N | S : t.Pieces[i] == 2 ? E | W : 15);
            }
            // Two road neighbours link if either asks for it, so side-by-side parallel straights don't fuse but a straight still
            // joins a cross street (COLLDAT 1/2 is not always the run's axis for district-specific blocks, e.g. WCITY block 69).
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    int i = x + y * map.Width, m = 0;
                    if (!IsRoadTag(t.Tags[i])) continue;
                    for (int s = 0; s < 4; s++)
                    {
                        int nx = x + Dx[s], ny = y + Dy[s], j = nx + ny * map.Width, b = 1 << ((s + 2) & 3);
                        if (!t.IsRoad(nx, ny)) continue;
                        bool a = (want[i] & 1 << s) != 0, back = (want[j] & b) != 0;
                        if ((a || back) && (a || !hard[i]) && (back || !hard[j])) m |= 1 << s;
                    }
                    t.Masks[i] = (byte)m;
                }
            return t;
        }
    }

    public struct LaneNode
    {
        public float X, Y, Z;
        /// <summary>Heading (side index 0..3 = N, E, S, W) of traffic crossing this cell boundary.</summary>
        public int Heading;
        /// <summary>The cell this node leaves (the next cell is CellX + Dx[Heading], CellY + Dy[Heading]).</summary>
        public int CellX, CellY;
    }

    public struct LaneEdge
    {
        public int From, To;
        /// <summary>The road cell the edge crosses.</summary>
        public int CellX, CellY;
        public TurnKind Turn;
        /// <summary>Plan-view length in engine units: chord for straights, quarter arc for turns, half circle for U-turns.</summary>
        public float Length;
    }

    /// <summary>Directed lane graph over a TrafficMap, in engine units. Nodes sit at cell-edge midpoints, offset
    /// LaneOffset to the driver's right (left when leftHand). Adjacent cells share the boundary node.</summary>
    public sealed class LaneGraph
    {
        public const float LaneOffset = 100;

        public List<LaneNode> Nodes { get; } = new List<LaneNode>();
        public List<LaneEdge> Edges { get; } = new List<LaneEdge>();
        readonly List<List<int>> outEdges = new List<List<int>>();
        readonly Dictionary<long, int> nodeIds = new Dictionary<long, int>();

        /// <summary>Indices into Edges leaving this node.</summary>
        public IReadOnlyList<int> OutEdges(int node) => outEdges[node];

        /// <param name="groundZ">Engine Z at (x, y), e.g. DistrictMesh.SupportZ; null gives Z = 0.</param>
        public static LaneGraph Build(TrafficMap map, bool leftHand = false, Func<float, float, float>? groundZ = null)
        {
            var g = new LaneGraph();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    int m = map.IsRoad(x, y) ? map.Mask(x, y) : 0;
                    if (m == 0) continue;
                    bool deadEnd = (m & (m - 1)) == 0;
                    for (int a = 0; a < 4; a++)
                    {
                        if ((m & 1 << a) == 0) continue;
                        // Entering through side a means heading opposite a, leaving the neighbour on that side.
                        int hin = (a + 2) & 3;
                        int from = g.Node(x + TrafficMap.Dx[a], y + TrafficMap.Dy[a], hin, leftHand, groundZ);
                        for (int b = 0; b < 4; b++)
                        {
                            if ((m & 1 << b) == 0 || (a == b && !deadEnd)) continue;
                            int to = g.Node(x, y, b, leftHand, groundZ);
                            var turn = (TurnKind)((b - hin) & 3);
                            float d = Dist(g.Nodes[from], g.Nodes[to]);
                            float len = turn == TurnKind.Straight ? d : turn == TurnKind.UTurn ? (float)Math.PI * d / 2 : (float)(Math.PI / 2 * d / Math.Sqrt(2));
                            g.outEdges[from].Add(g.Edges.Count);
                            g.Edges.Add(new LaneEdge { From = from, To = to, CellX = x, CellY = y, Turn = turn, Length = len });
                        }
                    }
                }
            return g;
        }

        /// <summary>The node where traffic heading h leaves cell (cx, cy).</summary>
        int Node(int cx, int cy, int h, bool leftHand, Func<float, float, float>? groundZ)
        {
            long key = ((long)cy * 65536 + cx) * 4 + h;
            if (nodeIds.TryGetValue(key, out int id)) return id;
            const float half = DistrictLayout.CellSize / 2f;
            float sign = leftHand ? -1 : 1;
            int r = (h + 1) & 3; // right of heading h
            float px = cx * DistrictLayout.CellSize + half + TrafficMap.Dx[h] * half + sign * LaneOffset * TrafficMap.Dx[r];
            float py = cy * DistrictLayout.CellSize + half + TrafficMap.Dy[h] * half + sign * LaneOffset * TrafficMap.Dy[r];
            id = Nodes.Count;
            Nodes.Add(new LaneNode { X = px, Y = py, Z = groundZ == null ? 0 : groundZ(px, py), Heading = h, CellX = cx, CellY = cy });
            outEdges.Add(new List<int>());
            nodeIds[key] = id;
            return id;
        }

        static float Dist(LaneNode a, LaneNode b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }
}
