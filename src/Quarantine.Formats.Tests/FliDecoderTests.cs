using System.Security.Cryptography;
using Quarantine.Formats;
using Xunit.Abstractions;

/// <summary>Step 28: FliDecoder and StoryScript. Hashes (first 16 hex of SHA-256 over pixels + 8-bit palette) were taken
/// after a pixel-exact compare of every frame of all three FLIs with ffmpeg 7.1's flic decoder (rgb24, passthrough).
/// No game text or imagery is stored: only hashes, counts and file names.</summary>
public class FliDecoderTests
{
    readonly ITestOutputHelper _out;
    public FliDecoderTests(ITestOutputHelper output) { _out = output; }

    static string Hash(FliDecoder d) => Convert.ToHexString(SHA256.HashData(d.Pixels.Concat(d.Rgb).ToArray()))[..16];

    [GameDataTheory]
    [InlineData("TITLE.FLI", 30, "902F2661FAC6915F", "5C1107637C16E364", 30)]
    [InlineData("INTRO.FLI", 258, "B390F1ACBA3FFF09", "FF39F62D3762F29C", 258)]
    [InlineData("END.FLI", 201, "51C33CFEB2289E57", "51C33CFEB2289E57", 200)]
    public void Frames_decode_to_the_ffmpeg_checked_hashes(string file, int frames, string first, string last, int lcChunks)
    {
        var d = FliDecoder.Load(TestData.PathOf(file));
        Assert.Equal(frames, d.FrameCount);
        Assert.Equal(5 / 70.0, d.FrameSeconds, 6);
        Assert.True(d.Next());
        Assert.Equal(first, Hash(d));
        while (d.FrameIndex < d.FrameCount) Assert.True(d.Next());
        Assert.Equal(last, Hash(d));
        Assert.True(d.Next());  // the ring frame
        Assert.False(d.Next());
        // the real files use only COLOR_64 (frame 0), BRUN (frame 0) and DELTA_FLI
        Assert.Equal(new[] { 11, 12, 15 }, d.ChunkCounts.Keys.OrderBy(k => k).ToArray());
        Assert.Equal(1, d.ChunkCounts[11]);
        Assert.Equal(1, d.ChunkCounts[15]);
        Assert.Equal(lcChunks, d.ChunkCounts[12]);
        _out.WriteLine($"{file}: {d.FrameCount}+1 frames, chunks {string.Join(" ", d.ChunkCounts.OrderBy(k => k.Key).Select(k => $"{k.Key}:{k.Value}"))}");
    }

    /// <summary>The chunk types no retail file uses (COLOR_256, BLACK, COPY, DELTA_FLC), on a hand-built 4x2 FLC.</summary>
    [Fact]
    public void Unused_chunk_types_decode_by_the_autodesk_layout()
    {
        static byte[] Chunk(int type, params byte[] data) => BitConverter.GetBytes(6 + data.Length).Concat(BitConverter.GetBytes((ushort)type)).Concat(data).ToArray();
        static byte[] Frame(params byte[][] chunks)
        {
            var body = chunks.SelectMany(c => c).ToArray();
            return BitConverter.GetBytes(16 + body.Length).Concat(new byte[] { 0xFA, 0xF1, (byte)chunks.Length, 0, 0, 0, 0, 0, 0, 0, 0, 0 }).Concat(body).ToArray();
        }
        var f0 = Frame(Chunk(FliDecoder.ColorFlc, 1, 0, 2, 2, 10, 20, 30, 40, 50, 60), Chunk(FliDecoder.Copy, 1, 2, 3, 4, 5, 6, 7, 8));
        // SS2: 2 lines; line 0: last-pixel word 0x8009, 1 packet skip 1 copy 1 word (7,7); line 1: skip-1-line word 0xFFFF... then 0 packets
        var f1 = Frame(Chunk(FliDecoder.DeltaFlc, 2, 0, 0x09, 0x80, 1, 0, 1, 1, 7, 7, 0, 0));
        var f2 = Frame(Chunk(FliDecoder.Black));
        var body = f0.Concat(f1).Concat(f2).ToArray();
        var head = new byte[128];
        BitConverter.GetBytes(128 + body.Length).CopyTo(head, 0);
        head[4] = 0x12; head[5] = 0xAF; head[6] = 3; head[8] = 4; head[10] = 2; head[12] = 8; head[16] = 50;
        var d = new FliDecoder(head.Concat(body).ToArray(), "synthetic.flc");
        Assert.Equal(0.05, d.FrameSeconds, 6);
        d.Next();
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, d.Pixels);
        Assert.Equal(new byte[] { 10, 20, 30, 40, 50, 60 }, d.Rgb.Skip(6).Take(6).ToArray());
        d.Next();
        Assert.Equal(new byte[] { 1, 7, 7, 9, 5, 6, 7, 8 }, d.Pixels);
        d.Next();
        Assert.All(d.Pixels, p => Assert.Equal(0, p));
    }

    [GameDataFact]
    public void Story_script_names_the_files_the_exe_plays()
    {
        var exe = File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        Assert.Equal(new[] { "DRAKESS4.IMG", "DRAKESS2.IMG", "DRAKESS3.IMG", "DRAKESS6.IMG" }, StoryScript.Stills(exe, 0));
        Assert.Equal(new[] { "ENDSS2.IMG", "ENDSS3.IMG", "ENDSS4.IMG" }, StoryScript.Stills(exe, 1));
        Assert.Equal(new[] { "CRED1.IMG", "CRED2.IMG", "CRED3.IMG", "CRED4.IMG" }, StoryScript.CreditImages(exe));
        foreach (var n in StoryScript.Stills(exe, 0).Concat(StoryScript.Stills(exe, 1)).Concat(StoryScript.CreditImages(exe))) Assert.True(File.Exists(TestData.PathOf(n)), n);
        // the texts: sizes only. Both start with 12 blank lines and end in '\n' (so the last segment is empty).
        int[] chars = { 2036, 502 }, lines = { 85, 51 };
        for (int m = 0; m < 2; m++)
        {
            string t = StoryScript.Text(exe, m);
            Assert.Equal(chars[m], t.Length);
            Assert.Equal(lines[m], t.Split('\n').Length);
            Assert.StartsWith(new string('\n', 12), t);
            Assert.EndsWith("\n", t);
            Assert.All(t, c => Assert.True(c == '\n' || (c >= 32 && c < 127)));
        }
    }

    [GameDataFact]
    public void Ending_scroll_runs_to_its_end_and_only_brightens()
    {
        var g = new GameData(TestData.Dir!);
        var exe = File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        var bg = g.GetImg("ENDSS4.IMG");
        var shades = StoryScript.ShadeTables(bg.Palette);
        var font = g.GetSprite("FONT.SPR");
        string text = StoryScript.Text(exe, 1);
        int step = 0, changed = 0;
        var screen = (byte[])bg.Indices.Clone();
        while (!StoryScript.DrawScroll(screen = (byte[])bg.Indices.Clone(), 320, text, step, font, shades)) step++;
        // the end comes into view when 12 lines are left: (51 segments - 1 - 13) lines of 8 px, give or take one line
        Assert.InRange(step, (50 - 13) * 8, (50 - 12) * 8);
        StoryScript.DrawScroll(screen = (byte[])bg.Indices.Clone(), 320, text, 30 * 8, font, shades);
        for (int i = 0; i < screen.Length; i++)
            if (screen[i] != bg.Indices[i])
            {
                changed++;
                Assert.InRange(i / 320, StoryScript.ClipTop, StoryScript.ClipBottom);
                int before = bg.Palette.R(bg.Indices[i]) + bg.Palette.G(bg.Indices[i]) + bg.Palette.B(bg.Indices[i]);
                Assert.True(bg.Palette.R(screen[i]) + bg.Palette.G(screen[i]) + bg.Palette.B(screen[i]) >= before);
            }
        Assert.True(changed > 500, $"only {changed} pixels brightened");
        _out.WriteLine($"ending text end in view at step {step}; step 240 brightens {changed} pixels");
    }
}
