using System.Collections.Generic;
using System.Linq;
using Quarantine.Formats;
using Xunit;
using Xunit.Abstractions;

/// <summary>Step 20 roof fill (DistrictMesh.BuildRoofs) against all six real districts.</summary>
public class RoofTests
{
    readonly ITestOutputHelper output;
    public RoofTests(ITestOutputHelper output) => this.output = output;

    static bool Covers(MeshFace f, float x, float y)
    {
        float x0 = f.Vertices.Min(v => v.X), x1 = f.Vertices.Max(v => v.X), y0 = f.Vertices.Min(v => v.Y), y1 = f.Vertices.Max(v => v.Y);
        return x > x0 && x < x1 && y > y0 && y < y1;
    }

    [GameDataFact]
    public void Roofs_cover_enclosed_cells_never_open_road_or_the_outside()
    {
        var g = new GameData(TestData.Dir!);
        var coll = CollDat.Load(TestData.PathOf("COLLDAT.DAT"));
        foreach (var d in g.GetDistricts())
        {
            var mesh = DistrictMesh.Load(g, d);
            var map = mesh.Map;
            var roofs = mesh.BuildRoofs();
            Assert.All(roofs, r => { Assert.True(r.Roof); Assert.Equal(FaceKind.Floor, r.Kind); Assert.False(r.Ceiling); Assert.Equal(4, r.Vertices.Length); });

            // Empty cells (no floors or walls) and which of them connect to the map edge.
            var empty = new bool[map.Width, map.Height];
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    var faces = mesh.BuildCell(x, y);
                    int s = BlkFile.SlotForBlockId(map[x, y].BlockId);
                    var slots = g.GetBlk(d).Slots;
                    empty[x, y] = s < 0 || s >= slots.Length || slots[s].Floors.Length + slots[s].Walls.Length == 0;
                }
            var outside = new bool[map.Width, map.Height];
            var queue = new Queue<(int, int)>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if ((x == 0 || y == 0 || x == map.Width - 1 || y == map.Height - 1) && empty[x, y]) { outside[x, y] = true; queue.Enqueue((x, y)); }
            while (queue.Count > 0)
            {
                var (x, y) = queue.Dequeue();
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                    if (nx >= 0 && ny >= 0 && nx < map.Width && ny < map.Height && empty[nx, ny] && !outside[nx, ny]) { outside[nx, ny] = true; queue.Enqueue((nx, ny)); }
            }
            var roofedCells = new HashSet<(int, int)>(roofs.Select(r => (r.CellX, r.CellY)));
            int enclosed = 0, enclosedRoofed = 0, outsideRoofed = 0;
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    if (!empty[x, y]) continue;
                    if (outside[x, y]) { if (roofedCells.Contains((x, y))) outsideRoofed++; continue; }
                    enclosed++;
                    if (roofedCells.Contains((x, y))) enclosedRoofed++;
                }

            // Open road: no roof may cover a lane node (the middle of a driving lane).
            var page = TrafficMap.CollPage(coll, d.Index);
            var lanes = page == null ? new List<LaneNode>() : LaneGraph.Build(TrafficMap.Classify(map, page)).Nodes.ToList();
            var byCell = roofs.GroupBy(r => (r.CellX, r.CellY)).ToDictionary(x => x.Key, x => x.ToList());
            int laneHits = 0;
            foreach (var n in lanes)
            {
                var key = ((int)(n.X / DistrictLayout.CellSize), (int)(n.Y / DistrictLayout.CellSize));
                if (byCell.TryGetValue(key, out var list) && list.Any(r => Covers(r, n.X, n.Y))) laneHits++;
            }
            output.WriteLine($"{d.Stem}: {roofs.Count} roof faces in {roofedCells.Count} cells; enclosed empty cells {enclosedRoofed}/{enclosed} roofed; " +
                             $"outside empty cells roofed {outsideRoofed}; lane nodes under a roof {laneHits}/{lanes.Count}");
            Assert.Equal(0, outsideRoofed);
            Assert.Equal(0, laneHits);
        }
    }
}
