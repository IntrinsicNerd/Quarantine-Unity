using System;
using System.IO;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>SAVE0..4.GAM save slot (RESEARCH §17). Empty = "0NO GAME SAVED\r\n" (16 bytes); occupied = '1' + 40-char description + blob.</summary>
    /// <remarks>Only the empty form occurs in our data. The occupied blob depends on the EXE and is kept raw.</remarks>
    public sealed class Gam
    {
        public const string EmptyForm = "0NO GAME SAVED\r\n";
        public const int DescriptionLength = 40;

        public bool IsEmpty;
        public string Description = "";          // occupied only; 40 chars as stored (Latin-1 byte→char)
        public byte[] Blob = Array.Empty<byte>(); // occupied only: state after the description, raw
        public byte[] Raw = Array.Empty<byte>();

        public static Gam Read(Stream s)
        {
            string name = FormatError.SourceName(s);
            byte[] b = FormatError.ReadAll(s);
            var g = new Gam { Raw = b };
            if (b.Length > 0 && b[0] == (byte)'0')
            {
                if (b.Length != EmptyForm.Length || Encoding.ASCII.GetString(b) != EmptyForm)
                    throw new FormatException($"{name} @0x0: slot flag '0' but content is not exactly \"0NO GAME SAVED\\r\\n\" ({b.Length} bytes)");
                g.IsEmpty = true;
                return g;
            }
            if (b.Length > 0 && b[0] == (byte)'1')
            {
                if (b.Length < 1 + DescriptionLength) throw new FormatException($"{name} @0x1: expected {DescriptionLength}-char description, file is {b.Length} bytes");
                g.Description = Encoding.GetEncoding(28591).GetString(b, 1, DescriptionLength);
                g.Blob = b.AsSpan(1 + DescriptionLength).ToArray();
                return g;
            }
            throw new FormatException($"{name} @0x0: expected slot flag '0' or '1', got {(b.Length == 0 ? "empty file" : $"0x{b[0]:X2}")}");
        }

        public static Gam Load(string path) { using var f = File.OpenRead(path); return Read(f); }
    }
}
