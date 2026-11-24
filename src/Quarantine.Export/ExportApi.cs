using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Quarantine.Formats;

// Shared export code for Explorer + Cli (the Formats library stays parse-only).
// API contract written by main for step 03; bodies implemented by the export worker (S03-T02).
namespace Quarantine.Export;

/// <summary>Minimal PNG writer (RGBA8, no dependencies; zlib via System.IO.Compression).</summary>
public static class Png
{
    public static readonly byte[] Signature = { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A };

    public static byte[] Encode(int width, int height, byte[] rgba)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException($"PNG needs a positive size, got {width}x{height}.");
        if (rgba.Length != width * height * 4) throw new ArgumentException($"rgba must be {width}x{height}x4={width * height * 4} bytes, got {rgba.Length}.");
        var ms = new MemoryStream();
        ms.Write(Signature);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; ihdr[9] = 6; // 8-bit, colour type 6 (RGBA); compression, filter, interlace = 0
        Chunk(ms, "IHDR", ihdr);
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < height; y++)
            {
                zs.WriteByte(0); // filter type 0 (None)
                zs.Write(rgba, y * width * 4, width * 4);
            }
        Chunk(ms, "IDAT", z.ToArray());
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    public static void Write(string path, int width, int height, byte[] rgba) => File.WriteAllBytes(path, Encode(width, height, rgba));

    static void Chunk(Stream s, string type, byte[] data)
    {
        var head = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(head, data.Length);
        Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
        s.Write(head);
        s.Write(data);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(Crc32(0xFFFFFFFF, head.AsSpan(4)), data) ^ 0xFFFFFFFF);
        s.Write(crc);
    }

    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    /// <summary>Running CRC-32 (PNG spec, ISO 3309). Start with 0xFFFFFFFF, XOR the final value with 0xFFFFFFFF.</summary>
    public static uint Crc32(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}

/// <summary>WAV writer for the game's 8-bit unsigned mono PCM.</summary>
public static class Wav
{
    public static byte[] Encode(int sampleRate, byte[] pcm8Unsigned)
    {
        if (sampleRate <= 0) throw new ArgumentException($"sample rate must be positive, got {sampleRate}.");
        var ms = new MemoryStream(44 + pcm8Unsigned.Length + 1);
        var w = new BinaryWriter(ms); // little-endian
        int pad = pcm8Unsigned.Length & 1; // RIFF chunks are word-aligned
        w.Write("RIFF"u8); w.Write(36 + pcm8Unsigned.Length + pad); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); // PCM, mono
        w.Write(sampleRate); w.Write(sampleRate); w.Write((short)1); w.Write((short)8); // byte rate, block align, bits
        w.Write("data"u8); w.Write(pcm8Unsigned.Length); w.Write(pcm8Unsigned);
        if (pad != 0) w.Write((byte)0);
        return ms.ToArray();
    }

    public static void Write(string path, int sampleRate, byte[] pcm8Unsigned) => File.WriteAllBytes(path, Encode(sampleRate, pcm8Unsigned));
}

/// <summary>Lossless JSON of any parsed structure (public properties and fields; byte[] as hex strings).</summary>
public static class JsonDump
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        MaxDepth = 4096, // BSP trees nest deeply
        Converters = { new HexBytes(), new JsonStringEnumConverter(), new MultiDimArrays() },
    };

    public static string ToJson(object parsed) => JsonSerializer.Serialize(parsed, parsed.GetType(), Options);

    sealed class HexBytes : JsonConverter<byte[]>
    {
        public override byte[] Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => Convert.FromHexString(r.GetString()!);
        public override void Write(Utf8JsonWriter w, byte[] v, JsonSerializerOptions o) => w.WriteStringValue(Convert.ToHexString(v));
    }

    /// <summary>T[,] / T[,,] ... as nested arrays (System.Text.Json has no built-in support).</summary>
    sealed class MultiDimArrays : JsonConverterFactory
    {
        public override bool CanConvert(Type t) => t.IsArray && t.GetArrayRank() > 1;
        public override JsonConverter CreateConverter(Type t, JsonSerializerOptions o) => new Conv();

        sealed class Conv : JsonConverter<Array>
        {
            public override bool CanConvert(Type t) => t.IsArray && t.GetArrayRank() > 1;
            public override Array Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => throw new NotSupportedException("multi-dimensional arrays are write-only");
            public override void Write(Utf8JsonWriter w, Array a, JsonSerializerOptions o) => Dim(w, a, new int[a.Rank], 0, o);

            static void Dim(Utf8JsonWriter w, Array a, int[] ix, int d, JsonSerializerOptions o)
            {
                w.WriteStartArray();
                for (ix[d] = 0; ix[d] < a.GetLength(d); ix[d]++)
                    if (d == a.Rank - 1) JsonSerializer.Serialize(w, a.GetValue(ix), a.GetType().GetElementType()!, o);
                    else Dim(w, a, ix, d + 1, o);
                w.WriteEndArray();
            }
        }
    }
}

/// <summary>Indexed pixels → RGBA, and which palette a file should be shown with.</summary>
public static class Render
{
    public static byte[] ToRgba(byte[] indices, Palette palette, bool index0Transparent)
    {
        var lut = palette.ToRgba32(index0Transparent);
        var o = new byte[indices.Length * 4];
        for (int i = 0; i < indices.Length; i++) Buffer.BlockCopy(lut, indices[i] * 4, o, i * 4, 4);
        return o;
    }

    /// <summary>Best palette for a file: the district floor IMG's palette chosen from the file name
    /// (e.g. K* → KFLOOR.IMG); IMGs use their own palette; default = district 0 (FLOOR.IMG).</summary>
    public static Palette PaletteFor(GameData g, string fileName)
    {
        string n = Path.GetFileName(fileName).ToUpperInvariant();
        if (n.EndsWith(".IMG") && g.Has(n) && ImgOrNull(g, n) is { } img) return img.Palette;
        return g.GetImg(PaletteFileFor(n)).Palette;
    }

    /// <summary>The floor IMG whose palette a non-IMG file is drawn with.
    /// Rule: a file named in a district's own table (its 16 wall/object banks from Textures.Districts, its floor IMG
    /// or its sky IMG) gets that district's floor palette, e.g. KWALL3.SPR → KFLOOR.IMG, POBJECT2.SPR → PFLOOR.IMG,
    /// SWALL1.SPR → SFLOOR.IMG. Anything else (sprites, fonts, UI, CITY's own banks) gets district 0's FLOOR.IMG.
    /// A bare prefix is not enough: e.g. KEMOMAP*, PANEL*, SKY.IMG are not district-specific.</summary>
    public static string PaletteFileFor(string fileName)
    {
        string n = Path.GetFileName(fileName).ToUpperInvariant();
        foreach (var d in Textures.Districts)
            if (d.Banks.Contains(n) || d.FloorImg == n || d.SkyImg == n) // SKY.IMG (CITY and SCITY) hits district 0 first
                return d.FloorImg;
        return Textures.Districts[0].FloorImg;
    }

    static ImgFile? ImgOrNull(GameData g, string n)
    {
        using (var s = g.Open(n)) if (!ImgFile.IsImagex(s)) return null; // MISSIL*.IMG are text
        return g.GetImg(n);
    }
}

public sealed record ExportResult(int FilesWritten, IReadOnlyList<string> Errors);

public static class Exporter
{
    public static readonly string[] Types = { "spr", "img", "voc", "enc", "fli", "all" };

    /// <summary>Extensions that are programs/scripts/video containers, not game data formats (validate reports them as skipped).</summary>
    public static readonly string[] NonDataExtensions = { ".EXE", ".386", ".DRV", ".BAT", ".AVI" };

    public static bool IsDataFormat(string fileName) => !NonDataExtensions.Contains(Path.GetExtension(fileName).ToUpperInvariant());

    /// <summary>Default output: &lt;repo&gt;/extracted (found by walking up to Quarantine.sln), else ./extracted.</summary>
    public static string DefaultOutDir()
    {
        foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Quarantine.sln"))) return Path.Combine(d.FullName, "extracted");
        return Path.Combine(Environment.CurrentDirectory, "extracted");
    }

    /// <summary>Exports one game file by type into outDir/&lt;TYPE&gt;/: SPR → one PNG per frame + sheet PNG + JSON metadata;
    /// IMG → PNG; VOC → WAV; ENC → TXT (fare text) or JSON; FLI → MP4 via ffmpeg; anything parseable → JSON.</summary>
    public static ExportResult ExportFile(GameData g, string fileName, string outDir, Action<string>? log = null)
    {
        string name = Path.GetFileName(fileName).ToUpperInvariant();
        string stem = Path.GetFileNameWithoutExtension(name);
        string dir = Path.Combine(outDir, Path.GetExtension(name).TrimStart('.'));
        int written = 0;
        var errors = new List<string>();
        void Out(string file, byte[] bytes) { File.WriteAllBytes(Path.Combine(dir, file), bytes); written++; }
        try
        {
            object parsed = Parse(g, name);
            Directory.CreateDirectory(dir);
            switch (parsed)
            {
                case SprFile spr: ExportSpr(g, name, stem, spr, Out); break;
                case ImgFile img: Out(stem + ".png", Png.Encode(img.ImageWidth, img.ImageHeight, Render.ToRgba(img.Indices, img.Palette, false))); break;
                case Voc voc: Out(stem + ".wav", Wav.Encode(voc.SampleRate, voc.Pcm8Unsigned)); break;
                case EncFile { Kind: EncKind.FareText } enc: Out(stem + ".txt", enc.Decoded); break;
                case Fli: if (Ffmpeg(g.PathOf(name), Path.Combine(dir, stem + ".mp4"), out var err)) written++; else errors.Add($"{name}: {err}"); break;
                case Zzz zzz:
                    Out(stem + ".png", Png.Encode(Zzz.Width, Zzz.Height, Render.ToRgba(zzz.Pixels, Palette.FromVga6(zzz.Palette6), false)));
                    Out(stem + ".json", Encoding.UTF8.GetBytes(JsonDump.ToJson(parsed)));
                    break;
                default: Out(stem + ".json", Encoding.UTF8.GetBytes(JsonDump.ToJson(parsed))); break;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            errors.Add($"{name}: {e.GetType().Name}: {e.Message}");
        }
        foreach (var e in errors) log?.Invoke("ERROR " + e);
        log?.Invoke($"{name}: {written} file(s)");
        return new ExportResult(written, errors);
    }

    /// <summary>type: one of Types. Never throws on a single bad file; collects errors instead.</summary>
    public static ExportResult ExportAll(GameData g, string type, string outDir, Action<string>? log = null)
    {
        type = type.ToLowerInvariant();
        if (!Types.Contains(type)) throw new ArgumentException($"unknown export type '{type}' (expected {string.Join("|", Types)})");
        var exts = type switch { "spr" => new[] { ".SPR", ".NEW" }, "all" => null, _ => new[] { "." + type.ToUpperInvariant() } };
        int written = 0;
        var errors = new List<string>();
        foreach (var f in g.FileNames.Where(f => IsDataFormat(f) && (exts == null || exts.Contains(Path.GetExtension(f)))))
        {
            var r = ExportFile(g, f, outDir, log);
            written += r.FilesWritten;
            errors.AddRange(r.Errors);
        }
        return new ExportResult(written, errors);
    }

    /// <summary>Parses any known game file into its Formats object (MapFile, SprFile, VocFile, ...) by extension/name.</summary>
    /// <remarks>Return types: MAP MapFile, BLK BlkFile, BSP BspFile (against the same-stem BLK), SPR/NEW SprFile, IMG ImgFile
    /// (MISSIL*.IMG and other non-IMAGEX → RawData), VOC Voc, ENC EncFile (GAME.ENC/unknown kinds → RawData), FLI Fli,
    /// DAT whatever DatTables.Load returns, ZZZ Zzz, KPG Kpg, GAM Gam, SET RawData.
    /// Non-data files (NonDataExtensions) and unknown extensions throw NotSupportedException.</remarks>
    public static object Parse(GameData g, string fileName)
    {
        string name = Path.GetFileName(fileName).ToUpperInvariant();
        string path = g.PathOf(name);
        switch (Path.GetExtension(name))
        {
            case ".MAP": return MapFile.Load(path);
            case ".BLK": return BlkFile.Load(path);
            case ".BSP": return BspFile.Load(path, BlkFile.Load(g.PathOf(Path.ChangeExtension(name, ".BLK"))));
            case ".SPR": case ".NEW": return g.GetSprite(name); // GUN1.NEW is SPR format (FORMATS.md)
            case ".IMG":
                using (var s = g.Open(name)) if (!ImgFile.IsImagex(s)) return RawData.Load(path);
                return g.GetImg(name);
            case ".VOC": return Voc.Load(path);
            case ".ENC": return EncFile.KindFor(name) == EncKind.Unknown ? RawData.Load(path) : EncFile.Load(path);
            case ".FLI": return Fli.Load(path);
            case ".DAT": return DatTables.Load(path);
            case ".ZZZ": return Zzz.Load(path);
            case ".KPG": return Kpg.Load(path);
            case ".GAM": return Gam.Load(path);
            case ".SET": return RawData.Load(path);
        }
        throw new NotSupportedException(IsDataFormat(name) ? $"{name}: unknown file type" : $"{name}: not a data format (program/script/video)");
    }

    /// <summary>ffmpeg.exe on PATH, else the known install folder, else null.</summary>
    public static string? FindFfmpeg()
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var d in dirs)
        {
            try { var p = Path.Combine(d.Trim('"'), "ffmpeg.exe"); if (File.Exists(p)) return p; } catch (ArgumentException) { }
        }
        const string known = @"C:\Program Files\ffmpeg-7.1-full_build\bin\ffmpeg.exe";
        return File.Exists(known) ? known : null;
    }

    static bool Ffmpeg(string input, string output, out string error)
    {
        var exe = FindFfmpeg();
        if (exe == null) { error = "ffmpeg not found (not on PATH, not in C:\\Program Files\\ffmpeg-7.1-full_build\\bin); FLI not converted. See docs/SETUP.md."; return false; }
        var psi = new ProcessStartInfo(exe) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "-y", "-loglevel", "error", "-i", input, "-pix_fmt", "yuv420p", output }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEndAsync();
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        error = p.ExitCode == 0 ? "" : $"ffmpeg exit {p.ExitCode}: {err.Trim()}";
        return p.ExitCode == 0;
    }

    static void ExportSpr(GameData g, string name, string stem, SprFile spr, Action<string, byte[]> outFile)
    {
        var layout = SprFile.KnownLayout(name);
        string paletteFile = Render.PaletteFileFor(name);
        var pal = g.GetImg(paletteFile).Palette;
        var pixels = spr.Frames.Select(f => layout == SprLayout.Planar ? f.Deplanarize() : f.Pixels).ToList();

        // Shelf-pack the sheet: rows of frames, wrapping at max(widest frame, 512) px.
        int sheetW = Math.Max(512, spr.Frames.Select(f => f.Width).DefaultIfEmpty(0).Max()), x = 0, y = 0, rowH = 0;
        var pos = new (int X, int Y)[spr.Frames.Count];
        for (int i = 0; i < spr.Frames.Count; i++)
        {
            var f = spr.Frames[i];
            if (x > 0 && x + f.Width > sheetW) { x = 0; y += rowH + 1; rowH = 0; }
            pos[i] = (x, y);
            x += f.Width + 1; rowH = Math.Max(rowH, f.Height);
        }
        int sheetH = y + rowH;
        var frames = new List<object>();
        var sheet = sheetH > 0 ? new byte[sheetW * sheetH] : null; // index 0 = transparent background
        for (int i = 0; i < spr.Frames.Count; i++)
        {
            var f = spr.Frames[i];
            bool empty = f.Width == 0 || f.Height == 0;
            frames.Add(new { index = i, w = f.Width, h = f.Height, x = pos[i].X, y = pos[i].Y, png = empty ? null : $"{stem}_{i:D3}.png" });
            if (empty) continue;
            outFile($"{stem}_{i:D3}.png", Png.Encode(f.Width, f.Height, Render.ToRgba(pixels[i], pal, true)));
            for (int r = 0; r < f.Height; r++) Buffer.BlockCopy(pixels[i], r * f.Width, sheet!, (pos[i].Y + r) * sheetW + pos[i].X, f.Width);
        }
        if (sheet != null) outFile(stem + "_sheet.png", Png.Encode(sheetW, sheetH, Render.ToRgba(sheet, pal, true)));
        var meta = new
        {
            file = name,
            layout = layout switch { SprLayout.Planar => "planar", SprLayout.Linear => "linear", _ => "unknown" }, // unknown → exported linear
            palette = paletteFile,
            sheet = sheet != null ? new { png = stem + "_sheet.png", w = sheetW, h = sheetH } : null,
            frames,
        };
        outFile(stem + ".json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true })));
    }
}
