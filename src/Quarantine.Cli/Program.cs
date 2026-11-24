using Quarantine.Formats;

static int Usage()
{
    Console.WriteLine("""
        Quarantine.Cli <command>
          inventory [dir] [--diff otherDir] [--out file.md]   list every file (size, SHA-1); dir defaults to %QUARANTINE_DOS_DIR%
          nrg2cue <image.nrg> <outDir>                        split a Nero image into ISO + audio tracks + .cue for DOSBox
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
        default:
            return Usage();
    }
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
{
    Console.Error.WriteLine("Error: " + e.Message);
    return 2;
}
