using Quarantine.Formats;

// Shared export code for Explorer + Cli (the Formats library stays parse-only).
// API contract written by main for step 03; bodies implemented by the export worker (S03-T02).
namespace Quarantine.Export;

/// <summary>Minimal PNG writer (RGBA8, no dependencies; zlib via System.IO.Compression).</summary>
public static class Png
{
    public static byte[] Encode(int width, int height, byte[] rgba) => throw new NotImplementedException();
    public static void Write(string path, int width, int height, byte[] rgba) => File.WriteAllBytes(path, Encode(width, height, rgba));
}

/// <summary>WAV writer for the game's 8-bit unsigned mono PCM.</summary>
public static class Wav
{
    public static byte[] Encode(int sampleRate, byte[] pcm8Unsigned) => throw new NotImplementedException();
    public static void Write(string path, int sampleRate, byte[] pcm8Unsigned) => File.WriteAllBytes(path, Encode(sampleRate, pcm8Unsigned));
}

/// <summary>Lossless JSON of any parsed structure (public properties and fields; byte[] as hex strings).</summary>
public static class JsonDump
{
    public static string ToJson(object parsed) => throw new NotImplementedException();
}

/// <summary>Indexed pixels → RGBA, and which palette a file should be shown with.</summary>
public static class Render
{
    public static byte[] ToRgba(byte[] indices, Palette palette, bool index0Transparent) => throw new NotImplementedException();

    /// <summary>Best palette for a file: the district floor IMG's palette chosen from the file name
    /// (e.g. K* → KFLOOR.IMG); IMGs use their own palette; default = district 0 (FLOOR.IMG).</summary>
    public static Palette PaletteFor(GameData g, string fileName) => throw new NotImplementedException();
}

public sealed record ExportResult(int FilesWritten, IReadOnlyList<string> Errors);

public static class Exporter
{
    public static readonly string[] Types = { "spr", "img", "voc", "enc", "fli", "all" };

    /// <summary>Default output: &lt;repo&gt;/extracted (found by walking up to Quarantine.sln), else ./extracted.</summary>
    public static string DefaultOutDir() => throw new NotImplementedException();

    /// <summary>Exports one game file by type into outDir/&lt;TYPE&gt;/: SPR → one PNG per frame + sheet PNG + JSON metadata;
    /// IMG → PNG; VOC → WAV; ENC → TXT (fare text) or JSON; FLI → MP4 via ffmpeg; anything parseable → JSON.</summary>
    public static ExportResult ExportFile(GameData g, string fileName, string outDir, Action<string>? log = null) => throw new NotImplementedException();

    /// <summary>type: one of Types. Never throws on a single bad file; collects errors instead.</summary>
    public static ExportResult ExportAll(GameData g, string type, string outDir, Action<string>? log = null) => throw new NotImplementedException();

    /// <summary>Parses any known game file into its Formats object (MapFile, SprFile, VocFile, ...) by extension/name.</summary>
    public static object Parse(GameData g, string fileName) => throw new NotImplementedException();
}
