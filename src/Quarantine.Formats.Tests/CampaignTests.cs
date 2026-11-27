using System;
using System.Linq;
using Quarantine.Formats;
using Xunit;

public class CampaignTests
{
    static byte[] Exe() => System.IO.File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
    static int Word(byte[] exe, int ds) => (short)(exe[0x7D600 + ds] | exe[0x7D600 + ds + 1] << 8);

    [Fact]
    public void Order_is_KCITY_PCITY_CITY_JCITY_WCITY()
    {
        Assert.Equal(new[] { 1, 2, 0, 3, 4 }, Campaign.Order());
        Assert.Equal(-1, Campaign.Next(4));
        Assert.True(Campaign.PasswordMatches("ABC", "ABC"));
        Assert.True(Campaign.PasswordMatches("abc", "ABC"));         // the screen only types capitals
        Assert.True(Campaign.PasswordMatches("ABCDEF", "ABC"));      // 0x13374 checks the password's length only
        Assert.False(Campaign.PasswordMatches("AB", "ABC"));
        Assert.False(Campaign.PasswordMatches(new string('A', 41), new string('A', 41)));
        Assert.True(Campaign.Accepts("kemo sity a nice place to visit", "X", 4));
        Assert.True(Campaign.Accepts("KEMO CITY IS A NICE PLACE TO VISIT", "X", 4));
        Assert.False(Campaign.Accepts("KEMO SITY A NICE PLACE TO VISIT", "X", 0));   // WCITY only
        Assert.True(Campaign.Accepts("1234", "X", 1, new[] { "1234" }));                // a supplied code
        // Every district: the EXE's password + 1 international code; WCITY + 2 more spellings (user request).
        Assert.Equal(new[] { 1, 1, 1, 1, 3 }, System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(Campaign.AlsoAccepted, a => a.Length)));
        Assert.True(Campaign.Accepts("98645782", "X", 1));                                // KCITY's exit → level 2
        Assert.False(Campaign.Accepts("98645782", "X", 2));                               // only at its own exit
        Assert.False(Campaign.Accepts("12345", "X", 1, new[] { "1234" }));              // whole match for extras
        Assert.Equal(Campaign.ExitText.TwoLeft, Campaign.AfterWrong(1));
        Assert.Equal(Campaign.ExitText.FinalAttempt, Campaign.AfterWrong(2));
        Assert.Equal(Campaign.ExitText.Tampering, Campaign.AfterWrong(3));
    }

    [GameDataFact]
    public void Tables_match_the_exe()
    {
        var exe = Exe();
        for (int d = 0; d < 5; d++)
        {
            Assert.Equal(Campaign.NextAfterTunnel[d], Word(exe, 0x6DA0 + 2 * d));
            Assert.Equal(Campaign.TunnelStart[d], (Word(exe, 0x6D78 + 4 * d), Word(exe, 0x6D7A + 4 * d)));
            Assert.Equal(Campaign.JobCount[d], exe[0x7D600 + 0xAE3D + d]);
        }
        // SCITY's block-script list (DS:AE20[5]) is the single pair (block 7, script 6), and script 6 is the exit script.
        int p = BitConverter.ToInt32(exe, 0x7D600 + 0xAE20 + 4 * 5) & 0xFFFFF;
        Assert.Equal((7, 6, -1), (Word(exe, p), Word(exe, p + 2), Word(exe, p + 4)));
        Assert.Equal(0x3FCE0 - 0x10000, BitConverter.ToInt32(exe, 0x7D600 + 0xA96C + 4 * 6));
    }

    [GameDataFact]
    public void Bays_and_exit_texts_read_from_the_exe()
    {
        var exe = Exe();
        for (int d = 0; d < 5; d++)
        {
            var bays = Campaign.ReadBays(exe, d);
            Assert.Equal(6, bays.Length);                                // 2 images each: repair, weapons, exit
            foreach (var t in new[] { Campaign.BayType.Repair, Campaign.BayType.Weapons, Campaign.BayType.Exit })
                Assert.Equal(2, bays.Count(b => b.Type == t));
            var pw = Campaign.Password(exe, d);
            Assert.InRange(pw.Length, 20, Campaign.MaxPasswordLength);    // never asserted as text
            Assert.Equal(pw.ToUpperInvariant(), pw);
        }
        Assert.Empty(Campaign.ReadBays(exe, 5));
        foreach (Campaign.ExitText t in Enum.GetValues(typeof(Campaign.ExitText)))
            Assert.InRange(Campaign.Text(exe, t).Length, 10, 60);
    }

    [GameDataFact]
    public void Every_district_has_one_exit_gate_cell()
    {
        var g = new GameData(TestData.Dir!);
        var exe = Exe();
        for (int d = 0; d < 5; d++)
        {
            var bays = Campaign.ReadBays(exe, d);
            var walls = DistrictMesh.Load(g, Textures.Districts[d]).BuildDistrict().Where(f => f.Kind == FaceKind.Wall).ToList();
            var exitCells = walls.Where(f => bays.Any(b => b.Type == Campaign.BayType.Exit && b.Bank == f.Bank && b.Image == f.Image))
                                 .Select(f => (f.CellX, f.CellY)).Distinct().Count();
            Assert.InRange(exitCells, 1, 2);                              // WCITY has two
            Assert.Contains(walls, f => bays.Any(b => b.Type == Campaign.BayType.Weapons && b.Bank == f.Bank && b.Image == f.Image));
            Assert.Contains(walls, f => bays.Any(b => b.Type == Campaign.BayType.Repair && b.Bank == f.Bank && b.Image == f.Image));
        }
    }
    [Fact]
    public void Exit_gate_gives_three_tries()
    {
        var gate = new ExitGate("SECRET WORDS");
        Assert.Equal(Campaign.ExitText.TwoLeft, gate.Submit("SECRET", false));
        Assert.Equal(Campaign.ExitText.FinalAttempt, gate.Submit("WRONG", false));
        Assert.Equal(Campaign.ExitText.Tampering, gate.Submit("WRONG", false));
        Assert.True(gate.Closed && !gate.Open);
        Assert.Equal(Campaign.ExitText.Tampering, gate.Submit("SECRET WORDS", false)); // closed: no more tries
        var ok = new ExitGate("SECRET WORDS");
        Assert.Equal(Campaign.ExitText.TunnelOpened, ok.Submit("SECRET WORDS", false));
        Assert.Equal(Campaign.ExitText.ExternalAccess, new ExitGate("X").Submit("X", true));
        var locked = new ExitGate("X", 4, null, locked: true);      // passwords must be earned, and this one isn't yet
        Assert.Equal(Campaign.ExitText.TwoLeft, locked.Submit("X", true));
        Assert.Equal(Campaign.ExitText.FinalAttempt, locked.Submit("33289642", true));
        Assert.False(locked.Open);
        var esc = new ExitGate("X"); esc.Abort();
        Assert.True(esc.Closed); Assert.Equal(Campaign.ExitText.Aborted, esc.Message);
    }

    [Fact]
    public void Tunnel_exit_needs_149_steps_in_a_block_8_cell()
    {
        var t = new TunnelExitCounter();
        for (int i = 0; i < Campaign.TunnelExitCount; i++) Assert.False(t.Step(8));
        Assert.True(t.Step(8));
        t.Reset();
        for (int i = 0; i < 100; i++) t.Step(8);
        Assert.False(t.Step(3));             // leaving the block resets the count
        Assert.Equal(0, t.Count);
    }

    [GameDataFact]
    public void Scity_has_block_8_cells_near_each_tunnel_start()
    {
        var g = new GameData(TestData.Dir!);
        var map = g.GetMap(Textures.Districts[5]);
        var exits = new System.Collections.Generic.List<(int X, int Y)>();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if ((map.Words[x + y * map.Width] & 0x7F) == Campaign.TunnelExitCabBlock) exits.Add((x, y));
        Assert.NotEmpty(exits);
        foreach (var (sx, sy) in Campaign.TunnelStart)
            Assert.Contains(exits, e => Math.Abs(e.X - sx) + Math.Abs(e.Y - sy) < 120); // every start has an exit in the tunnel
    }
}
