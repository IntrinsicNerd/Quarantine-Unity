using Quarantine.Formats;
using Xunit.Abstractions;

public class WorldTests
{
    readonly ITestOutputHelper _out;
    public WorldTests(ITestOutputHelper output) { _out = output; }

    // ---------- synthetic ----------

    [Fact]
    public void MapCell_decodes_bits()
    {
        var c = new MapCell(0b111111_10_1_0100100); // marker 63, variant 2, latch, block 36
        Assert.Equal(36, c.BlockId);
        Assert.True(c.Latch);
        Assert.Equal(2, c.Variant);
        Assert.Equal(63, c.Marker);
        var spawnEast = new MapCell(0x026E); // RESEARCH §4 example
        Assert.Equal(0x6E, spawnEast.BlockId);
        Assert.Equal(2, spawnEast.Variant);
        Assert.False(spawnEast.Latch);
        Assert.Equal(0, spawnEast.Marker);
    }

    [Fact]
    public void Map_reads_synthetic_grid_row_major()
    {
        var bytes = new byte[] { 2, 0, 1, 0, 0x24, 0x00, 0x6E, 0x02 };
        var m = MapFile.Read(new MemoryStream(bytes));
        Assert.Equal((2, 1), (m.Width, m.Height));
        Assert.Equal(0x24, m[0, 0].Raw);
        Assert.Equal(0x6E, m[1, 0].BlockId);
    }

    [Fact]
    public void Map_rejects_wrong_size()
    {
        var ex = Assert.Throws<FormatException>(() => MapFile.Read(new MemoryStream(new byte[] { 2, 0, 2, 0, 1, 0 })));
        Assert.Contains("4+2*2*2", ex.Message);
    }

    [Fact]
    public void Blk_rejects_bad_version_and_trailing_bytes()
    {
        Assert.Contains("version", Assert.Throws<FormatException>(() => BlkFile.Read(new MemoryStream(new byte[] { 2, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0 }))).Message);
        Assert.Contains("remain", Assert.Throws<FormatException>(() => BlkFile.Read(new MemoryStream(new byte[] { 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9 }))).Message);
    }

    [Fact]
    public void Bsp_reports_divergence_instead_of_throwing()
    {
        // one slot with 1 floor: ordinal 0, BE plane, no sides, children empty -> 5 bytes. Give 6.
        var blkBytes = new List<byte> { 1, 0, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0 };
        blkBytes.AddRange(new byte[18]);
        var blk = BlkFile.Read(new MemoryStream(blkBytes.ToArray()));
        var ok = BspFile.Read(new MemoryStream(new byte[] { 0, 0, 0, 0, 0x6C }), blk);
        Assert.True(ok.MatchesBlk);
        Assert.Equal(0x6C, ok.Roots[0]!.Plane[0]);
        var bad = BspFile.Read(new MemoryStream(new byte[] { 0, 0, 0, 0, 0x6C, 7 }), blk);
        Assert.Equal(-1, bad.Divergence!.Slot);
        Assert.Equal(5, bad.Divergence.Offset);
    }

    // ---------- real data ----------

    static readonly Dictionary<string, (int W, int H)> Grids = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CITY"] = (73, 63), ["JCITY"] = (100, 77), ["KCITY"] = (199, 63),
        ["PCITY"] = (100, 100), ["SCITY"] = (120, 46), ["WCITY"] = (197, 58),
    };

    public static IEnumerable<object[]> MapFiles => TestData.Files("MAP");
    public static IEnumerable<object[]> BlkFiles => TestData.Files("BLK");
    public static IEnumerable<object[]> Stems => Textures.Districts.Select(d => new object[] { d.Stem });

    [GameDataTheory, MemberData(nameof(MapFiles))]
    public void Map_parses_with_known_grid(string file)
    {
        var m = MapFile.Load(TestData.PathOf(file));
        Assert.Equal(Grids[Path.GetFileNameWithoutExtension(file)], (m.Width, m.Height));
    }

    [GameDataTheory, MemberData(nameof(BlkFiles))]
    public void Blk_parses_and_consumes_file(string file)
    {
        var blk = BlkFile.Load(TestData.PathOf(file)); // Read throws unless the payload ends exactly at EOF
        Assert.Equal(1, blk.Version);
        Assert.Equal(128, blk.Slots.Length);
    }

    [GameDataFact]
    public void Map_block_ids_have_slots_except_scity_19()
    {
        var missing = new List<string>();
        foreach (var d in Textures.Districts)
        {
            var map = MapFile.Load(TestData.PathOf(d.MapFile));
            var blk = BlkFile.Load(TestData.PathOf(d.BlkFile));
            foreach (var id in map.Words.Select(w => new MapCell(w).BlockId).Where(i => i > 0).Distinct().OrderBy(i => i))
                if (blk.Slots[BlkFile.SlotForBlockId(id)].IsEmpty) missing.Add($"{d.Stem}:{id}");
        }
        Assert.Equal(new[] { "SCITY:19" }, missing);
    }

    [GameDataFact]
    public void District_table_matches_exe()
    {
        var exe = Textures.ReadDistrictsFromExe(File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE")));
        for (int d = 0; d < 6; d++)
        {
            var a = Textures.Districts[d]; var e = exe[d];
            Assert.Equal((e.Stem, e.Name, e.FloorImg, e.SkyImg), (a.Stem, a.Name, a.FloorImg, a.SkyImg));
            Assert.Equal(e.Banks, a.Banks);
        }
    }

    [GameDataFact]
    public void District_files_exist()
    {
        foreach (var d in Textures.Districts)
            foreach (var f in new[] { d.MapFile, d.BlkFile, d.BspFile, d.FloorImg, d.SkyImg, d.TextureDat }.Concat(d.Banks))
                Assert.True(File.Exists(TestData.PathOf(f)), $"{d.Stem}: {f} missing");
    }

    /// <summary>Entry count of an SPR bank (byte 0, docs/FORMATS.md SPR).</summary>
    static int SprCount(string name) => File.ReadAllBytes(TestData.PathOf(name))[0];

    // Material refs that don't resolve in the shipped data (found 2026-11-23). "used" = the MAP has a cell with this
    // block id and variant; placements have no variant, so "used" = the block id appears at all.
    static readonly string[] KnownUnresolved =
    {
        "CITY s73 v1 m1 wall 1:13 used", "CITY s73 v2 m45 wall 1:13 used", "CITY s73 v2 m51 wall 1:13 used",
        "JCITY s32 v1 m2 wall 1:13 unused", "JCITY s52 v1 m6 wall 5:12 used", "JCITY s52 v1 m7 wall 5:12 used",
        "JCITY s52 v1 m18 wall 5:12 used",
    };

    [GameDataFact]
    public void Materials_resolve_except_known()
    {
        var bad = new List<string>();
        int wallRefs = 0, floorRefs = 0;
        foreach (var d in Textures.Districts)
        {
            var blk = BlkFile.Load(TestData.PathOf(d.BlkFile));
            var map = MapFile.Load(TestData.PathOf(d.MapFile));
            var usedCells = map.Words.Select(w => new MapCell(w)).Select(c => (c.BlockId, c.Variant)).ToHashSet();
            var counts = d.Banks.Select(SprCount).ToArray();
            foreach (var slot in blk.Slots.Where(s => !s.IsEmpty))
            {
                // every non-empty slot's referenced materials exactly fill one variant (no padding, no overflow)
                Assert.Equal(slot.VariantStride, slot.Floors.Length + slot.Walls.Sum(w => w.MaterialCount));
                for (int v = 0; v < 4; v++)
                    for (int m = 0; m < slot.VariantStride; m++)
                    {
                        var p = slot.Material(v, m);
                        string tag = usedCells.Contains((slot.Index + 1, v)) ? "used" : "unused";
                        if (m < slot.Floors.Length)
                        {
                            floorRefs++;
                            if (p.Image >= 15) bad.Add($"{d.Stem} s{slot.Index} v{v} m{m} floor tile {p.Image} {tag}");
                        }
                        else
                        {
                            wallRefs++;
                            // wall materials must hit a 12-entry wall bank, not an object bank
                            if (p.Bank >= 16 || counts[p.Bank] != 12 || !d.Banks[p.Bank].Contains("WALL") || p.Image >= 12)
                                bad.Add($"{d.Stem} s{slot.Index} v{v} m{m} wall {p.Bank}:{p.Image} {tag}");
                        }
                    }
            }
        }
        _out.WriteLine($"floor refs {floorRefs}, wall refs {wallRefs}");
        foreach (var b in bad) _out.WriteLine(b);
        Assert.Equal(KnownUnresolved, bad);
    }

    // CITY placements use bank 15 = OBJECTS.SPR (23 entries), but CITY.BLK has images up to 48 (14 of 539 out of range).
    static readonly string[] KnownUnresolvedPlacements =
        new[] { "s0 48", "s1 43", "s3 23", "s9 26", "s10 48", "s10 26", "s15 48", "s15 26", "s16 23", "s19 26", "s21 43", "s78 43", "s79 43", "s80 43" }
        .Select(x => x.Split(' ')).Select(x => $"CITY {x[0]} bank 0->15 image {x[1]} used").ToArray();

    [GameDataFact]
    public void Placements_resolve_except_known()
    {
        var bad = new List<string>();
        int total = 0;
        foreach (var d in Textures.Districts)
        {
            var blk = BlkFile.Load(TestData.PathOf(d.BlkFile));
            var map = MapFile.Load(TestData.PathOf(d.MapFile));
            var usedIds = map.Words.Select(w => new MapCell(w).BlockId).ToHashSet();
            var counts = d.Banks.Select(SprCount).ToArray();
            var imgs = blk.Slots.SelectMany(s => s.Placements).GroupBy(p => d.PlacementBankIndex(p)).Select(g => $"bank {g.Key} ({d.Banks[g.Key]}, {counts[g.Key]} entries): {g.Count()} placements, images {g.Min(p => p.Image)}..{g.Max(p => p.Image)}");
            _out.WriteLine($"{d.Stem}: " + string.Join("; ", imgs));
            foreach (var slot in blk.Slots)
                foreach (var pl in slot.Placements)
                {
                    total++;
                    int bank = d.PlacementBankIndex(pl);
                    if (bank < 0 || bank > 15 || pl.Image >= counts[bank])
                        bad.Add($"{d.Stem} s{slot.Index} bank {pl.Bank}->{bank} image {pl.Image} {(usedIds.Contains(slot.Index + 1) ? "used" : "unused")}");
                }
        }
        _out.WriteLine($"placements {total}");
        foreach (var b in bad) _out.WriteLine(b);
        Assert.Equal(KnownUnresolvedPlacements, bad);
    }

    // Shipped BSPs are build output; 4 of 6 don't match their BLK (stale). Verified 2026-11-23: KCITY and SCITY decode
    // exactly; the others hit a side byte the DOS builder can never write (0x3F64B..0x3F665 only emits 0xFF or 0x01)
    // or an impossible ordinal. Values: (slot, offset) of the divergence, or null for an exact match.
    static readonly Dictionary<string, (int Slot, long Offset)?> BspState = new()
    {
        ["CITY"] = (55, 0x2105), ["JCITY"] = (126, 0xA2FD), ["KCITY"] = null,
        ["PCITY"] = (114, 0x1924), ["SCITY"] = null, ["WCITY"] = (126, 0x3836),
    };

    [GameDataTheory, MemberData(nameof(Stems))]
    public void Bsp_known_state(string stem)
    {
        var d = Textures.ForStem(stem)!;
        var blk = BlkFile.Load(TestData.PathOf(d.BlkFile));
        var bsp = BspFile.Load(TestData.PathOf(d.BspFile), blk);
        _out.WriteLine($"{stem}: length {bsp.Length}, roots {bsp.Roots.Count}, divergence {bsp.Divergence?.ToString() ?? "none"}");
        var got = bsp.Divergence == null ? ((int, long)?)null : (bsp.Divergence.Slot, bsp.Divergence.Offset);
        Assert.Equal(BspState[stem], got);
        Assert.Equal(got == null ? 128 : got.Value.Item1, bsp.Roots.Count);
    }
}
