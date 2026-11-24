using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Quarantine.Formats
{
    /// <summary>Entry point to a Quarantine data folder: finds files case-insensitively and loads them as typed, cached objects.</summary>
    public sealed class GameData
    {
        public const string EnvVar = "QUARANTINE_DOS_DIR";
        /// <summary>Files whose absence means "this isn't a Quarantine install".</summary>
        public static readonly string[] RequiredFiles = { "SKIPIT.EXE", "CITY.MAP", "CITY.BLK", "FLOOR.IMG" };

        readonly Dictionary<string, string> files;   // UPPER name -> full path
        readonly Dictionary<string, object> cache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public string Root { get; }

        public GameData(string root)
        {
            if (string.IsNullOrEmpty(root)) throw new ArgumentException($"No game folder given and {EnvVar} is not set (see docs/SETUP.md).");
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Game folder not found: {root}");
            Root = root;
            files = Directory.EnumerateFiles(root).ToDictionary(p => Path.GetFileName(p).ToUpperInvariant(), p => p);
            var missing = RequiredFiles.Where(f => !Has(f)).ToArray();
            if (missing.Length > 0)
                throw new FileNotFoundException($"{root} doesn't look like a Quarantine install (missing {string.Join(", ", missing)}). Point {EnvVar} at the folder with SKIPIT.EXE.");
        }

        /// <summary>Uses %QUARANTINE_DOS_DIR%.</summary>
        public static GameData FromEnvironment() => new GameData(Environment.GetEnvironmentVariable(EnvVar) ?? "");

        public IEnumerable<string> FileNames => files.Keys.OrderBy(k => k, StringComparer.Ordinal);
        public bool Has(string name) => files.ContainsKey(name.ToUpperInvariant());
        public string PathOf(string name) =>
            files.TryGetValue(name.ToUpperInvariant(), out var p) ? p : throw new FileNotFoundException($"{name} not found in {Root}");
        public Stream Open(string name) => File.OpenRead(PathOf(name));

        /// <summary>Districts whose MAP and BLK are present, in engine index order.</summary>
        public DistrictInfo[] GetDistricts() => Textures.Districts.Where(d => Has(d.MapFile) && Has(d.BlkFile)).ToArray();

        public MapFile GetMap(DistrictInfo d) => Get(d.MapFile, MapFile.Load);
        public BlkFile GetBlk(DistrictInfo d) => Get(d.BlkFile, BlkFile.Load);
        public SprFile GetSprite(string name) => Get(name, SprFile.Load);
        public ImgFile GetImg(string name) => Get(name, ImgFile.Load);
        public TextureFlagsDat GetTextureFlags(DistrictInfo d) => Get(d.TextureDat, TextureFlagsDat.Load);

        /// <summary>The district palette = its floor IMG's colour table (docs/FORMATS.md, Palette).</summary>
        public Palette GetPalette(DistrictInfo d) => GetImg(d.FloorImg).Palette;
        public Palette GetPalette() => GetPalette(Textures.Districts[0]);

        /// <summary>Wall/object SPR for a material or placement bank number in this district.</summary>
        public SprFile GetBank(DistrictInfo d, int bank) =>
            bank >= 0 && bank < d.Banks.Length ? GetSprite(d.Banks[bank]) : throw new ArgumentOutOfRangeException(nameof(bank), bank, "bank must be 0-15");

        /// <summary>Extensions that are programs/scripts/video, not game data (skipped by validate).</summary>
        public static readonly string[] NonDataExtensions = { ".EXE", ".386", ".DRV", ".BAT", ".AVI" };

        public static bool IsDataFormat(string fileName) => !NonDataExtensions.Contains(Path.GetExtension(fileName).ToUpperInvariant());

        /// <summary>Parses any known game file into its Formats object (MapFile, SprFile, Voc, ...) by extension/name.
        /// Formats nobody has decoded come back as RawData. Shared by the CLI, Explorer and Unity (moved here from Quarantine.Export).</summary>
        public object Parse(string fileName)
        {
            string name = Path.GetFileName(fileName).ToUpperInvariant();
            string path = PathOf(name);
            switch (Path.GetExtension(name))
            {
                case ".MAP": return MapFile.Load(path);
                case ".BLK": return BlkFile.Load(path);
                case ".BSP": return BspFile.Load(path, BlkFile.Load(PathOf(Path.ChangeExtension(name, ".BLK"))));
                case ".SPR": case ".NEW": return GetSprite(name); // GUN1.NEW is SPR format (FORMATS.md)
                case ".IMG":
                    using (var s = Open(name)) if (!ImgFile.IsImagex(s)) return RawData.Load(path);
                    return GetImg(name);
                case ".VOC": return Voc.Load(path);
                case ".ENC": return EncFile.KindFor(name) == EncKind.Unknown ? (object)RawData.Load(path) : EncFile.Load(path);
                case ".FLI": return Fli.Load(path);
                case ".DAT": return DatTables.Load(path);
                case ".ZZZ": return Zzz.Load(path);
                case ".KPG": return Kpg.Load(path);
                case ".GAM": return Gam.Load(path);
                case ".SET": return RawData.Load(path);
            }
            throw new NotSupportedException(IsDataFormat(name) ? $"{name}: unknown file type" : $"{name}: not a data format (program/script/video)");
        }

        T Get<T>(string name, Func<string, T> load) where T : class
        {
            if (cache.TryGetValue(name, out var o)) return (T)o;
            var v = load(PathOf(name));
            cache[name] = v;
            return v;
        }
    }
}
