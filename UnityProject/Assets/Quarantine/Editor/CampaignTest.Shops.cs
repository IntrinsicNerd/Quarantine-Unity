using System;
using System.IO;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 26 batch check (edit mode, exits by itself): -executeMethod Quarantine.Editor.CampaignTest.ShopsBatch -dataPath dir -outDir dir.
    /// Per road district, a fresh campaign with 5000 cash: the cab touching the weapons bay face is in that bay; buying the first
    /// stocked item fits it with full ammo and selects its row for exactly its price; firing uses ammo; topping up costs exactly
    /// units × ammo price; repairs from 50 % rise by 4 per unit, capped at 100, at 5 per unit. Writes both shop screens (KCITY)
    /// for a look (game art: keep the folder out of the repo). The player's saved campaign is put back afterwards.
    /// </summary>
    public static partial class CampaignTest
    {
        public static void ShopsBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            string saved = PlayerPrefs.GetString(CampaignKey, "\u0000");
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                foreach (var stem in FareDistricts) pass &= Shops(stem, g, outDir, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally
            {
                if (saved == "\u0000") PlayerPrefs.DeleteKey(CampaignKey); else PlayerPrefs.SetString(CampaignKey, saved);
                PlayerPrefs.Save();
                CampaignState.End();
                Time.timeScale = 1f;
            }
            log.AppendLine(pass ? "CAMPAIGN SHOPS PASS" : "CAMPAIGN SHOPS FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Shops(string stem, GameData g, string outDir, StringBuilder log)
        {
            var district = Array.Find(Textures.Districts, d => d.Stem == stem);
            var st = CampaignState.StartNew(g);
            st.district = district.Index; st.cash = 5000;
            var t = TrafficTest.Open(stem, g, out var rig);
            if (!rig.cab.TryGetComponent(out CabDamage dmg)) dmg = rig.cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind(); // PlayerRig.Awake does this in play mode
            var dir = Ensure<CampaignDirector>(rig); dir.rig = rig; dir.Init(g);
            var shop = Ensure<ShopScreen>(rig); shop.rig = rig;
            var ws = Ensure<WeaponSystem>(rig); ws.rig = rig; ws.Init(g);
            if (!shop.Load(g)) throw new InvalidOperationException("shops did not load");
            var tables = ShopTables.Read(File.ReadAllBytes(g.PathOf("GAME.ENC")), File.ReadAllBytes(g.PathOf("BSTOCK.ENC")));
            bool ok = true;
            var sb = new StringBuilder($"{stem}: ");

            // The weapons bay: touching its face is being in it (step 24's trigger raises BayEntered → ShopScreen.Open).
            bool face = dir.FindBayFace(Campaign.BayType.Weapons, 0, out var centre, out var normal);
            var inBay = face ? dir.BayAt(centre + normal * 1f) : Campaign.BayType.None;
            ok &= inBay == Campaign.BayType.Weapons;
            sb.Append($"weapons bay face {face}, BayAt {inBay}; ");

            // Buy the first stocked item of row 0 (always stocked): price only, full ammo, row selected.
            shop.Open(Campaign.BayType.Weapons);
            shop.SelectRow(0);
            int row = shop.Row, col = shop.Col;
            var e = tables.Weapon(row, col);
            int cash0 = st.cash;
            bool bought = shop.Buy();
            bool fitted = bought && st.cash == cash0 - e.W0 && st.weaponItem[row] == col + 1 && st.weaponAmmo[row] == e.W2 && st.selectedWeapon == row;
            ok &= fitted;
            sb.Append($"bought row {row} item {col}: price {e.W0}, cash {cash0} → {st.cash}, ammo {st.weaponAmmo[row]}/{e.W2}, selected {st.selectedWeapon} {fitted}; ");
            if (stem == "KCITY") File.WriteAllBytes(Path.Combine(outDir, "shop_weapons_KCITY.png"), shop.Frame.EncodeToPNG());
            shop.Close();

            // Fire it: ammo goes down.
            float dt = 1f / 35f;
            int ammo0 = st.weaponAmmo[row];
            ws.trigger = true;
            for (int k = 0; k < 35; k++) ws.Tick(dt);
            ws.trigger = false;
            int used = ammo0 - st.weaponAmmo[row];
            ok &= used > 0 && ws.ShotsFired >= used;
            sb.Append($"fired {used} rounds in 1 s; ");

            // Top up: exactly units × ammo price.
            shop.Open(Campaign.BayType.Weapons);
            shop.SelectRow(row);
            int cash1 = st.cash, units = e.W2 - st.weaponAmmo[row];
            bool topped = shop.Buy() && st.cash == cash1 - tables.AmmoCost(row, col, units) && st.weaponAmmo[row] == e.W2;
            ok &= topped;
            sb.Append($"top-up {units} rounds cost {cash1 - st.cash} (= {units} × {e.W3}) {topped}; ");
            shop.Close();

            // Repair from 50 %: +4 per unit, capped at 100, 5 per unit.
            rig.damage.Integrity = 50;
            shop.Open(Campaign.BayType.Repair);
            shop.SelectRow(0);
            for (int k = 0; k < 24; k++) shop.Cycle(1); // 25 units asked for
            int cash2 = st.cash;
            bool repaired = shop.Buy() && Mathf.RoundToInt(rig.damage.Integrity) == 100 && st.cash == cash2 - 13 * tables.Repair[0].W3;
            ok &= repaired;
            sb.Append($"repair 50 → {rig.damage.Integrity:0} for {cash2 - st.cash} {repaired}");
            if (stem == "KCITY") File.WriteAllBytes(Path.Combine(outDir, "shop_repair_KCITY.png"), shop.Frame.EncodeToPNG());
            shop.Close();

            // Follow-up 3: the photon spinner fires on release with the charge (×3 after a second: 3 rounds); spike mines come
            // three for a round; bumper bombs toggle once per press.
            if (stem == "KCITY")
            {
                void Hold(int ticks, bool on) { ws.trigger = on; for (int k = 0; k < ticks; k++) ws.Tick(dt); }
                Hold(35, false);
                st.weaponItem[1] = 4; st.weaponAmmo[1] = 50; st.selectedWeapon = 1;
                int shots0 = ws.ShotsFired;
                Hold(35, true);
                bool held = ws.ShotsFired == shots0 && ws.PhotonCharge == 8;
                Hold(1, false);
                bool photon = held && ws.ShotsFired == shots0 + 1 && st.weaponAmmo[1] == 47;
                st.weaponItem[3] = 3; st.weaponAmmo[3] = 30; st.selectedWeapon = 3;
                shots0 = ws.ShotsFired; Hold(1, true); Hold(35, false);
                bool spikes = ws.ShotsFired == shots0 + 3 && st.weaponAmmo[3] == 29;
                st.weaponItem[4] = 2; st.weaponAmmo[4] = 3; st.selectedWeapon = 4;
                Hold(10, true); bool armed = ws.BumperArmed;
                Hold(1, false); Hold(1, true); bool disarmed = !ws.BumperArmed && st.weaponAmmo[4] == 3;
                Hold(1, false);
                // The map's arrows pick bays by direction from the last pick (follow-up 3 ▸ 5).
                var way = Ensure<Wayfinder>(rig); way.rig = rig;
                int picks = 0, inSector = 0;
                foreach (var arrow in new[] { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down })
                {
                    var from = way.Picked != Campaign.BayType.None ? way.PickedAt : rig.cab.position;
                    if (!way.PickToward(arrow)) continue;
                    picks++;
                    var d = way.PickedAt - from;
                    float a = Mathf.Repeat(Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg, 360f), want = arrow.x > 0 ? 0 : arrow.x < 0 ? 180 : arrow.y > 0 ? 270 : 90;
                    if (Mathf.Abs(Mathf.DeltaAngle(a, want)) < 45f) inSector++;
                }
                bool picking = picks >= 2 && inSector == picks && way.Resolve(out _, out int lbl) && lbl == (way.Picked == Campaign.BayType.Exit ? Wayfinder.Exit : way.Picked == Campaign.BayType.Repair ? Wayfinder.Repair : Wayfinder.Weapon);
                sb.Append($", map picks {picks} ({inSector} in sector) {picking}");
                // The Shocker destroys the cars in its box ahead (0x1A5E8) for one charge.
                st.weaponItem[0] = 4; st.weaponAmmo[0] = 5; st.selectedWeapon = 0;
                int hits0 = ws.TargetHits; Hold(1, true); Hold(35, false);
                bool shocker = st.weaponAmmo[0] == 4 && ws.ShotsFired > shots0;
                sb.Append($", shocker charge used {shocker} (cars in its box: {ws.TargetHits - hits0})");
                bool extras = photon && spikes && armed && disarmed && picking && shocker;
                ok &= extras;
                sb.Append($"; photon held {held} fired ×3 {photon}, spikes {spikes}, bumper arm/disarm {armed}/{disarmed}");
            }

            log.AppendLine((ok ? "  " : "FAIL ") + sb);
            CampaignState.End();
            return ok;
        }
    }
}
