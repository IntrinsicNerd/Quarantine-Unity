using Quarantine.Formats;
using Xunit.Abstractions;

public class TrafficTests
{
    readonly ITestOutputHelper output;
    public TrafficTests(ITestOutputHelper output) { this.output = output; }

    // Block id = COLLDAT piece in this fake page, so the map words are the pieces.
    static readonly int[] IdentityPage = Enumerable.Range(0, 128).ToArray();

    static TrafficMap Plus() => TrafficMap.Classify(new MapFile(3, 3, new ushort[] { 13, 1, 13, 2, 3, 2, 13, 1, 13 }), IdentityPage);

    [Fact]
    public void Plus_crossing_classifies_and_builds()
    {
        var t = Plus();
        Assert.Equal(RoadTag.Intersection, t.Tag(1, 1));
        Assert.Equal(15, t.Mask(1, 1));
        Assert.Equal(TrafficMap.S, t.Mask(1, 0));
        Assert.Equal(TrafficMap.W, t.Mask(2, 1));
        Assert.Equal(RoadTag.Building, t.Tag(0, 0));

        var g = LaneGraph.Build(t);
        Assert.Equal(8, g.Nodes.Count);              // 4 shared boundaries x 2 directions
        Assert.Equal(12 + 4, g.Edges.Count);         // 4 entries x 3 exits at the centre + 1 U-turn per arm
        Assert.All(g.Edges.Where(e => e.Turn == TurnKind.UTurn), e => Assert.NotEqual((1, 1), (e.CellX, e.CellY)));
        Assert.Equal(4, g.Edges.Count(e => e.Turn == TurnKind.UTurn));
        Assert.Equal(4, g.Edges.Count(e => e.Turn == TurnKind.Right));
        Assert.Equal(4, g.Edges.Count(e => e.Turn == TurnKind.Left));
        Assert.All(Enumerable.Range(0, g.Nodes.Count), n => Assert.NotEmpty(g.OutEdges(n)));

        // Right-hand traffic: N(-Y) keeps right at +X, E keeps +Y (south), S keeps -X, W keeps -Y.
        LaneNode Leaving(LaneGraph lg, int h) => lg.Nodes.Single(n => n.CellX == 1 && n.CellY == 1 && n.Heading == h);
        Assert.Equal((868f, 512f), (Leaving(g, 0).X, Leaving(g, 0).Y));
        Assert.Equal((1024f, 868f), (Leaving(g, 1).X, Leaving(g, 1).Y));
        Assert.Equal((668f, 1024f), (Leaving(g, 2).X, Leaving(g, 2).Y));
        Assert.Equal((512f, 668f), (Leaving(g, 3).X, Leaving(g, 3).Y));

        var lh = LaneGraph.Build(t, leftHand: true, groundZ: (x, y) => 7);
        Assert.Equal((668f, 512f), (Leaving(lh, 0).X, Leaving(lh, 0).Y));
        Assert.Equal((1024f, 668f), (Leaving(lh, 1).X, Leaving(lh, 1).Y));
        Assert.All(lh.Nodes, n => Assert.Equal(7f, n.Z));

        // Right turns are tighter than left turns under right-hand traffic.
        Assert.True(g.Edges.First(e => e.Turn == TurnKind.Right).Length < g.Edges.First(e => e.Turn == TurnKind.Left).Length);
        Assert.Equal(512f, g.Edges.First(e => e.Turn == TurnKind.Straight).Length);
    }

    [Fact]
    public void Override_cuts_a_link_both_ways()
    {
        var ov = new Dictionary<int, RoadOverride> { [1] = new RoadOverride(RoadTag.Building) };
        var t = TrafficMap.Classify(new MapFile(3, 3, new ushort[] { 13, 1, 13, 2, 3, 2, 13, 1, 13 }), IdentityPage, ov);
        Assert.Equal(TrafficMap.E | TrafficMap.W, t.Mask(1, 1));
        Assert.Equal(2 + 2, LaneGraph.Build(t).Edges.Count); // centre straights both ways + 2 dead-end U-turns
    }

    [Fact]
    public void No_coll_page_means_no_traffic()
    {
        var t = TrafficMap.Classify(new MapFile(3, 3, new ushort[9]), null);
        Assert.False(t.HasTraffic);
        Assert.Empty(LaneGraph.Build(t).Nodes);
    }

    [GameDataFact]
    public void Real_districts_build_connected_lane_graphs()
    {
        var g = new GameData(TestData.Dir!);
        var coll = CollDat.Load(TestData.PathOf("COLLDAT.DAT"));
        var pieceMask = new Dictionary<int, Dictionary<int, int>>();
        foreach (var d in Textures.Districts)
        {
            var map = g.GetMap(d);
            var page = TrafficMap.CollPage(coll, d.Index);
            var t = TrafficMap.Classify(map, page);
            var lg = LaneGraph.Build(t);
            if (page == null)
            {
                Assert.False(t.HasTraffic);
                Assert.Empty(lg.Nodes);
                output.WriteLine($"{d.Stem}: no COLLDAT page, no traffic");
                continue;
            }

            int straight = 0, straightSide = 0, straightBroken = 0;
            for (int y = 0; y < t.Height; y++)
                for (int x = 0; x < t.Width; x++)
                {
                    int p = t.Pieces[x + y * t.Width], m = t.Mask(x, y);
                    if (p >= 4 && p <= 11)
                    {
                        if (!pieceMask.TryGetValue(p, out var c)) pieceMask[p] = c = new Dictionary<int, int>();
                        c[m] = c.TryGetValue(m, out int k) ? k + 1 : 1;
                    }
                    if (p == 1 || p == 2)
                    {
                        straight++;
                        int axis = p == 1 ? TrafficMap.N | TrafficMap.S : TrafficMap.E | TrafficMap.W, raw = 0;
                        for (int s = 0; s < 4; s++) if (t.IsRoad(x + TrafficMap.Dx[s], y + TrafficMap.Dy[s])) raw |= 1 << s;
                        if ((raw & ~axis) != 0) straightSide++;  // road beside it across its axis (parallel road)
                        if ((m & axis) != axis) straightBroken++; // an along-axis side does not link (dead end or the next cell refuses)
                    }
                }

            var inDeg = new int[lg.Nodes.Count];
            foreach (var e in lg.Edges) inDeg[e.To]++;
            Assert.All(Enumerable.Range(0, lg.Nodes.Count), n => Assert.NotEmpty(lg.OutEdges(n)));
            Assert.All(inDeg, k => Assert.True(k > 0));
            Assert.All(lg.Edges, e => Assert.True(t.IsRoad(e.CellX, e.CellY)));
            Assert.All(lg.Nodes, n => Assert.True(t.IsRoad(n.CellX, n.CellY) && t.IsRoad(n.CellX + TrafficMap.Dx[n.Heading], n.CellY + TrafficMap.Dy[n.Heading])));

            double share = (double)LargestScc(lg) / lg.Nodes.Count;
            output.WriteLine($"{d.Stem}: {lg.Nodes.Count} nodes, {lg.Edges.Count} edges, largest SCC {share:P2}; straights {straight}: road across axis {straightSide}, axis broken {straightBroken}");
            // Observed islands are real: PCITY's street networks meet only across parkland (COLLDAT 14, not road); JCITY has two
            // road islands (top-left estate, east strip) separated by open ground. Floors sit just under the observed shares.
            Assert.True(share >= (d.Stem == "PCITY" ? 0.60 : d.Stem == "JCITY" ? 0.85 : 0.90), $"{d.Stem} largest SCC only {share:P1}");
        }
        foreach (var p in pieceMask.OrderBy(kv => kv.Key))
        {
            int total = p.Value.Values.Sum();
            output.WriteLine($"piece {p.Key}: " + string.Join(", ", p.Value.OrderByDescending(kv => kv.Value).Take(3).Select(kv => $"{MaskName(kv.Key)} {100.0 * kv.Value / total:F0}%")) + $" (n={total})");
        }
    }

    static string MaskName(int m) => m == 0 ? "-" : string.Concat("NESW".Where((c, i) => (m & 1 << i) != 0));

    /// <summary>Kosaraju, iterative (graphs have tens of thousands of nodes).</summary>
    static int LargestScc(LaneGraph g)
    {
        int n = g.Nodes.Count;
        var rev = new List<int>[n];
        for (int i = 0; i < n; i++) rev[i] = new List<int>();
        foreach (var e in g.Edges) rev[e.To].Add(e.From);
        var order = new List<int>(n);
        var seen = new bool[n];
        for (int s = 0; s < n; s++)
        {
            if (seen[s]) continue;
            var stack = new Stack<(int node, int next)>();
            stack.Push((s, 0)); seen[s] = true;
            while (stack.Count > 0)
            {
                var (v, i) = stack.Pop();
                var outs = g.OutEdges(v);
                if (i < outs.Count)
                {
                    stack.Push((v, i + 1));
                    int w = g.Edges[outs[i]].To;
                    if (!seen[w]) { seen[w] = true; stack.Push((w, 0)); }
                }
                else order.Add(v);
            }
        }
        var comp = new bool[n];
        int best = 0;
        for (int k = n - 1; k >= 0; k--)
        {
            if (comp[order[k]]) continue;
            int size = 0;
            var st = new Stack<int>();
            st.Push(order[k]); comp[order[k]] = true;
            while (st.Count > 0)
            {
                int v = st.Pop(); size++;
                foreach (int w in rev[v]) if (!comp[w]) { comp[w] = true; st.Push(w); }
            }
            best = Math.Max(best, size);
        }
        return best;
    }
}
