using Quarantine.Formats;
using Xunit.Abstractions;

/// <summary>Step 17: FARE*.ENC blocks, GAME.ENC fare constants, the BODA figure and FONT.SPR. No game text is stored here:
/// lines are only compared with other reads of the same file, and logged by file and index.</summary>
public class FareTests
{
    readonly ITestOutputHelper _out;
    public FareTests(ITestOutputHelper output) { _out = output; }

    static GameData G => new GameData(TestData.Dir!);

    [GameDataFact]
    public void Ambient_fares_are_FARE_ENC_and_story_fares_carry_job_codes()
    {
        var ambient = FareText.Blocks(EncFile.Load(TestData.PathOf("FARE.ENC")), "FARE.ENC");
        Assert.Equal(80, ambient.Count);
        Assert.All(ambient, b => { Assert.Equal(6, b.Lines.Count); Assert.False(b.IsJob); });
        Assert.Equal(80, FareText.Ambient(G).Count);
        int jobs = 0;
        for (int d = 0; d < 5; d++)
        {
            var story = FareText.Blocks(EncFile.Load(TestData.PathOf($"FARE{d}.ENC")), $"FARE{d}.ENC");
            Assert.All(story, b => Assert.True(b.IsJob));
            jobs += story.Count;
            _out.WriteLine($"FARE{d}.ENC: {story.Count} blocks, all with a job code; line counts {string.Join(",", story.ConvertAll(b => b.Lines.Count))}");
        }
        Assert.Equal(84, jobs);
    }

    /// <summary>Index check: every ambient line equals its own raw line in the decoded file (XOR 0x55 here, independently of EncFile).</summary>
    [GameDataFact]
    public void Ambient_lines_match_their_decoded_source_lines()
    {
        var raw = File.ReadAllBytes(TestData.PathOf("FARE.ENC"));
        var lines = System.Text.Encoding.GetEncoding(28591).GetString(Array.ConvertAll(raw, b => (byte)(b ^ 0x55))).Split("\r\n");
        foreach (var b in FareText.Ambient(G))
            for (int i = 0; i < 6; i++)
            {
                string src = lines[b.LineIndex[i]].Trim();
                Assert.StartsWith("\"", src);
                Assert.Contains(b.Lines[i], src);
                Assert.Equal(src.TrimEnd(',', ' ').Trim('"').Trim(), b.Lines[i]);
                Assert.True(b.LineIndex[i] > b.HeaderLine && b.LineIndex[i] <= b.HeaderLine + 6);
            }
    }

    [GameDataFact]
    public void Every_ambient_line_fits_the_panel_box_in_FONT()
    {
        var font = new MaskFont(G.GetSprite("FONT.SPR"));
        int worst = 0; string where = "";
        foreach (var b in FareText.Ambient(G))
            for (int i = 0; i < 6; i++)
            {
                var w = font.Wrap(b.Lines[i], MapView.DialogueWidth);
                Assert.All(w, l => Assert.True(font.Width(l) <= MapView.DialogueWidth));
                if (w.Count > worst) { worst = w.Count; where = $"FARE.ENC line {b.LineIndex[i]}"; }
            }
        _out.WriteLine($"most wrapped lines: {worst} ({where})");
        Assert.True(worst <= MapView.DialogueLines);
    }

    [GameDataFact]
    public void Game_enc_fare_constants()
    {
        var r = FareRules.Read(File.ReadAllBytes(TestData.PathOf("GAME.ENC")));
        Assert.Equal(10, r.StartCash);
        Assert.Equal(new[] { 20, 15, 15, 30, 40 }, r.RatePerCell);
        Assert.Equal(new[] { 70, 140, 55, 90, 100 }, r.TimeFactor);
        Assert.Equal(600, r.Price(0, 30, 7));             // a 30-cell CITY fare pays about 600 (decomp example)
        Assert.Equal(600 - 600 * 7 / 256, r.Price(0, 30, 0));
        Assert.Equal(30 + 23, r.LimitSeconds(0, 30, 0));  // CITY 30 cells: 30-39 + 23 s
        Assert.Equal(30 + 46, r.LimitSeconds(1, 30, 0));  // KCITY: + 46 s
    }

    [GameDataFact]
    public void Boda_figure_layers_cover_102_files_and_compose()
    {
        int total = 0;
        foreach (var l in BodaFigure.Layers) total += l.Count;
        Assert.Equal(102, total);
        var g = G;
        for (int seed = 0; seed < 20; seed++)
        {
            var f = BodaFigure.Random(new Random(seed));
            var (w, h, px) = f.Compose(n => g.GetSprite($"BODA{n}.SPR"));
            var body = g.GetSprite("BODA1.SPR").Frames[f.Body];
            Assert.True(w >= body.Width && h >= body.Height && w <= 52 && h <= 138);
            Assert.Contains(px, v => v != 0);
        }
    }

    [GameDataFact]
    public void Passenger_screen_draws_figure_in_view_and_text_in_box()
    {
        var g = G;
        var md = MapDisplay.ReadFromExe(File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE")));
        var view = new MapView(CityMap.Load(g), md, g.GetSprite("MAPICONS.SPR"), 1, null);
        var font = new MaskFont(g.GetSprite("FONT.SPR"));
        var fig = BodaFigure.Random(new Random(3)).Compose(n => g.GetSprite($"BODA{n}.SPR"));
        var (cx, cy) = md.ToMapFitted(1, 135 * 512 + 256, 19 * 512 + 256);
        var (left, top) = MapView.Window(cx, cy, 1);
        var a = view.Compose(left, top, 1, (cx, cy), 90, new string[0], "$0", (cx + 20, cy + 10), new[] { "1.23KM", "$450", "00:41" });
        var b = (byte[])a.Clone();
        var longest = FareText.Ambient(g).SelectMany(s => s.Lines).OrderByDescending(font.Width).First();
        var (lines, x, y) = view.DrawPassenger(b, fig, font, longest);
        Assert.InRange(lines.Count, 1, MapView.DialogueLines);
        Assert.True(x >= 0 && x + fig.W <= MapView.ScreenW && y >= 0 && y + fig.H <= MapView.ViewH);
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i])
            {
                int px = i % MapView.ScreenW, py = i / MapView.ScreenW;
                bool inFig = px >= x && px < x + fig.W && py >= y && py < y + fig.H;
                bool inBox = px >= 48 && px <= 210 && py >= 163 && py <= 195;
                Assert.True(inFig || inBox, $"pixel ({px},{py}) changed outside the figure and the dialogue box");
                if (inBox) Assert.Equal(0, a[i]); // text only lands on the box's black
            }
    }
}
