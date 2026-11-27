using Quarantine.Formats;
using Xunit.Abstractions;

/// <summary>Step 16: the city map (KEMOMAP1-4.ZZZ) and the district → map transform.</summary>
public class MapTests
{
    readonly ITestOutputHelper _out;
    public MapTests(ITestOutputHelper output) { _out = output; }

    static GameData G => new GameData(TestData.Dir!);
    static MapDisplay Exe => MapDisplay.ReadFromExe(File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE")));

    [GameDataFact]
    public void Exe_map_constants_decode()
    {
        var md = Exe;
        Assert.Equal((1, 1, 256, 256), (md.ScaleX, md.ScaleY, md.DivisorX, md.DivisorY));
        Assert.Equal(new[] { (253, 85), (98, 205), (396, 30), (57, 90), (96, 282), (0, 0) }, md.Offsets);
        Assert.Equal(new[] { (230, 236), (224, 230), (236, 242), (242, 248), (248, 254) }, md.Highlight);
        Assert.Equal(new[] { 124, 123, 122, 121, 120, 127, 126, 125 }, md.HeadingIcons);
        Assert.Equal("CURRENT LOCATION", md.CurrentLocation);
    }

    [GameDataFact]
    public void City_map_assembles_640x400_with_one_palette()
    {
        var q = Array.ConvertAll(CityMap.Files, f => Zzz.Load(TestData.PathOf(f)));
        Assert.All(q, z => Assert.Equal(q[3].Palette6, z.Palette6)); // all four ZZZ palettes are identical
        var m = CityMap.Assemble(q);
        Assert.Equal(CityMap.Width * CityMap.Height, m.Pixels.Length);
        Assert.Equal(q[3].Pixels[199 * 320 + 319], m.Pixels[399 * 640 + 639]);
        Assert.Equal(q[1].Pixels[0], m.Pixels[320]);
        Assert.Equal(q[2].Pixels[0], m.Pixels[200 * 640]);
    }

    /// <summary>BAY coordinates are city-wide: local + EXE offset·256. Every bay lands inside its district's grid on a cell
    /// corner, with its district field set, and (they are garages) next to a road.</summary>
    [GameDataFact]
    public void Bays_land_in_their_district_next_to_roads()
    {
        var g = G; var md = Exe; var coll = (CollDat)g.Parse("COLLDAT.DAT");
        for (int d = 0; d < 5; d++)
        {
            var map = g.GetMap(Textures.Districts[d]);
            var tm = TrafficMap.Classify(map, TrafficMap.CollPage(coll, d));
            var bays = ((BayDat)g.Parse($"BAY{d}.DAT")).Records;
            int near = 0;
            foreach (var b in bays)
            {
                Assert.Equal(d, b.District);
                var (lx, ly) = md.BayToLocal(d, b.X, b.Y);
                Assert.Equal(0, lx % 512); Assert.Equal(0, ly % 512);
                int cx = (int)lx / 512, cy = (int)ly / 512;
                Assert.InRange(cx, 0, map.Width - 1); Assert.InRange(cy, 0, map.Height - 1);
                bool n = false;
                for (int a = -1; a <= 1; a++) for (int c = -1; c <= 1; c++) n |= tm.IsRoad(cx + a, cy + c);
                if (n) near++;
            }
            _out.WriteLine($"district {d}: {bays.Count} bays, {near} within one cell of a road");
            Assert.True(near >= bays.Count * 0.4, $"district {d}: only {near}/{bays.Count} bays near a road");
        }
    }

    /// <summary>Re-derives <see cref="MapDisplay.RoadFit"/>: slide each district's road cells over the map and keep the offset where
    /// road cells are most often black and non-road cells least often (a clear single peak, ~0.6-0.86 vs ~0 at the raw EXE offset).</summary>
    [GameDataFact]
    public void RoadFit_is_the_best_road_alignment()
    {
        var g = G; var md = Exe; var coll = (CollDat)g.Parse("COLLDAT.DAT"); var m = CityMap.Load(g);
        for (int d = 0; d < 5; d++)
        {
            var map = g.GetMap(Textures.Districts[d]);
            var tm = TrafficMap.Classify(map, TrafficMap.CollPage(coll, d));
            double Score(int ox, int oy)
            {
                int rb = 0, rn = 0, nb = 0, nn = 0;
                for (int cy = 0; cy < map.Height; cy++)
                    for (int cx = 0; cx < map.Width; cx++)
                    {
                        int px = ox + cx * 2, py = oy + cy * 2;
                        if (px < 0 || py < 0 || px >= CityMap.Width || py >= CityMap.Height) continue;
                        bool black = m.Pixels[py * CityMap.Width + px] == 0;
                        if (tm.IsRoad(cx, cy)) { rn++; if (black) rb++; } else { nn++; if (black) nb++; }
                    }
                return (double)rb / rn - (double)nb / nn;
            }
            var (ex, ey) = md.Offsets[d];
            var best = (x: 0, y: 0, s: double.MinValue);
            for (int dy = -16; dy <= 16; dy++)
                for (int dx = -16; dx <= 16; dx++) { double s = Score(ex + dx, ey + dy); if (s > best.s) best = (dx, dy, s); }
            _out.WriteLine($"district {d}: raw EXE offset score {Score(ex, ey):F3}, best ({best.x},{best.y}) score {best.s:F3}, uniform (4,4) score {Score(ex + 4, ey + 4):F3}");
            Assert.Equal(MapDisplay.RoadFit[d], (best.x, best.y));
            Assert.True(best.s > 0.6, $"district {d}: weak road fit {best.s:F3}");
        }
    }
}
