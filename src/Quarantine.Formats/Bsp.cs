using System.Collections.Generic;
using System.IO;

namespace Quarantine.Formats
{
    // Stream structure per reference/seabrook-quarantine/Qwebgpu/district-worker.js:76-149 (readPartitions) and RESEARCH §6.
    // Per BLK slot, the initial item list is floors in reverse order, then walls in reverse order. Item ids are
    // "surfaces": 0..n0−1 = floor records, n0..n0+n1−1 = wall records. Each node:
    //   u8 splitter ordinal (== list length: failure leaf, nothing follows), big-endian i32 plane
    //   (floor: 1 value, height written positive; wall: X, Y, normalX, normalY), one i8 ±1 per other item,
    //   then the negative child and the positive child. Child lists are the items of each side in REVERSE order.
    //   An empty list emits nothing.

    public sealed class BspNode
    {
        public long Offset { get; internal set; }
        public int SplitterOrdinal { get; internal set; }
        /// <summary>True when the ordinal equals the list length: the builder found no splitter. No other fields.</summary>
        public bool IsFailureLeaf { get; internal set; }
        /// <summary>Surface id of the splitter (floor index if &lt; floor count, else n0 + wall index).</summary>
        public int Surface { get; internal set; }
        public bool IsFloor { get; internal set; }
        /// <summary>Plane values as stored (big-endian i32): floors 1 value (the engine negates it), walls X, Y, nX, nY.</summary>
        public int[] Plane { get; internal set; } = new int[0];
        /// <summary>One entry per non-splitter item in list order: −1 negative, +1 positive.</summary>
        public sbyte[] Sides { get; internal set; } = new sbyte[0];
        public BspNode? Negative { get; internal set; }
        public BspNode? Positive { get; internal set; }
    }

    public sealed class BspDivergence
    {
        public BspDivergence(int slot, long offset, string reason) { Slot = slot; Offset = offset; Reason = reason; }
        /// <summary>BLK slot being parsed when the stream stopped matching; −1 = after the last slot (trailing bytes).</summary>
        public int Slot { get; }
        public long Offset { get; }
        public string Reason { get; }
        public override string ToString() => $"slot {Slot} @0x{Offset:X}: {Reason}";
    }

    public sealed class BspFile
    {
        /// <summary>Root per BLK slot, for the slots decoded before any divergence. Null = empty item list.</summary>
        public List<BspNode?> Roots { get; } = new List<BspNode?>();
        public long Length { get; internal set; }
        /// <summary>Null when the stream matched the BLK and was consumed exactly.</summary>
        public BspDivergence? Divergence { get; internal set; }
        public bool MatchesBlk => Divergence == null;

        public static BspFile Load(string path, BlkFile blk) { using var f = File.OpenRead(path); return Read(f, blk); }

        /// <summary>Decodes the stream against the BLK's item counts. A stream that does not match the BLK is not an
        /// exception: the result records where it diverged (some shipped BSPs are stale build output).</summary>
        public static BspFile Read(Stream s, BlkFile blk)
        {
            var b = FormatError.ReadAll(s);
            var result = new BspFile { Length = b.Length };
            long at = 0;

            for (int slot = 0; slot < blk.Slots.Length; slot++)
            {
                var bs = blk.Slots[slot];
                int floors = bs.Floors.Length, walls = bs.Walls.Length;
                var items = new List<int>(floors + walls);
                for (int i = floors - 1; i >= 0; i--) items.Add(i);
                for (int i = floors + walls - 1; i >= floors; i--) items.Add(i);
                try
                {
                    result.Roots.Add(Branch(items));
                }
                catch (DivergedException d)
                {
                    result.Divergence = new BspDivergence(slot, d.Offset, d.Message);
                    return result;
                }

                BspNode? Branch(List<int> list)
                {
                    if (list.Count == 0) return null;
                    var node = new BspNode { Offset = at };
                    int ord = U8();
                    node.SplitterOrdinal = ord;
                    if (ord == list.Count) { node.IsFailureLeaf = true; return node; }
                    if (ord > list.Count) throw new DivergedException(node.Offset, $"splitter ordinal {ord} > item count {list.Count}");
                    node.Surface = list[ord];
                    node.IsFloor = node.Surface < floors;
                    node.Plane = new int[node.IsFloor ? 1 : 4];
                    for (int k = 0; k < node.Plane.Length; k++) node.Plane[k] = I32BE();
                    node.Sides = new sbyte[list.Count - 1];
                    var neg = new List<int>(); var pos = new List<int>();
                    for (int i = 0, k = 0; i < list.Count; i++)
                    {
                        if (i == ord) continue;
                        long o = at;
                        var side = (sbyte)U8();
                        if (side != -1 && side != 1) throw new DivergedException(o, $"partition side ±1, found {side}");
                        node.Sides[k++] = side;
                        (side < 0 ? neg : pos).Add(list[i]);
                    }
                    neg.Reverse(); pos.Reverse();
                    node.Negative = Branch(neg);
                    node.Positive = Branch(pos);
                    return node;
                }
            }
            if (at != b.Length) result.Divergence = new BspDivergence(-1, at, $"end of stream after all slots, but {b.Length - at} bytes remain");
            return result;

            int U8()
            {
                if (at >= b.Length) throw new DivergedException(at, "unexpected end of BSP stream");
                return b[at++];
            }
            int I32BE()
            {
                if (at + 4 > b.Length) throw new DivergedException(at, "unexpected end of BSP stream (i32)");
                int v = b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3];
                at += 4;
                return v;
            }
        }

        sealed class DivergedException : System.Exception
        {
            public DivergedException(long offset, string message) : base(message) { Offset = offset; }
            public long Offset { get; }
        }
    }
}
