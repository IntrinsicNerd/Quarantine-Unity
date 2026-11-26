using Quarantine.Formats;
using Xunit.Abstractions;

public class HazardTests
{
    readonly ITestOutputHelper _out;
    public HazardTests(ITestOutputHelper output) { _out = output; }

    [GameDataFact]
    public void Kcity_marker_counts_match_docs()
    {
        var m = MapFile.Load(TestData.PathOf("KCITY.MAP"));
        var n = new int[64];
        foreach (var w in m.Words) n[new MapCell(w).Marker]++;
        Assert.Equal((211, 65, 42), (n[1], n[2], n[3]));
    }

    [GameDataFact]
    public void Exe_hazard_tables_decode()
    {
        var t = HazardTables.ReadFromExe(File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE")));
        for (int d = 0; d < 6; d++) _out.WriteLine($"district {d} guns: {string.Join(",", t.GunBlocks[d])}");
        _out.WriteLine($"mine selectors {string.Join(",", t.MineSelectors)}, callbacks {string.Join(",", t.MineCallbacks.Select(c => "0x" + c.ToString("X")))}");
        _out.WriteLine($"lanes {string.Join(" ", t.Lanes)}");
        var enemy = EncFile.Load(TestData.PathOf("ENEMY.ENC"));
        for (int d = 0; d < 6; d++) _out.WriteLine($"district {d} mine damage {HazardTables.MineDamage(enemy, d)}");

        Assert.Equal(new[] { 29, 30, 31, 32 }, t.GunBlocks[0]);
        Assert.Equal(new[] { 0, 1, 2 }, t.MineSelectors);
        Assert.All(t.MineCallbacks, c => Assert.Equal(0x3C758u, c));
        Assert.Equal(1, t.GunSlot(0, 30));
        Assert.Equal(-1, t.GunSlot(0, 0));
        Assert.Equal((256, 256), t.MinePosition(1, 1, 0));
    }
}
