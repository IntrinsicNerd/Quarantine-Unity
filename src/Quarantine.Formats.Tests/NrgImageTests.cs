using System.Buffers.Binary;
using System.Text;
using Quarantine.Formats;

public class NrgImageTests
{
    // Builds a tiny synthetic NER5 image: 2 data sectors + 1 audio sector with a 1-sector pregap.
    static byte[] Synthetic()
    {
        var ms = new MemoryStream();
        ms.Write(new byte[2 * 2048]);                 // track 1 data @0
        ms.Write(new byte[2352]);                     // track 2 pregap
        ms.Write(Enumerable.Repeat((byte)0xAB, 2352).ToArray()); // track 2 audio
        long chunks = ms.Length;
        var daox = new byte[22 + 2 * 42];
        daox[20] = 1; daox[21] = 2;
        void Track(int p, ushort ssz, byte mode, long i0, long i1, long end)
        {
            BinaryPrimitives.WriteUInt16BigEndian(daox.AsSpan(p + 12), ssz);
            daox[p + 14] = mode;
            BinaryPrimitives.WriteUInt64BigEndian(daox.AsSpan(p + 18), (ulong)i0);
            BinaryPrimitives.WriteUInt64BigEndian(daox.AsSpan(p + 26), (ulong)i1);
            BinaryPrimitives.WriteUInt64BigEndian(daox.AsSpan(p + 34), (ulong)end);
        }
        Track(22, 2048, 0, 0, 0, 4096);
        Track(64, 2352, 7, 4096, 4096 + 2352, 4096 + 2 * 2352);
        var w = new BinaryWriter(ms);
        void Chunk(string id, byte[] body)
        {
            w.Write(Encoding.ASCII.GetBytes(id));
            var sz = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(sz, (uint)body.Length); w.Write(sz);
            w.Write(body);
        }
        Chunk("DAOX", daox);
        Chunk("END!", Array.Empty<byte>());
        w.Write(Encoding.ASCII.GetBytes("NER5"));
        var off = new byte[8]; BinaryPrimitives.WriteUInt64BigEndian(off, (ulong)chunks); w.Write(off);
        return ms.ToArray();
    }

    [Fact]
    public void ReadsTrackTable()
    {
        var t = NrgImage.ReadTracks(new MemoryStream(Synthetic()));
        Assert.Equal(2, t.Count);
        Assert.False(t[0].IsAudio);
        Assert.Equal(2, t[0].Sectors);
        Assert.True(t[1].IsAudio);
        Assert.Equal(1, t[1].Sectors);
    }

    [Fact]
    public void SplitWritesCueWithPregap()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nrgtest_" + Guid.NewGuid().ToString("N"));
        string nrg = dir + ".nrg";
        File.WriteAllBytes(nrg, Synthetic());
        try
        {
            string cue = File.ReadAllText(NrgImage.SplitToCue(nrg, dir));
            Assert.Contains("TRACK 01 MODE1/2048", cue);
            Assert.Contains("TRACK 02 AUDIO", cue);
            Assert.Contains("PREGAP 00:00:01", cue);
            Assert.Equal(4096, new FileInfo(Path.Combine(dir, "track01.iso")).Length);
            Assert.All(File.ReadAllBytes(Path.Combine(dir, "track02.bin")), b => Assert.Equal(0xAB, b));
        }
        finally { File.Delete(nrg); Directory.Delete(dir, true); }
    }

    [Fact]
    public void RejectsNonNero() =>
        Assert.Throws<InvalidDataException>(() => NrgImage.ReadTracks(new MemoryStream(new byte[64])));
}
