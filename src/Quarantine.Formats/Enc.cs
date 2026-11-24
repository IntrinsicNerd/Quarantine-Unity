using System;
using System.Collections.Generic;
using System.IO;

namespace Quarantine.Formats
{
    public enum EncKind { FareText, PasswordTable, PlainWords, Unknown }

    /// <summary>The *.ENC files (RESEARCH §10, FORMATS.md ENC). Kind is chosen from the file name only, never from content.</summary>
    /// <remarks>FARE*.ENC: XOR 0x55 → CRLF text. PW.ENC: 468 records × 4 u16, each XOR 0x5555 (layout as in
    /// reference/seabrook-quarantine/Qwebgpu/dos-assets.js, MIT). BSTOCK/ENEMY: plain u16 LE tables (verified, no XOR).
    /// Anything else (GAME.ENC): raw only.</remarks>
    public sealed class EncFile
    {
        public const int PasswordRecords = 468, PasswordFields = 4;

        public EncKind Kind;
        public byte[] Raw = Array.Empty<byte>();
        public byte[] Decoded = Array.Empty<byte>();      // FareText: XORed bytes
        public List<string> Lines = new List<string>();   // FareText: split on CRLF, Latin-1 byte→char; last entry is text after the final CRLF ("" if it ends with CRLF)
        public ushort[][] Passwords = Array.Empty<ushort[]>(); // PasswordTable: [468][4], XOR already removed
        public ushort[] Words = Array.Empty<ushort>();    // PlainWords
        public byte[] Trailing = Array.Empty<byte>();     // PlainWords: odd final byte, if any

        public static EncKind KindFor(string fileName)
        {
            string n = Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant();
            if (n == "FARE" || (n.Length == 5 && n.StartsWith("FARE") && char.IsDigit(n[4]))) return EncKind.FareText;
            if (n == "PW") return EncKind.PasswordTable;
            if (n == "BSTOCK" || n == "ENEMY") return EncKind.PlainWords;
            return EncKind.Unknown;
        }

        /// <summary>Kind from the FileStream's name; use the overload for other streams.</summary>
        public static EncFile Read(Stream s) => Read(s, FormatError.SourceName(s));

        /// <summary>fileName decides the kind.</summary>
        public static EncFile Read(Stream s, string fileName)
        {
            string name = FormatError.SourceName(s);
            byte[] b = FormatError.ReadAll(s);
            var e = new EncFile { Kind = KindFor(fileName), Raw = b };
            switch (e.Kind)
            {
                case EncKind.FareText:
                    e.Decoded = new byte[b.Length];
                    for (int i = 0; i < b.Length; i++) e.Decoded[i] = (byte)(b[i] ^ 0x55);
                    var text = System.Text.Encoding.GetEncoding(28591).GetString(e.Decoded);
                    e.Lines = new List<string>(text.Split(new[] { "\r\n" }, StringSplitOptions.None));
                    break;
                case EncKind.PasswordTable:
                    if (b.Length != PasswordRecords * PasswordFields * 2) throw new FormatException($"{name} @0x0: expected {PasswordRecords * PasswordFields * 2} bytes ({PasswordRecords} × 4 u16), got {b.Length}");
                    e.Passwords = new ushort[PasswordRecords][];
                    for (int r = 0; r < PasswordRecords; r++)
                    {
                        e.Passwords[r] = new ushort[PasswordFields];
                        for (int f = 0; f < PasswordFields; f++) e.Passwords[r][f] = (ushort)(U16(b, (r * PasswordFields + f) * 2) ^ 0x5555);
                    }
                    break;
                case EncKind.PlainWords:
                    e.Words = new ushort[b.Length / 2];
                    for (int i = 0; i < e.Words.Length; i++) e.Words[i] = U16(b, i * 2);
                    e.Trailing = b.AsSpan(e.Words.Length * 2).ToArray();
                    break;
            }
            return e;
        }

        public static EncFile Load(string path) { using var f = File.OpenRead(path); return Read(f, path); }

        static ushort U16(byte[] b, int p) => (ushort)(b[p] | b[p + 1] << 8);
    }
}
