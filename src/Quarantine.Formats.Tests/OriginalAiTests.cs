using Quarantine.Formats;

public class OriginalAiTests
{
    static readonly int[] IdentityPage = Enumerable.Range(0, 128).ToArray();

    // 7x3: a W-E road (piece 2) along row 1 with a crossroads at x=3, side roads (piece 1) north and south of it.
    static TrafficMap Road() => TrafficMap.Classify(new MapFile(7, 3, new ushort[]
    {
        13, 13, 13, 1, 13, 13, 13,
         2,  2,  2, 3,  2,  2,  2,
        13, 13, 13, 1, 13, 13, 13,
    }), IdentityPage);

    [Fact]
    public void Walk_follows_a_straight_and_turns_at_ends()
    {
        var map = Road();
        Assert.True(OriginalAi.WalkRoad(map, 0, 1, 1, 2, new Random(1), out int x, out int y));
        Assert.Equal((2, 1), (x, y));
        // Starting north on a W-E straight picks east or west, never leaves the road.
        for (int seed = 0; seed < 20; seed++)
        {
            Assert.True(OriginalAi.WalkRoad(map, 1, 1, 0, 1, new Random(seed), out x, out y));
            Assert.True(map.IsRoad(x, y));
        }
        // Into the crossroads from the west: three exits, never straight back.
        var seen = new HashSet<(int, int)>();
        for (int seed = 0; seed < 60; seed++)
        {
            Assert.True(OriginalAi.WalkRoad(map, 2, 1, 1, 2, new Random(seed), out x, out y));
            seen.Add((x, y));
        }
        Assert.Equal(new HashSet<(int, int)> { (3, 0), (4, 1), (3, 2) }, seen);
    }

    [Fact]
    public void Walk_off_road_fails_after_three_steps()
    {
        var map = Road();
        Assert.True(OriginalAi.WalkRoad(map, 0, 0, 1, 2, new Random(0), out _, out _)); // two building cells, then the side road
        Assert.False(OriginalAi.WalkRoad(map, 4, 0, 1, 4, new Random(0), out _, out _)); // leaves the map
        var blank = TrafficMap.Classify(new MapFile(8, 1, new ushort[] { 0, 0, 0, 0, 0, 0, 0, 0 }), IdentityPage);
        Assert.True(OriginalAi.WalkRoad(blank, 0, 0, 1, 4, new Random(0), out _, out _));
        Assert.False(OriginalAi.WalkRoad(blank, 0, 0, 1, 5, new Random(0), out _, out _)); // a 5th class-0 cell ends it
        // Plazas and buildings (12-15, 17) are crossed; class 16 ends the walk.
        var plaza = TrafficMap.Classify(new MapFile(5, 1, new ushort[] { 12, 13, 14, 16, 12 }), IdentityPage);
        Assert.True(OriginalAi.WalkRoad(plaza, 0, 0, 1, 3, new Random(0), out int px, out _));
        Assert.Equal(3, px);
        Assert.False(OriginalAi.WalkRoad(plaza, 0, 0, 1, 4, new Random(0), out _, out _));
    }

    [Fact]
    public void Retire_and_spawn_classes()
    {
        Assert.False(OriginalAi.Retire(5, -5));
        Assert.True(OriginalAi.Retire(6, 0));
        Assert.True(OriginalAi.Retire(0, -6));
        Assert.True(OriginalAi.CarsMaySpawn(1) && OriginalAi.CarsMaySpawn(3) && !OriginalAi.CarsMaySpawn(2) && !OriginalAi.CarsMaySpawn(0));
        Assert.True(OriginalAi.PedsMaySpawn(2) && OriginalAi.PedsMaySpawn(3) && !OriginalAi.PedsMaySpawn(1));
        Assert.Equal(OriginalAi.PedKind.Armed, OriginalAi.RollPed(1, 2)); // PCITY has no walkers
        Assert.Equal(OriginalAi.PedKind.Walker, OriginalAi.RollPed(1, 0));
        Assert.Equal("L", OriginalAi.PedSeries(3));
    }

    [GameDataFact]
    public void Enemy_tables_match_the_decoded_values()
    {
        var t = EnemyTables.Load(TestData.PathOf("ENEMY.ENC"));
        Assert.Equal(8, t.VehicleType(0, 0));                       // CITY kind 0 = CAB1SPR
        Assert.Equal("CAB1SPR", OriginalAi.TypeBanks[t.VehicleType(0, 0)]);
        Assert.Equal(EnemyTables.NoType, t.VehicleType(2, 6));      // PCITY has 6 kinds
        Assert.Equal(EnemyTables.Placement.Never, t.Where(0, 6));    // CITY's blimp never spawns as traffic
        var cab = t.Stats(0, 0, 0);
        Assert.Equal((20, 18, 1, 8), (cab.Hp, cab.Cruise, cab.Accel, cab.Decel));
        int cursor = 5;
        Assert.Equal(0, t.NextKind(0, ref cursor, onRoad: true));   // skips kind 6 (placement 0)
        int pc = 2;
        Assert.Equal(0, t.NextKind(2, ref pc, onRoad: true));        // PCITY kinds 3, 4 are off-road only, 5 and 6 never
        Assert.Equal(3, t.NextKind(2, ref pc, onRoad: false));
    }
}
