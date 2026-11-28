using System.IO;
using System.Linq;
using Quarantine.Formats;
using Xunit;

/// <summary>Step 26 shops against the real GAME.ENC / BSTOCK.ENC / SKIPIT.EXE (docs/DECOMP_LOG.md "shops"). No item text is asserted.</summary>
public class ShopTests
{
    static ShopTables Tables() => ShopTables.Read(File.ReadAllBytes(TestData.PathOf("GAME.ENC")), File.ReadAllBytes(TestData.PathOf("BSTOCK.ENC")));

    [GameDataFact]
    public void Tables_match_the_decomp_examples()
    {
        var t = Tables();
        void Is(int row, int col, int price, int dmg, int max, int unit)
        {
            var e = t.Weapon(row, col);
            Assert.Equal((price, dmg, max, unit), (e.W0, e.W1, e.W2, e.W3));
        }
        Is(0, 0, 549, 3, 300, 1);    // gel lobber
        Is(0, 1, 249, 10, 35, 3);    // flamethrower
        Is(1, 0, 399, 10, 50, 4);    // ballistic missile
        Is(2, 2, 439, 50, 10, 30);   // spike mine
        Is(4, 0, 899, 1, 150, 5);    // headlight MG 22 cal
        Is(5, 0, 199, 1, 250, 10);   // 20 mm shells
        Assert.Equal(5, t.Repair[0].W3);                              // repairs, 5 per unit
        Assert.Equal((249, 30), (t.RepairItem(1, 0).W0, t.RepairItem(1, 0).W2)); // first battery
        Assert.Equal((349, 100), (t.RepairItem(2, 0).W0, t.RepairItem(2, 0).W2)); // steel armour
        Assert.Equal(3, t.RepairItem(3, 0).W2);                       // nitro, 3
    }

    [GameDataFact]
    public void Stock_per_district_matches_the_decomp()
    {
        var t = Tables();
        (int, int)[] Weapons(int d) => Enumerable.Range(0, 30).Where(k => t.WeaponStocked(d, k / 5, k % 5)).Select(k => (k / 5, k % 5)).ToArray();
        (int, int)[] Repairs(int d) => Enumerable.Range(0, 12).Where(k => t.RepairStocked(d, k / 3, k % 3)).Select(k => (k / 3, k % 3)).ToArray();
        // KCITY: gel lobber, ballistic, hover mine, saw, slot 17, MG 22, 20 mm, 10 gauge; repairs, first battery, steel, nitro.
        Assert.Equal(new[] { (0, 0), (1, 0), (2, 0), (3, 0), (3, 2), (4, 0), (5, 0), (5, 1) }, Weapons(1));
        Assert.Equal(new[] { (0, 0), (1, 0), (2, 0), (3, 0) }, Repairs(1));
        // CITY repair: repairs, all three batteries, steel + titanium, nitro.
        Assert.Equal(new[] { (0, 0), (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (3, 0) }, Repairs(0));
        for (int d = 0; d < 5; d++)
            for (int row = 0; row < 6; row++)
            {
                Assert.True(t.WeaponStocked(d, row, 0), $"district {d} row {row} first item");
                Assert.False(t.WeaponStocked(d, row, 4)); // column 4 is never stocked
            }
        // WCITY = JCITY + bumper bombs (row 3 column 1).
        Assert.False(t.WeaponStocked(3, 3, 1));
        Assert.True(t.WeaponStocked(4, 3, 1));
        Assert.Equal(1, t.NextStocked(1, 5, 0, 1, true));  // KCITY shells: 20 mm → 10 gauge
        Assert.Equal(0, t.NextStocked(1, 5, 1, 1, true));  // → wraps to 20 mm
    }

    [GameDataFact]
    public void Item_text_reads_30_and_12_entries_of_at_most_5_lines()
    {
        var exe = File.ReadAllBytes(TestData.PathOf("SKIPIT.EXE"));
        var w = ShopTables.ReadItemText(exe, true);
        var r = ShopTables.ReadItemText(exe, false);
        Assert.Equal(30, w.Length);
        Assert.Equal(12, r.Length);
        Assert.All(w.Concat(r), s => Assert.InRange(s.Split('\n').Length, 1, 5));
        Assert.All(w.Concat(r), s => Assert.All(s.Split('\n'), line => Assert.True(line.Length <= 32)));
    }

    [GameDataFact]
    public void Purchases_take_exactly_the_price()
    {
        var t = Tables();
        var item = new int[6]; var ammo = new int[6]; int sel = 0, cash = 5000;
        Assert.True(Shop.Install(t, 1, 1, 0, ref cash, item, ammo, ref sel)); // KCITY ballistic missile
        Assert.Equal((5000 - 399, 1, 50, 1), (cash, item[1], ammo[1], sel));
        ammo[1] = 20;
        Assert.Equal(30, Shop.BuyAmmo(t, 1, 99, ref cash, item, ammo));       // capped at the room
        Assert.Equal(5000 - 399 - 30 * 4, cash);
        Assert.Equal(0, Shop.BuyAmmo(t, 1, 5, ref cash, item, ammo));         // full
        Assert.False(Shop.Install(t, 1, 0, 1, ref cash, item, ammo, ref sel)); // flamethrower isn't sold in KCITY
        Assert.True(Shop.Install(t, 1, 5, 0, ref cash, item, ammo, ref sel));  // roof gun shells: don't change the selection
        Assert.Equal(1, sel);
        int integrity = 50, c2 = 1000;
        Assert.Equal(13, Shop.Repair(t, 99, ref c2, ref integrity));            // ceil(50 / 4) units, capped at 100
        Assert.Equal((100, 1000 - 13 * 5), (integrity, c2));
        var stock = new int[4]; int c3 = 400;
        Assert.True(Shop.BuyRepairItem(t, 1, 2, 0, ref c3, stock));            // steel armour
        Assert.Equal((51, 100), (c3, stock[2]));
        Assert.False(Shop.BuyRepairItem(t, 1, 2, 0, ref c3, stock));           // already full (and too dear)
        int poor = 100;
        Assert.False(Shop.Install(t, 1, 1, 0, ref poor, item, ammo, ref sel));
        Assert.Equal(100, poor);
    }
}
