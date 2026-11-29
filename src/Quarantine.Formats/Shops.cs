using System;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>
    /// The two campaign shops (step 26; docs/DECOMP_LOG.md "shops", "cab weapons"). GAME.ENC words 5–124 are the weapons shop
    /// (30 entries, item = row × 5 + column: price, damage per hit, max ammo, ammo price per unit) and words 125–172 the repair
    /// shop (12 entries, row × 3 + column: price, -, maximum, unit price). BSTOCK.ENC holds 50 0/1 words per district: 30 for the
    /// weapons shop (6 × 5), 20 for the repair shop (4 × 5). Item text comes from SKIPIT.EXE at runtime only.
    /// </summary>
    public sealed class ShopTables
    {
        public const int WeaponRows = 6, WeaponCols = 5, RepairRows = 4, RepairCols = 3, RepairStockCols = 5;
        /// <summary>Row 5: the headlight machine guns (Space), the one row that is never the selected special (DECOMP_LOG
        /// "follow-up 2 ▸ 5": rows 0 roof cannons, 1 hood weapons, 2 missiles, 3 mines, 4 saw and bumper bombs, 5 these guns).</summary>
        public const int RoofGunRow = 5;
        // Item text DS:3CA4 and ammo text DS:3D1C (0x11548; until 2026-11-28 the port read DS:3CB8, five entries late), repair DS:3D94.
        const int DataObject = 0x7D600, WeaponText = 0x3CA4, AmmoText = 0x3D1C, RepairText = 0x3D94;

        public struct Entry
        {
            /// <summary>Weapons: price, damage per hit, max ammo, ammo price per unit (row 5: word 2 = purchase divisor, word 3 = step).
            /// Repair: price, -, maximum (word 2), unit price.</summary>
            public int W0, W1, W2, W3;
        }

        public readonly Entry[] Weapons = new Entry[WeaponRows * WeaponCols];
        public readonly Entry[] Repair = new Entry[RepairRows * RepairCols];
        readonly bool[][] weaponStock = new bool[Campaign.Districts][], repairStock = new bool[Campaign.Districts][];

        public static ShopTables Read(byte[] gameEnc, byte[] bstock)
        {
            if (gameEnc.Length != FareRules.Words * 2) throw new FormatException($"GAME.ENC: expected {FareRules.Words * 2} bytes, got {gameEnc.Length}");
            if (bstock.Length != Campaign.Districts * 50 * 2) throw new FormatException($"BSTOCK.ENC: expected 500 bytes, got {bstock.Length}");
            int W(byte[] b, int i) => (short)(b[2 * i] | b[2 * i + 1] << 8);
            var t = new ShopTables();
            for (int i = 0; i < t.Weapons.Length; i++) t.Weapons[i] = new Entry { W0 = W(gameEnc, 5 + 4 * i), W1 = W(gameEnc, 6 + 4 * i), W2 = W(gameEnc, 7 + 4 * i), W3 = W(gameEnc, 8 + 4 * i) };
            for (int i = 0; i < t.Repair.Length; i++) t.Repair[i] = new Entry { W0 = W(gameEnc, 125 + 4 * i), W1 = W(gameEnc, 126 + 4 * i), W2 = W(gameEnc, 127 + 4 * i), W3 = W(gameEnc, 128 + 4 * i) };
            for (int d = 0; d < Campaign.Districts; d++)
            {
                t.weaponStock[d] = new bool[30]; t.repairStock[d] = new bool[20];
                for (int k = 0; k < 30; k++) t.weaponStock[d][k] = W(bstock, d * 50 + k) != 0;
                for (int k = 0; k < 20; k++) t.repairStock[d][k] = W(bstock, d * 50 + 30 + k) != 0;
            }
            return t;
        }

        public Entry Weapon(int row, int col) => Weapons[row * WeaponCols + col];
        public Entry RepairItem(int row, int col) => Repair[row * RepairCols + col];
        public bool WeaponStocked(int district, int row, int col) => col >= 0 && col < WeaponCols && weaponStock[district][row * WeaponCols + col];
        public bool RepairStocked(int district, int row, int col) => col >= 0 && col < RepairCols && repairStock[district][row * RepairStockCols + col];

        /// <summary>shop_next_item_in_stock / _prev (0x12768 / 0x127D8): the next stocked column after <paramref name="col"/> in
        /// direction <paramref name="step"/> (wrapping), or -1 when the row has none.</summary>
        public int NextStocked(int district, int row, int col, int step, bool weapons)
        {
            int n = weapons ? WeaponCols : RepairCols;
            for (int k = 1; k <= n; k++)
            {
                int c = ((col + step * k) % n + n) % n;
                if (weapons ? WeaponStocked(district, row, c) : RepairStocked(district, row, c)) return c;
            }
            return -1;
        }

        // ---------- Prices (shop_draw_price 0x1166C) ----------
        public int ItemPrice(int row, int col) => Weapon(row, col).W0;

        /// <summary>Ammo for rows 0–4 costs quantity × word 3; for row 5 the decoded rule is ceil(quantity / word 2).</summary>
        public int AmmoCost(int row, int col, int quantity)
        {
            var e = Weapon(row, col);
            if (quantity <= 0) return 0;
            return row < RoofGunRow ? quantity * e.W3 : (quantity + Math.Max(1, e.W2) - 1) / Math.Max(1, e.W2);
        }

        /// <summary>Repairs (row 0) cost quantity × entry 0's word 3.</summary>
        public int RepairCost(int quantity) => Math.Max(0, quantity) * Repair[0].W3;

        // ---------- Item text (SKIPIT.EXE, runtime only) ----------
        /// <summary>The 30 weapons-shop or 12 repair-shop descriptions: DS-relative offsets at DS:3CA4 / DS:3D94 to NUL-terminated
        /// strings, '#' = line break (up to 5 lines of about 30 characters). "EMPTY" slots share one string.</summary>
        public static string[] ReadItemText(byte[] exe, bool weapons) => ReadText(exe, weapons ? WeaponText : RepairText, weapons ? WeaponRows * WeaponCols : RepairRows * RepairCols);

        /// <summary>The 30 weapons-shop ammo descriptions (DS:3D1C), shown while the fitted item is selected.</summary>
        public static string[] ReadAmmoText(byte[] exe) => ReadText(exe, AmmoText, WeaponRows * WeaponCols);

        static string[] ReadText(byte[] exe, int offset, int n)
        {
            int table = DataObject + offset;
            var r = new string[n];
            for (int i = 0; i < n; i++)
            {
                int at = DataObject + BitConverter.ToInt32(exe, table + 4 * i);
                if (at < DataObject || at >= exe.Length) throw new FormatException($"SKIPIT.EXE: shop text pointer {i} out of range");
                int end = Array.IndexOf(exe, (byte)0, at);
                if (end < 0 || end - at > 400) throw new FormatException($"SKIPIT.EXE: shop text {i} not terminated");
                r[i] = Encoding.ASCII.GetString(exe, at, end - at).Replace('#', '\n').Trim('\n');
            }
            return r;
        }
    }

    /// <summary>The shop purchases on the campaign inventory: <c>item[row]</c> = fitted column + 1 (0 = none), <c>ammo[row]</c>,
    /// <c>stock[row]</c> = repair-shop items (batteries, armour, nitro). Every method takes the cash only if it can do the whole thing.</summary>
    public static class Shop
    {
        public const int RepairPerUnit = 4, MaxIntegrity = 100;

        /// <summary>shop_install_weapon 0x1200C: fit the item with full ammo (word 2) and select its row (not the roof gun row).</summary>
        public static bool Install(ShopTables t, int district, int row, int col, ref int cash, int[] item, int[] ammo, ref int selected)
        {
            int price = t.ItemPrice(row, col);
            if (!t.WeaponStocked(district, row, col) || price <= 0 || cash < price) return false;
            cash -= price;
            item[row] = col + 1;
            ammo[row] = t.Weapon(row, col).W2;
            if (row != ShopTables.RoofGunRow) selected = row;
            return true;
        }

        /// <summary>Room for more ammo in a fitted row (shop_adjust_quantity 0x123E8 caps buys at word 2).</summary>
        public static int AmmoRoom(ShopTables t, int row, int[] item, int[] ammo) => item[row] > 0 ? Math.Max(0, t.Weapon(row, item[row] - 1).W2 - ammo[row]) : 0;

        /// <summary>Buys up to <paramref name="quantity"/> rounds for the fitted item; returns the rounds bought (0 = nothing).</summary>
        public static int BuyAmmo(ShopTables t, int row, int quantity, ref int cash, int[] item, int[] ammo)
        {
            int q = Math.Min(quantity, AmmoRoom(t, row, item, ammo));
            if (q <= 0) return 0;
            int cost = t.AmmoCost(row, item[row] - 1, q);
            if (cash < cost) return 0;
            cash -= cost; ammo[row] += q;
            return q;
        }

        /// <summary>Repairs: integrity += quantity × 4 up to 100, 5 per unit (word 3). Returns the units bought.</summary>
        public static int Repair(ShopTables t, int quantity, ref int cash, ref int integrity)
        {
            int q = Math.Min(quantity, (MaxIntegrity - integrity + RepairPerUnit - 1) / RepairPerUnit);
            if (q <= 0) return 0;
            int cost = t.RepairCost(q);
            if (cash < cost) return 0;
            cash -= cost; integrity = Math.Min(MaxIntegrity, integrity + q * RepairPerUnit);
            return q;
        }

        /// <summary>Batteries, armour, nitro (rows 1–3): pay word 0 and fill the row's stock up to the item's word 2.</summary>
        public static bool BuyRepairItem(ShopTables t, int district, int row, int col, ref int cash, int[] stock)
        {
            var e = t.RepairItem(row, col);
            if (row < 1 || !t.RepairStocked(district, row, col) || e.W0 <= 0 || cash < e.W0 || stock[row] >= e.W2) return false;
            cash -= e.W0; stock[row] = e.W2;
            return true;
        }
    }
}
