using System;
using System.Collections.Generic;

namespace Quarantine.Formats
{
    public struct WalkNode
    {
        public float X, Y, Z;
        public int CellX, CellY;
    }

    public struct WalkEdge
    {
        public int A, B;
        /// <summary>Crosses the roadway (a junction mouth), so cars must give way.</summary>
        public bool Crosswalk;
        /// <summary>Plan-view length in engine units.</summary>
        public float Length;
    }

    /// <summary>Floor and wall queries over district faces, in engine units (X east, Y south, Z down).
    /// Floors are the upward (non-ceiling) floor polygons; walls are the 2D segments of wall faces with their Z span.</summary>
    public sealed class WalkProbe
    {
        struct Floor { public float[] Xs, Ys; public float Z; }
        struct Wall { public float Ax, Ay, Bx, By, Top, Bottom; }
        sealed class Cell { public Floor[] Floors = Array.Empty<Floor>(); public Wall[] Walls = Array.Empty<Wall>(); }

        readonly Func<int, int, IList<MeshFace>> faces;
        readonly int width, height;
        readonly Dictionary<int, Cell> cells = new Dictionary<int, Cell>();

        /// <param name="cellFaces">Faces of a cell, e.g. DistrictMesh.BuildCell.</param>
        public WalkProbe(Func<int, int, IList<MeshFace>> cellFaces, int width, int height) { faces = cellFaces; this.width = width; this.height = height; }

        Cell? Get(int cx, int cy)
        {
            if (cx < 0 || cy < 0 || cx >= width || cy >= height) return null;
            int key = cx + cy * width;
            if (cells.TryGetValue(key, out var c)) return c;
            c = new Cell();
            var fl = new List<Floor>(); var wl = new List<Wall>();
            foreach (var f in faces(cx, cy))
            {
                var v = f.Vertices;
                if (f.Kind == FaceKind.Floor && !f.Ceiling)
                {
                    var xs = new float[v.Length]; var ys = new float[v.Length];
                    for (int i = 0; i < v.Length; i++) { xs[i] = v[i].X; ys[i] = v[i].Y; }
                    fl.Add(new Floor { Xs = xs, Ys = ys, Z = v[0].Z });
                }
                else if (f.Kind == FaceKind.Wall)
                {
                    int j = 1;
                    while (j < v.Length && v[j].X == v[0].X && v[j].Y == v[0].Y) j++;
                    if (j == v.Length) continue;
                    float top = float.MaxValue, bottom = float.MinValue;
                    foreach (var p in v) { top = Math.Min(top, p.Z); bottom = Math.Max(bottom, p.Z); }
                    wl.Add(new Wall { Ax = v[0].X, Ay = v[0].Y, Bx = v[j].X, By = v[j].Y, Top = top, Bottom = bottom });
                }
            }
            c.Floors = fl.ToArray(); c.Walls = wl.ToArray();
            cells[key] = c;
            return c;
        }

        /// <summary>Z of the upward floor under (x, y), NaN when there is none. With <paramref name="near"/> the floor closest
        /// to it, otherwise the street level (largest Z, as DistrictMesh.SupportZ). Points on a polygon edge are ambiguous for
        /// the crossing test, so a miss retries 1 unit off in each diagonal.</summary>
        public float FloorZ(float x, float y, float near = float.NaN)
        {
            float z = FloorAt(x, y, near);
            for (int k = 0; k < 4 && float.IsNaN(z); k++) z = FloorAt(x + (k < 2 ? 1 : -1), y + (k % 2 == 0 ? 1 : -1), near);
            return z;
        }

        float FloorAt(float x, float y, float near)
        {
            var c = Get((int)Math.Floor(x / DistrictLayout.CellSize), (int)Math.Floor(y / DistrictLayout.CellSize));
            if (c == null) return float.NaN;
            float best = float.NaN;
            foreach (var f in c.Floors)
            {
                if (!Inside(f.Xs, f.Ys, x, y)) continue;
                bool better = float.IsNaN(best) || (float.IsNaN(near) ? f.Z > best : Math.Abs(f.Z - near) < Math.Abs(best - near));
                if (better) best = f.Z;
            }
            return best;
        }

        /// <summary>2D distance from (x, y) to the nearest wall that blocks someone standing on floor z (the wall reaches below
        /// head height, 2 m above z, and rises more than 4 units above z). Searches this cell and its 8 neighbours, so results
        /// above about one cell are capped at <paramref name="limit"/>.</summary>
        public float WallDistance(float x, float y, float z, float limit = 64)
        {
            int cx = (int)Math.Floor(x / DistrictLayout.CellSize), cy = (int)Math.Floor(y / DistrictLayout.CellSize);
            float best = limit;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    var c = Get(cx + dx, cy + dy);
                    if (c == null) continue;
                    foreach (var w in c.Walls)
                    {
                        if (w.Bottom < z - 32 || w.Top > z - 4) continue;
                        best = Math.Min(best, SegDist(x, y, w.Ax, w.Ay, w.Bx, w.By));
                    }
                }
            return best;
        }

        static float SegDist(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            float t = len2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / len2)) : 0;
            float ex = ax + t * dx - px, ey = ay + t * dy - py;
            return (float)Math.Sqrt(ex * ex + ey * ey);
        }

        static bool Inside(float[] xs, float[] ys, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = xs.Length - 1; i < xs.Length; j = i++)
                if ((ys[i] > y) != (ys[j] > y) && x <= (xs[j] - xs[i]) * (y - ys[i]) / (ys[j] - ys[i]) + xs[i]) inside = !inside;
            return inside;
        }
    }

    /// <summary>
    /// Undirected pedestrian graph over a TrafficMap (docs/TRAFFIC.md "Pedestrians"). The data has no sidewalk tag: road
    /// blocks have a 256-unit roadway in the middle, pavement floor strips beside it and facades about 192 units out, so the
    /// walk lines sit <see cref="KerbOffset"/> from the cell centre. Per road cell: four corner nodes at (±K, ±K); an open
    /// side links its two corners to the shared boundary nodes, a closed side links its two corners along the kerb, and at a
    /// junction (3+ open sides) the two corners of every open side are linked across the road as a crosswalk. Open ground
    /// (COLLDAT 12) gets a node at each cell centre, linked to open neighbours and to the facing corners of road neighbours.
    /// Validation (when a probe is given): nodes need an upward floor and <see cref="Clearance"/> from walls; edges are
    /// sampled every <see cref="SampleStep"/> and need the same, with the floor within <see cref="StepTolerance"/> of the
    /// straight line between the end heights. Failing nodes/edges are dropped and the rest renumbered.
    /// </summary>
    public sealed class SidewalkGraph
    {
        public const float KerbOffset = 160, Clearance = 16, SampleStep = 8, StepTolerance = 4;

        public List<WalkNode> Nodes { get; } = new List<WalkNode>();
        public List<WalkEdge> Edges { get; } = new List<WalkEdge>();
        readonly List<List<int>> adj = new List<List<int>>();
        public int DroppedNodes { get; private set; }
        public int DroppedEdges { get; private set; }

        /// <summary>Edge indices touching this node.</summary>
        public IReadOnlyList<int> EdgesOf(int node) => adj[node];
        public int Other(int edge, int node) => Edges[edge].A == node ? Edges[edge].B : Edges[edge].A;

        /// <param name="probe">Floor/wall data for validation and heights; null keeps every node at Z = 0 (synthetic tests).</param>
        public static SidewalkGraph Build(TrafficMap map, WalkProbe? probe, bool openGround = true)
        {
            var ids = new Dictionary<long, int>();
            var raw = new List<WalkNode>();
            var rawEdges = new List<WalkEdge>();
            var edgeKeys = new HashSet<long>();
            const float S = DistrictLayout.CellSize, H = S / 2, K = KerbOffset;

            int Node(float x, float y, int cx, int cy)
            {
                long key = (long)Math.Round(y * 2) * 1_000_000L + (long)Math.Round(x * 2);
                if (ids.TryGetValue(key, out int id)) return id;
                ids[key] = raw.Count;
                raw.Add(new WalkNode { X = x, Y = y, CellX = cx, CellY = cy });
                return raw.Count - 1;
            }
            void Link(int a, int b, bool cross)
            {
                if (a == b) return;
                long k = (long)Math.Min(a, b) << 32 | (uint)Math.Max(a, b);
                if (edgeKeys.Add(k)) rawEdges.Add(new WalkEdge { A = a, B = b, Crosswalk = cross });
            }

            // Corner (qx, qy) ∈ {-1, 1}²; side s has corners at ±along its edge.
            for (int cy = 0; cy < map.Height; cy++)
                for (int cx = 0; cx < map.Width; cx++)
                {
                    float ox = cx * S + H, oy = cy * S + H;
                    if (map.IsRoad(cx, cy))
                    {
                        int m = map.Mask(cx, cy), open = 0;
                        for (int s = 0; s < 4; s++) open += m >> s & 1;
                        for (int s = 0; s < 4; s++)
                        {
                            int dx = TrafficMap.Dx[s], dy = TrafficMap.Dy[s];
                            // The two corners of side s: centre + K*(side dir) ± K*(perpendicular).
                            int c1 = Node(ox + K * dx - K * dy, oy + K * dy + K * dx, cx, cy);
                            int c2 = Node(ox + K * dx + K * dy, oy + K * dy - K * dx, cx, cy);
                            if ((m & 1 << s) == 0) { Link(c1, c2, false); continue; }
                            Link(c1, Node(ox + H * dx - K * dy, oy + H * dy + K * dx, cx, cy), false);
                            Link(c2, Node(ox + H * dx + K * dy, oy + H * dy - K * dx, cx, cy), false);
                            if (open >= 3) Link(c1, c2, true);
                        }
                    }
                    else if (openGround && map.Tag(cx, cy) == RoadTag.Open)
                    {
                        int centre = Node(ox, oy, cx, cy);
                        for (int s = 0; s < 4; s++)
                        {
                            int nx = cx + TrafficMap.Dx[s], ny = cy + TrafficMap.Dy[s];
                            if (nx < 0 || ny < 0 || nx >= map.Width || ny >= map.Height) continue;
                            if (map.Tag(nx, ny) == RoadTag.Open) Link(centre, Node(ox + S * TrafficMap.Dx[s], oy + S * TrafficMap.Dy[s], nx, ny), false);
                            else if (map.IsRoad(nx, ny) && (map.Mask(nx, ny) & 1 << ((s + 2) & 3)) == 0)
                            {
                                // The road neighbour's closed side facing us: its two corners.
                                float rx = nx * S + H - K * TrafficMap.Dx[s], ry = ny * S + H - K * TrafficMap.Dy[s];
                                Link(centre, Node(rx - K * TrafficMap.Dy[s], ry + K * TrafficMap.Dx[s], nx, ny), false);
                                Link(centre, Node(rx + K * TrafficMap.Dy[s], ry - K * TrafficMap.Dx[s], nx, ny), false);
                            }
                        }
                    }
                }

            // Validate nodes, then edges, then renumber.
            var keep = new int[raw.Count];
            var g = new SidewalkGraph();
            for (int i = 0; i < raw.Count; i++)
            {
                var n = raw[i];
                if (probe != null)
                {
                    n.Z = probe.FloorZ(n.X, n.Y);
                    if (float.IsNaN(n.Z) || probe.WallDistance(n.X, n.Y, n.Z) < Clearance) { keep[i] = -1; g.DroppedNodes++; continue; }
                }
                keep[i] = g.Nodes.Count;
                g.Nodes.Add(n);
                g.adj.Add(new List<int>());
            }
            foreach (var e in rawEdges)
            {
                int a = keep[e.A], b = keep[e.B];
                if (a < 0 || b < 0 || (probe != null && !EdgeOk(probe, g.Nodes[a], g.Nodes[b]))) { g.DroppedEdges++; continue; }
                var na = g.Nodes[a]; var nb = g.Nodes[b];
                g.adj[a].Add(g.Edges.Count); g.adj[b].Add(g.Edges.Count);
                g.Edges.Add(new WalkEdge { A = a, B = b, Crosswalk = e.Crosswalk, Length = (float)Math.Sqrt((na.X - nb.X) * (na.X - nb.X) + (na.Y - nb.Y) * (na.Y - nb.Y)) });
            }
            return g;
        }

        static bool EdgeOk(WalkProbe p, WalkNode a, WalkNode b)
        {
            float len = (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            int steps = Math.Max(1, (int)Math.Ceiling(len / SampleStep));
            for (int k = 1; k < steps; k++)
            {
                float t = (float)k / steps, x = a.X + (b.X - a.X) * t, y = a.Y + (b.Y - a.Y) * t, z = a.Z + (b.Z - a.Z) * t;
                float f = p.FloorZ(x, y, z);
                if (float.IsNaN(f) || Math.Abs(f - z) > StepTolerance || p.WallDistance(x, y, z) < Clearance) return false;
            }
            return true;
        }

        /// <summary>Connected component id per node (undirected), and each component's size.</summary>
        public int[] Components(out int[] sizes)
        {
            var comp = new int[Nodes.Count];
            for (int i = 0; i < comp.Length; i++) comp[i] = -1;
            var list = new List<int>();
            var stack = new Stack<int>();
            for (int s = 0; s < comp.Length; s++)
            {
                if (comp[s] >= 0) continue;
                int id = list.Count, n = 0;
                comp[s] = id; stack.Push(s);
                while (stack.Count > 0)
                {
                    int v = stack.Pop(); n++;
                    foreach (int e in adj[v]) { int w = Other(e, v); if (comp[w] < 0) { comp[w] = id; stack.Push(w); } }
                }
                list.Add(n);
            }
            sizes = list.ToArray();
            return comp;
        }
    }
}
