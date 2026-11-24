using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Quarantine.Export;
using Quarantine.Formats;

public class ExportTests
{
    [Fact]
    public void Png_StructureAndCrc()
    {
        var rgba = Enumerable.Range(0, 3 * 2 * 4).Select(i => (byte)i).ToArray();
        var png = Png.Encode(3, 2, rgba);
        Assert.Equal(Png.Signature, png[..8]);

        var chunks = new List<(string Type, byte[] Data)>();
        for (int p = 8; p < png.Length;)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(p));
            var typeAndData = png.AsSpan(p + 4, 4 + len);
            uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(p + 8 + len));
            Assert.Equal(crc, Png.Crc32(0xFFFFFFFF, typeAndData) ^ 0xFFFFFFFF);
            chunks.Add((Encoding.ASCII.GetString(typeAndData[..4]), typeAndData[4..].ToArray()));
            p += 12 + len;
        }
        Assert.Equal(new[] { "IHDR", "IDAT", "IEND" }, chunks.Select(c => c.Type));
        var ihdr = chunks[0].Data;
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(ihdr));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(ihdr.AsSpan(4)));
        Assert.Equal(new byte[] { 8, 6, 0, 0, 0 }, ihdr[8..]);

        // Known CRC: IEND chunk is always AE 42 60 82.
        Assert.Equal(new byte[] { 0xAE, 0x42, 0x60, 0x82 }, png[^4..]);

        // IDAT inflates to filter byte 0 + one row per scanline.
        var raw = new MemoryStream();
        using (var z = new ZLibStream(new MemoryStream(chunks[1].Data), CompressionMode.Decompress)) z.CopyTo(raw);
        Assert.Equal(new byte[] { 0 }.Concat(rgba[..12]).Concat(new byte[] { 0 }).Concat(rgba[12..]), raw.ToArray());

        Assert.Throws<ArgumentException>(() => Png.Encode(0, 1, Array.Empty<byte>()));
        Assert.Throws<ArgumentException>(() => Png.Encode(2, 2, new byte[15]));
    }

    [Fact]
    public void Wav_Header()
    {
        var w = Wav.Encode(11111, new byte[] { 0x80, 0x81, 0x82 });
        Assert.Equal("RIFF", Encoding.ASCII.GetString(w, 0, 4));
        Assert.Equal(w.Length - 8, BitConverter.ToInt32(w, 4));
        Assert.Equal("WAVEfmt ", Encoding.ASCII.GetString(w, 8, 8));
        Assert.Equal(16, BitConverter.ToInt32(w, 16));
        Assert.Equal(1, BitConverter.ToInt16(w, 20));      // PCM
        Assert.Equal(1, BitConverter.ToInt16(w, 22));      // mono
        Assert.Equal(11111, BitConverter.ToInt32(w, 24));
        Assert.Equal(11111, BitConverter.ToInt32(w, 28));  // byte rate
        Assert.Equal(1, BitConverter.ToInt16(w, 32));      // block align
        Assert.Equal(8, BitConverter.ToInt16(w, 34));
        Assert.Equal("data", Encoding.ASCII.GetString(w, 36, 4));
        Assert.Equal(3, BitConverter.ToInt32(w, 40));
        Assert.Equal(new byte[] { 0x80, 0x81, 0x82, 0 }, w[44..]); // odd length padded
    }

    [Fact]
    public void JsonDump_HexBytesEnumsAnd2D()
    {
        var doc = JsonDocument.Parse(JsonDump.ToJson(new { B = new byte[] { 0xAB, 0x01 }, E = SprLayout.Planar, M = new byte[,] { { 1, 2 }, { 3, 4 } } }));
        Assert.Equal("AB01", doc.RootElement.GetProperty("B").GetString());
        Assert.Equal("Planar", doc.RootElement.GetProperty("E").GetString());
        Assert.Equal("[[1,2],[3,4]]", doc.RootElement.GetProperty("M").GetRawText().Replace(" ", "").Replace("\r", "").Replace("\n", ""));
    }

    static IEnumerable<string> DataFiles(GameData g) => g.FileNames.Where(Exporter.IsDataFormat);

    /// <summary>Same rule as `validate`: every data file parses (RawData for undecoded formats); programs/scripts are skipped.</summary>
    [GameDataFact]
    public void Parse_EveryDataFile()
    {
        var g = new GameData(TestData.Dir!);
        var failures = new List<string>();
        foreach (var f in DataFiles(g))
            try { Exporter.Parse(g, f); } catch (Exception e) { failures.Add($"{f}: {e.Message}"); }
        Assert.Empty(failures);
        Assert.IsType<RawData>(Exporter.Parse(g, "MISSIL0.IMG"));
        Assert.Throws<NotSupportedException>(() => Exporter.Parse(g, "SKIPIT.EXE"));
    }

    /// <summary>JsonDump on one file of each parsed type (covers every DAT class, BSP trees, 2-D TEXTURE flags).</summary>
    [GameDataFact]
    public void JsonDump_OneOfEachParsedType()
    {
        var g = new GameData(TestData.Dir!);
        var byType = DataFiles(g).Select(f => Exporter.Parse(g, f)).GroupBy(o => o.GetType()).ToList();
        Assert.True(byType.Count >= 20, $"only {byType.Count} parsed types");
        foreach (var grp in byType)
        {
            var json = JsonDump.ToJson(grp.First());
            using var doc = JsonDocument.Parse(json);
            Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
        }
        var tex = JsonDocument.Parse(JsonDump.ToJson(Exporter.Parse(g, "TEXTURE0.DAT"))).RootElement.GetProperty("Flags");
        Assert.Equal(TextureFlagsDat.Banks, tex.GetArrayLength());
        Assert.Equal(TextureFlagsDat.Images, tex[0].GetArrayLength());
    }

    [GameDataFact]
    public void Render_PaletteRule()
    {
        Assert.Equal("KFLOOR.IMG", Render.PaletteFileFor("KWALL3.SPR"));
        Assert.Equal("PFLOOR.IMG", Render.PaletteFileFor("POBJECT2.SPR"));
        Assert.Equal("SFLOOR.IMG", Render.PaletteFileFor("SOBJECTS.SPR"));
        Assert.Equal("FLOOR.IMG", Render.PaletteFileFor("KEMOMAP1.ZZZ"));
        Assert.Equal("FLOOR.IMG", Render.PaletteFileFor("BFONT1.SPR"));
        var g = new GameData(TestData.Dir!);
        Assert.Same(g.GetImg("CAB.IMG").Palette, Render.PaletteFor(g, "CAB.IMG"));
        Assert.Same(g.GetImg("JFLOOR.IMG").Palette, Render.PaletteFor(g, "JWALL1.SPR"));
    }

    [GameDataFact]
    public void ExportFile_SprAndVoc_ToTempDir()
    {
        var g = new GameData(TestData.Dir!);
        string dir = Path.Combine(Path.GetTempPath(), "qexport_" + Guid.NewGuid().ToString("N"));
        try
        {
            var r = Exporter.ExportFile(g, "KWALL1.SPR", dir);
            Assert.Empty(r.Errors);
            int n = g.GetSprite("KWALL1.SPR").Frames.Count;
            Assert.Equal(n + 2, r.FilesWritten);
            var meta = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "SPR", "KWALL1.json"))).RootElement;
            Assert.Equal("linear", meta.GetProperty("layout").GetString());
            Assert.Equal(n, meta.GetProperty("frames").GetArrayLength());
            Assert.Equal("unknown", JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "SPR", ExportSprJson(g, dir)))).RootElement.GetProperty("layout").GetString());
            Assert.Empty(Exporter.ExportFile(g, "AARGH1.VOC", dir).Errors);
            Assert.True(File.Exists(Path.Combine(dir, "VOC", "AARGH1.wav")));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    // Exports the first SPR with no known layout and returns its JSON file name.
    static string ExportSprJson(GameData g, string dir)
    {
        var name = g.FileNames.First(f => f.EndsWith(".SPR") && SprFile.KnownLayout(f) == null);
        Assert.Empty(Exporter.ExportFile(g, name, dir).Errors);
        return Path.GetFileNameWithoutExtension(name) + ".json";
    }
}
