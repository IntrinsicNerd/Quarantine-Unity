using System.Linq;
using Quarantine.Formats;
using Xunit;

/// <summary>Step 27 special jobs against the real FARE0-4.ENC / MISSIL0-4.IMG. No dialogue text is asserted.</summary>
public class JobTests
{
    [Fact]
    public void Missil_parses_boxes_pay_and_actor_lines()
    {
        var r = MissilFile.Parse(":  ,60  ,41,41,24,24  ,500,10  :  ,60  ,61,67,24,28  ,1000  ,2  ,62,25,1,0,270,0,0,100,24  ,63,26,1,0,270,0,0,100,24  :,10,5,5,6,6,500,10");
        Assert.Equal(3, r.Count);
        Assert.Equal((60, 41, 41, 24, 24, 500, 10), (r[0].First, r[0].X0, r[0].X1, r[0].Y0, r[0].Y1, r[0].Pay, r[0].Count));
        Assert.Empty(r[0].Actors); // delivery: count 10, no actor lines
        Assert.Equal(2, r[1].Actors.Count);
        Assert.Equal(new[] { 62, 25, 1, 0, 270, 0, 0, 100, 24 }, r[1].Actors[0]);
        Assert.True(r[1].InBox(64, 27));
        Assert.False(r[1].InBox(68, 27));
        Assert.True(r[2].Last);
        Assert.False(r[0].Last);
    }

    [Fact]
    public void Progress_byte_and_clocks()
    {
        Assert.Equal(1, JobRules.Won(0));
        Assert.Equal(0x83, JobRules.Failed(3));
        Assert.True(JobRules.UseB(0x83));
        Assert.Equal(3, JobRules.Index(0x83));
        Assert.Equal(4, JobRules.Won(0x83)); // winning the B re-offer clears bit 7
        Assert.Equal(50 * 60, JobRules.ClockSeconds(1));
        Assert.Equal(30 * 60, JobRules.ClockSeconds(3));
        Assert.Equal(5 * 60, JobRules.ClockSeconds(8));
        Assert.Equal(5 * 60, JobRules.ClockSeconds(13));
        Assert.Equal(40, JobRules.KillQuota(13));
        Assert.Equal(30, JobRules.KillQuota(10));
        Assert.Equal(15, JobRules.LumpPositions().Count());
        Assert.Equal((0x4700 + 4 * 512, 0x2B00 + 2 * 512), JobRules.LumpPositions().Last());
    }

    [GameDataFact]
    public void Every_district_has_its_jobs_and_records()
    {
        var g = new GameData(TestData.Dir!);
        int[] expected = { 7, 7, 9, 11, 8 };
        // The shipped files use kinds 10-13 too (PCITY 11/13/12, JCITY 10, WCITY 11), which DECOMP_LOG says never ship (FORMATS.md).
        var kinds = new[] { 1, 3, 5, 6, 7, 8, 9, 10, 11, 12, 13 };
        for (int d = 0; d < 5; d++)
        {
            var recs = MissilFile.Load(g, d);
            var jobs = SpecialJob.Load(g, d);
            Assert.Equal(expected[d], recs.Count);
            Assert.Equal(expected[d], jobs.Count);
            Assert.All(jobs, j => Assert.Contains(j.Kind, kinds));
            Assert.All(jobs, j => Assert.InRange(j.Record, 0, recs.Count - 1));
            Assert.All(jobs, j => { Assert.InRange(j.A.Lines.Count, 5, 7); Assert.InRange(j.B.Lines.Count, 5, 7); }); // FARE1 has a 5- and a 7-line block
            Assert.All(jobs, j => Assert.All(new[] { FareLine.Offer, FareLine.Accepted, FareLine.Thanks, FareLine.Late }, l => { Assert.NotEmpty(j.Line(false, l)); Assert.NotEmpty(j.Line(true, l)); }));
            Assert.True(recs[jobs.Last().Record].Last, $"district {d}: the last job's record is the last job");
            Assert.All(recs, r => Assert.True(r.X0 <= r.X1 && r.Y0 <= r.Y1 && r.Pay > 0));
            // Kinds 1 and 3 have their target actors in the record.
            Assert.All(jobs.Where(j => j.Kind == 1 || j.Kind == 3), j => Assert.NotEmpty(recs[j.Record].Actors));
        }
    }
}
