using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// DAT small-table parsers. Layouts follow docs/RESEARCH.md §9, which cites
// reference/seabrook-quarantine (MIT): Qwebgpu/district-worker.js (readTextureFlags,
// tablePage, readAnimations, streetPalette, OBJ row loop) and Qwebgpu/map-view.js (bay records).
// Logic is reimplemented here from those readers and checked against the real bytes.
namespace Quarantine.Formats
{
    public enum DatKind { TextureFlags, Floor, DistrictData, Anim, ObjClass, Coll, Trig, Bay, Config, Input, Sound, Cd, CdType, Normal }

    public static class DatTables
    {
        static readonly Regex Numbered = new Regex(@"^(TEXTURE|FLOOR|DATA|ANIM|OBJ|BAY)([0-9])\.DAT$", RegexOptions.IgnoreCase);

        /// <summary>Which DAT family a file name belongs to. Unknown names throw.</summary>
        public static DatKind Identify(string fileName)
        {
            var name = Path.GetFileName(fileName).ToUpperInvariant();
            var m = Numbered.Match(name);
            if (m.Success)
            {
                int d = m.Groups[2].Value[0] - '0';
                string fam = m.Groups[1].Value.ToUpperInvariant();
                if (d <= (fam == "BAY" ? 4 : 5))
                    switch (fam)
                    {
                        case "TEXTURE": return DatKind.TextureFlags;
                        case "FLOOR": return DatKind.Floor;
                        case "DATA": return DatKind.DistrictData;
                        case "ANIM": return DatKind.Anim;
                        case "OBJ": return DatKind.ObjClass;
                        case "BAY": return DatKind.Bay;
                    }
            }
            switch (name)
            {
                case "COLLDAT.DAT": return DatKind.Coll;
                case "TRIGDAT.DAT": return DatKind.Trig;
                case "CONFIG.DAT": return DatKind.Config;
                case "INPUT.DAT": return DatKind.Input;
                case "SOUND.DAT": return DatKind.Sound;
                case "CD.DAT": return DatKind.Cd;
                case "CDTYPE.DAT": return DatKind.CdType;
                case "NORMAL.DAT": return DatKind.Normal;
            }
            throw new FormatException($"{name}: not a known DAT file (expected TEXTURE0-5, FLOOR0-5, DATA0-5, ANIM0-5, OBJ0-5, BAY0-4, COLLDAT, TRIGDAT, CONFIG, INPUT, SOUND, CD, CDTYPE or NORMAL)");
        }

        /// <summary>Identifies the file by name and parses it with the matching class.</summary>
        public static object Load(string path)
        {
            var kind = Identify(path);
            switch (kind)
            {
                case DatKind.TextureFlags: return TextureFlagsDat.Load(path);
                case DatKind.Floor: return FloorDat.Load(path);
                case DatKind.DistrictData: return DistrictDataDat.Load(path);
                case DatKind.Anim: return AnimDat.Load(path);
                case DatKind.ObjClass: return ObjClassDat.Load(path);
                case DatKind.Coll: return CollDat.Load(path);
                case DatKind.Trig: return TrigDat.Load(path);
                case DatKind.Bay: return BayDat.Load(path);
                default: return ConfigDat.Load(path);
            }
        }

        /// <summary>
        /// Splits an ASCII CRLF text file into lines. Every line, including the last, must end in CRLF,
        /// so string.Join("\r\n", lines) + "\r\n" gives back the exact bytes.
        /// </summary>
        internal static string[] ReadLines(Stream s, out string src)
        {
            src = FormatError.SourceName(s);
            var b = FormatError.ReadAll(s);
            var lines = new List<string>();
            var sb = new StringBuilder();
            for (int i = 0; i < b.Length; i++)
            {
                byte c = b[i];
                if (c >= 0x80) throw new FormatException($"{src} @0x{i:X}: non-ASCII byte 0x{c:X2} in a text DAT");
                if (c == '\r')
                {
                    if (i + 1 >= b.Length || b[i + 1] != '\n') throw new FormatException($"{src} @0x{i:X}: CR without LF");
                    lines.Add(sb.ToString()); sb.Clear(); i++;
                }
                else if (c == '\n') throw new FormatException($"{src} @0x{i:X}: LF without CR");
                else sb.Append((char)c);
            }
            if (sb.Length > 0) throw new FormatException($"{src} @0x{b.Length:X}: last line has no CRLF");
            return lines.ToArray();
        }

        internal static FormatException Line(string src, int index, string expected) =>
            new FormatException($"{src} line {index + 1}: {expected}");
    }

    /// <summary>TEXTURE%d.DAT: 15 rows (bank) of 12 hex nibbles (image) = wall flags, then a legend.</summary>
    public sealed class TextureFlagsDat
    {
        public const int Banks = 15, Images = 12;
        public const int Transparent = 1, DoubleSided = 2, Animated = 4, NonSolid = 8;
        static readonly Regex Row = new Regex("^[0-9A-Fa-f]{12}$");

        public IReadOnlyList<string> Lines { get; }
        /// <summary>flags[bank, image], 0-15.</summary>
        public byte[,] Flags { get; } = new byte[Banks, Images];
        /// <summary>Lines after the 15 rows (the in-file bit legend). Not used by the game reader.</summary>
        public IReadOnlyList<string> Trailer { get; }

        TextureFlagsDat(string[] lines, string src)
        {
            Lines = lines;
            if (lines.Length < Banks) throw DatTables.Line(src, lines.Length, $"expected {Banks} rows of 12 hex digits, file has {lines.Length} lines");
            for (int b = 0; b < Banks; b++)
            {
                if (!Row.IsMatch(lines[b])) throw DatTables.Line(src, b, $"expected 12 hex digits, got \"{lines[b]}\"");
                for (int i = 0; i < Images; i++) Flags[b, i] = (byte)Convert.ToInt32(lines[b][i].ToString(), 16);
            }
            Trailer = lines[Banks..];
        }

        public bool Has(int bank, int image, int bit) => (Flags[bank, image] & bit) != 0;
        public bool IsTransparent(int bank, int image) => Has(bank, image, Transparent);
        public bool IsDoubleSided(int bank, int image) => Has(bank, image, DoubleSided);
        public bool IsAnimated(int bank, int image) => Has(bank, image, Animated);
        public bool IsNonSolid(int bank, int image) => Has(bank, image, NonSolid);

        public static TextureFlagsDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new TextureFlagsDat(l, src); }
        public static TextureFlagsDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>FLOOR%d.DAT: one line of 15 decimal digits (one per floor tile), then optional legend lines.</summary>
    public sealed class FloorDat
    {
        public const int Count = 15;
        static readonly Regex Row = new Regex("^[0-9]{15}$");

        public IReadOnlyList<string> Lines { get; }
        public byte[] Values { get; } = new byte[Count];
        /// <summary>Lines after the digit row. FLOOR2/FLOOR4 carry "BITS / 0=Flowing X / 1=Flowing Y".</summary>
        public IReadOnlyList<string> Extra { get; }

        FloorDat(string[] lines, string src)
        {
            Lines = lines;
            if (lines.Length == 0 || !Row.IsMatch(lines[0])) throw DatTables.Line(src, 0, "expected 15 decimal digits");
            for (int i = 0; i < Count; i++) Values[i] = (byte)(lines[0][i] - '0');
            Extra = lines[1..];
        }

        // Bit meanings come from the legend inside FLOOR2/FLOOR4.DAT, not from SB.
        public bool FlowingX(int tile) => (Values[tile] & 1) != 0;
        public bool FlowingY(int tile) => (Values[tile] & 2) != 0;

        public static FloorDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new FloorDat(l, src); }
        public static FloorDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>DATA%d.DAT: annotated lines ":v:v:v   label". Line 1 = depth-shade RGB as fractions of 63.</summary>
    public sealed class DistrictDataDat
    {
        public sealed class Entry
        {
            public int LineIndex { get; }
            public IReadOnlyList<double> Values { get; }
            public IReadOnlyList<string> ValueText { get; }
            public string Label { get; }
            internal Entry(int line, string[] text, double[] values, string label) { LineIndex = line; ValueText = text; Values = values; Label = label; }
        }

        static readonly Regex Annotated = new Regex(@"^((?::[0-9]+(?:\.[0-9]+)?)+)\s+(\S.*)$");

        public IReadOnlyList<string> Lines { get; }
        /// <summary>Every non-blank line, decoded. The remaining lines are blank.</summary>
        public IReadOnlyList<Entry> Entries { get; }
        public IReadOnlyList<double> DepthShadeFractions => Entries[0].Values;
        /// <summary>Depth-shade colour in 6-bit DAC units: trunc(63 * fraction), as streetPalette() does.</summary>
        public byte[] DepthShadeRgb63 { get; } = new byte[3];

        DistrictDataDat(string[] lines, string src)
        {
            Lines = lines;
            var entries = new List<Entry>();
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0) continue;
                var m = Annotated.Match(lines[i]);
                if (!m.Success) throw DatTables.Line(src, i, $"expected \":number:number...  label\", got \"{lines[i]}\"");
                var text = m.Groups[1].Value.Substring(1).Split(':');
                var vals = Array.ConvertAll(text, t => double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture));
                entries.Add(new Entry(i, text, vals, m.Groups[2].Value.TrimEnd()));
            }
            Entries = entries;
            if (entries.Count == 0 || entries[0].LineIndex != 0 || entries[0].Values.Count != 3)
                throw DatTables.Line(src, 0, "expected the depth-shade line \":r:g:b  Depth Shade RGB\" with 3 values");
            for (int c = 0; c < 3; c++)
            {
                double v = Math.Truncate(63 * entries[0].Values[c]);
                if (v < 0 || v > 63) throw DatTables.Line(src, 0, $"depth-shade component {entries[0].ValueText[c]} is outside 0..1");
                DepthShadeRgb63[c] = (byte)v;
            }
        }

        public static DistrictDataDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new DistrictDataDat(l, src); }
        public static DistrictDataDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>ANIM%d.DAT: lines "s&lt;mask&gt;" + ten ":bank,image" pairs. Bank 99 ends the frame list.</summary>
    public sealed class AnimDat
    {
        public const int PairsPerSequence = 10, EndBank = 99;
        static readonly Regex Seq = new Regex(@"^s([0-9]+)((?::[0-9]+,[0-9]+){10})(\s*)$");

        public sealed class Sequence
        {
            public int LineIndex { get; }
            public int Mask { get; }
            /// <summary>All ten pairs as written, including the 99 terminator and padding after it.</summary>
            public IReadOnlyList<(int Bank, int Image)> Pairs { get; }
            /// <summary>Pairs before the first bank 99 (all ten if there is none).</summary>
            public IReadOnlyList<(int Bank, int Image)> Frames { get; }
            /// <summary>Whitespace after the last pair (ANIM2 line 3 has one space).</summary>
            public string TrailingWhitespace { get; }
            internal Sequence(int line, int mask, (int, int)[] pairs, string tail)
            {
                LineIndex = line; Mask = mask; Pairs = pairs; TrailingWhitespace = tail;
                int n = Array.FindIndex(pairs, p => p.Item1 == EndBank);
                Frames = pairs[..(n < 0 ? pairs.Length : n)];
            }
        }

        public IReadOnlyList<string> Lines { get; }
        /// <summary>One per non-blank line; all other lines are blank.</summary>
        public IReadOnlyList<Sequence> Sequences { get; }

        AnimDat(string[] lines, string src)
        {
            Lines = lines;
            var seqs = new List<Sequence>();
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0) continue;
                var m = Seq.Match(lines[i]);
                if (!m.Success) throw DatTables.Line(src, i, $"expected s<mask> followed by ten :bank,image pairs, got \"{lines[i]}\"");
                var parts = m.Groups[2].Value.Substring(1).Split(':');
                var pairs = Array.ConvertAll(parts, p => { var bi = p.Split(','); return (int.Parse(bi[0], CultureInfo.InvariantCulture), int.Parse(bi[1], CultureInfo.InvariantCulture)); });
                seqs.Add(new Sequence(i, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), pairs, m.Groups[3].Value));
            }
            Sequences = seqs;
        }

        public static AnimDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new AnimDat(l, src); }
        public static AnimDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>OBJ%d.DAT: rows of decimal digits (interaction class per placement image) until a line "EOF", then comments.</summary>
    public sealed class ObjClassDat
    {
        static readonly Regex Row = new Regex("^[0-9]+$");

        public IReadOnlyList<string> Lines { get; }
        /// <summary>Digit rows before EOF, in order. Blank lines before EOF are skipped (only OBJ2 has one, right before EOF;
        /// SB's reader stops at the first blank line, which gives the same rows for every shipped file).</summary>
        public IReadOnlyList<byte[]> Rows { get; }
        public int EofLineIndex { get; }
        /// <summary>Lines after EOF (the class legend).</summary>
        public IReadOnlyList<string> Comment { get; }

        ObjClassDat(string[] lines, string src)
        {
            Lines = lines;
            var rows = new List<byte[]>();
            int i = 0;
            for (; i < lines.Length && lines[i] != "EOF"; i++)
            {
                if (lines[i].Length == 0) continue;
                if (!Row.IsMatch(lines[i])) throw DatTables.Line(src, i, $"expected a row of decimal digits or EOF, got \"{lines[i]}\"");
                rows.Add(Array.ConvertAll(lines[i].ToCharArray(), c => (byte)(c - '0')));
            }
            if (i == lines.Length) throw DatTables.Line(src, i, "missing EOF line");
            Rows = rows; EofLineIndex = i; Comment = lines[(i + 1)..];
        }

        public static ObjClassDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new ObjClassDat(l, src); }
        public static ObjClassDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>COLLDAT/TRIGDAT: lines of comma-prefixed decimals (",13,1,2") and blank lines, ending at a line ":".</summary>
    public abstract class DistrictPagedDat
    {
        public const int PageSize = 128;
        static readonly Regex Row = new Regex("^(?:,[0-9]+)+$");

        public IReadOnlyList<string> Lines { get; }
        /// <summary>All values in file order.</summary>
        public IReadOnlyList<int> Values { get; }
        public int TerminatorLineIndex { get; }
        /// <summary>Lines after ":" (none in the shipped files).</summary>
        public IReadOnlyList<string> Trailer { get; }
        /// <summary>Number of complete 128-entry district pages. Values.Count is always a multiple of 128 (checked).</summary>
        public int DistrictCount => Values.Count / PageSize;

        protected DistrictPagedDat(string[] lines, string src)
        {
            Lines = lines;
            var vals = new List<int>();
            int i = 0;
            for (; i < lines.Length && lines[i] != ":"; i++)
            {
                if (lines[i].Length == 0) continue;
                if (!Row.IsMatch(lines[i])) throw DatTables.Line(src, i, $"expected \",n,n,...\" or \":\", got \"{lines[i]}\"");
                foreach (var t in lines[i].Substring(1).Split(','))
                    if (!int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out int v) || v > ushort.MaxValue)
                        throw DatTables.Line(src, i, $"value {t} does not fit u16");
                    else vals.Add(v);
            }
            if (i == lines.Length) throw DatTables.Line(src, i, "missing terminator line \":\"");
            if (vals.Count % PageSize != 0) throw DatTables.Line(src, i, $"{vals.Count} values is not a whole number of {PageSize}-entry district pages");
            Values = vals; TerminatorLineIndex = i; Trailer = lines[(i + 1)..];
        }

        /// <summary>The 128 entries for a district (indexed by MAP block id), as SB's tablePage() reads them.</summary>
        public int[] Page(int district)
        {
            if (district < 0 || district >= DistrictCount) throw new ArgumentOutOfRangeException(nameof(district), $"file has pages for districts 0..{DistrictCount - 1}");
            var p = new int[PageSize];
            for (int k = 0; k < PageSize; k++) p[k] = Values[district * PageSize + k];
            return p;
        }
    }

    /// <summary>COLLDAT.DAT: per-block collision / road lane class (1 or 2 = lane, district-hazards.js:34).</summary>
    public sealed class CollDat : DistrictPagedDat
    {
        CollDat(string[] l, string src) : base(l, src) { }
        public static CollDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new CollDat(l, src); }
        public static CollDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>TRIGDAT.DAT: per-block trigger value. Meaning undocumented.</summary>
    public sealed class TrigDat : DistrictPagedDat
    {
        TrigDat(string[] l, string src) : base(l, src) { }
        public static TrigDat Read(Stream s) { var l = DatTables.ReadLines(s, out var src); return new TrigDat(l, src); }
        public static TrigDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>BAY%d.DAT: 40-byte little-endian records (map-view.js:62-70).</summary>
    public sealed class BayDat
    {
        public const int RecordSize = 40;

        public sealed class Record
        {
            public byte[] Raw { get; }
            public short Type => BitConverter.ToInt16(Raw, 0);
            public short District => BitConverter.ToInt16(Raw, 2);
            public int X => BitConverter.ToInt32(Raw, 4);
            public int Y => BitConverter.ToInt32(Raw, 8);
            /// <summary>Bytes +12..+39, undocumented. In the shipped files +12..+35 are zero and +36 holds a small i32 (1-19).</summary>
            public byte[] Unknown28 => Raw[12..];
            internal Record(byte[] raw) { Raw = raw; }
        }

        public IReadOnlyList<Record> Records { get; }

        BayDat(List<Record> r) { Records = r; }

        public static BayDat Read(Stream s)
        {
            var b = FormatError.ReadAll(s);
            if (b.Length % RecordSize != 0) throw FormatError.At(s, b.Length - b.Length % RecordSize, $"size {b.Length} is not a multiple of {RecordSize}");
            if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("BayDat assumes a little-endian host");
            var r = new List<Record>();
            for (int at = 0; at < b.Length; at += RecordSize) r.Add(new Record(b[at..(at + RecordSize)]));
            return new BayDat(r);
        }
        public static BayDat Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }

    /// <summary>Installer/settings files: CONFIG, INPUT, SOUND, CD, CDTYPE, NORMAL. Raw bytes plus the obvious decode.</summary>
    public sealed class ConfigDat
    {
        public DatKind Kind { get; }
        public byte[] Raw { get; }
        /// <summary>CD: drive path ("D:\"); NORMAL: install path ("C:\Q", trailing space trimmed); INPUT: the key letter. Null otherwise.</summary>
        public string? Text { get; }
        /// <summary>CONFIG: the byte; CDTYPE, SOUND: the u16. Null otherwise.</summary>
        public int? Value { get; }

        ConfigDat(DatKind kind, byte[] raw, string src)
        {
            Kind = kind; Raw = raw;
            int want = kind == DatKind.Config ? 1 : kind == DatKind.Input || kind == DatKind.Sound || kind == DatKind.CdType ? 2 : -1;
            if (want >= 0 && raw.Length != want) throw new FormatException($"{src}: expected {want} bytes, got {raw.Length}");
            switch (kind)
            {
                case DatKind.Config: Value = raw[0]; break;
                case DatKind.Sound:
                case DatKind.CdType: Value = raw[0] | raw[1] << 8; break;
                case DatKind.Input: Text = Ascii(raw, src).TrimEnd('\r', '\n'); break;
                case DatKind.Cd:
                case DatKind.Normal: Text = Ascii(raw, src).TrimEnd('\r', '\n', ' '); break;
                default: throw new ArgumentException($"{kind} is not a settings DAT", nameof(kind));
            }
        }

        static string Ascii(byte[] b, string src)
        {
            int bad = Array.FindIndex(b, c => c >= 0x80 || (c < 0x20 && c != '\r' && c != '\n'));
            if (bad >= 0) throw new FormatException($"{src} @0x{bad:X}: expected printable ASCII, got 0x{b[bad]:X2}");
            return Encoding.ASCII.GetString(b);
        }

        public static ConfigDat Read(Stream s, DatKind kind) => new ConfigDat(kind, FormatError.ReadAll(s), FormatError.SourceName(s));
        public static ConfigDat Load(string path) { using var f = File.OpenRead(path); return Read(f, DatTables.Identify(path)); }
    }
}
