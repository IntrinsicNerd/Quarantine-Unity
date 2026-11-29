using System;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 24: what the campaign carries between districts, as the original keeps it (docs/DECOMP_LOG.md "fares", "mission
    /// scripting", "cab weapons"). Plain data: steps 25–27 fill in fares, jobs and the shop inventory, and step 28 adds real
    /// saves. Until then the one running campaign lives in <see cref="Current"/> (survives scene loads) and is mirrored to
    /// PlayerPrefs so "Continue campaign" works after a restart.
    /// </summary>
    [Serializable]
    public sealed class CampaignState
    {
        /// <summary>The district the campaign is in (0 CITY … 4 WCITY); while in the tunnel, the one it was entered from.</summary>
        public int district = Campaign.FirstDistrict;
        public int cash;
        /// <summary>DS:38D8 per district: low 7 bits = the next special job, bit 7 = offer its B variant.</summary>
        public int[] jobProgress = new int[Campaign.Districts];
        /// <summary>DS:37AC: special jobs are offered when this is below 0.</summary>
        public int fareCooldown;
        /// <summary>DS:38DC: starts at 60 (initialize_district_for_play) and is re-read from each job record; waiting fares spawn only
        /// while it is non-zero, and in WCITY a value under 20 gives a 10-minute fare limit. Meaning Unknown (quota or day clock).</summary>
        public int fareGate = 60;
        /// <summary>Exit passwords the player has been given (the district's last job's success text, step 27).</summary>
        public bool[] passwordKnown = new bool[Campaign.Districts];
        /// <summary>DS:15B8 rows 0–5: fitted item (1-based, 0 = none) and ammo; DS:258C repair stock (step 26).</summary>
        public int[] weaponItem = new int[6], weaponAmmo = new int[6], repairStock = new int[4];
        /// <summary>The armour fitted (0 none, 1 steel, 2 titanium, 3 plastisteel); its points are <c>repairStock[2]</c>.</summary>
        public int armourType;
        /// <summary>This campaign's generated exit passwords (GameSettings.dynamicPasswords at its start), else empty: the EXE's.</summary>
        public string[] passwords = new string[0];
        public bool Dynamic => passwords != null && passwords.Length == Campaign.Districts;
        /// <summary>DS:3884: the weapon row Ctrl fires (0–4; row 5 is the roof gun on Space).</summary>
        public int selectedWeapon;
        /// <summary>True between the exit gate and the tunnel's far end (the cab is in SCITY).</summary>
        public bool inTunnel;
        /// <summary>Step 28: the cab's integrity when this was written to a save slot (not kept live; see <see cref="CampaignSaves"/>).</summary>
        public float integrity = 100;

        const string Key = "Quarantine.Campaign";
        public static CampaignState Current { get; private set; }
        public static bool Active => Current != null;
        public static bool HasSaved => CampaignSaves.Any || PlayerPrefs.HasKey(Key);
        internal static void Use(CampaignState s) => Current = s;

        /// <summary>A new campaign: KCITY, GAME.ENC word 0 as cash.</summary>
        public static CampaignState StartNew(GameData g)
        {
            int cash = 10;
            try { if (g != null && g.Has("GAME.ENC")) { var b = System.IO.File.ReadAllBytes(g.PathOf("GAME.ENC")); cash = (short)(b[0] | b[1] << 8); } } // plain u16 words (load_game_enc 0x455FC)
            catch (Exception e) { Debug.LogWarning("Quarantine campaign: GAME.ENC not read, starting cash 10: " + e.Message); }
            Current = new CampaignState { cash = cash };
            // The hood guns come fitted with the 20 mm shells (row 5, column 0): the dash's bullet count reads 250 in every new-game
            // shot, the 20 mm's max ammo (Likely: the manual, the shots and the user; the new-game reset 0x326A8 isn't read).
            int rounds = 250;
            try
            {
                if (g != null && g.Has("GAME.ENC") && g.Has("BSTOCK.ENC"))
                    rounds = ShopTables.Read(System.IO.File.ReadAllBytes(g.PathOf("GAME.ENC")), System.IO.File.ReadAllBytes(g.PathOf("BSTOCK.ENC"))).Weapon(ShopTables.RoofGunRow, 0).W2;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine campaign: shop tables not read, 250 hood-gun rounds: " + e.Message); }
            Current.weaponItem[ShopTables.RoofGunRow] = 1; Current.weaponAmmo[ShopTables.RoofGunRow] = rounds;
            if (GameSettings.Load().dynamicPasswords) Current.passwords = PasswordGenerator.Generate(Environment.TickCount);
            Current.Save();
            return Current;
        }

        /// <summary>Title ▸ Continue campaign: the newest save slot (step 28), else the PlayerPrefs mirror from before step 28.</summary>
        public static bool ContinueSaved()
        {
            if (CampaignSaves.Resume(CampaignSaves.Newest())) return true;
            try
            {
                var s = JsonUtility.FromJson<CampaignState>(PlayerPrefs.GetString(Key, ""));
                if (s == null || s.district < 0 || s.district >= Campaign.Districts) return false;
                Current = s;
                return true;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine campaign: saved campaign unreadable: " + e.Message); return false; }
        }

        /// <summary>Leaves campaign mode (Free Roam, the title after the ending). The saved copy stays for Continue.</summary>
        public static void End() => Current = null;

        public void Save() { PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }

        /// <summary>The stem to load for this state: SCITY while in the tunnel, else the district.</summary>
        public string Stem => Textures.Districts[inTunnel ? Campaign.Tunnel : district].Stem;
    }
}
