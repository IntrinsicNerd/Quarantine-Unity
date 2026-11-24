using Quarantine.Formats;

public class GameDataTests
{
    [Fact]
    public void MissingFolderGivesClearError()
    {
        var e = Assert.Throws<DirectoryNotFoundException>(() => new GameData(@"C:\definitely\not\here"));
        Assert.Contains("not found", e.Message);
        Assert.Throws<ArgumentException>(() => new GameData(""));
    }

    [Fact]
    public void FolderWithoutGameFilesIsRejected()
    {
        string dir = Directory.CreateTempSubdirectory("qnotgame").FullName;
        try { Assert.Contains("SKIPIT.EXE", Assert.Throws<FileNotFoundException>(() => new GameData(dir)).Message); }
        finally { Directory.Delete(dir, true); }
    }

    [GameDataFact]
    public void FindsAllSixDistrictsCaseInsensitively()
    {
        var g = new GameData(TestData.Dir!);
        Assert.Equal(new[] { "CITY", "KCITY", "PCITY", "JCITY", "WCITY", "SCITY" }, g.GetDistricts().Select(d => d.Stem));
        Assert.True(g.Has("city.map"));
        Assert.Same(g.GetMap(g.GetDistricts()[0]), g.GetMap(g.GetDistricts()[0])); // cached
    }

    [GameDataFact]
    public void EveryFileADistrictReferencesExistsAndParses()
    {
        var g = new GameData(TestData.Dir!);
        foreach (var d in g.GetDistricts())
        {
            Assert.True(g.Has(d.BspFile), d.BspFile);
            Assert.Equal(256 * 3, g.GetPalette(d).Rgb.Length);
            Assert.True(g.Has(d.SkyImg), d.SkyImg);
            Assert.Equal(15, g.GetTextureFlags(d).Flags.GetLength(0));
            for (int b = 0; b < 16; b++) Assert.NotEmpty(g.GetBank(d, b).Frames);
        }
    }
}
