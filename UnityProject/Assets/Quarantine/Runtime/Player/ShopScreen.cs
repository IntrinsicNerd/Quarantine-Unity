using System;
using System.IO;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// Step 26 Campaign shops: the weapons shop (bay type 3, WEAPKING.IMG) and the repair shop (type 1, REPAIRMA.IMG), opened by
    /// <see cref="CampaignDirector.BayEntered"/>. Stock, prices and rules are Formats <see cref="ShopTables"/> / <see cref="Shop"/>
    /// (decoded); item text is read from SKIPIT.EXE at runtime. The screen layout is our design on the original picture: the fitted
    /// rows in the left bars, the item's text in the box, its price after the "$", cash and integrity in their fields.
    /// Keys (ours; the picture shows "CYCLE ←→", "BUY ↵", "EXIT ESC" and F-key tabs): Up/Down row, Left/Right item (repairs: amount),
    /// Enter buy, F1–F7 / F1–F4 tabs, Esc leave. Leaving puts the cab outside the bay, facing out.
    /// </summary>
    [DefaultExecutionOrder(110)] // after PlayerRig: Esc closing the shop must not leave the pause menu open
    public sealed class ShopScreen : MonoBehaviour
    {
        public PlayerRig rig;
        public bool IsOpen { get; private set; }
        public Campaign.BayType Type { get; private set; }
        public int Row { get; private set; }
        public int Col { get; private set; }
        /// <summary>Repairs: units to buy (each = 4 % integrity).</summary>
        public int Quantity { get; private set; } = 1;
        public string Message { get; private set; } = "";
        public Texture2D Frame { get; private set; }

        // Weapons-shop tabs F1–F7 (CANNON, FIRE, MISSLE, MINES, BUMPER, STANDARD, AMMO) → rows; CANNON and FIRE are both the hood row (Likely).
        static readonly int[] WeaponTabRow = { 0, 0, 1, 2, 3, 4, 5 };
        const int W = 320, H = 200;

        static ShopTables tables;
        static string[] weaponText, ammoText, repairText;
        static MaskFont font;
        static ImgFile weaponImg, repairImg;
        Color32[] rgba;
        byte ink, hot, dim, black;

        CampaignState State => CampaignState.Current;
        int District => Mathf.Clamp(State?.district ?? 1, 0, Campaign.Districts - 1);
        bool Weapons => Type == Campaign.BayType.Weapons;

        void OnEnable() => CampaignDirector.BayEntered += Open;
        void OnDisable() { CampaignDirector.BayEntered -= Open; if (IsOpen) Time.timeScale = 1f; }

        public bool Load(GameData g = null)
        {
            if (tables != null) return true;
            try
            {
                g ??= QuarantinePaths.Open();
                var exe = File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
                tables = ShopTables.Read(File.ReadAllBytes(g.PathOf("GAME.ENC")), File.ReadAllBytes(g.PathOf("BSTOCK.ENC")));
                weaponText = ShopTables.ReadItemText(exe, true);
                ammoText = ShopTables.ReadAmmoText(exe);
                repairText = ShopTables.ReadItemText(exe, false);
                font = new MaskFont(g.GetSprite("FONT.SPR"));
                weaponImg = g.GetImg("WEAPKING.IMG");
                repairImg = g.GetImg("REPAIRMA.IMG");
                return true;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: shops unavailable (" + e.Message + ")."); tables = null; return false; }
        }

        public void Open(Campaign.BayType type)
        {
            if (!CampaignState.Active || (type != Campaign.BayType.Weapons && type != Campaign.BayType.Repair) || !Load()) return;
            Type = type; IsOpen = true; Message = ""; Quantity = 1;
            if (rig != null && rig.TryGetComponent<Battery>(out var battery)) battery.Fill(); // the original tops the battery up on every shop visit
            SelectRow(Weapons ? Mathf.Clamp(State.selectedWeapon, 0, ShopTables.WeaponRows - 1) : 0);
            Time.timeScale = 0f;
            Render();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (rig == null || !rig.MenuOpen) Time.timeScale = 1f;
            State?.Save();
            // Outside the bay, facing out (the bay is a wall face; its normal points to the street).
            var dir = CampaignDirector.Instance;
            if (rig != null && dir != null && dir.LastBayFace(out var centre, out var normal))
            {
                var p = centre + normal * 6f;
                rig.cab.Teleport(new Vector3(p.x, rig.cab.position.y, p.z), Mathf.Atan2(normal.x, normal.z) * Mathf.Rad2Deg);
            }
        }

        // ---------- Selection and buying (public: CampaignTest.ShopsBatch drives these) ----------
        public void SelectRow(int row)
        {
            int rows = Weapons ? ShopTables.WeaponRows : ShopTables.RepairRows;
            Row = (row % rows + rows) % rows;
            int fitted = Weapons ? State.weaponItem[Row] - 1 : -1;
            Col = fitted >= 0 ? fitted : Math.Max(0, tables.NextStocked(District, Row, -1, 1, Weapons));
            Message = "";
        }

        public void Cycle(int step)
        {
            if (!Weapons && Row == 0) { Quantity = Mathf.Clamp(Quantity + step, 1, 25); return; }
            int c = tables.NextStocked(District, Row, Col, step, Weapons);
            if (c >= 0) Col = c;
            Message = "";
        }

        /// <summary>Enter. Weapons: fit the item (full ammo), or top up the fitted item's ammo with as much as the cash covers.
        /// Repair: buy the repair units, or fill the battery / armour / nitro row. Returns true if anything was bought.</summary>
        public bool Buy()
        {
            var s = State;
            int cash = s.cash;
            bool ok;
            if (Weapons)
            {
                if (s.weaponItem[Row] == Col + 1)
                {
                    int room = Shop.AmmoRoom(tables, Row, s.weaponItem, s.weaponAmmo), q = room;
                    while (q > 0 && tables.AmmoCost(Row, Col, q) > cash) q--;
                    ok = q > 0 && Shop.BuyAmmo(tables, Row, q, ref cash, s.weaponItem, s.weaponAmmo) > 0;
                    Message = ok ? "" : room == 0 ? "FULLY LOADED" : "NOT ENOUGH MONEY";
                }
                else
                {
                    ok = Shop.Install(tables, District, Row, Col, ref cash, s.weaponItem, s.weaponAmmo, ref s.selectedWeapon);
                    Message = ok ? "" : tables.ItemPrice(Row, Col) <= 0 ? "NOT FOR SALE" : "NOT ENOUGH MONEY";
                }
            }
            else if (Row == 0)
            {
                int integrity = rig != null && rig.damage != null ? Mathf.RoundToInt(rig.damage.Integrity) : 100;
                ok = Shop.Repair(tables, Quantity, ref cash, ref integrity) > 0;
                if (ok && rig != null && rig.damage != null) rig.damage.Integrity = integrity;
                Message = ok ? "" : integrity >= Shop.MaxIntegrity ? "NO DAMAGE" : "NOT ENOUGH MONEY";
            }
            else
            {
                ok = Shop.BuyRepairItem(tables, District, Row, Col, ref cash, s.repairStock);
                if (ok && Row == 2) s.armourType = Col + 1; // steel 1, titanium 2, plastisteel 3: the DS:8C34 shift index
                Message = ok ? "" : s.repairStock[Row] >= tables.RepairItem(Row, Col).W2 ? "FULL" : "NOT ENOUGH MONEY";
            }
            s.cash = cash;
            if (ok) s.Save();
            Render();
            return ok;
        }

        /// <summary>What Enter would cost now.</summary>
        public int PriceNow
        {
            get
            {
                var s = State;
                if (Weapons) return s.weaponItem[Row] == Col + 1 ? tables.AmmoCost(Row, Col, Shop.AmmoRoom(tables, Row, s.weaponItem, s.weaponAmmo)) : tables.ItemPrice(Row, Col);
                return Row == 0 ? tables.RepairCost(Quantity) : tables.RepairItem(Row, Col).W0;
            }
        }

        // ---------- Input ----------
        void Update()
        {
            if (!IsOpen) return;
            var kb = Keyboard.current;
            var step = PadInput.Step(); // step 29: d-pad / stick moves, A buys, B leaves
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || PadInput.Back)
            {
                if (rig != null && rig.MenuOpen) { rig.MenuOpen = false; rig.ApplySettings(); } // the rig saw the same Esc
                Close();
                return;
            }
            bool changed = true;
            if ((kb != null && kb.upArrowKey.wasPressedThisFrame) || step.y > 0) SelectRow(Row - 1);
            else if ((kb != null && kb.downArrowKey.wasPressedThisFrame) || step.y < 0) SelectRow(Row + 1);
            else if ((kb != null && kb.leftArrowKey.wasPressedThisFrame) || step.x < 0) Cycle(-1);
            else if ((kb != null && kb.rightArrowKey.wasPressedThisFrame) || step.x > 0) Cycle(1);
            else if ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || PadInput.Confirm) { Buy(); changed = false; }
            else if (kb == null) changed = false;
            else
            {
                changed = false;
                var f = new[] { kb.f1Key, kb.f2Key, kb.f3Key, kb.f4Key, kb.f5Key, kb.f6Key, kb.f7Key };
                for (int i = 0; i < (Weapons ? 7 : 4); i++)
                    if (f[i].wasPressedThisFrame) { SelectRow(Weapons ? WeaponTabRow[i] : i); changed = true; }
            }
            if (changed) Render();
        }

        // ---------- Drawing ----------
        static string FirstLine(string s) => s.Split('\n')[0];

        /// <summary>Composes the shop into <see cref="Frame"/>.</summary>
        public void Render()
        {
            var img = Weapons ? weaponImg : repairImg;
            if (img == null) return;
            var px = new byte[W * H];
            for (int y = 0; y < Math.Min(H, img.ImageHeight); y++)
                Buffer.BlockCopy(img.Indices, y * img.ImageWidth, px, y * W, Math.Min(W, img.ImageWidth));
            var pal = img.Palette;
            ink = Nearest(pal, 235, 235, 235); hot = Nearest(pal, 255, 220, 40); dim = Nearest(pal, 120, 120, 120); black = Nearest(pal, 0, 0, 0);
            var s = State;

            // Left bars: weapons = the six rows (fitted item, ammo); repair = batteries / armour / nitro stock (bars at rows 1–3).
            int bars = Weapons ? ShopTables.WeaponRows : ShopTables.RepairRows;
            for (int r = Weapons ? 0 : 1; r < bars; r++)
            {
                int y = Weapons ? 51 + 10 * r : 71 + 10 * (r - 1);
                string text;
                if (Weapons) text = s.weaponItem[r] > 0 ? Fit(FirstLine(weaponText[r * 5 + s.weaponItem[r] - 1]), 70) + " " + s.weaponAmmo[r] : "-";
                else text = s.repairStock[r].ToString(); // the right-hand tabs name the rows (BATTERY, ARMOUR, NITRO)
                Clear(px, 18, y, 96, 7);
                font.Draw(px, W, H, text, 19, y, r == Row ? hot : ink);
            }

            // The item's text (up to 5 lines) in the box, then the price after the "$".
            string desc = Weapons ? (s.weaponItem[Row] == Col + 1 ? ammoText : weaponText)[Row * 5 + Col] : Row == 0 ? FirstLine(repairText[0]) + $"\n\nREPAIR {Quantity * Shop.RepairPerUnit}% ({Quantity} UNITS)" : repairText[Row * 3 + Col];
            var lines = desc.Split('\n');
            for (int i = 0; i < Math.Min(5, lines.Length); i++) font.Draw(px, W, H, lines[i], 22, 131 + 8 * i, ink);
            Clear(px, 84, 170, 160, 7);
            font.Draw(px, W, H, Message.Length > 0 ? Message : PriceNow.ToString(), 84, 170, Message.Length > 0 ? hot : ink);

            // Cash after "MONEY $" and integrity before the "%".
            Clear(px, 174, 89, 30, 7);
            font.Draw(px, W, H, s.cash.ToString(), 174, 89, ink);
            int integrity = rig != null && rig.damage != null ? Mathf.RoundToInt(rig.damage.Integrity) : 100;
            string pct = integrity.ToString();
            font.Draw(px, W, H, pct, 234 - font.Width(pct), 75, ink);

            if (Frame == null) Frame = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Shop screen (runtime)", hideFlags = HideFlags.DontSave };
            rgba ??= new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = px[y * W + x];
                    rgba[(H - 1 - y) * W + x] = new Color32(pal.R(i), pal.G(i), pal.B(i), 255);
                }
            Frame.SetPixels32(rgba);
            Frame.Apply(false, false);
        }

        string Fit(string s, int width) { while (s.Length > 1 && font.Width(s) > width) s = s.Substring(0, s.Length - 1); return s; }

        void Clear(byte[] px, int x0, int y0, int w, int h) // the fields are black in the picture (index 0 is a colour here)
        {
            for (int y = y0; y < y0 + h && y < H; y++)
                for (int x = x0; x < x0 + w && x < W; x++) px[y * W + x] = black;
        }

        static byte Nearest(Palette p, int r, int g, int b)
        {
            int best = 0, err = int.MaxValue;
            for (int i = 1; i < 256; i++)
            {
                int e = (p.R(i) - r) * (p.R(i) - r) + (p.G(i) - g) * (p.G(i) - g) + (p.B(i) - b) * (p.B(i) - b);
                if (e < err) { err = e; best = i; }
            }
            return (byte)best;
        }

        void OnGUI()
        {
            if (!IsOpen || Frame == null || Event.current.type != EventType.Repaint) return;
            float w = Mathf.Min(Screen.width, Screen.height * 4f / 3f), h = w * 3f / 4f;
            var c = GUI.color; GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), Frame, ScaleMode.StretchToFill, false);
        }
    }
}
