using System;
using System.IO;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// Step 18 weapons sandbox (docs/TRAFFIC.md "Weapons (step 18)"). Free Roam weapons, off by default (GameSettings.weapons):
    /// Fire (Ctrl / left mouse) shoots the selected weapon along the cab's heading, Next weapon (Alt) cycles. Projectiles hit
    /// cars and blimps (TrafficSystem.ShootCars), pedestrians (PedestrianSystem.ShootPeds, the step 14 deaths), wall guns
    /// (HazardSystem.ShootGuns) and walls. Also runs the hostile cars' shots at the cab (TrafficSystem.HostileFire), which fire
    /// in Original aggression whatever the Weapons setting is. Everything is pooled.
    /// Sprites and sounds were identified by eye (docs/FORMATS.md "Weapon sprites and sounds"); each stat says whether it is
    /// from the unmerged step 11 decomp (unverified) or our design.
    /// </summary>
    public sealed class WeaponSystem : MonoBehaviour
    {
        public enum Kind { HoodGun, Uzi, Missile, Plasma, Flamethrower, Mine }

        public sealed class Weapon
        {
            public string Name; public Kind Kind;
            /// <summary>Damage in target hit points; seconds between shots; projectile speed (m/s) and life (s); hit radius and
            /// blast radius (m, 0 = hits one target).</summary>
            public float Damage, Interval, Speed, Life, Radius, Splash;
            /// <summary>Follow-up 3: initial climb (m/s, + up) and gravity (m/s², pulls down); Burst = blow up at the top of the arc.</summary>
            public float Up, Gravity;
            public bool Burst;
            /// <summary>Follow-up 3: homing. A car within LockRange inside a 30° cone ahead becomes the target; then the shot turns toward
            /// it at Turn degrees per second (≥ 720 = straight at it). 0 = flies straight.</summary>
            public float Turn, LockRange;
            /// <summary>Follows the lanes (the cars' corner and junction routines) until it locks a target.</summary>
            public bool FollowRoad;
            public int MaxAmmo;
            public string Sound;
        }

        // decomp = DECOMP_LOG "cab weapons" (GAME.ENC words, DS:7038 reloads), unverified. Everything else is our design.
        public static readonly Weapon[] Weapons =
        {
            // Headlight MG 22 cal: damage 1, 150 ammo, 1 shot per 8 frames at 20 fps (decomp). Speed and life ours.
            new Weapon { Name = "Hood gun", Kind = Kind.HoodGun, Damage = 1, MaxAmmo = 150, Interval = 0.4f, Speed = 96, Life = 1.5f, Radius = 0.3f, Sound = "HOODGUN.VOC" },
            // Our guess: the uzi is the roof gun (20 mm shells: damage 1, 250 ammo, decomp). Auto fire every 0.12 s ours (the decomp has 4–6 round bursts).
            new Weapon { Name = "Uzi", Kind = Kind.Uzi, Damage = 1, MaxAmmo = 250, Interval = 0.12f, Speed = 96, Life = 1.5f, Radius = 0.3f, Sound = "HOODGUN.VOC" },
            // Ballistic missile: damage 10, 50 ammo, 5/12 s reload (decomp). Speed, life and the 4 m blast ours.
            new Weapon { Name = "Missile", Kind = Kind.Missile, Damage = 10, MaxAmmo = 50, Interval = 5f / 12f, Speed = 60, Life = 4, Radius = 0.5f, Splash = 4, Sound = "HOODGUN.VOC" },
            // No decomp match (Shocker or Fission Boy?): all ours.
            new Weapon { Name = "Plasma", Kind = Kind.Plasma, Damage = 15, MaxAmmo = 30, Interval = 0.6f, Speed = 45, Life = 3, Radius = 0.8f, Splash = 3, Sound = "FUSION.VOC" },
            // Flamethrower: damage 10, 35 ammo, 0.5 s reload, speed 112 values (84 m/s) for up to 5 s, ends at a wall (decomp). Radius ours.
            new Weapon { Name = "Flamethrower", Kind = Kind.Flamethrower, Damage = 10, MaxAmmo = 35, Interval = 0.5f, Speed = 84, Life = 5, Radius = 1f, Sound = "FLAMTHRO.VOC" },
            // Spike mine, dropped behind: damage 50, 10 ammo, 10/12 s reload (decomp). Trigger radius, blast, 60 s life ours.
            new Weapon { Name = "Mine", Kind = Kind.Mine, Damage = 50, MaxAmmo = 10, Interval = 10f / 12f, Speed = 0, Life = 60, Radius = 2.5f, Splash = 4 },
        };

        const float MineArmSeconds = 1f, FlashSeconds = 0.06f, GunWallGrace = 3f;

        public PlayerRig rig;
        public static WeaponSystem Instance { get; private set; }
        public int Selected;
        /// <summary>Fire held (input in play mode; batch tests set it).</summary>
        [NonSerialized] public bool trigger;
        public readonly int[] Ammo = new int[Weapons.Length];
        public string Status { get; private set; } = "not initialised";

        // ---------- Stats (tests, debug HUD) ----------
        public int ShotsFired, TargetHits, WallHits, Blasts; // hostile shots live in HazardSystem (step 26)

        sealed class Anim { public SpriteBank bank; public int first, count; public float fps; public bool loop, directional; }

        public sealed class Shot
        {
            public GameObject go; public DirectionalBillboard bb; public bool active, enemy, missile;
            public int weapon; public Vector3 pos, dir; public float speed, life, age, damage;
            /// <summary>Step 26: per shot, so a campaign item can differ from the stand-in it borrows its look from.</summary>
            public Kind kind; public float radius, splash;
            public float vy, gravity; public bool burst;
            public float turn, lockRange; public TrafficSystem.Car target;
            public int lane = -1;
        }
        public sealed class Fx { public GameObject go; public DirectionalBillboard bb; public bool active; public float age, life; }

        public readonly List<Shot> shots = new List<Shot>();
        public readonly List<Fx> fxs = new List<Fx>();
        readonly List<Vector3> destroyed = new List<Vector3>();
        readonly Dictionary<Shot, Anim> shotAnim = new Dictionary<Shot, Anim>();
        readonly Dictionary<Fx, Anim> fxAnim = new Dictionary<Fx, Anim>();
        readonly RaycastHit[] hits = new RaycastHit[16];

        Anim[] weaponAnim;
        Anim explosion, plasmaHit, muzzleFlash;
        readonly List<SpriteBank> banks = new List<SpriteBank>();
        Material material;
        AudioClip[] clips;
        AudioClip[] blastClips;
        AudioSource source;
        TrafficSystem traffic;
        PedestrianSystem peds;
        HazardSystem hazards;
        InputAction fire, next, roofGun, nitro;
        float cool, flash, roofCool;
        [NonSerialized] public bool roofTrigger; // Space held: the hood guns (step 26 roof gun; batch tests set it)
        // Free Roam (user request 2026-11-28): every special weapon (rows 0-4) and the best hood-gun shells, full ammo.
        readonly List<int> roamItems = new List<int>(); // row * 5 + col, Alt order
        readonly int[] roamAmmo = new int[ShopTables.WeaponRows * ShopTables.WeaponCols];
        int roamSel, roamHood = -1;
        static ShopTables shop;
        static string[] itemText;
        bool wasOn, wasWrecked;

        GameSettings Settings => rig != null ? rig.Settings : null;
        public Weapon Current => Weapons[Selected];

        void Start()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
            try { Init(QuarantinePaths.Open()); }
            catch (Exception e) { Status = "off: " + e.Message; Debug.LogWarning("Quarantine weapons: " + e.Message); }
            var map = rig != null && rig.controls != null ? rig.controls.FindActionMap("Player", false) : null;
            fire = map?.FindAction("Fire", false); next = map?.FindAction("NextWeapon", false);
            // As the original: Space = the hood guns (roof gun row), Tab or N = nitro (the reference card says N, the decomp Tab).
            // Step 29 pad: the shoulders (UpDown in fly mode only, and these fire only in the cab).
            roofGun = new InputAction("RoofGun", binding: "<Keyboard>/space"); roofGun.AddBinding("<Gamepad>/rightShoulder"); roofGun.Enable();
            nitro = new InputAction("Nitro", binding: "<Keyboard>/tab"); nitro.AddBinding("<Keyboard>/n"); nitro.AddBinding("<Gamepad>/leftShoulder"); nitro.Enable();
            if (rig != null && rig.cab != null) { rig.cab.Impact -= OnCabImpact; rig.cab.Impact += OnCabImpact; }
        }

        // ---------- Bumper bombs (follow-up 3 ▸ 1, Verified: 0x2DEA0, vehicle_hits_cab 0x14A6C, 0x2DF1C) ----------
        /// <summary>Ctrl arms and disarms them ("REMOTE ARM/DISARM"; DS:1388A toggles). Armed, ramming a car in front destroys it,
        /// uses one charge and disarms them; the hoverboy rival goes the same way (0x142C8).</summary>
        public bool BumperArmed { get; private set; }
        const int BumperRow = 4, BumperCol = 1;

        void OnCabImpact(Collider other, Vector3 normal, Vector3 relativeVelocity)
        {
            if (!BumperArmed || !Campaign || traffic == null || !traffic.CarAt(other, out var at)) return;
            var st = CampaignState.Current;
            if (st.weaponItem[BumperRow] != BumperCol + 1 || st.weaponAmmo[BumperRow] <= 0) { BumperArmed = false; return; }
            var d = at - rig.cab.position; d.y = 0;
            if (Vector3.Angle(d, rig.cab.Forward) > 45f) return; // 0x15070 == 1: in front (shortcut: a 90° sector; the exact bounds are Unknown)
            traffic.ShootCars(at, at, 2f, 9999f, HitMode.Nearest, destroyed);
            Explode(); PlayBlast();
            st.weaponAmmo[BumperRow]--;
            BumperArmed = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            roofGun?.Dispose(); nitro?.Dispose();
            foreach (var b in banks) if (b != null) Destroy(b.Texture);
            if (material != null) Destroy(material);
            if (clips != null) foreach (var c in clips) if (c != null) Destroy(c);
            if (blastClips != null) foreach (var c in blastClips) if (c != null) Destroy(c);
        }

        /// <summary>Builds the sprite banks and sounds for the scene's district. Safe to call again.</summary>
        public void Init(GameData g)
        {
            Instance = this;
            if (rig == null) rig = GetComponent<PlayerRig>();
            traffic = rig.GetComponent<TrafficSystem>();
            peds = traffic != null ? traffic.peds : rig.GetComponent<PedestrianSystem>();
            hazards = rig.GetComponent<HazardSystem>();
            var root = FindAnyObjectByType<DistrictRoot>() ?? throw new InvalidOperationException("no DistrictRoot in the scene");
            var d = Textures.Districts[root.districtIndex];
            if (material == null)
            {
                var pal = g.GetPalette(d);
                var shader = traffic != null && traffic.tuning != null && traffic.tuning.vehicleShader != null ? traffic.tuning.vehicleShader : Shader.Find("Quarantine/Vehicle");
                material = new Material(shader) { name = "Weapons", hideFlags = HideFlags.DontSave };
                SpriteBank Bank(string file, float units, int first = 0, int count = -1)
                {
                    var f = g.GetSprite(file).Frames;
                    var b = VehicleSprites.Build(file, f.GetRange(first, count < 0 ? f.Count - first : count), new[] { 1 }, pal, QuarantineWorld.Metres(units));
                    banks.Add(b);
                    return b;
                }
                Anim A(SpriteBank b, float fps = 0, bool loop = false, bool dir = false) => new Anim { bank = b, count = b.Frames, fps = fps, loop = loop, directional = dir };
                var bullet = A(Bank("GUN1.NEW", 0.75f));
                // MISSILE2 = EMISSILE (byte-identical): 16 views a full turn round, frame 0 nose-on; drawn unmirrored.
                var missileBank = Bank("MISSILE2.SPR", 0.75f);
                missileBank.SideFrames = new int[16];
                for (int i = 0; i < 16; i++) missileBank.SideFrames[i] = i;
                var missile = A(missileBank, dir: true);
                weaponAnim = new[]
                {
                    bullet, bullet, missile,
                    A(Bank("PLASMA4.SPR", 0.75f), 10),                 // green orb growing (3 frames), holds the last
                    A(Bank("FIRE.SPR", 1.5f, 0, 7), 15, loop: true),   // the 7 upright flames
                    A(Bank("MINE3.SPR", 0.5f), 6, loop: true),         // green spiked star (5 frames)
                };
                explosion = A(Bank("EXPLO.SPR", 1f), 15);
                plasmaHit = A(Bank("PLASMA1.SPR", 1f), 15);
                var mf = Bank("MFLASH.SPR", 0.75f);
                mf.SideFrames = missileBank.SideFrames;
                muzzleFlash = A(mf, dir: true);
                clips = new AudioClip[Weapons.Length];
                for (int i = 0; i < Weapons.Length; i++) if (Weapons[i].Sound != null && g.Has(Weapons[i].Sound)) clips[i] = QuarantineAudio.Clip(g, Weapons[i].Sound);
                blastClips = new[] { QuarantineAudio.Clip(g, "EXPLO1.VOC"), QuarantineAudio.Clip(g, "EXPLO2.VOC") };
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false; source.spatialBlend = 0;
            }
            try
            {
                shop ??= ShopTables.Read(File.ReadAllBytes(g.PathOf("GAME.ENC")), File.ReadAllBytes(g.PathOf("BSTOCK.ENC")));
                itemText ??= ShopTables.ReadItemText(File.ReadAllBytes(g.PathOf("SKIPIT.EXE")), true);
            }
            catch (Exception e) { Debug.LogWarning("Quarantine weapons: campaign items unavailable: " + e.Message); }
            ReleaseAll(true);
            Refill();
            Status = $"{d.Stem}: {Weapons.Length} stand-ins, {roamItems.Count} Free Roam items";
        }

        public void Refill()
        {
            for (int i = 0; i < Weapons.Length; i++) Ammo[i] = Weapons[i].MaxAmmo;
            roamItems.Clear(); roamHood = -1;
            if (shop == null) return;
            for (int row = 0; row < ShopTables.WeaponRows; row++)
                for (int col = 0; col < ShopTables.WeaponCols; col++)
                {
                    int k = row * ShopTables.WeaponCols + col, max = shop.Weapon(row, col).W2;
                    roamAmmo[k] = max;
                    if (max <= 0 || shop.Weapon(row, col).W0 <= 0) continue; // no ammo or never sold (empty slot)
                    if (row == ShopTables.RoofGunRow) roamHood = k;          // the last = the strongest shells
                    else roamItems.Add(k);
                }
            roamSel = Mathf.Clamp(roamSel, 0, Mathf.Max(0, roamItems.Count - 1));
        }

        /// <summary>Free Roam with Weapons on and the shop tables read: the full original arsenal instead of the six stand-ins.</summary>
        public bool Roam => !standIns && !Campaign && shop != null && roamItems.Count > 0 && Settings != null && Settings.weapons;
        /// <summary>Tests: keep step 18's six stand-ins in Free Roam.</summary>
        [NonSerialized] public bool standIns;

        /// <summary>The hood guns' rounds (the beige dash counter, "right above the steering wheel"); -1 = none fitted.</summary>
        public int HoodAmmo => Campaign ? (CampaignState.Current.weaponItem[ShopTables.RoofGunRow] > 0 ? CampaignState.Current.weaponAmmo[ShopTables.RoofGunRow] : -1)
            : Roam && roamHood >= 0 ? roamAmmo[roamHood] : -1;

        /// <summary>CWICON weapon icon (0-20; frame = 2 × icon) per shop stats slot row * 5 + col, -1 none. By the icon banners
        /// (read 2026-11-28): Ground Round = the roller-mine rack (its text says so), Fission Boy = the uranium-fuelled photon spinner,
        /// Thrasher shows a saw, Hood Guns .22/.33/.50; the rest follow the shop order within their row (Likely).</summary>
        static readonly int[] IconOfSlot =
        {
            0, 3, 1, 2, -1,      // row 0 roof cannons: Punisher (20 mm), Mr. Mulch (10 gauge), Banshee (60 mm), Shocker
            4, 5, 6, 16, -1,     // row 1 hood: gel lobber (Fire Belcher), flamethrower (Charbroiler), mortar (Can Man), photon spinner (Fission Boy)
            7, 8, 9, 10, -1,     // row 2 missile racks: Reaper, Obliterater, Snakebite, Wide n'Shriek
            11, 12, 13, 20, -1,  // row 3 mines: Widowmaker, Devastater, Backjack, Ground Round
            15, 14, -1, -1, -1,  // row 4: power saw (Thrasher), bumper bombs (Backstabber)
            17, 18, 19, -1, -1,  // row 5 headlight guns on Space: .22, .33 + Uzi, .50 + Uzi
        };

        /// <summary>The weapon screen's icon frame for the selected special weapon (CockpitOverlay), -1 none.</summary>
        public int SpecialIcon
        {
            get
            {
                int k = -1;
                if (Campaign) { var st = CampaignState.Current; if (st.weaponItem[st.selectedWeapon] > 0) k = st.selectedWeapon * 5 + st.weaponItem[st.selectedWeapon] - 1; }
                else if (Roam) k = roamItems[roamSel];
                return k >= 0 && k < IconOfSlot.Length && IconOfSlot[k] >= 0 ? 2 * IconOfSlot[k] : -1;
            }
        }

        /// <summary>The side arm: the 33 or 50 cal hood guns come with a free sub machine gun (their shop text; the icons say
        /// "HOOD GUNS + UZI"), which makes the side views the drive-by screen. Free Roam has the 50 cal. Stand-in mode: always.</summary>
        public bool HasSideArm => Campaign ? CampaignState.Current.weaponItem[ShopTables.RoofGunRow] >= 2 : !Roam || roamHood % 5 >= 1;

        /// <summary>The selected special weapon's ammo (the top display); -1 = none.</summary>
        public int SpecialAmmo
        {
            get
            {
                if (Campaign) { var st = CampaignState.Current; return st.weaponItem[st.selectedWeapon] > 0 ? st.weaponAmmo[st.selectedWeapon] : -1; }
                return Roam ? roamAmmo[roamItems[roamSel]] : -1;
            }
        }

        void Update()
        {
            if (weaponAnim == null) return;
            if (fire != null && rig != null)
            {
                bool live = !rig.MenuOpen && rig.mode == PlayerRig.Mode.Cab && Time.timeScale > 0;
                trigger = live && fire.IsPressed();
                roofTrigger = live && (Campaign || Roam || (driveBy != null && driveBy.Active)) && roofGun != null && roofGun.IsPressed();
                if (Campaign)
                {
                    if (live && next != null && next.WasPressedThisFrame()) NextCampaignRow();
                    if (live && nitro != null && nitro.WasPressedThisFrame()) UseNitro();
                }
                else if (Roam) { if (live && next != null && next.WasPressedThisFrame()) roamSel = (roamSel + 1) % roamItems.Count; }
                else if (live && next != null && next.WasPressedThisFrame()) Selected = (Selected + 1) % Weapons.Length;
            }
            Tick(Time.deltaTime);
        }

        // ---------- Tick ----------
        public void Tick(float dt)
        {
            if (weaponAnim == null || rig == null || rig.cab == null) return;
            var s = Settings;
            bool on = Campaign || (s != null && s.weapons); // Campaign: the bought inventory, always live
            if (wasOn && !on) ReleaseAll(false); // the player's shots and mines go; hostile shots stay
            wasOn = on;
            bool wrecked = rig.damage != null && rig.damage.IsWrecked;
            if (wasWrecked && !wrecked && !Campaign) Refill(); // respawned: full ammo (our design; Campaign keeps what you bought)
            wasWrecked = wrecked;
            if (!trigger && cool > 1e6f) cool = 0; // Ctrl let go after a bumper-bomb toggle
            cool -= dt; flash -= dt; roofCool -= dt;
            if (on && trigger && !wrecked && cool <= 0 && rig.mode == PlayerRig.Mode.Cab) Fire(s);
            if (Campaign && !wrecked && rig.mode == PlayerRig.Mode.Cab) TickPhoton(dt);
            if (driveBy == null) driveBy = rig.GetComponent<DriveBy>();
            if (roofTrigger && !wrecked && roofCool <= 0 && rig.mode == PlayerRig.Mode.Cab && driveBy != null && driveBy.Active) FireUzi(driveBy.AimRay);
            else if (roofTrigger && !wrecked && roofCool <= 0 && rig.mode == PlayerRig.Mode.Cab)
            {
                if (Campaign) FireCampaign(ShopTables.RoofGunRow);
                else if (Roam && roamHood >= 0) FireRoam(roamHood);
            }
            for (int i = 0; i < shots.Count; i++) if (shots[i].active && !shots[i].enemy) TickShot(shots[i], dt);
            for (int i = 0; i < fxs.Count; i++)
            {
                var f = fxs[i];
                if (!f.active) continue;
                f.age += dt;
                var a = fxAnim[f];
                int frame = Mathf.FloorToInt(f.age * a.fps);
                if (f.age >= f.life || (!a.directional && frame >= a.count)) { f.active = false; f.go.SetActive(false); }
                else if (!a.directional) f.bb.fixedFrame = a.first + frame;
            }
        }

        void Fire(GameSettings s)
        {
            if (Campaign) { FireCampaign(CampaignState.Current.selectedWeapon); return; }
            if (Roam) { FireRoam(roamItems[roamSel]); return; }
            var w = Current;
            bool limited = s.ammo == global::Quarantine.Ammo.Limited;
            if (limited && Ammo[Selected] <= 0) return;
            if (limited) Ammo[Selected]--;
            cool = w.Interval;
            Launch(w, Selected);
        }

        /// <summary>One shot of weapon <paramref name="w"/>, drawn and sounding like stand-in <paramref name="look"/> (an index into Weapons).</summary>
        void Launch(Weapon w, int look, Vector3? from = null, Vector3? along = null)
        {
            ShotsFired++;
            var cab = rig.cab; var f = along ?? cab.Forward;
            var p = Take(weaponAnim[look]);
            p.enemy = false; p.weapon = look; p.damage = w.Damage; p.life = w.Life; p.age = 0; p.speed = w.Speed; p.dir = f;
            p.kind = w.Kind; p.radius = w.Radius; p.splash = w.Splash; p.vy = w.Up; p.gravity = w.Gravity; p.burst = w.Burst; p.turn = w.Turn; p.lockRange = w.LockRange; p.target = null;
            p.lane = w.FollowRoad && traffic != null ? traffic.LaneEdgeAlong(p.pos, p.dir) : -1;
            if (from.HasValue) p.pos = from.Value;
            else if (w.Kind == Kind.Mine) p.pos = cab.position - f * (cab.tuning.bodySize.z / 2 + 1.5f) - Vector3.up * cab.tuning.rideHeight;
            else p.pos = cab.position + f * (cab.tuning.bodySize.z / 2 + 0.5f) - Vector3.up * 0.3f;
            // Our design: shots fly level, so missiles and plasma lift toward a blimp near the heading (else none could be hit).
            if (!along.HasValue && (w.Kind == Kind.Missile || w.Kind == Kind.Plasma) && traffic != null && traffic.BlimpAhead(p.pos, f, out var aim)) p.dir = (aim - p.pos).normalized;
            Place(p);
            if (w.Kind == Kind.HoodGun) Spawn(muzzleFlash, p.pos + f * 1.5f, f, 0.08f);
            if (w.Kind == Kind.Uzi) flash = FlashSeconds;
            var clip = clips[look];
            if (clip != null && source != null) source.PlayOneShot(clip, 0.6f);
        }

        // ---------- Campaign (step 26) ----------
        public bool Campaign => CampaignState.Active && shop != null;

        /// <summary>
        /// The campaign item in a row: decoded damage (GAME.ENC word 1), max ammo (word 2) and reload (DS:7038, twelfths of a second)
        /// on one of step 18's six stand-in looks; <paramref name="look"/> is that stand-in's index (sprite, sound). Follow-up 3 ▸ 1
        /// decoded each item's speed, life, arc and hit; the switch below uses them. The photon charge, spike fan, Shocker, homing and
        /// road-following are handled outside this table.
        /// </summary>
        public static Weapon CampaignWeapon(int row, int col, ShopTables.Entry e, out int look)
        {
            Weapon Like(Kind k, float interval, float damage = -1, float splash = -1, float radius = -1, float life = -1)
            {
                var b = Weapons[(int)k];
                return new Weapon { Name = b.Name, Kind = k, Damage = damage >= 0 ? damage : e.W1, Interval = interval, Speed = b.Speed,
                    Life = life >= 0 ? life : b.Life, Radius = radius >= 0 ? radius : b.Radius, Splash = splash >= 0 ? splash : b.Splash, MaxAmmo = e.W2, Sound = b.Sound };
            }
            const float Frame = 1f / 20f, Twelfth = 1f / 12f;
            Weapon w;
            // Slot = row × 5 + column, decoded in DECOMP_LOG "follow-up 3 ▸ 1" (Verified unless noted). Speeds are the EXE's speed values
            // × 0.75 m/s (12 v units/s, 16 units/m); climbs and drops are raw units per frame at 20 fps × 1.25 m/s; the arc's +1 per
            // 1/12 s tick is 15 m/s². Damage is word 1 of the fitted item (0x2E1F8, by row) unless noted. The bomber, multi and roller follow the
            // lanes until they lock (FollowLane); hitscans are fast bullets.
            const float Ms = 0.75f, Climb = 1.25f, Arc = 15f;
            switch (row * 5 + col)
            {
                // Row 0, roof cannons (0x28D40). Rail guns: a 20-step hitscan of 56 units (70 m) along the heading; the 20 mm every
                // F792 + 2 frames, the 60 mm every frame; 1 round per hitscan; sound 19.
                case 0: w = Like(Kind.HoodGun, 3 * Frame, life: 70f / 96f); break;
                case 2: w = Like(Kind.HoodGun, Frame, life: 70f / 96f); break;
                // 10 gauge shotgun (0x294F8): one per press, speed 112, 5 s, sinks 1 unit a frame, passes through what it hits; sound 29.
                case 1: w = Like(Kind.Flamethrower, 6 * Twelfth, life: 5); w.Speed = 112 * Ms; w.Up = -1 * Climb; break;
                // Shocker (0x297BC): damage word 0; a 512-unit box carried with the cab, a white flash (0x354B4), sparks. How it pushes
                // or hurts is Unknown: plasma stand-in.
                case 3: w = Like(Kind.Plasma, 0.6f, damage: 0); break; // fired by FireCampaign's own case (the wave's box kill)
                // Row 1, hood (0x29840). Gel lobber (0x29B94 → 0x299B8): speed 48, starts 4 units/frame up, +1 per tick to 17 down;
                // bursts on what it hits or splats on the floor; sound 7.
                case 5: w = Like(Kind.Missile, 5 * Twelfth, splash: 0, life: 10); w.Speed = 48 * Ms; w.Up = 4 * Climb; w.Gravity = Arc; break;
                // Flamethrower (0x2A5A4 → 0x2A1E8): held, a stream of up to 6 segments, 1 fuel and 1 damage per frame at its tip; sound 8.
                case 6: w = Like(Kind.Flamethrower, Frame, life: 0.12f); w.Speed = 40; break;
                // Mortar (0x29EC4 → 0x29CC8): speed 50, 7 units/frame up; at the top it bursts into 24 bomblets (0x29FE8) and an area kill
                // (DS:13894, Likely the 1024-unit box); sound 4.
                case 7: w = Like(Kind.Missile, 20 * Twelfth, damage: 999, splash: 32, life: 10); w.Speed = 50 * Ms; w.Up = 7 * Climb; w.Gravity = Arc; w.Burst = true; break;
                // Photon spinner (0x2A6F4): hold to charge (×1–×3 damage and size), release to fire at speed 64; sound 31. Charge not ported.
                case 8: w = Like(Kind.Plasma, Twelfth, splash: 0, life: 5); w.Speed = 64 * Ms; break;
                // Row 2, missiles (0x277C0), set up by 0x27F50; sound 7; each lasts F844 (7.5 s). Ballistic (0x27A08 → 0x278B8): speed 100,
                // straight on a height profile (DS:640C). Targeted (0x28558 → 0x282D0): climbs, cruises at 32–48, then locks on a car
                // within 24 units (homing not ported). Remote bomber (0x27E60) and multi-target (0x27EE8) → 0x27A80: follow the roads
                // with the traffic AI at 96, the bomber bombing the first car ahead, the multi homing on a target (not ported).
                case 10: w = Like(Kind.Missile, 10 * Twelfth, splash: 0, life: 7.5f); w.Speed = 100 * Ms; break;
                // Targeted: once a car is within ±24 cells·32 units (48 m) it fires straight at it (0x2817C → 0x285E0).
                case 11: w = Like(Kind.Missile, 10 * Twelfth, splash: 0, life: 11.3f); w.Speed = 48 * Ms; w.Turn = 720; w.LockRange = 48; break;
                // Remote bomber: a car in the box ahead (0x28050: ±6, 2–10 × 32 units) gets its 3 bombs (0x288BC): a hit there.
                case 12: w = Like(Kind.Missile, 10 * Twelfth, splash: 0, life: 7.5f); w.Speed = 96 * Ms; w.Turn = 720; w.LockRange = 20; w.FollowRoad = true; break;
                // Multi-target: locks a car in the same box, then turns toward it at F9A0[12] (144°/s, 0x169AC(12)).
                case 13: w = Like(Kind.Missile, 10 * Twelfth, splash: 0, life: 7.5f); w.Speed = 96 * Ms; w.Turn = 144; w.LockRange = 20; w.FollowRoad = true; break;
                // Row 3, mines (0x238B0). Hover mine (0x23B10 → 0x23A08): speed 90 for up to 90 frames, follows the floor, blows on contact.
                case 15: w = Like(Kind.Missile, 10 * Twelfth, splash: 0, life: 90 * Frame); w.Speed = 90 * Ms; break;
                // Matter disruptor (0x24014 → 0x23DF0): speed 80, armed 5 s; contact kills outright (0x23DF0 sets hit points 0).
                case 16: w = Like(Kind.Missile, 40 * Twelfth, damage: 999, splash: 0, life: 5); w.Speed = 80 * Ms; break;
                // Spike mine (0x23D04 → 0x23BD0): three at −16°, 0°, +16°, speed 90 for 24 frames, then they wait 3.75 s (single here).
                case 17: w = Like(Kind.Mine, 10 * Twelfth, splash: 0, life: 3.75f); break;
                // Roller mine (0x24934 → 0x2452C): follows the roads with the traffic AI at 80 for 7.5 s (straight here).
                case 18: w = Like(Kind.Missile, 10 * Twelfth, splash: 0, life: 7.5f); w.Speed = 80 * Ms; w.FollowRoad = true; break;
                // Row 4. Power saw (0x2DE50 + 0x2E240): held; 1 fuel per 9 frames; a 0x60-unit probe ahead (box 0x28): people die,
                // cars lose DS:2652 (= the saw's own word 1) per frame.
                case 20: w = Like(Kind.HoodGun, Frame, life: 6f / 96f); break;
                // Bumper bombs (0x2DEA0): one charge per press, left/right (DS:7010), sound 5; what they do on contact is Unknown.
                case 21: case 22: w = Like(Kind.HoodGun, 8 * Frame, damage: Math.Max(1, e.W1)); break;
                // Row 5, headlight guns (Space, 0x26D40 → 0x26D88): a press starts a 4–6 frame burst, kept going while held; every
                // F792 + 1 frames (0.1 s at 20 fps) a 20-step hitscan of 48 units (60 m, 0x26F78) and 1 round; damage word 1 (22 cal 1,
                // 33 cal 2, 50 cal 3) on cars and people alike. With the 33/50 cal in a side view the same shots go out of the window
                // (the look heading ±8°): that is the Uzi. Sound 14.
                default: w = Like(Kind.Uzi, 2 * Frame, damage: Math.Max(1, e.W1), life: 60f / 96f); break;
            }
            look = (int)w.Kind;
            return w;
        }

        /// <summary>Fires the fitted item of a campaign row (0-4 Ctrl, 5 Space) if it has ammo.</summary>
        public void FireCampaign(int row)
        {
            var st = CampaignState.Current;
            int col = st.weaponItem[row] - 1;
            if (col < 0 || st.weaponAmmo[row] <= 0) return;
            if (row == BumperRow && col == BumperCol) { BumperArmed = !BumperArmed; cool = float.MaxValue; Sfx.Play("CLICKER.VOC"); return; } // one toggle per press; sound 5 = CLICKER.VOC
            var w = CampaignWeapon(row, col, shop.Weapon(row, col), out int look);
            if (row == PhotonRow && col == PhotonCol) { cool = 0; return; } // fires on release (TickPhoton)
            st.weaponAmmo[row]--;
            if (row == ShopTables.RoofGunRow) roofCool = w.Interval; else cool = w.Interval;
            if (row == 0 && col == 3) // the Shocker: every car in the ±25 m box round the wave is flung away and destroyed
            {
                // 0x1A5E8 (follow-up 3, Verified): while DS:13890 is set, a car within 800 units (±400) of the wave actor goes to state 99,
                // thrown along the wave's heading. shortcut: one box 25 m ahead of the cab instead of the wave sweeping forward.
                var at = rig.cab.position + rig.cab.Forward * 25f;
                ShotsFired++;
                if (traffic != null && traffic.ShootCars(at, at, 25f, 9999f, HitMode.All, destroyed) >= 0) TargetHits++;
                Explode(); PlayBlast();
                return;
            }
            if (row == 3 && col == 2) // spike mines (0x23D04): three for one round, at 0, +16 and −16°, each 24 frames at speed 90 (81 m) ahead
            {
                foreach (float deg in new[] { 0f, 16f, -16f })
                {
                    var dir = Quaternion.Euler(0, deg, 0) * rig.cab.Forward;
                    Launch(w, look, rig.cab.position + dir * (24 * (1f / 20f) * 90 * 0.75f) - Vector3.up * rig.cab.tuning.rideHeight, dir);
                }
                return;
            }
            Launch(w, look);
        }

        // ---------- Photon spinner charge (0x2A6F4, Verified) ----------
        // Hold Ctrl: the charge rises 1 per 1/12 s tick up to 8; release: damage, size and the ammo spent are × (charge / 4 + 1).
        const int PhotonRow = 1, PhotonCol = 3;
        float photonHeld = -1;
        public int PhotonCharge => photonHeld < 0 ? 0 : Mathf.Min(8, Mathf.FloorToInt(photonHeld * 12f));

        void TickPhoton(float dt)
        {
            var st = CampaignState.Current;
            bool photon = st.selectedWeapon == PhotonRow && st.weaponItem[PhotonRow] == PhotonCol + 1 && st.weaponAmmo[PhotonRow] > 0;
            if (photon && trigger) { photonHeld = Mathf.Max(0, photonHeld) + dt; return; }
            if (photonHeld < 0) return;
            int mult = PhotonCharge / 4 + 1;
            photonHeld = -1;
            if (!photon) return;
            var w = CampaignWeapon(PhotonRow, PhotonCol, shop.Weapon(PhotonRow, PhotonCol), out int look);
            w.Damage *= mult; w.Radius *= mult;
            st.weaponAmmo[PhotonRow] = Mathf.Max(0, st.weaponAmmo[PhotonRow] - mult);
            Launch(w, look);
        }

        DriveBy driveBy;
        /// <summary>The Uzi's muzzle flash is showing (drive-by arm, cockpit uzi).</summary>
        public bool UziFlashing => flash > 0;

        /// <summary>Drive-by: one Uzi round along <paramref name="aim"/> out of the side window. It spends the hood guns' rounds
        /// (our design: what the original's Uzi uses isn't decoded); without them (stand-in mode) the stand-in Uzi's ammo.</summary>
        public void FireUzi(Ray aim)
        {
            var w = Weapons[(int)Kind.Uzi];
            bool limited = Settings == null || Settings.ammo == global::Quarantine.Ammo.Limited;
            if (Campaign)
            {
                var st = CampaignState.Current;
                if (st.weaponItem[ShopTables.RoofGunRow] <= 0 || st.weaponAmmo[ShopTables.RoofGunRow] <= 0) return;
                st.weaponAmmo[ShopTables.RoofGunRow]--;
            }
            else if (Roam && roamHood >= 0) { if (limited && roamAmmo[roamHood] <= 0) return; if (limited) roamAmmo[roamHood]--; }
            else { int u = (int)Kind.Uzi; if (limited && Ammo[u] <= 0) return; if (limited) Ammo[u]--; }
            roofCool = w.Interval;
            Launch(w, (int)Kind.Uzi, aim.origin + aim.direction * 1.5f, aim.direction.normalized);
        }

        /// <summary>Free Roam: one shot of item k (row * 5 + col) from its own ammo (Unlimited ammo: never runs out).</summary>
        void FireRoam(int k)
        {
            int row = k / ShopTables.WeaponCols, col = k % ShopTables.WeaponCols;
            bool limited = Settings == null || Settings.ammo == global::Quarantine.Ammo.Limited;
            if (limited && roamAmmo[k] <= 0) return;
            var w = CampaignWeapon(row, col, shop.Weapon(row, col), out int look);
            if (limited) roamAmmo[k]--;
            if (row == ShopTables.RoofGunRow) roofCool = w.Interval; else cool = w.Interval;
            Launch(w, look);
        }

        /// <summary>Alt: the next fitted row 0-4 (0x2D4CC).</summary>
        public void NextCampaignRow()
        {
            var st = CampaignState.Current;
            for (int k = 1; k <= 5; k++)
            {
                int r = (st.selectedWeapon + k) % 5;
                if (st.weaponItem[r] > 0) { st.selectedWeapon = r; return; }
            }
        }

        /// <summary>Tab: nitro from the repair shop's stock (row 3): speed 700 (87.5 m/s) for 40 frames (2 s at our 20 fps).</summary>
        public void UseNitro()
        {
            var st = CampaignState.Current;
            if (st.repairStock[3] <= 0 || rig == null || rig.cab == null) return;
            st.repairStock[3]--;
            rig.cab.Nitro(700f / 8f, 40f / 20f);
        }

        /// <summary>The HUD's weapon line: the selected weapon (Campaign: the fitted item's first text line) and its ammo.</summary>
        public string HudLabel(GameSettings s)
        {
            if (Campaign)
            {
                var st = CampaignState.Current;
                int r = st.selectedWeapon, col = st.weaponItem[r] - 1;
                string name = col >= 0 && itemText != null ? itemText[r * 5 + col].Split('\n')[0] : "NO WEAPON";
                int roof = ShopTables.RoofGunRow;
                return name + " " + st.weaponAmmo[r] + (st.weaponItem[roof] > 0 ? "  ·  ROOF " + st.weaponAmmo[roof] : "");
            }
            bool inf = s != null && s.ammo == global::Quarantine.Ammo.Unlimited;
            if (Roam)
            {
                int k = roamItems[roamSel];
                string name = itemText != null ? itemText[k].Split('\n')[0] : "WEAPON " + k;
                return name + " " + (inf ? "∞" : roamAmmo[k].ToString()) + (roamHood >= 0 ? "  ·  HOOD " + (inf ? "∞" : roamAmmo[roamHood].ToString()) : "");
            }
            return Current.Name + " " + (inf ? "∞" : Ammo[Selected].ToString());
        }

        void TickShot(Shot p, float dt)
        {
            p.age += dt;
            p.life -= dt;
            if (p.kind == Kind.Mine)
            {
                if (p.age >= MineArmSeconds && ((traffic != null && traffic.ShootCars(p.pos, p.pos, p.radius, 0, HitMode.Probe, null) >= 0) ||
                                                (peds != null && peds.ShootPeds(p.pos, p.pos, p.radius, true, HitMode.Probe) >= 0)))
                { TargetHits++; Detonate(p, p.pos); }
                else if (p.life <= 0) Release(p);
                else Animate(p);
                return;
            }
            if (p.turn > 0 && traffic != null) Home(p, dt);
            if (p.lane >= 0 && p.target == null && traffic != null) FollowLane(p);
            var a = p.pos;
            float full = p.speed * dt, len = full;
            bool wall = WallHit(a, p.dir, len, out float wallDist);
            if (wall) len = wallDist;
            var b = a + p.dir * len;
            bool blast = p.splash > 0 || p.kind == Kind.Flamethrower;
            float tc = traffic != null ? traffic.ShootCars(a, b, p.radius, 0, HitMode.Probe, null) : -1;
            float tp = peds != null ? peds.ShootPeds(a, b, p.radius, blast, HitMode.Probe) : -1;
            // A wall gun stands inside its block's low walls (HazardSystem.LineOfSight): those don't shield it (our design).
            var bGun = a + p.dir * Mathf.Min(full, len + GunWallGrace);
            float tg = hazards != null ? hazards.ShootGuns(a, bGun, p.radius, 0, HitMode.Probe, null) : -1;
            if (tg >= 0) tg = tg * (bGun - a).magnitude / Mathf.Max(1e-4f, len); // as a fraction of a→b (may pass 1)
            int which = -1; float t = 2;
            if (tc >= 0 && tc < t) { t = tc; which = 0; }
            if (tp >= 0 && tp < t) { t = tp; which = 1; }
            if (tg >= 0 && tg < t) { t = tg; which = 2; }
            if (which == 2 && t > 1) { b = a + p.dir * Mathf.Min(full, len + GunWallGrace); t = 1; }
            if (which >= 0)
            {
                TargetHits++;
                var at = Vector3.Lerp(a, b, t);
                if (p.splash > 0) { Detonate(p, at); return; }
                if (which == 0) traffic.ShootCars(a, b, p.radius, p.damage, HitMode.Nearest, destroyed);
                else if (which == 1) peds.ShootPeds(a, b, p.radius, blast, HitMode.Nearest);
                else hazards.ShootGuns(a, bGun, p.radius, p.damage, HitMode.Nearest, destroyed);
                Explode();
                Release(p);
                return;
            }
            if (wall) { WallHits++; if (p.splash > 0) Detonate(p, b); else Release(p); return; }
            if (p.vy != 0 || p.gravity != 0) // lobbed (follow-up 3): climb and fall; the mortar bursts at the top, the rest land
            {
                b.y += p.vy * dt;
                p.vy -= p.gravity * dt;
                if (p.burst && p.vy <= 0) { Detonate(p, b); return; }
                if (Physics.Raycast(b + Vector3.up * 3f, Vector3.down, out var floor, 3f, rig.cab.mask, QueryTriggerInteraction.Ignore))
                { if (p.splash > 0) Detonate(p, b); else { Explode(); Release(p); } return; }
            }
            p.pos = b;
            if (p.life <= 0) { if (p.splash > 0) Detonate(p, b); else Release(p); return; }
            Place(p);
        }

        /// <summary>Heads for the end of the current lane edge; near it, takes the traffic's next edge there (a random turn at a
        /// junction, as the cars). Height is kept. shortcut: aims node to node instead of the original's lane offsets and turn rates.</summary>
        void FollowLane(Shot p)
        {
            var end = traffic.LaneEnd(p.lane);
            var d = end - p.pos; d.y = 0;
            if (d.magnitude < Mathf.Max(2f, p.speed * 0.06f))
            {
                p.lane = traffic.NextLaneEdge(p.lane);
                if (p.lane < 0) return;
                d = traffic.LaneEnd(p.lane) - p.pos; d.y = 0;
            }
            if (d.sqrMagnitude > 1e-4f) p.dir = new Vector3(d.normalized.x, p.dir.y, d.normalized.z).normalized;
        }

        void Home(Shot p, float dt)
        {
            if (p.target != null && !p.target.active) p.target = null;
            if (p.target == null)
            {
                float best = p.lockRange * p.lockRange;
                foreach (var c in traffic.cars)
                {
                    if (!c.active) continue;
                    var d = c.pos - p.pos; d.y = 0;
                    if (d.sqrMagnitude < best && Vector3.Angle(d, new Vector3(p.dir.x, 0, p.dir.z)) < 30f) { best = d.sqrMagnitude; p.target = c; }
                }
                if (p.target == null) return;
            }
            var to = p.target.pos - p.pos; to.y = 0;
            var flat = new Vector3(p.dir.x, 0, p.dir.z);
            if (to.sqrMagnitude < 1e-4f || flat.sqrMagnitude < 1e-6f) return;
            var turned = Vector3.RotateTowards(flat.normalized, to.normalized, p.turn * Mathf.Deg2Rad * dt, 0f);
            p.dir = new Vector3(turned.x, p.dir.y, turned.z).normalized;
        }

        /// <summary>Blast: every car, blimp, ped and wall gun within the weapon's splash radius takes its damage.</summary>
        void Detonate(Shot p, Vector3 at)
        {
            Blasts++;
            traffic?.ShootCars(at, at, p.splash, p.damage, HitMode.All, destroyed);
            peds?.ShootPeds(at, at, p.splash, true, HitMode.All);
            hazards?.ShootGuns(at, at, p.splash, p.damage, HitMode.All, destroyed);
            Spawn(p.kind == Kind.Plasma ? plasmaHit : explosion, at - Vector3.up * 1f, Vector3.forward, 2f);
            PlayBlast();
            Explode();
            Release(p);
        }

        /// <summary>An explosion where each destroyed target stood (EXPLO.SPR, the wreck blast).</summary>
        void Explode()
        {
            foreach (var at in destroyed) { Spawn(explosion, at - Vector3.up * 1f, Vector3.forward, 2f); PlayBlast(); }
            destroyed.Clear();
        }

        void PlayBlast()
        {
            var clip = blastClips[UnityEngine.Random.Range(0, blastClips.Length)] ?? blastClips[0];
            if (clip != null && source != null) source.PlayOneShot(clip, 0.8f);
        }

        // ---------- Helpers ----------
        /// <summary>The nearest wall or floor (district geometry, not cars, not the cab) along the ray.</summary>
        bool WallHit(Vector3 a, Vector3 dir, float len, out float dist)
        {
            dist = len;
            bool any = false;
            int n = Physics.RaycastNonAlloc(a, dir, hits, len, rig.cab.mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c.attachedRigidbody != null || c.transform.IsChildOf(rig.transform)) continue;
                if (hits[i].distance < dist) { dist = hits[i].distance; any = true; }
            }
            return any;
        }

        Shot Take(Anim anim)
        {
            Shot p = null;
            foreach (var q in shots) if (!q.active) { p = q; break; }
            if (p == null)
            {
                var go = new GameObject("Shot", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                p = new Shot { go = go, bb = go.AddComponent<DirectionalBillboard>() };
                shots.Add(p);
            }
            shotAnim[p] = anim;
            p.bb.Init(anim.bank, 0, material);
            p.bb.fixedFrame = anim.directional ? -1 : anim.first;
            p.active = true; p.missile = false;
            p.go.SetActive(true);
            return p;
        }

        void Place(Shot p)
        {
            var anim = shotAnim[p];
            // Bottom-centred sprite: drop it by half its height so the shot's line runs through the middle of the picture.
            p.go.transform.SetPositionAndRotation(p.pos - Vector3.up * (p.kind == Kind.Mine && !p.enemy ? 0 : anim.bank.Size.y * 0.5f),
                Quaternion.LookRotation(p.dir + Vector3.forward * 1e-4f));
            Animate(p);
        }

        void Animate(Shot p)
        {
            var a = shotAnim[p];
            if (a.directional || a.count <= 1) return;
            int f = Mathf.FloorToInt(p.age * a.fps);
            p.bb.fixedFrame = a.first + (a.loop ? f % a.count : Mathf.Min(f, a.count - 1));
        }

        void Release(Shot p) { p.active = false; p.go.SetActive(false); }

        void Spawn(Anim anim, Vector3 at, Vector3 dir, float life)
        {
            Fx f = null;
            foreach (var q in fxs) if (!q.active) { f = q; break; }
            if (f == null)
            {
                var go = new GameObject("Weapon Fx", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                f = new Fx { go = go, bb = go.AddComponent<DirectionalBillboard>() };
                fxs.Add(f);
            }
            fxAnim[f] = anim;
            f.bb.Init(anim.bank, 0, material);
            f.bb.fixedFrame = anim.directional ? -1 : anim.first;
            f.age = 0; f.life = life; f.active = true;
            f.go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir + Vector3.forward * 1e-4f));
            f.go.SetActive(true);
        }

        void ReleaseAll(bool enemyToo)
        {
            foreach (var p in shots) if (p.active && (enemyToo || !p.enemy)) Release(p);
            if (enemyToo) foreach (var f in fxs) { f.active = false; f.go.SetActive(false); }
        }

        public int LiveShots { get { int n = 0; foreach (var p in shots) if (p.active) n++; return n; } }
        public int LiveFx { get { int n = 0; foreach (var f in fxs) if (f.active) n++; return n; } }

        /// <summary>The cockpit uzi (UZISPR.SPR, drawn into the dash by CockpitOverlay): shown while Weapons is on and the Uzi
        /// is selected; <paramref name="flashFrame"/> = UZISPR 3–5 for a moment after each shot, else -1.</summary>
        public bool CockpitUzi(out int flashFrame)
        {
            flashFrame = flash > 0 ? 3 + (ShotsFired % 3) : -1;
            return weaponAnim != null && Settings != null && Settings.weapons && Current.Kind == Kind.Uzi && (rig.damage == null || !rig.damage.IsWrecked);
        }

        /// <summary>Faces every live sprite to a camera (batch renders; in play mode DirectionalBillboard.LateUpdate does it).</summary>
        public void FaceAll(Vector3 cam)
        {
            foreach (var p in shots) if (p.active) p.bb.Face(cam);
            foreach (var f in fxs) if (f.active) f.bb.Face(cam);
        }
    }
}
