using System.Numerics;
using Quarantine.Formats;
using Xunit.Abstractions;

public class LayoutTests
{
    readonly ITestOutputHelper _out;
    public LayoutTests(ITestOutputHelper output) { _out = output; }

    static void Near(Vector3 expected, Vector3 actual, float eps = 1e-4f) =>
        Assert.True(Vector3.Distance(expected, actual) <= eps, $"expected {expected}, got {actual}");

    // ---------- synthetic ----------

    [Fact]
    public void Cell_origin_and_spawn()
    {
        Assert.Equal(new Vector3(69120, 9728, 0), DistrictLayout.CellOrigin(135, 19));
        var s = DistrictLayout.NewGameSpawn;
        Assert.Equal(DistrictLayout.CellOrigin(s.CellX, s.CellY) + new Vector3(256, 256, 0), s.Position);
        Assert.Equal(new Vector3(69376, 9984, 0), s.Position);
        Assert.Equal("KCITY", Textures.Districts[s.District].Stem);
        Assert.Equal(1440, s.Heading); // quarter turn
    }

    [Fact]
    public void Floor_height_formula()
    {
        Assert.Equal(20, DistrictLayout.FloorZ(0));
        Assert.Equal(-108, DistrictLayout.FloorZ(-32)); // upper deck east of spawn (RESEARCH §3)
        Assert.Equal(new FloorRecord(new byte[] { 0, 0, 0, unchecked((byte)-32), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }).Z, DistrictLayout.FloorZ(-32));
    }

    [Fact]
    public void Engine_to_unity_is_a_rotation_of_handedness_not_a_mirror()
    {
        Vector3 east = new(1, 0, 0), south = new(0, 1, 0), up = new(0, 0, -1);
        Near(Vector3.UnitX, DistrictLayout.EngineToUnity(east));
        Near(Vector3.UnitZ, DistrictLayout.EngineToUnity(-south)); // north
        Near(Vector3.UnitY, DistrictLayout.EngineToUnity(up));
        // Engine is right-handed: east x south = down (+Z).
        Near(new Vector3(0, 0, 1), Vector3.Cross(east, south));
        // The axis map has determinant -1 (RH -> LH), so the arithmetic cross flips sign: exactly the handedness change,
        // with east/north/up landing on Unity's east/north/up. A mirror would instead swap one of those directions.
        var e = DistrictLayout.EngineToUnity(east); var n = DistrictLayout.EngineToUnity(-south); var u = DistrictLayout.EngineToUnity(up);
        Near(-u, Vector3.Cross(e, n));
        // Round trip.
        var p = new Vector3(123, -456, 789);
        Near(p, DistrictLayout.UnityToEngine(DistrictLayout.EngineToUnity(p)));
    }

    [Fact]
    public void Unity_fan_faces_the_converted_normal()
    {
        // An up-facing engine quad wound per MeshFace's rule (cross along Normal).
        var f = new[] { new Vector3(0, 0, 20), new Vector3(0, 512, 20), new Vector3(512, 512, 20), new Vector3(512, 0, 20) };
        var normal = new Vector3(0, 0, -1);
        Assert.True(Vector3.Dot(DistrictMesh.AreaNormal(f), normal) > 0);
        var u = f.Select(DistrictLayout.EngineToUnity).ToArray();
        var tri = DistrictLayout.UnityFan(4);
        Assert.Equal(new[] { 0, 2, 1, 0, 3, 2 }, tri);
        for (int t = 0; t < tri.Length; t += 3)
        {
            // Unity: clockwise front, front normal = Cross(b-a, c-a).
            var c = Vector3.Cross(u[tri[t + 1]] - u[tri[t]], u[tri[t + 2]] - u[tri[t]]);
            Assert.True(Vector3.Dot(c, DistrictLayout.EngineToUnity(normal)) > 0);
        }
    }

    [Fact]
    public void Heading_conversion()
    {
        Assert.Equal(90f, DistrictLayout.HeadingToUnityYaw(DistrictLayout.DegreesToHeading(90)), 3); // east
        Assert.Equal(180f, DistrictLayout.HeadingToUnityYaw(0), 3);   // engine 0 = +Y = south
        Assert.Equal(0f, DistrictLayout.HeadingToUnityYaw(2880), 3);  // north
        Assert.Equal(270f, DistrictLayout.HeadingToUnityYaw(4320), 3); // west
        Near(new Vector3(1, 0, 0), DistrictLayout.HeadingForward(1440), 1e-5f);
        for (int h = 0; h < 5760; h += 97)
        {
            double yaw = DistrictLayout.HeadingToUnityYaw(h) * Math.PI / 180;
            Near(new Vector3((float)Math.Sin(yaw), 0, (float)Math.Cos(yaw)), DistrictLayout.EngineToUnity(DistrictLayout.HeadingForward(h)), 1e-4f);
        }
    }

    // ---------- real data ----------

    static GameData Game() => new GameData(TestData.Dir!);

    static bool InCell(MeshFace f, Vector3 p) =>
        p.X >= f.CellX * 512 && p.X <= f.CellX * 512 + 512 && p.Y >= f.CellY * 512 && p.Y <= f.CellY * 512 + 512;

    [GameDataFact]
    public void Every_district_builds()
    {
        var g = Game();
        foreach (var d in Textures.Districts)
        {
            var m = DistrictMesh.Load(g, d);
            var faces = m.BuildDistrict();
            int floors = faces.Count(f => f.Kind == FaceKind.Floor), walls = faces.Count(f => f.Kind == FaceKind.Wall),
                placements = faces.Count(f => f.Kind == FaceKind.Placement);
            var unresolved = faces.Where(f => !f.Resolved).GroupBy(f => f.Kind).Select(k => $"{k.Key}:{k.Count()}");
            var noBsp = new DistrictMesh(d, g.GetBlk(d), g.GetMap(d), g.GetTextureFlags(d),
                d.Banks.Select(b => (SprFile?)g.GetSprite(b)).ToArray()).BuildDistrict().Count;
            _out.WriteLine($"{d.Stem}: {faces.Count} faces = {floors} floors ({faces.Count(f => f.Ceiling)} ceilings), {walls} walls " +
                $"({faces.Count(f => f.DoubleSided)} double-sided, {faces.Count(f => f.Transparent && f.Kind == FaceKind.Wall)} transparent), " +
                $"{placements} placements; unresolved [{string.Join(", ", unresolved)}]; BSP-hidden {noBsp - faces.Count}");
            Assert.True(faces.Count > 0);
            // Winding invariant on every face with area. JCITY has 3 zero-area floors (all four vertices on one line), which the JS also emits.
            var flat = faces.Where(f => f.Kind != FaceKind.Placement && DistrictMesh.AreaNormal(f.Vertices).Length() == 0).ToList();
            foreach (var f in flat) _out.WriteLine($"  zero-area {d.Stem} {f.Kind} cell {f.CellX},{f.CellY} slot {f.Slot} rec {f.Record}: {string.Join(" ", f.Vertices)}");
            Assert.Equal(d.Stem == "JCITY" ? 3 : 0, flat.Count);
            foreach (var f in faces.Where(f => f.Kind != FaceKind.Placement).Except(flat))
                Assert.True(Vector3.Dot(DistrictMesh.AreaNormal(f.Vertices), f.Normal) > 0, $"{d.Stem} {f.Kind} cell {f.CellX},{f.CellY} rec {f.Record}");
        }
    }

    [GameDataFact]
    public void Floors_and_walls_stay_in_their_cell()
    {
        var g = Game();
        foreach (var d in Textures.Districts)
        {
            var faces = DistrictMesh.Load(g, d).BuildDistrict();
            var floors = faces.Where(f => f.Kind == FaceKind.Floor).ToList();
            var walls = faces.Where(f => f.Kind == FaceKind.Wall).ToList();
            var badFloors = floors.Where(f => !f.Vertices.All(v => InCell(f, v))).ToList();
            var badWalls = walls.Where(f => !f.Vertices.All(v => InCell(f, v))).ToList();
            var badPlace = faces.Where(f => f.Kind == FaceKind.Placement && !InCell(f, f.Center)).ToList();
            _out.WriteLine($"{d.Stem}: floors outside cell {badFloors.Count}/{floors.Count} (slots {Slots(badFloors)}), " +
                $"walls {badWalls.Count}/{walls.Count} (slots {Slots(badWalls)}), placements {badPlace.Count}");
            Assert.Empty(badFloors); Assert.Empty(badWalls); Assert.Empty(badPlace); // all six districts: none overhang
        }
        static string Slots(List<MeshFace> l) => string.Join(",", l.Select(f => f.Slot).Distinct().OrderBy(s => s).Take(12));
    }

    [GameDataFact]
    public void Spawn_cab_sits_on_a_floor()
    {
        var g = Game();
        var s = DistrictLayout.NewGameSpawn;
        var d = Textures.Districts[s.District];
        var m = DistrictMesh.Load(g, d);
        var floors = m.BuildCell(s.CellX, s.CellY).Where(f => f.Kind == FaceKind.Floor && !f.Ceiling).ToList();
        var under = floors.Where(f => Contains(f.Vertices, s.Position)).ToList();
        foreach (var f in floors) _out.WriteLine($"floor rec {f.Record} z {f.Vertices[0].Z} contains spawn {Contains(f.Vertices, s.Position)}");
        Assert.Contains(under, f => Math.Abs(f.Vertices[0].Z - (s.Position.Z + DistrictLayout.CabRideHeight)) <= 4);
    }

    [GameDataFact]
    public void SupportZ_finds_the_spawn_floor_and_is_zero_off_map()
    {
        var s = DistrictLayout.NewGameSpawn;
        var m = DistrictMesh.Load(Game(), Textures.Districts[s.District]);
        Assert.Equal(s.Position.Z + DistrictLayout.CabRideHeight, m.SupportZ(s.Position.X, s.Position.Y), 3);
        Assert.Equal(0f, m.SupportZ(-1000, -1000));
    }

    static bool Contains(Vector3[] poly, Vector3 p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
        return inside;
    }

    [GameDataFact]
    public void Floor_edges_continue_into_neighbour_cells()
    {
        var g = Game();
        int total = 0, matched = 0;
        foreach (var d in Textures.Districts)
        {
            var faces = DistrictMesh.Load(g, d).BuildDistrict().Where(f => f.Kind == FaceKind.Floor && !f.Ceiling);
            // Edges lying on a cell boundary, keyed by (vertical?, line coordinate, Z).
            var edges = new Dictionary<(bool, float, float), List<(float lo, float hi, int cell)>>();
            var mine = new List<((bool, float, float) key, float lo, float hi, int cell)>();
            foreach (var f in faces)
            {
                int cell = f.CellY * 100000 + f.CellX;
                for (int i = 0; i < f.Vertices.Length; i++)
                {
                    var a = f.Vertices[i]; var b = f.Vertices[(i + 1) % f.Vertices.Length];
                    (bool, float, float) key; float lo, hi;
                    if (a.X == b.X && a.X % 512 == 0) { key = (true, a.X, a.Z); lo = Math.Min(a.Y, b.Y); hi = Math.Max(a.Y, b.Y); }
                    else if (a.Y == b.Y && a.Y % 512 == 0) { key = (false, a.Y, a.Z); lo = Math.Min(a.X, b.X); hi = Math.Max(a.X, b.X); }
                    else continue;
                    if (hi <= lo) continue;
                    if (!edges.TryGetValue(key, out var list)) edges[key] = list = new();
                    list.Add((lo, hi, cell));
                    mine.Add((key, lo, hi, cell));
                }
            }
            int t = 0, ok = 0;
            foreach (var e in mine)
            {
                t++;
                if (edges[e.key].Any(o => o.cell != e.cell && o.lo < e.hi && o.hi > e.lo)) ok++;
            }
            _out.WriteLine($"{d.Stem}: boundary floor edges {t}, continued in neighbour at same Z {ok} ({100.0 * ok / Math.Max(1, t):F1}%)");
            total += t; matched += ok;
        }
        double ratio = (double)matched / total;
        _out.WriteLine($"ALL: {matched}/{total} = {100 * ratio:F1}%");
        Assert.True(ratio > 0.5, $"continuity {ratio:P1}");
    }
}
