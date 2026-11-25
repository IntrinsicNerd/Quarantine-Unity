using System.Numerics;
using Quarantine.Formats;
using Xunit.Abstractions;

public class SidewalkTests
{
    readonly ITestOutputHelper output;
    public SidewalkTests(ITestOutputHelper output) { this.output = output; }

    static readonly int[] IdentityPage = Enumerable.Range(0, 128).ToArray();

    /// <summary>A flat floor (Z = 20) over every cell, plus optional walls per cell (cell-local 2D segments).</summary>
    static WalkProbe FlatProbe(int w, int h, Func<int, int, (float, float, float, float)[]>? walls = null) =>
        new WalkProbe((cx, cy) =>
        {
            var o = new Vector3(cx * 512, cy * 512, 0);
            var list = new List<MeshFace>
            {
                new MeshFace { Kind = FaceKind.Floor, Vertices = new[] { o + new Vector3(0, 0, 20), o + new Vector3(0, 512, 20), o + new Vector3(512, 512, 20), o + new Vector3(512, 0, 20) } },
            };
            foreach (var (ax, ay, bx, by) in walls?.Invoke(cx, cy) ?? Array.Empty<(float, float, float, float)>())
                list.Add(new MeshFace { Kind = FaceKind.Wall, Vertices = new[] { o + new Vector3(ax, ay, -44), o + new Vector3(bx, by, -44), o + new Vector3(bx, by, 20), o + new Vector3(ax, ay, 20) } });
            return list;
        }, w, h);

    [Fact]
    public void Straight_road_gives_two_parallel_walkways()
    {
        // Column x = 1 is a N-S road (piece 1) three cells long, between buildings.
        var t = TrafficMap.Classify(new MapFile(3, 3, new ushort[] { 13, 1, 13, 13, 1, 13, 13, 1, 13 }), IdentityPage);
        var g = SidewalkGraph.Build(t, FlatProbe(3, 3));
        Assert.Empty(g.Edges.Where(e => e.Crosswalk));
        var xs = g.Nodes.Select(n => n.X).Distinct().OrderBy(x => x).ToArray();
        Assert.Equal(new[] { 768f - 160, 768f + 160 }, xs);                  // two lines, ±160 from the centre line
        // In the middle cell every edge runs along one of the lines (the map-edge dead ends cap the two lines together).
        var mid = g.Edges.Where(e => g.Nodes[e.A].Y >= 512 && g.Nodes[e.A].Y <= 1024 && g.Nodes[e.B].Y >= 512 && g.Nodes[e.B].Y <= 1024).ToList();
        Assert.Equal(6, mid.Count); // per line: boundary-corner, corner-corner, corner-boundary
        Assert.All(mid, e => Assert.Equal(g.Nodes[e.A].X, g.Nodes[e.B].X));
        Assert.All(g.Nodes, n => Assert.Equal(20f, n.Z));
    }

    [Fact]
    public void Intersection_gives_crosswalks()
    {
        var t = TrafficMap.Classify(new MapFile(3, 3, new ushort[] { 13, 1, 13, 2, 3, 2, 13, 1, 13 }), IdentityPage);
        var g = SidewalkGraph.Build(t, null);
        var cross = g.Edges.Where(e => e.Crosswalk).ToList();
        Assert.Equal(4, cross.Count);
        Assert.All(cross, e => Assert.True(g.Nodes[e.A].CellX == 1 && g.Nodes[e.A].CellY == 1));
        Assert.All(cross, e => Assert.Equal(320f, e.Length));
        g.Components(out var sizes);
        Assert.Single(sizes); // the crosswalks join all four corners
    }

    [Fact]
    public void Walls_drop_close_nodes_and_crossing_edges()
    {
        // A wall along the west pavement line of the middle cell (cell-local x = 96) kills its nodes and the edges through it.
        var t = TrafficMap.Classify(new MapFile(3, 3, new ushort[] { 13, 1, 13, 13, 1, 13, 13, 1, 13 }), IdentityPage);
        var g = SidewalkGraph.Build(t, FlatProbe(3, 3, (cx, cy) => cx == 1 && cy == 1 ? new[] { (100f, 0f, 100f, 512f) } : null));
        Assert.True(g.DroppedNodes > 0);
        var probe = FlatProbe(3, 3, (cx, cy) => cx == 1 && cy == 1 ? new[] { (100f, 0f, 100f, 512f) } : null);
        Assert.All(g.Nodes, n => Assert.True(probe.WallDistance(n.X, n.Y, n.Z) >= SidewalkGraph.Clearance));
        Assert.True(float.IsNaN(probe.FloorZ(-5, -5)));
    }

    [GameDataFact]
    public void Real_districts_build_valid_walkways()
    {
        var g = new GameData(TestData.Dir!);
        var coll = CollDat.Load(TestData.PathOf("COLLDAT.DAT"));
        foreach (var d in Textures.Districts)
        {
            var map = g.GetMap(d);
            var t = TrafficMap.Classify(map, TrafficMap.CollPage(coll, d.Index));
            var mesh = DistrictMesh.Load(g, d);
            var probe = new WalkProbe((x, y) => mesh.BuildCell(x, y), map.Width, map.Height);
            var sw = SidewalkGraph.Build(t, probe);
            if (!t.HasTraffic)
            {
                Assert.Empty(sw.Nodes); // SCITY: no COLLDAT page, so no walkways and no peds (our choice, TRAFFIC.md)
                output.WriteLine($"{d.Stem}: no COLLDAT page, no walkways");
                continue;
            }
            int offFloor = 0, nearWall = 0;
            foreach (var n in sw.Nodes)
            {
                float z = probe.FloorZ(n.X, n.Y);
                if (float.IsNaN(z)) offFloor++;
                if (probe.WallDistance(n.X, n.Y, n.Z) < SidewalkGraph.Clearance) nearWall++;
            }
            sw.Components(out var sizes);
            double share = sizes.Length == 0 ? 0 : (double)sizes.Max() / sw.Nodes.Count;
            int cross = sw.Edges.Count(e => e.Crosswalk);
            output.WriteLine($"{d.Stem}: {sw.Nodes.Count} nodes, {sw.Edges.Count} edges ({cross} crosswalks), dropped {sw.DroppedNodes} nodes / {sw.DroppedEdges} edges, " +
                             $"{sizes.Length} components, largest {share:P1}, components >= 40 nodes cover {(double)sizes.Where(s => s >= 40).Sum() / sw.Nodes.Count:P1}");
            Assert.Equal(0, offFloor);
            Assert.Equal(0, nearWall);
            Assert.True(sw.Nodes.Count > 1000, $"{d.Stem}: only {sw.Nodes.Count} nodes");
            Assert.True(cross > 0);
        }
    }
}
