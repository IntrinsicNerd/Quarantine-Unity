using System;
using System.IO;

namespace Quarantine.Formats
{
    /// <summary>The 11-bit-distance LZSS shared by KPG and ZZZ (RESEARCH §16).</summary>
    /// <remarks>Logic ported from reference/seabrook-quarantine/Qwebgpu/map-view.js (readOverlay, MIT), which mirrors
    /// SKIPIT 0x44A90 (disassembly/.../resource_io/expand_lzss_11bit_distance.asm). Flag byte MSB first; clear bit =
    /// literal; set bit = u16 LE, low 11 bits = distance (0 = 2048), high 5 bits + 3 = length; overlapping copies allowed;
    /// no terminator. Like Seabrook, a distance reaching before the output start is an error (no pre-filled window).</remarks>
    public static class Lzss
    {
        /// <summary>Decodes src[start..end). Throws if a match is cut off, reaches before the output, or output exceeds maxOutput.</summary>
        public static byte[] Decode(byte[] src, int start, int end, string source = "(lzss)", int maxOutput = int.MaxValue)
        {
            if (start < 0 || end > src.Length || start > end) throw new ArgumentOutOfRangeException(nameof(end));
            var output = new MemoryStream();
            int input = start;
            while (input < end)
            {
                int flags = src[input++];
                for (int mask = 0x80; mask != 0 && input < end; mask >>= 1)
                {
                    if ((flags & mask) == 0)
                    {
                        if (output.Length >= maxOutput) throw Err(source, input, $"output exceeds {maxOutput} bytes");
                        output.WriteByte(src[input++]);
                        continue;
                    }
                    if (input + 1 >= end) throw Err(source, input, "match token cut off by end of input (need 2 bytes)");
                    int code = src[input] | src[input + 1] << 8;
                    int distance = (code & 0x7FF) == 0 ? 2048 : code & 0x7FF, length = (code >> 11) + 3;
                    if (distance > output.Length) throw Err(source, input, $"match distance {distance} reaches before output start (output is {output.Length} bytes)");
                    if (output.Length + length > maxOutput) throw Err(source, input, $"output exceeds {maxOutput} bytes");
                    input += 2;
                    byte[] buf = output.GetBuffer();
                    for (int i = 0; i < length; i++)
                    {
                        output.WriteByte(buf[output.Length - distance]);
                        buf = output.GetBuffer(); // WriteByte may reallocate
                    }
                }
            }
            return output.ToArray();
        }

        static FormatException Err(string source, int offset, string what) => new FormatException($"{source} @0x{offset:X}: LZSS {what}");
    }
}
