using System;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>Bytes of a format nobody has decoded yet (JUNK.SET, GAME.ENC, MISSIL*.IMG), plus why it is kept raw.</summary>
    public sealed class RawData
    {
        public byte[] Bytes = Array.Empty<byte>();
        public string Reason = "";

        public static RawData Read(Stream s, string reason) => new RawData { Bytes = FormatError.ReadAll(s), Reason = reason };

        public static RawData Load(string path, string? reason = null)
        {
            using var f = File.OpenRead(path);
            return Read(f, reason ?? DefaultReason(Path.GetFileName(path)));
        }

        public static string DefaultReason(string fileName)
        {
            string n = fileName.ToUpperInvariant();
            if (n == "JUNK.SET") return "SET format unknown; no reference decodes it (RESEARCH §18).";
            if (n == "GAME.ENC") return "GAME.ENC encoding unknown; XOR 0x55 gives only ~90% printable (FORMATS.md ENC).";
            if (n.StartsWith("MISSIL") && n.EndsWith(".IMG")) return "MISSIL*.IMG holds text fields, not a picture; meaning undocumented (FORMATS.md open question 6).";
            return "Format not decoded.";
        }
    }
}
