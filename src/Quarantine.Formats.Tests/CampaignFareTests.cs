using System.Collections.Generic;
using System.IO;
using Quarantine.Formats;
using Xunit;

/// <summary>Step 25: the original's fare rules (docs/DECOMP_LOG.md "fares") on fixed RNG values.</summary>
public class CampaignFareTests
{
    static FareRules Rules()
    {
        // GAME.ENC words 173-177 and 178-182 as on the CD (FareTests checks them against the real file).
        var b = new byte[FareRules.Words * 2];
        int[] rate = { 20, 15, 15, 30, 40 }, time = { 70, 140, 55, 90, 100 };
        for (int d = 0; d < 5; d++) { b[2 * (173 + d)] = (byte)rate[d]; b[2 * (178 + d)] = (byte)time[d]; }
        return FareRules.Read(b);
    }

    [Fact]
    public void Thirty_cell_fares_match_the_decomp_examples()
    {
        var r = Rules();
        // CITY: base 20 × 30 = 600, ± 3 % (rand16 0..15, 7 = no change); "about 600".
        Assert.Equal(600, r.Price(0, 30, 7));
        Assert.Equal(584, r.Price(0, 30, 0));
        Assert.Equal(618, r.Price(0, 30, 15));
        // Limits: CITY 30-39 + 70 × 33 / 100 = 23 → 53..62 s; KCITY 30-39 + 46 s.
        Assert.Equal(53, r.LimitSeconds(0, 30, 0));
        Assert.Equal(62, r.LimitSeconds(0, 30, 9));
        Assert.Equal(30 + 46, r.LimitSeconds(1, 30, 0));
        Assert.Equal(39 + 46, r.LimitSeconds(1, 30, 9));
    }

    [Fact]
    public void Wharf_limit_is_elapsed_plus_600_while_the_gate_is_under_20()
    {
        var r = Rules();
        Assert.Equal(12 + 600, r.CampaignLimitSeconds(4, 30, 5, fareGate: 10, elapsed: 12));
        Assert.Equal(r.LimitSeconds(4, 30, 5), r.CampaignLimitSeconds(4, 30, 5, fareGate: 60, elapsed: 12));
        Assert.Equal(r.LimitSeconds(0, 30, 5), r.CampaignLimitSeconds(0, 30, 5, fareGate: 10, elapsed: 12)); // only WCITY
    }

    [Fact]
    public void Late_fare_drops_10_a_second_down_to_0()
    {
        Assert.Equal(600, FareRules.LateFare(600, 50, 53));
        Assert.Equal(600, FareRules.LateFare(600, 53, 53));
        Assert.Equal(590, FareRules.LateFare(600, 54, 53));
        Assert.Equal(300, FareRules.LateFare(600, 83, 53));
        Assert.Equal(0, FareRules.LateFare(600, 200, 53));
    }

    [Fact]
    public void Payout_counts_5_a_frame_then_1()
    {
        Assert.Equal(5, FareRules.PayStep(600));
        Assert.Equal(5, FareRules.PayStep(5));
        Assert.Equal(1, FareRules.PayStep(4));
        Assert.Equal(0, FareRules.PayStep(0));
        int cash = 0, left = 23, frames = 0;
        while (left > 0) { int s = FareRules.PayStep(left); cash += s; left -= s; frames++; }
        Assert.Equal(23, cash);
        Assert.Equal(4 + 3, frames); // 5,5,5,5 then 1,1,1
    }

    [Fact]
    public void Destination_accepts_8_to_49_cells_only()
    {
        Assert.False(FareDestinationScan.Accept(7, 0));
        Assert.True(FareDestinationScan.Accept(8, 0));
        Assert.True(FareDestinationScan.Accept(0, -49));
        Assert.False(FareDestinationScan.Accept(50, 0));
        Assert.False(FareDestinationScan.Accept(35, 35)); // 49.5
        Assert.False(FareDestinationScan.Accept(0, 0));
    }

    [Fact]
    public void Destination_scan_stops_on_fare_markers_in_range_and_keeps_its_cursor()
    {
        // 60x1 strip: fare markers (60, 63) at x = 3 (too close), 20 and 40; a non-fare marker 59 at x = 30.
        var words = new ushort[60];
        words[3] = 60 << 10; words[20] = 63 << 10; words[30] = 59 << 10; words[40] = 61 << 10;
        var map = new MapFile(60, 1, words);
        var scan = new FareDestinationScan();
        var rolls = new Queue<int>(new[] { 5, 200, 5, 7 }); // x=3 stops (rejected: 3 cells), x=20 skipped (200 >= 20), x=40 stops
        Assert.True(scan.Pick(map, 0, 0, () => rolls.Dequeue(), out int x, out int y));
        Assert.Equal((40, 0), (x, y));
        Assert.Equal(40, scan.Cursor);
        Assert.True(scan.Pick(map, 0, 0, () => 0, out x, out _)); // the walk goes on from 40, wraps, the next stop in range is 20
        Assert.Equal(20, x);
        Assert.False(new FareDestinationScan().Pick(new MapFile(10, 1, new ushort[10]), 0, 0, () => 0, out _, out _, maxPasses: 2));
    }

    [GameDataFact]
    public void Every_road_district_has_fare_marker_cells()
    {
        var g = new GameData(TestData.Dir!);
        for (int d = 0; d < 5; d++)
        {
            var map = g.GetMap(Textures.Districts[d]);
            int n = 0;
            for (int i = 0; i < map.Words.Length; i++) if (FareDestinationScan.IsFareMarker(map.Words[i] >> 10)) n++;
            Assert.True(n > 0, Textures.Districts[d].Stem + " has no fare markers");
        }
    }
}
