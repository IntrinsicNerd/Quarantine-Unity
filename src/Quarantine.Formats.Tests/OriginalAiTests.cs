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
        Assert.Equal(12, t.Mass(8));                                  // CAB1SPR: word 2 of type 8 (side-hit damage)
        int cursor = 5;
        Assert.Equal(0, t.NextKind(0, ref cursor, onRoad: true));   // skips kind 6 (placement 0)
        int pc = 2;
        Assert.Equal(0, t.NextKind(2, ref pc, onRoad: true));        // PCITY kinds 3, 4 are off-road only, 5 and 6 never
        Assert.Equal(3, t.NextKind(2, ref pc, onRoad: false));
    }
    [GameDataFact]
    public void Enemy_weapons_and_damage_match_the_decoded_values()
    {
        var t = EnemyTables.Load(TestData.PathOf("ENEMY.ENC"));
        int Kind(int d, string bank) { for (int k = 0; k < EnemyTables.Kinds; k++) { int vt = t.VehicleType(d, k); if (vt != EnemyTables.NoType && OriginalAi.TypeBanks[vt] == bank) return k; } return -1; }
        // CITY CAB1SPR: only variant 2 carries a rear rocket.
        int cab = Kind(0, "CAB1SPR");
        Assert.Equal((OriginalAi.FrontGun.None, OriginalAi.RearWeapon.None), t.Weapons(0, cab, 0));
        Assert.Equal((OriginalAi.FrontGun.None, OriginalAi.RearWeapon.Rocket), t.Weapons(0, cab, 2));
        // WCITY CUBVSPR: volley + mine on every variant.
        int cub = Kind(4, "CUBVSPR1");
        for (int v = 0; v < 4; v++) Assert.Equal((OriginalAi.FrontGun.Volley, OriginalAi.RearWeapon.Mine), t.Weapons(4, cub, v));
        // JCITY MAKOCAM: homing missiles on variants 2-3.
        Assert.Equal(OriginalAi.FrontGun.Homing, t.Weapons(3, Kind(3, "MAKOCAM"), 3).Front);
        Assert.Equal((9, 40, 80), (t.Damage(0, EnemyTables.BulletDamage), t.Damage(0, EnemyTables.ExplosionDamage), t.Damage(0, EnemyTables.MissileDamage)));
        Assert.Equal(45, t.Damage(4, EnemyTables.MissileDamage));
        Assert.Equal(0, t.Damage(2, EnemyTables.DroppedMineDamage));
    }

    [Fact]
    public void Attack_modes_and_fire_zones()
    {
        Assert.Equal(OriginalAi.Attack.RamAndMine, OriginalAi.AttackFor(18));  // YZBKSPR
        Assert.Equal(OriginalAi.Attack.RivalCab, OriginalAi.AttackFor(8));     // CAB1SPR
        Assert.Equal(OriginalAi.Attack.Opportunist, OriginalAi.AttackFor(5));  // MAKOCAM
        var op = OriginalAi.Attack.Opportunist;
        Assert.Equal(OriginalAi.Shot.Front, OriginalAi.Decide(op, 10, 1, 2, out _));   // head-on at 20 m
        Assert.Equal(OriginalAi.Shot.Front, OriginalAi.Decide(op, -10, 1, 0, out _));  // tailing at 20 m
        Assert.Equal(OriginalAi.Shot.None, OriginalAi.Decide(op, 10, 3, 2, out _));    // not lined up
        Assert.Equal(OriginalAi.Shot.None, OriginalAi.Decide(op, 30, 0, 2, out _));    // too far
        Assert.Equal(OriginalAi.Shot.Rear, OriginalAi.Decide(op, 5, 4, 0, out _));     // driving ahead of the cab
        Assert.Equal(OriginalAi.Shot.None, OriginalAi.Decide(op, 10, 0, 1, out _));    // crossing
        var ram = OriginalAi.Attack.RamAndMine;
        Assert.Equal(OriginalAi.Shot.None, OriginalAi.Decide(ram, -20, 2, 0, out bool flat)); Assert.True(flat);
        Assert.Equal(OriginalAi.Shot.Rear, OriginalAi.Decide(ram, 40, 2, 0, out flat)); Assert.True(flat);
        Assert.Equal(OriginalAi.Shot.None, OriginalAi.Decide(OriginalAi.Attack.RivalCab, 10, 0, 2, out flat)); Assert.False(flat);
    }
    [GameDataFact]
    public void Marker_tables_match_the_exe()
    {
        var exe = System.IO.File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        int Word(int ds) => (short)(exe[0x7D600 + ds] | exe[0x7D600 + ds + 1] << 8);
        // DS:60B4 column list, terminated by 99.
        for (int i = 0; i < OriginalAi.MarkerScanColumns.Length; i++) Assert.Equal(OriginalAi.MarkerScanColumns[i], Word(0x60B4 + 2 * i));
        Assert.Equal(99, Word(0x60B4 + 2 * OriginalAi.MarkerScanColumns.Length));
        // DS:6064: 4 headings (0 = +y, 90 = +x, 180 = -y, 270 = -x) x 5 columns of (dx, dy).
        var fwd = new[] { (0, 1), (1, 0), (0, -1), (-1, 0) };
        for (int q = 0; q < 4; q++)
            for (int c = 0; c < 5; c++)
                Assert.Equal((Word(0x6064 + q * 20 + c * 4), Word(0x6066 + q * 20 + c * 4)), OriginalAi.MarkerScanOffset(fwd[q].Item1, fwd[q].Item2, c));
        for (int d = 0; d < 5; d++)
        {
            Assert.Equal(OriginalAi.ParkedKind[d], Word(0x42C6 + 2 * d));
            Assert.Equal(OriginalAi.StoppedKinds[d][0], Word(0x42D0 + 4 * d));
            Assert.Equal(OriginalAi.StoppedKinds[d][1], Word(0x42D2 + 4 * d));
            Assert.Equal(OriginalAi.FlyerKind[d], Word(0xB4EC + 2 * d));
        }
        Assert.Equal(OriginalAi.MarkerActor.ParkedCar, OriginalAi.MarkerKind(34));
        Assert.Equal(OriginalAi.MarkerActor.None, OriginalAi.MarkerKind(47));
        Assert.Equal(OriginalAi.MarkerActor.Other, OriginalAi.MarkerKind(54));
        Assert.Equal(OriginalAi.MarkerActor.Fare, OriginalAi.MarkerKind(60));
        Assert.Equal(OriginalAi.MarkerActor.Fare, OriginalAi.MarkerKind(63));
    }
    [GameDataFact]
    public void Ped_combat_tables_match_the_exe()
    {
        var exe = System.IO.File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        int Word(int ds) => (short)(exe[0x7D600 + ds] | exe[0x7D600 + ds + 1] << 8);
        for (int i = 0; i < 12; i++) Assert.Equal(OriginalAi.ShootSequence[i], Word(0x5890 + 4 * i));
        Assert.Equal(99, Word(0x5890 + 48));
        for (int i = 0; i < 12; i++) Assert.Equal(OriginalAi.GrenadeSequence[i], Word(0x594C + 4 * i));
        Assert.Equal(99, Word(0x594C + 48));
    }

    [Fact]
    public void Thug_attacks()
    {
        Assert.Equal(OriginalAi.PedAttack.Grenade, OriginalAi.ThugDecide(8, 2, 2, 0));  // ahead, facing the cab
        Assert.Equal(OriginalAi.PedAttack.Shoot, OriginalAi.ThugDecide(8, 2, 2, 1));
        Assert.Equal(OriginalAi.PedAttack.None, OriginalAi.ThugDecide(8, 2, 2, 5));
        Assert.Equal(OriginalAi.PedAttack.Shoot, OriginalAi.ThugDecide(-8, 2, 2, 5));  // behind
        Assert.Equal(OriginalAi.PedAttack.None, OriginalAi.ThugDecide(20, 0, 2, 0));   // too far
        Assert.Equal(OriginalAi.PedAttack.None, OriginalAi.ThugDecide(8, 6, 2, 0));    // too far across
        Assert.Equal(OriginalAi.PedAttack.None, OriginalAi.ThugDecide(8, 0, 0, 0));    // same way
        Assert.Equal((12, 32), OriginalAi.GrenadeThrow(true, 0, 0));
        Assert.Equal((5, 63), OriginalAi.GrenadeThrow(false, 1, 15));
        Assert.Equal(OriginalAi.MarkerActor.Gunner, OriginalAi.MarkerKind(36));
        Assert.Equal(OriginalAi.MarkerActor.Dropper, OriginalAi.MarkerKind(40));
    }
    [GameDataFact]
    public void Marker_hazard_tables_match_the_exe()
    {
        var exe = System.IO.File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        int Word(int ds) => (short)(exe[0x7D600 + ds] | exe[0x7D600 + ds + 1] << 8);
        void Table(int[] t, int ds) { for (int i = 0; i < t.Length; i++) Assert.Equal(t[i], Word(ds + 2 * i)); Assert.Equal(99, Word(ds + 2 * t.Length)); }
        Table(OriginalAi.PopupRise, 0x5838);
        Table(OriginalAi.PopupFire, 0x5842);
        Table(OriginalAi.PopupHold, 0x5858);
        Table(OriginalAi.PopupLower, 0x587A);
        // Marker table (12 bytes per marker from DS:5D64): selector word at +4.
        Assert.Equal(0, Word(0x5D68 + 12 * 50));
        Assert.Equal(1, Word(0x5D68 + 12 * 53));
        Assert.False(OriginalAi.BomberDropsBombs(50));
        Assert.True(OriginalAi.BomberDropsBombs(53));
        Assert.Equal(OriginalAi.MarkerActor.PopupTurret, OriginalAi.MarkerKind(41));
        Assert.Equal(OriginalAi.MarkerActor.Bomber, OriginalAi.MarkerKind(53));
        Assert.True(SprFile.Load(TestData.PathOf("EMISSILE.SPR")).Frames.Count >= OriginalAi.BomberFirstViewFrame + OriginalAi.BomberViews);
    }
    [GameDataFact]
    public void Trap_post_and_flyer_tables_match_the_exe()
    {
        var exe = System.IO.File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        int Word(int ds) => (short)(exe[0x7D600 + ds] | exe[0x7D600 + ds + 1] << 8);
        for (int i = 0; i < 8; i++) Assert.Equal(OriginalAi.PostSweep[i], Word(0xC608 + 4 * i));
        Assert.True(OriginalAi.TrapAllowed(1) && OriginalAi.TrapAllowed(4) && !OriginalAi.TrapAllowed(2) && !OriginalAi.TrapAllowed(3));
        Assert.True(OriginalAi.TrapTriggered(512, 512, 1500, 100, false));   // same 3-cell block
        Assert.False(OriginalAi.TrapTriggered(512, 512, 1600, 100, false));  // next block
        Assert.True(OriginalAi.TrapTriggered(512, 512, 1600, 100, true));    // 4-cell block when fast
        Assert.Equal(OriginalAi.MarkerActor.MissilePost, OriginalAi.MarkerKind(55));
        Assert.Equal(OriginalAi.MarkerActor.Flyer, OriginalAi.MarkerKind(48));
        // Marker table selectors (DS:5D64 + 12·marker, word at +4): 31 burns (0), 32 does not (1).
        Assert.Equal(0, Word(0x5D68 + 12 * 31));
        Assert.Equal(1, Word(0x5D68 + 12 * 32));
        Assert.True(OriginalAi.WreckBurns(31) && !OriginalAi.WreckBurns(32));
        Assert.Equal(OriginalAi.MarkerActor.WreckedCar, OriginalAi.MarkerKind(33));
    }
}
