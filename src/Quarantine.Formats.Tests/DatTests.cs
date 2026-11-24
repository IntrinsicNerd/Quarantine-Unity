using System.Text;
using Quarantine.Formats;

public class DatTests
{
    static IReadOnlyList<string>? LinesOf(object o) => o switch
    {
        TextureFlagsDat t => t.Lines,
        FloorDat f => f.Lines,
        DistrictDataDat d => d.Lines,
        AnimDat a => a.Lines,
        ObjClassDat ob => ob.Lines,
        DistrictPagedDat p => p.Lines,
        _ => null,
    };

    [GameDataFact]
    public void ThereAre43DatFiles() => Assert.Equal(43, TestData.Files("DAT").Count());

    [GameDataTheory]
    [MemberData(nameof(TestData.Files), "DAT", MemberType = typeof(TestData))]
    public void EveryDatParsesAndAccountsForEveryByte(string name)
    {
        DatTables.Identify(name);
        var path = TestData.PathOf(name);
        var bytes = File.ReadAllBytes(path);
        var parsed = DatTables.Load(path);
        switch (parsed)
        {
            case BayDat bay:
                Assert.Equal(bytes, bay.Records.SelectMany(r => r.Raw).ToArray());
                break;
            case ConfigDat cfg:
                Assert.Equal(bytes, cfg.Raw);
                break;
            default:
                // Every text parser either decodes a line, accepts it as blank, or keeps it as a named trailer.
                var lines = LinesOf(parsed)!;
                Assert.Equal(Encoding.ASCII.GetString(bytes), string.Join("\r\n", lines) + "\r\n");
                break;
        }
    }

    [GameDataFact]
    public void RealCounts()
    {
        for (int d = 0; d < 6; d++)
        {
            var t = TextureFlagsDat.Load(TestData.PathOf($"TEXTURE{d}.DAT"));
            Assert.Equal(15, t.Flags.GetLength(0));
            Assert.Equal(12, t.Flags.GetLength(1));
            Assert.Contains("76543210", t.Trailer);

            var data = DistrictDataDat.Load(TestData.PathOf($"DATA{d}.DAT"));
            Assert.Equal(2, data.Entries.Count);
            Assert.Equal("Poly man    RGB", data.Entries[1].Label);
        }
        Assert.True(TextureFlagsDat.Load(TestData.PathOf("TEXTURE0.DAT")).IsNonSolid(5, 2)); // '9' = transparent + non-solid
        Assert.True(TextureFlagsDat.Load(TestData.PathOf("TEXTURE0.DAT")).IsTransparent(5, 2));

        Assert.Equal(new byte[] { 5, 1, 0 }, DistrictDataDat.Load(TestData.PathOf("DATA3.DAT")).DepthShadeRgb63); // 0.09/0.03/0
        Assert.Equal(new byte[] { 31, 38, 43 }, DistrictDataDat.Load(TestData.PathOf("DATA4.DAT")).DepthShadeRgb63);

        Assert.Equal(new[] { 1, 1, 6, 1, 6, 1 }, Enumerable.Range(0, 6).Select(d => FloorDat.Load(TestData.PathOf($"FLOOR{d}.DAT")).Extra.Count));
        Assert.True(FloorDat.Load(TestData.PathOf("FLOOR4.DAT")).FlowingY(14));

        Assert.Equal(new[] { 8, 8, 3, 10, 7, 1 }, Enumerable.Range(0, 6).Select(d => AnimDat.Load(TestData.PathOf($"ANIM{d}.DAT")).Sequences.Count));
        var anim3 = AnimDat.Load(TestData.PathOf("ANIM3.DAT"));
        Assert.Equal(10, anim3.Sequences[4].Frames.Count); // no 99 terminator on this line
        Assert.Equal(" ", AnimDat.Load(TestData.PathOf("ANIM2.DAT")).Sequences[2].TrailingWhitespace);

        Assert.Equal(new[] { 1, 1, 9, 1, 1, 1 }, Enumerable.Range(0, 6).Select(d => ObjClassDat.Load(TestData.PathOf($"OBJ{d}.DAT")).Rows.Count));
        Assert.Equal(23, ObjClassDat.Load(TestData.PathOf("OBJ0.DAT")).Rows[0].Length);

        foreach (DistrictPagedDat p in new DistrictPagedDat[] { CollDat.Load(TestData.PathOf("COLLDAT.DAT")), TrigDat.Load(TestData.PathOf("TRIGDAT.DAT")) })
        {
            Assert.Equal(640, p.Values.Count); // 5 districts, not 6: there is no page for district 5
            Assert.Equal(5, p.DistrictCount);
            Assert.Empty(p.Trailer);
            Assert.Equal(40, p.Lines.Count(l => l.StartsWith(","))); // 8 rows of 16 per page
            Assert.All(p.Lines.Where(l => l.StartsWith(",")), l => Assert.Equal(16, l.Count(c => c == ',')));
        }
        Assert.Equal(13, CollDat.Load(TestData.PathOf("COLLDAT.DAT")).Page(1)[0]);

        Assert.Equal(new[] { 14, 19, 23, 14, 46 }, Enumerable.Range(0, 5).Select(d => BayDat.Load(TestData.PathOf($"BAY{d}.DAT")).Records.Count));
        for (int d = 0; d < 5; d++)
            Assert.All(BayDat.Load(TestData.PathOf($"BAY{d}.DAT")).Records, r =>
            {
                Assert.Equal(d, r.District);
                Assert.InRange(r.Type, 1, 3);
                Assert.All(r.Raw[12..36], b => Assert.Equal(0, b));
            });
        var bay0 = BayDat.Load(TestData.PathOf("BAY0.DAT")).Records[0];
        Assert.Equal((1, 0, 96512, 26368), ((int)bay0.Type, (int)bay0.District, bay0.X, bay0.Y));

        Assert.Equal("D:\\", ((ConfigDat)DatTables.Load(TestData.PathOf("CD.DAT"))).Text);
        Assert.Equal("C:\\Q", ((ConfigDat)DatTables.Load(TestData.PathOf("NORMAL.DAT"))).Text);
        Assert.Equal("K", ((ConfigDat)DatTables.Load(TestData.PathOf("INPUT.DAT"))).Text);
        Assert.Equal(5, ((ConfigDat)DatTables.Load(TestData.PathOf("CONFIG.DAT"))).Value);
        Assert.Equal(1, ((ConfigDat)DatTables.Load(TestData.PathOf("CDTYPE.DAT"))).Value);
        Assert.Equal(0, ((ConfigDat)DatTables.Load(TestData.PathOf("SOUND.DAT"))).Value);
    }

    static MemoryStream Text(string s) => new MemoryStream(Encoding.ASCII.GetBytes(s));

    [Fact]
    public void IdentifyRejectsUnknownNames()
    {
        Assert.Equal(DatKind.Bay, DatTables.Identify("bay4.dat"));
        Assert.Throws<FormatException>(() => DatTables.Identify("BAY5.DAT"));
        Assert.Throws<FormatException>(() => DatTables.Identify("TEXTURE6.DAT"));
        Assert.Throws<FormatException>(() => DatTables.Identify("FOO.DAT"));
    }

    [Fact]
    public void AnimSyntheticSequence()
    {
        var a = AnimDat.Read(Text("s03:02,01:02,02:99,00:99,00:99,00:99,00:99,00:99,00:99,00:99,00\r\n\r\n"));
        var s = Assert.Single(a.Sequences);
        Assert.Equal(3, s.Mask);
        Assert.Equal(new[] { (2, 1), (2, 2) }, s.Frames);
        Assert.Equal(10, s.Pairs.Count);
    }

    [Fact]
    public void PagedSyntheticAndMalformed()
    {
        var row = "," + string.Join(",", Enumerable.Range(0, 16)) + "\r\n";
        var c = CollDat.Read(Text(string.Concat(Enumerable.Repeat(row, 8)) + "\r\n:\r\n"));
        Assert.Equal(1, c.DistrictCount);
        Assert.Equal(15, c.Page(0)[127]);
        Assert.Throws<FormatException>(() => CollDat.Read(Text(row + ":\r\n")));        // 16 values: not a whole page
        Assert.Throws<FormatException>(() => CollDat.Read(Text(row + "1,2\r\n:\r\n"))); // row without leading comma
        Assert.Throws<FormatException>(() => CollDat.Read(Text(row)));                  // no ':' terminator
    }

    [Fact]
    public void TextureAndBayMalformed()
    {
        var ok = string.Concat(Enumerable.Repeat("00000000000F\r\n", 15));
        Assert.True(TextureFlagsDat.Read(Text(ok)).IsNonSolid(14, 11));
        Assert.Throws<FormatException>(() => TextureFlagsDat.Read(Text(ok.Replace("00000000000F\r\n", "0000000000G0\r\n"))));
        Assert.Throws<FormatException>(() => TextureFlagsDat.Read(Text("000000000000\n")));  // bare LF
        Assert.Throws<FormatException>(() => BayDat.Read(new MemoryStream(new byte[41])));
    }
}
