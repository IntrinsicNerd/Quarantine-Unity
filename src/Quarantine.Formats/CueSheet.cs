using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Quarantine.Formats
{
    /// <summary>The audio tracks of a .cue sheet: where each one's raw Red Book PCM (44.1 kHz, 16-bit LE, stereo) lives.</summary>
    /// <remarks>Handles one BIN per track (our <see cref="NrgImage.SplitToCue"/> output) and one BIN for the whole disc.
    /// A track runs from INDEX 01 to the next track's first INDEX in the same file (so a stored INDEX 00 pregap is skipped),
    /// or to the end of the file. PREGAP lines are not stored in the file and are ignored.</remarks>
    public static class CueSheet
    {
        public const int SectorBytes = 2352, SampleRate = 44100, Channels = 2;

        public sealed class AudioTrack
        {
            public int Number;
            public string File = "";
            public long Offset, Length;
            public double Seconds => Length / (double)(SampleRate * Channels * 2);
        }

        public static List<AudioTrack> ReadAudioTracks(string cuePath)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(cuePath)) ?? "";
            var all = new List<(int Number, bool Audio, string File, long First, long Index1)>();
            string? file = null;
            int number = 0; bool audio = false; long first = -1, index1 = -1;
            void Flush() { if (number > 0 && index1 >= 0) all.Add((number, audio, file!, first < 0 ? index1 : first, index1)); number = 0; first = index1 = -1; }

            foreach (string raw in System.IO.File.ReadAllLines(cuePath))
            {
                string line = raw.Trim();
                var words = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) continue;
                switch (words[0].ToUpperInvariant())
                {
                    case "FILE":
                        Flush();
                        int q1 = line.IndexOf('"'), q2 = line.LastIndexOf('"');
                        file = Path.Combine(dir, q2 > q1 ? line.Substring(q1 + 1, q2 - q1 - 1) : words[1]);
                        break;
                    case "TRACK":
                        Flush();
                        if (file == null) throw new FormatException($"{cuePath}: TRACK before FILE");
                        number = int.Parse(words[1], CultureInfo.InvariantCulture);
                        audio = words.Length > 2 && words[2].Equals("AUDIO", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "INDEX":
                        long at = Msf(words[2]) * SectorBytes;
                        if (first < 0) first = at;
                        if (int.Parse(words[1], CultureInfo.InvariantCulture) == 1) index1 = at;
                        break;
                }
            }
            Flush();

            var tracks = new List<AudioTrack>();
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].Audio) continue;
                long end = i + 1 < all.Count && all[i + 1].File == all[i].File ? all[i + 1].First : new FileInfo(all[i].File).Length;
                tracks.Add(new AudioTrack { Number = all[i].Number, File = all[i].File, Offset = all[i].Index1, Length = Math.Max(0, end - all[i].Index1) });
            }
            return tracks;
        }

        /// <summary>mm:ss:ff (75 frames per second) → sectors.</summary>
        public static long Msf(string msf)
        {
            var p = msf.Split(':').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            if (p.Length != 3) throw new FormatException("bad MSF time: " + msf);
            return (p[0] * 60L + p[1]) * 75 + p[2];
        }
    }
}
