using System.Collections.Generic;
using System.Linq;
using Quarantine.Formats;
using Xunit;
using Xunit.Abstractions;

/// <summary>Step 20 item 5: where each open map question sits, so it can be checked against the running original
/// (docs/FORMATS.md Open questions 0, 0b, 1). Prints MAP cells; asserts the counts so a parser change can't hide them.</summary>
public class OpenQuestionTests
{
    readonly ITestOutputHelper output;
    public OpenQuestionTests(ITestOutputHelper output) => this.output = output;

    static List<(int X, int Y)> CellsUsing(MapFile map, int slot)
    {
        var cells = new List<(int, int)>();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (BlkFile.SlotForBlockId(map[x, y].BlockId) == slot) cells.Add((x, y));
        return cells;
    }

    [GameDataFact]
    public void Open_map_questions_locations()
    {
        var g = new GameData(TestData.Dir!);
        var city = Textures.Districts[0];

        // 0. CITY placements past OBJECTS.SPR (images >= its frame count).
        var map = g.GetMap(city); var blk = g.GetBlk(city);
        int objFrames = g.GetSprite("OBJECTS.SPR").Frames.Count;
        var bad = new List<string>(); int placements = 0;
        for (int s = 0; s < blk.Slots.Length; s++)
            foreach (var p in blk.Slots[s].Placements)
                if (p.Scale > 0 && city.PlacementBankIndex(p) == 15 && p.Image >= objFrames)
                {
                    placements++;
                    var cells = CellsUsing(map, s);
                    bad.Add($"slot {s} image {p.Image} at local ({p.X},{p.Y}): {cells.Count} cells, e.g. {string.Join(" ", cells.Take(3))}");
                }
        output.WriteLine($"CITY placements past OBJECTS.SPR ({objFrames} frames): {placements}");
        foreach (var b in bad) output.WriteLine("  " + b);
        Assert.Equal(14, placements);

        // 0b. Wall images 12/13 in 12-entry banks.
        foreach (var d in g.GetDistricts())
        {
            var b2 = g.GetBlk(d); var m2 = g.GetMap(d);
            for (int s = 0; s < b2.Slots.Length; s++)
                for (int v = 0; v < 4; v++)
                    for (int k = 0; k < b2.Slots[s].VariantStride; k++)
                    {
                        var pair = b2.Slots[s].Material(v, k);
                        if (k < b2.Slots[s].Floors.Length || pair.Bank < 0 || pair.Bank >= d.Banks.Length || !g.Has(d.Banks[pair.Bank])) continue;
                        if (pair.Image < g.GetSprite(d.Banks[pair.Bank]).Frames.Count) continue;
                        var cells = CellsUsing(m2, s).Where(c => m2[c.X, c.Y].Variant == v).ToList();
                        output.WriteLine($"{d.Stem} slot {s} variant {v} material {k}: bank {pair.Bank} ({d.Banks[pair.Bank]}) image {pair.Image}; {cells.Count} cells, e.g. {string.Join(" ", cells.Take(3))}");
                    }
        }

        // 1. SCITY block ID 19 (no BLK slot).
        var sc = Textures.Districts[5]; var sm = g.GetMap(sc);
        var id19 = new List<(int, int)>();
        for (int y = 0; y < sm.Height; y++) for (int x = 0; x < sm.Width; x++) if (sm[x, y].BlockId == 19) id19.Add((x, y));
        output.WriteLine($"SCITY block ID 19: {string.Join(" ", id19)}");
        Assert.Equal(4, id19.Count);
    }
}
