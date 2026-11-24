using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>Reads the track table of a Nero v5 (NER5) image and splits it into ISO + raw audio + .cue for DOSBox.</summary>
    /// <remarks>Layout from the Nero NRG v2 footer: last 12 bytes = "NER5" + UInt64BE offset of a chunk list
    /// (4-char id + UInt32BE size + body, ending with "END!"). DAOX body: 22-byte header (bytes 20/21 = first/last track),
    /// then 42 bytes per track: ISRC[12], UInt16 sector size, mode byte, pad, UInt16, UInt64 index0, index1, end (all BE).
    /// Verified against our Quarantine.nrg: 12 tracks, 1 data + 11 audio.</remarks>
    public static class NrgImage
    {
        public sealed class Track
        {
            public int Number;
            public int SectorSize;
            public int Mode;        // 0 = data mode1/2048, 7 = audio
            public long Index0, Index1, End;
            public bool IsAudio => Mode == 7;
            public long Sectors => (End - Index1) / SectorSize;
        }

        public static List<Track> ReadTracks(Stream s)
        {
            var r = new BinaryReader(s);
            s.Seek(-12, SeekOrigin.End);
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "NER5") throw new InvalidDataException("Not a Nero v5 image (no NER5 footer).");
            s.Seek((long)ReadU64(r), SeekOrigin.Begin);
            var tracks = new List<Track>();
            while (true)
            {
                string id = Encoding.ASCII.GetString(r.ReadBytes(4));
                int size = (int)ReadU32(r);
                if (id == "END!") return tracks;
                byte[] body = r.ReadBytes(size);
                if (id != "DAOX") continue;
                for (int t = body[20], p = 22; t <= body[21]; t++, p += 42)
                {
                    tracks.Add(new Track
                    {
                        Number = t,
                        SectorSize = body[p + 12] << 8 | body[p + 13],
                        Mode = body[p + 14],
                        Index0 = (long)U64(body, p + 18),
                        Index1 = (long)U64(body, p + 26),
                        End = (long)U64(body, p + 34),
                    });
                }
            }
        }

        /// <summary>Writes trackNN.iso/.bin and quarantine.cue into outDir. Audio stays little-endian (Nero stores it as-is for this disc).</summary>
        public static string SplitToCue(string nrgPath, string outDir, Action<string>? log = null)
        {
            Directory.CreateDirectory(outDir);
            using var s = File.OpenRead(nrgPath);
            var cue = new StringBuilder();
            var buf = new byte[2352 * 512];
            foreach (var t in ReadTracks(s))
            {
                string name = $"track{t.Number:00}.{(t.IsAudio ? "bin" : "iso")}";
                if (!t.IsAudio && t.Mode != 0) throw new NotSupportedException($"Track {t.Number}: mode {t.Mode} not supported.");
                s.Seek(t.Index1, SeekOrigin.Begin);
                using (var o = File.Create(Path.Combine(outDir, name)))
                    for (long left = t.End - t.Index1; left > 0;)
                    {
                        int n = s.Read(buf, 0, (int)Math.Min(left, buf.Length));
                        if (n <= 0) throw new EndOfStreamException($"Track {t.Number} is truncated.");
                        o.Write(buf, 0, n);
                        left -= n;
                    }
                cue.AppendLine($"FILE \"{name}\" BINARY");
                cue.AppendLine($"  TRACK {t.Number:00} {(t.IsAudio ? "AUDIO" : "MODE1/2048")}");
                long gap = t.Index0 > 0 ? (t.Index1 - t.Index0) / t.SectorSize : 0;
                if (gap > 0) cue.AppendLine($"    PREGAP {gap / 4500:00}:{gap / 75 % 60:00}:{gap % 75:00}"); // keeps the disc's LBAs right
                cue.AppendLine("    INDEX 01 00:00:00");
                log?.Invoke($"{name}: {t.Sectors} sectors");
            }
            string cuePath = Path.Combine(outDir, "quarantine.cue");
            File.WriteAllText(cuePath, cue.ToString());
            return cuePath;
        }

        static ulong U64(byte[] b, int p) { ulong v = 0; for (int i = 0; i < 8; i++) v = v << 8 | b[p + i]; return v; }
        static ulong ReadU64(BinaryReader r) => U64(r.ReadBytes(8), 0);
        static uint ReadU32(BinaryReader r) { var b = r.ReadBytes(4); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
    }
}
