using System.Security.Cryptography;
using Quarantine.Formats;

public class ImageTests
{
    [GameDataTheory]
    [MemberData(nameof(SprFiles))]
    public void EverySprParsesAndConsumesFile(string name)
    {
        var spr = SprFile.Load(TestData.PathOf(name)); // Read throws unless the entries add up to the file size exactly
        long sum = 1 + 2 * spr.Frames.Count;
        foreach (var f in spr.Frames)
        {
            Assert.Equal(f.Width * f.Height, f.Pixels.Length);
            sum += f.Pixels.Length;
        }
        Assert.Equal(new FileInfo(TestData.PathOf(name)).Length, sum);
    }
    public static IEnumerable<object[]> SprFiles() => TestData.Files("SPR");

    [GameDataTheory]
    [MemberData(nameof(ImgFiles))]
    public void EveryImagexDecodes_MissilThrows(string name)
    {
        string path = TestData.PathOf(name);
        if (name.StartsWith("MISSIL", StringComparison.OrdinalIgnoreCase))
        {
            using (var f = File.OpenRead(path)) Assert.False(ImgFile.IsImagex(f));
            var ex = Assert.Throws<FormatException>(() => ImgFile.Load(path));
            Assert.Contains("not an IMAGEX image", ex.Message);
            return;
        }
        var img = ImgFile.Load(path);
        Assert.Equal(320, img.Width);
        Assert.Equal(200, img.Height);
        Assert.Equal(img.ImageWidth * img.ImageHeight, img.Indices.Length);
        Assert.Equal(320 * 200, img.Indices.Length);
        Assert.Equal(256, img.Palette.Rgb.Length / 3);
    }
    public static IEnumerable<object[]> ImgFiles() => TestData.Files("IMG");

    [GameDataFact]
    public void FloorPaletteHas256Entries()
    {
        var pal = Palette.FromImg(ImgFile.Load(TestData.PathOf("FLOOR.IMG")));
        Assert.Equal(768, pal.Raw.Length);
        Assert.Equal(1024, pal.ToRgba32(index0Transparent: true).Length);
        Assert.Equal(0, pal.ToRgba32(true)[3]);
        Assert.Equal(255, pal.ToRgba32(false)[3]);
    }

    // Golden: produced by tools/make_golden.ps1 (default args), which builds reference/quarantine-decode/spr2ppm.c (GPL, run only)
    // with MSYS2 ucrt64 gcc and runs `spr2ppm FLOOR.IMG WALL1.SPR` on the CD v1994-09 data. It writes 12 P3 PPMs (64x64);
    // the hash is SHA-256 over their RGB samples concatenated in frame order (147,456 bytes). RGB is compared, not indices,
    // because the palette may have duplicate colours.
    const string WallGoldenSha256 = "35397c6fa7f28f6616a11dd7edcb570976171b66d37d295e0f6f82f9c96aa43f";

    [GameDataFact]
    public void Wall1MatchesQuarantineDecodeGolden()
    {
        var pal = Palette.FromImg(ImgFile.Load(TestData.PathOf("FLOOR.IMG")));
        var spr = SprFile.Load(TestData.PathOf("WALL1.SPR"));
        var rgb = new List<byte>();
        foreach (var f in spr.Frames)
            foreach (var i in f.Pixels) { rgb.Add(pal.R(i)); rgb.Add(pal.G(i)); rgb.Add(pal.B(i)); }
        Assert.Equal(147456, rgb.Count);
        Assert.Equal(WallGoldenSha256, Convert.ToHexString(SHA256.HashData(rgb.ToArray())).ToLowerInvariant());
    }

    [Fact]
    public void SyntheticSpr_ParsesAndDeplanarizes()
    {
        // 2 entries: 4x2 and 1x1. Entry 0 stored planar: plane p, row y holds pixel (p, y).
        byte[] b = { 2, 4, 2, 1, 1, /*p0*/ 10, 20, /*p1*/ 11, 21, /*p2*/ 12, 22, /*p3*/ 13, 23, 99 };
        var spr = SprFile.Read(new MemoryStream(b));
        Assert.Equal(2, spr.Frames.Count);
        Assert.Equal(new byte[] { 10, 20, 11, 21, 12, 22, 13, 23 }, spr.Frames[0].Pixels);
        Assert.Equal(new byte[] { 10, 11, 12, 13, 20, 21, 22, 23 }, spr.Frames[0].Deplanarize());
        Assert.Equal(new byte[] { 99 }, spr.Frames[1].Pixels);
        Assert.Throws<InvalidOperationException>(() => spr.Frames[1].Deplanarize());
    }

    [Fact]
    public void MalformedSpr_Throws()
    {
        Assert.Throws<FormatException>(() => SprFile.Read(new MemoryStream(new byte[] { 1, 2, 2, 0, 0, 0 })));    // 3 of 4 pixels
        Assert.Throws<FormatException>(() => SprFile.Read(new MemoryStream(new byte[] { 1, 1, 1, 0, 0 })));       // 1 extra byte
        Assert.Throws<FormatException>(() => SprFile.Read(new MemoryStream(new byte[] { 3, 1 })));                // short directory
    }

    // 2x2 IMAGEX with pixels 0,1,1,0. Min code 2 (clear 4, end 5). Codes: 4,0,1,1 at 3 bits; adding entry 7 bumps width
    // to 4 bits; then 0,5 at 4 bits. LSB-first packing gives 44 02 05 (worked by hand).
    static byte[] TinyImagex(byte[] lzw, byte imageFlags = 0)
    {
        var ms = new MemoryStream();
        ms.Write("IMAGEX"u8);
        ms.Write(new byte[] { 2, 0, 2, 0, 0x87, 0, 0 });
        ms.Write(new byte[768]);
        ms.Write(new byte[] { 0x21, 0xFE, 2, (byte)'h', (byte)'i', 0 });            // comment extension
        ms.Write(new byte[] { 0x2C, 0, 0, 0, 0, 2, 0, 2, 0, imageFlags, 2, (byte)lzw.Length });
        ms.Write(lzw);
        ms.Write(new byte[] { 0, 0x3B, 0xAA });                                      // terminator, trailer, 1 trailing byte
        return ms.ToArray();
    }

    [Fact]
    public void SyntheticGif_DecodesWithCodeWidthGrowth()
    {
        var img = ImgFile.Read(new MemoryStream(TinyImagex(new byte[] { 0x44, 0x02, 0x05 })));
        Assert.Equal(new byte[] { 0, 1, 1, 0 }, img.Indices);
        Assert.True(img.LzwEndCode);
        Assert.Single(img.Extensions);
        Assert.Equal(0xFE, img.Extensions[0].Label);
        Assert.Equal(new byte[] { 0xAA }, img.TrailingBytes);
    }

    [Fact]
    public void SyntheticGif_KwKwKAndInterlace()
    {
        // Pixels 1,1,1,0: codes 4,1,6(=next, KwKwK "1,1"),0,5. After 1: nothing added; after 6: add 6, after 0: add 7 -> 4 bits; 5 at 4 bits.
        // bits: 100 100 011 000 1010 -> byte0 = 0b00_100_100 ... computed below.
        var codes = new (int code, int bits)[] { (4, 3), (1, 3), (6, 3), (0, 3), (5, 4) };
        var lzw = Pack(codes);
        var lin = ImgFile.Read(new MemoryStream(TinyImagex(lzw))).Indices;
        Assert.Equal(new byte[] { 1, 1, 1, 0 }, lin);
        // Same stream, interlaced flag: 2 rows -> pass 1 row 0, pass 4 row 1: same row order for h=2.
        Assert.Equal(lin, ImgFile.Read(new MemoryStream(TinyImagex(lzw, 0x40))).Indices);
    }

    static byte[] Pack((int code, int bits)[] codes)
    {
        var o = new List<byte>();
        int acc = 0, n = 0;
        foreach (var (c, b) in codes)
        {
            acc |= c << n; n += b;
            while (n >= 8) { o.Add((byte)acc); acc >>= 8; n -= 8; }
        }
        if (n > 0) o.Add((byte)acc);
        return o.ToArray();
    }

    [Fact]
    public void MalformedGif_Throws()
    {
        // End code after 1 of 4 pixels.
        Assert.Throws<FormatException>(() => ImgFile.Read(new MemoryStream(TinyImagex(Pack(new[] { (4, 3), (0, 3), (5, 3) })))));
        // Code 7 referenced before it exists.
        Assert.Throws<FormatException>(() => ImgFile.Read(new MemoryStream(TinyImagex(Pack(new[] { (4, 3), (0, 3), (7, 3) })))));
        // Text file, like MISSIL*.IMG.
        Assert.Throws<FormatException>(() => ImgFile.Read(new MemoryStream(":\r\n,60\r\n"u8.ToArray())));
        Assert.Throws<FormatException>(() => Palette.FromVga6(Enumerable.Repeat((byte)64, 768).ToArray()));
    }
}
