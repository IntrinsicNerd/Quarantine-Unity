using System;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>Builds descriptive FormatExceptions: which file, which offset, what was expected.</summary>
    public static class FormatError
    {
        public static FormatException At(Stream s, long offset, string expected) =>
            new FormatException($"{SourceName(s)} @0x{offset:X}: {expected}");

        public static string SourceName(Stream s) => s is FileStream fs ? Path.GetFileName(fs.Name) : "(stream)";

        /// <summary>Reads exactly n bytes or throws with the offset where data ran out.</summary>
        public static byte[] ReadExactly(Stream s, int n)
        {
            long at = s.CanSeek ? s.Position : -1;
            var b = new byte[n];
            for (int got = 0; got < n;)
            {
                int r = s.Read(b, got, n - got);
                if (r <= 0) throw At(s, at + got, $"unexpected end of data (wanted {n} bytes, got {got})");
                got += r;
            }
            return b;
        }

        /// <summary>Reads the rest of a stream (whole-file formats are small; the largest game file is ~1.4 MB).</summary>
        public static byte[] ReadAll(Stream s)
        {
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
