using System;
using System.IO;
using Quarantine.Formats;
using Xunit;

public class CueSheetTests
{
    [Fact]
    public void SingleBin_TracksSplitAtIndexes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cuetest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "disc.bin"), new byte[2352 * 300]);
            File.WriteAllText(Path.Combine(dir, "disc.cue"),
                "FILE \"disc.bin\" BINARY\n TRACK 01 MODE1/2352\n  INDEX 01 00:00:00\n" +
                " TRACK 02 AUDIO\n  INDEX 00 00:01:00\n  INDEX 01 00:01:50\n" +   // 75 / 125 sectors
                " TRACK 03 AUDIO\n  INDEX 01 00:03:00\n");                        // 225 sectors
            var t = CueSheet.ReadAudioTracks(Path.Combine(dir, "disc.cue"));
            Assert.Equal(2, t.Count);
            Assert.Equal(2, t[0].Number);
            Assert.Equal(125L * 2352, t[0].Offset);
            Assert.Equal(100L * 2352, t[0].Length);   // up to track 3's first index
            Assert.Equal(225L * 2352, t[1].Offset);
            Assert.Equal(75L * 2352, t[1].Length);    // to end of file
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>The user's CD image (QUARANTINE_CD_DIR): 11 audio tracks, one BIN each, about 42 minutes in all (DATA_SOURCES.md).</summary>
    [Fact]
    public void RealCue_ElevenTracks()
    {
        string? dir = Environment.GetEnvironmentVariable("QUARANTINE_CD_DIR");
        string cue = Path.Combine(dir ?? "", "quarantine.cue");
        if (string.IsNullOrEmpty(dir) || !File.Exists(cue)) return; // no CD image on this machine
        var t = CueSheet.ReadAudioTracks(cue);
        Assert.Equal(11, t.Count);
        Assert.Equal(2, t[0].Number);
        Assert.All(t, x => { Assert.Equal(0, x.Offset); Assert.Equal(new FileInfo(x.File).Length, x.Length); Assert.Equal(0, x.Length % 4); });
        double minutes = 0; foreach (var x in t) minutes += x.Seconds / 60;
        Assert.InRange(minutes, 40, 45);
    }
}
