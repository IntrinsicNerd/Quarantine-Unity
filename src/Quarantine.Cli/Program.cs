using System.Diagnostics;
using Quarantine.Export;
using Quarantine.Formats;

static int Usage()
{
    Console.WriteLine("""
        Quarantine.Cli <command>
          inventory [dir] [--diff otherDir] [--out file.md]   list every file (size, SHA-1); dir defaults to %QUARANTINE_DOS_DIR%
          nrg2cue <image.nrg> <outDir>                        split a Nero image into ISO + audio tracks + .cue for DOSBox
          export --type spr|img|voc|enc|fli|all [--out dir] [--data dir]
                                                              export game files (PNG/WAV/TXT/MP4/JSON); out defaults to <repo>/extracted
          export-surfaces --out dir [--data dir]                      the 64x64 world surfaces, 3x3 tiled (texture upscaling input)
          dump-json <file> [--data dir]                       print one parsed file as JSON
          validate [--data dir]                               parse every file in the data dir; pass/fail table by extension
        --data defaults to %QUARANTINE_DOS_DIR%.
        """);
    return 1;
}

static string? Opt(List<string> a, string name)
{
    int i = a.IndexOf(name);
    if (i < 0) return null;
    if (i + 1 >= a.Count) throw new ArgumentException($"{name} needs a value");
    string v = a[i + 1];
    a.RemoveRange(i, 2);
    return v;
}

static GameData Data(List<string> a)
{
    string? dir = Opt(a, "--data") ?? Environment.GetEnvironmentVariable(GameData.EnvVar);
    if (string.IsNullOrEmpty(dir)) throw new ArgumentException($"No --data folder given and {GameData.EnvVar} is not set. See docs/SETUP.md.");
    return new GameData(dir);
}

var args_ = args.ToList();
if (args_.Count == 0) return Usage();
string cmd = args_[0];
args_.RemoveAt(0);
try
{
    switch (cmd)
    {
        case "inventory":
        {
            string? diff = Opt(args_, "--diff"), output = Opt(args_, "--out");
            string? dir = args_.FirstOrDefault() ?? Environment.GetEnvironmentVariable("QUARANTINE_DOS_DIR");
            if (string.IsNullOrEmpty(dir)) { Console.Error.WriteLine("No folder given and QUARANTINE_DOS_DIR is not set. See docs/SETUP.md."); return 2; }
            var files = Inventory.Scan(dir);
            string md = Inventory.ToMarkdown(dir, files, diff, diff == null ? null : Inventory.Scan(diff));
            if (output == null) Console.Write(md); else { File.WriteAllText(output, md); Console.WriteLine($"{files.Count} files -> {output}"); }
            return 0;
        }
        case "nrg2cue" when args_.Count == 2:
            Console.WriteLine("Wrote " + NrgImage.SplitToCue(args_[0], args_[1], Console.WriteLine));
            return 0;
        case "export":
        {
            string type = Opt(args_, "--type") ?? throw new ArgumentException("export needs --type " + string.Join("|", Exporter.Types));
            string outDir = Opt(args_, "--out") ?? Exporter.DefaultOutDir();
            var g = Data(args_);
            var sw = Stopwatch.StartNew();
            var r = Exporter.ExportAll(g, type, outDir, Console.WriteLine);
            Console.WriteLine($"{r.FilesWritten} files written to {outDir} in {sw.Elapsed.TotalSeconds:F1} s, {r.Errors.Count} error(s).");
            foreach (var e in r.Errors) Console.Error.WriteLine("  " + e);
            return r.Errors.Count == 0 ? 0 : 3;
        }
        case "export-surfaces":
        {
            // S10-T06: the upscaler's input (tools/upscale_textures.ps1). Writes outside the repo only.
            string outDir = Opt(args_, "--out") ?? throw new ArgumentException("export-surfaces needs --out <folder>");
            var g = Data(args_);
            int n = SurfaceExport.Write(g, outDir, Console.WriteLine);
            Console.WriteLine($"{n} surfaces written to {outDir}");
            return 0;
        }
        case "dump-json" when args_.Count >= 1:
        {
            string file = args_[0];
            args_.RemoveAt(0);
            var g = Data(args_);
            Console.WriteLine(JsonDump.ToJson(Exporter.Parse(g, Path.GetFileName(file))));
            return 0;
        }
        case "validate":
            return Validate(Data(args_));
        default:
            return Usage();
    }
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or FormatException)
{
    Console.Error.WriteLine("Error: " + e.Message);
    return 2;
}

static int Validate(GameData g)
{
    var rows = new SortedDictionary<string, int[]>(); // ext -> pass, raw, skipped, fail
    var failures = new List<string>();
    foreach (var f in g.FileNames)
    {
        string ext = Path.GetExtension(f).ToUpperInvariant();
        if (!rows.TryGetValue(ext, out var c)) rows[ext] = c = new int[4];
        if (!Exporter.IsDataFormat(f)) { c[2]++; continue; }
        try { c[Exporter.Parse(g, f) is RawData ? 1 : 0]++; }
        catch (Exception e) { c[3]++; failures.Add($"{f}: {e.GetType().Name}: {e.Message}"); }
    }
    Console.WriteLine($"{"ext",-6}{"files",7}{"pass",7}{"raw",7}{"skipped",9}{"fail",7}");
    foreach (var (ext, c) in rows) Console.WriteLine($"{ext,-6}{c.Sum(),7}{c[0],7}{c[1],7}{c[2],9}{c[3],7}");
    int[] t = Enumerable.Range(0, 4).Select(i => rows.Values.Sum(c => c[i])).ToArray();
    Console.WriteLine($"{"TOTAL",-6}{t.Sum(),7}{t[0],7}{t[1],7}{t[2],9}{t[3],7}");
    Console.WriteLine("raw = parsed as RawData (format not decoded: MISSIL*.IMG text, GAME.ENC, JUNK.SET); skipped = not a data format (EXE/386/DRV/BAT/AVI).");
    foreach (var f in failures) Console.WriteLine("FAIL " + f);
    return failures.Count == 0 ? 0 : 3;
}
