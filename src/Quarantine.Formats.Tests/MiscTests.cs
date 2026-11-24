using Quarantine.Formats;
using Xunit.Abstractions;

public class MiscTests
{
    readonly ITestOutputHelper log;
    public MiscTests(ITestOutputHelper log) => this.log = log;

    public static IEnumerable<object[]> Voc => TestData.Files("VOC");
    public static IEnumerable<object[]> Enc => TestData.Files("ENC");
    public static IEnumerable<object[]> FliFiles => TestData.Files("FLI");
    public static IEnumerable<object[]> ZzzFiles => TestData.Files("ZZZ");
    public static IEnumerable<object[]> KpgFiles => TestData.Files("KPG");
    public static IEnumerable<object[]> GamFiles => TestData.Files("GAM");

    // ---- real data ----

    [GameDataFact]
    public void FileCounts()
    {
        Assert.Equal(38, Voc.Count());
        Assert.Equal(10, Enc.Count());
        Assert.Equal(3, FliFiles.Count());
        Assert.Equal(4, ZzzFiles.Count());
        Assert.Equal(4, KpgFiles.Count());
        Assert.Equal(5, GamFiles.Count());
    }

    [GameDataTheory, MemberData(nameof(Voc))]
    public void Voc_ParsesAndAccountsForEveryByte(string file)
    {
        var path = TestData.PathOf(file);
        var v = Quarantine.Formats.Voc.Load(path);
        long len = new FileInfo(path).Length;
        long covered = v.DataOffset + v.Blocks.Sum(b => b.Type == 0 ? 1 : 4 + b.Body.Length) + v.Trailing.Length;
        Assert.Equal(len, covered);
        Assert.Equal(0x1A, v.DataOffset);
        Assert.Equal(1, v.Blocks[0].Type);
        Assert.True(v.SampleRate > 0);
        Assert.NotEmpty(v.Pcm8Unsigned);
        Assert.Equal(new byte[] { 1, 0 }, v.Blocks.Select(b => b.Type).ToArray()); // every file: one sound block + terminator
        Assert.Empty(v.Trailing);
        Assert.Contains(v.SampleRate, new[] { 8000, 10989, 11111, 22222 });
        log.WriteLine($"{file}: ver 0x{v.Version:X4}/0x{v.VersionCheck:X4} rate {v.SampleRate} tc {v.Blocks[0].Body[0]} blocks [{string.Join(",", v.Blocks.Select(b => b.Type))}] term {v.HasTerminator} trailing {v.Trailing.Length} pcm {v.Pcm8Unsigned.Length}");
    }

    [GameDataTheory, MemberData(nameof(Enc))]
    public void Enc_ParsesByName(string file)
    {
        var e = EncFile.Load(TestData.PathOf(file));
        switch (e.Kind)
        {
            case EncKind.FareText:
                Assert.All(e.Decoded, c => Assert.True(c == '\r' || c == '\n' || c == '\t' || (c >= 0x20 && c < 0x7F), $"non-printable 0x{c:X2}"));
                Assert.Equal(e.Raw.Length, e.Decoded.Length);
                log.WriteLine($"{file}: FareText {e.Lines.Count} lines, ends with CRLF: {e.Lines[^1] == ""}");
                break;
            case EncKind.PasswordTable:
                Assert.Equal(468, e.Passwords.Length);
                log.WriteLine($"{file}: {e.Passwords.Length} records, speed range {e.Passwords.Min(r => r[1])}..{e.Passwords.Max(r => r[1])}");
                break;
            case EncKind.PlainWords:
                Assert.Equal(e.Raw.Length, e.Words.Length * 2 + e.Trailing.Length);
                log.WriteLine($"{file}: {e.Words.Length} words, trailing {e.Trailing.Length}");
                break;
            default:
                Assert.Equal("GAME.ENC", file.ToUpperInvariant());
                log.WriteLine($"{file}: Unknown, {e.Raw.Length} raw bytes");
                break;
        }
    }

    [GameDataFact]
    public void Enc_KnownFacts()
    {
        Assert.Equal(250, EncFile.Load(TestData.PathOf("BSTOCK.ENC")).Words.Length);
        Assert.Equal(1365, EncFile.Load(TestData.PathOf("ENEMY.ENC")).Words.Length);
        Assert.Equal(EncKind.Unknown, EncFile.KindFor("GAME.ENC"));
        Assert.Equal(EncKind.FareText, EncFile.KindFor("fare3.enc"));
    }

    [GameDataTheory, MemberData(nameof(FliFiles))]
    public void Fli_HeaderAndFrameWalk(string file)
    {
        var expected = new Dictionary<string, int> { ["TITLE.FLI"] = 30, ["INTRO.FLI"] = 258, ["END.FLI"] = 201 };
        var f = Fli.Load(TestData.PathOf(file));
        Assert.Equal(Fli.MagicFli, f.Magic);
        Assert.Equal(expected[file.ToUpperInvariant()], f.FrameCount);
        Assert.Equal((320, 200, 8), ((int)f.Width, (int)f.Height, (int)f.Depth));
        Assert.Equal(5u, f.Speed);
        Assert.Equal(128, f.FirstFrameOffset);
        Assert.Equal((uint)f.FileLength, f.Size);
        Assert.Equal(f.FileLength, f.FirstFrameOffset + f.Frames.Sum(x => (long)x.Size) + f.TrailingBytes);
        Assert.Equal(f.FrameCount + 1, f.Frames.Count); // the "uncovered" bytes are the FLI ring frame
        Assert.Equal(0, f.TrailingBytes);
        log.WriteLine($"{file}: declared {f.FrameCount}, walked {f.Frames.Count} (extra {f.Frames.Count - f.FrameCount}, last frame size {f.Frames[^1].Size}), flags 0x{f.Flags:X}, trailing {f.TrailingBytes}");
    }

    [GameDataTheory, MemberData(nameof(ZzzFiles))]
    public void Zzz_DecodesTo64000(string file)
    {
        var path = TestData.PathOf(file);
        var z = Zzz.Load(path);
        Assert.Equal(64000, z.Pixels.Length);
        Assert.Equal(768, z.Palette6.Length);
        Assert.All(z.Palette6, c => Assert.InRange(c, 0, 63));
        Assert.Equal(new FileInfo(path).Length, 768 + z.CompressedBytes);
        log.WriteLine($"{file}: {z.CompressedBytes} LZSS bytes consumed → {z.Pixels.Length}, leftover 0");
    }

    [GameDataTheory, MemberData(nameof(KpgFiles))]
    public void Kpg_BlocksAccountForFile(string file)
    {
        var path = TestData.PathOf(file);
        var k = Kpg.Load(path);
        Assert.Equal(new FileInfo(path).Length, 4 + k.Blocks.Sum(b => 2 + b.CompressedLength) + k.Trailing.Length);
        Assert.Equal(32, k.Blocks.Count);
        Assert.Empty(k.Trailing);
        log.WriteLine($"{file}: {k.Blocks.Count} blocks, decoded sizes {string.Join(",", k.Blocks.Select(b => b.Data.Length).Distinct())}, trailing {k.Trailing.Length}");
    }

    [GameDataTheory, MemberData(nameof(GamFiles))]
    public void Gam_EmptySlots(string file)
    {
        var g = Gam.Load(TestData.PathOf(file));
        Assert.True(g.IsEmpty);
        Assert.Equal(16, g.Raw.Length);
    }

    [GameDataFact]
    public void Raw_JunkSetAndMissil()
    {
        var j = RawData.Load(TestData.PathOf("JUNK.SET"));
        Assert.Equal(62998, j.Bytes.Length);
        Assert.Contains("unknown", j.Reason);
        Assert.Contains("MISSIL", RawData.Load(TestData.PathOf("MISSIL0.IMG")).Reason);
    }

    // ---- synthetic ----

    [Fact]
    public void Lzss_LiteralBackrefOverlap()
    {
        // flags 0b0010_0000: 'A','B' literals, then match dist 2 len 5 (code = (5-3)<<11 | 2), overlapping.
        byte[] src = { 0x20, (byte)'A', (byte)'B', 0x02, 0x10 };
        Assert.Equal("ABABABA", System.Text.Encoding.ASCII.GetString(Lzss.Decode(src, 0, src.Length)));
        // dist 1 len 4: run of the last byte.
        byte[] run = { 0x40, (byte)'Z', 0x01, 0x08 };
        Assert.Equal("ZZZZZ", System.Text.Encoding.ASCII.GetString(Lzss.Decode(run, 0, run.Length)));
    }

    [Fact]
    public void Lzss_DistanceBeforeStartThrows()
    {
        byte[] src = { 0x80, 0x05, 0x00 }; // match dist 5 with empty output
        Assert.Throws<FormatException>(() => Lzss.Decode(src, 0, src.Length));
        byte[] cut = { 0x40, 0x41, 0x01 }; // match token has only 1 byte
        Assert.Throws<FormatException>(() => Lzss.Decode(cut, 0, cut.Length));
    }

    static byte[] SyntheticVoc(bool truncate)
    {
        var ms = new MemoryStream();
        ms.Write(System.Text.Encoding.ASCII.GetBytes(Quarantine.Formats.Voc.Magic));
        ms.Write(new byte[] { 0x1A, 0x00, 0x0A, 0x01, 0x29, 0x11 });
        ms.Write(new byte[] { 1, 5, 0, 0, 156, 0, 0x80, 0x81, 0x82 });   // type 1: tc 156 → 10,000 Hz, 3 samples
        ms.Write(new byte[] { 2, 2, 0, 0, 0x7F, 0x7E });                  // type 2 continuation
        ms.Write(new byte[] { 0 });
        var b = ms.ToArray();
        return truncate ? b.AsSpan(0, b.Length - 4).ToArray() : b;
    }

    [Fact]
    public void Voc_TwoBlocks()
    {
        var v = Quarantine.Formats.Voc.Read(new MemoryStream(SyntheticVoc(false)));
        Assert.Equal(10000, v.SampleRate);
        Assert.Equal(new byte[] { 0x80, 0x81, 0x82, 0x7F, 0x7E }, v.Pcm8Unsigned);
        Assert.Equal(new byte[] { 1, 2, 0 }, v.Blocks.Select(b => b.Type).ToArray());
        Assert.True(v.HasTerminator);
        Assert.Empty(v.Trailing);
    }

    [Fact]
    public void Voc_MalformedThrows()
    {
        Assert.Throws<FormatException>(() => Quarantine.Formats.Voc.Read(new MemoryStream(SyntheticVoc(true))));
        Assert.Throws<FormatException>(() => Gam.Read(new MemoryStream(new byte[] { (byte)'0', 1, 2 })));
    }
}
