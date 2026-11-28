using System.Linq;
using Quarantine.Formats;
using Xunit;

public class DistrictRenderTests
{
    [GameDataFact]
    public void Shade_tables_and_panorama_flags_match_the_retail_exe()
    {
        var g = new GameData(TestData.Dir!);
        var all = Textures.Districts.Select(d => DistrictRender.Load(g, d)).ToArray();
        Assert.Equal(Enumerable.Range(0, 16).Select(i => (short)i), all[0].Weights);
        Assert.Equal(0, all[0].Bands[0]);
        Assert.Equal(15, all[0].Bands[63]);
        Assert.Equal(new[] { true, true, true, true, true, false }, all.Select(r => r.Panorama));
        // DATA%d.DAT shade colours: KCITY black, PCITY 0.31 grey, WCITY 0.50/0.61/0.69 (× 63, truncated).
        Assert.Equal(new byte[] { 0, 0, 0 }, all[1].ShadeRgb6);
        Assert.Equal(new byte[] { 19, 19, 19 }, all[2].ShadeRgb6);
        Assert.Equal(new byte[] { 31, 38, 43 }, all[4].ShadeRgb6);
    }

    [Fact]
    public void Band_is_four_depth_over_110_capped_at_63()
    {
        Assert.Equal(0, DistrictRender.Band(0));
        Assert.Equal(4, DistrictRender.Band(110));
        Assert.Equal(63, DistrictRender.Band(1760));
        Assert.Equal(63, DistrictRender.Band(100000));
    }
}
