using System;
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

        /// <summary>Hostile shots, from decomp (unverified): bullets 64 speed values (48 m/s) for 1.5 s, missiles 96 (72 m/s) for
        /// 100 frames (5 s at 20 fps). Damage = ENEMY.ENC words 195 (bullet) and 199 (missile) + 10·district, in the cab's
        /// 400-point scale (HazardSystem.CabHealthPoints). Hit radius 2.5 m around the cab: our design (as the decomp branch).</summary>
        public const float EnemyBulletSpeed = 48, EnemyBulletLife = 1.5f, EnemyMissileSpeed = 72, EnemyMissileLife = 5, CabHitRadius = 2.5f;
        const float MineArmSeconds = 1f, FlashSeconds = 0.06f, GunWallGrace = 3f;

        public PlayerRig rig;
        public static WeaponSystem Instance { get; private set; }
        public int Selected;
        /// <summary>Fire held (input in play mode; batch tests set it).</summary>
        [NonSerialized] public bool trigger;
        public readonly int[] Ammo = new int[Weapons.Length];
        public string Status { get; private set; } = "not initialised";

        // ---------- Stats (tests, debug HUD) ----------
        public int ShotsFired, TargetHits, WallHits, Blasts, EnemyShots, EnemyHits;
        public float EnemyDamagePercent;
        public float BulletDamagePercent { get; private set; }
        public float MissileDamagePercent { get; private set; }

        sealed class Anim { public SpriteBank bank; public int first, count; public float fps; public bool loop, directional; }

        public sealed class Shot
        {
            public GameObject go; public DirectionalBillboard bb; public bool active, enemy, missile;
            public int weapon; public Vector3 pos, dir; public float speed, life, age, damage;
        }
        public sealed class Fx { public GameObject go; public DirectionalBillboard bb; public bool active; public float age, life; }

        public readonly List<Shot> shots = new List<Shot>();
        public readonly List<Fx> fxs = new List<Fx>();
        readonly List<Vector3> destroyed = new List<Vector3>();
        readonly Dictionary<Shot, Anim> shotAnim = new Dictionary<Shot, Anim>();
        readonly Dictionary<Fx, Anim> fxAnim = new Dictionary<Fx, Anim>();
        readonly RaycastHit[] hits = new RaycastHit[16];

        Anim[] weaponAnim;
        Anim enemyBullet, explosion, plasmaHit, muzzleFlash;
        readonly List<SpriteBank> banks = new List<SpriteBank>();
        Material material;
        AudioClip[] clips;
        AudioClip[] blastClips;
        AudioSource source;
        TrafficSystem traffic;
        PedestrianSystem peds;
        HazardSystem hazards;
        InputAction fire, next;
        float cool, flash;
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
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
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
            // SCITY (6th) has no damage row of its own (the table holds 5 districts): it uses CITY's, our design.
            var enemy = EncFile.Load(g.PathOf("ENEMY.ENC"));
            int row = 195 + 10 * (d.Index <= 4 ? d.Index : 0);
            BulletDamagePercent = (short)enemy.Words[row] * 100f / HazardSystem.CabHealthPoints;
            MissileDamagePercent = (short)enemy.Words[row + 4] * 100f / HazardSystem.CabHealthPoints;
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
                // ETRACERS: 9 mirrored views round (head-on) → long (side), picked as HazardSystem does.
                var tf = g.GetSprite("ETRACERS.SPR").Frames;
                var nine = new List<SprFrame>();
                foreach (int i in new[] { 0, 1, 2, 3, 3, 3, 2, 1, 0 }) nine.Add(tf[i]);
                var tb = VehicleSprites.Build("ETRACERS", nine, new[] { 1 }, pal, QuarantineWorld.Metres(0.75f));
                banks.Add(tb);
                enemyBullet = A(tb, dir: true);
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
            ReleaseAll(true);
            Refill();
            Status = $"{d.Stem}: {Weapons.Length} weapons; hostile bullet {BulletDamagePercent:0.##}%, missile {MissileDamagePercent:0.##}% (ENEMY.ENC)";
        }

        public void Refill() { for (int i = 0; i < Weapons.Length; i++) Ammo[i] = Weapons[i].MaxAmmo; }

        void Update()
        {
            if (weaponAnim == null) return;
            if (fire != null && rig != null)
            {
                bool live = !rig.MenuOpen && rig.mode == PlayerRig.Mode.Cab;
                trigger = live && fire.IsPressed();
                if (live && next != null && next.WasPressedThisFrame()) Selected = (Selected + 1) % Weapons.Length;
            }
            Tick(Time.deltaTime);
        }

        // ---------- Tick ----------
        public void Tick(float dt)
        {
            if (weaponAnim == null || rig == null || rig.cab == null) return;
            var s = Settings;
            bool on = s != null && s.weapons;
            if (wasOn && !on) ReleaseAll(false); // the player's shots and mines go; hostile shots stay
            wasOn = on;
            bool wrecked = rig.damage != null && rig.damage.IsWrecked;
            if (wasWrecked && !wrecked) Refill(); // respawned: full ammo (our design)
            wasWrecked = wrecked;
            cool -= dt; flash -= dt;
            if (on && trigger && !wrecked && cool <= 0 && rig.mode == PlayerRig.Mode.Cab) Fire(s);
            for (int i = 0; i < shots.Count; i++) if (shots[i].active) { if (shots[i].enemy) TickEnemy(shots[i], dt, wrecked); else TickShot(shots[i], dt); }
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
            var w = Current;
            bool limited = s.ammo == global::Quarantine.Ammo.Limited;
            if (limited && Ammo[Selected] <= 0) return;
            if (limited) Ammo[Selected]--;
            cool = w.Interval;
            ShotsFired++;
            var cab = rig.cab; var f = cab.Forward;
            var p = Take(weaponAnim[Selected]);
            p.enemy = false; p.weapon = Selected; p.damage = w.Damage; p.life = w.Life; p.age = 0; p.speed = w.Speed; p.dir = f;
            if (w.Kind == Kind.Mine) p.pos = cab.position - f * (cab.tuning.bodySize.z / 2 + 1.5f) - Vector3.up * cab.tuning.rideHeight;
            else p.pos = cab.position + f * (cab.tuning.bodySize.z / 2 + 0.5f) - Vector3.up * 0.3f;
            // Our design: shots fly level, so missiles and plasma lift toward a blimp near the heading (else none could be hit).
            if ((w.Kind == Kind.Missile || w.Kind == Kind.Plasma) && traffic != null && traffic.BlimpAhead(p.pos, f, out var aim)) p.dir = (aim - p.pos).normalized;
            Place(p);
            if (w.Kind == Kind.HoodGun) Spawn(muzzleFlash, p.pos + f * 1.5f, f, 0.08f);
            if (w.Kind == Kind.Uzi) flash = FlashSeconds;
            var clip = clips[Selected];
            if (clip != null && source != null) source.PlayOneShot(clip, 0.6f);
        }

        void TickShot(Shot p, float dt)
        {
            var w = Weapons[p.weapon];
            p.age += dt;
            p.life -= dt;
            if (w.Kind == Kind.Mine)
            {
                if (p.age >= MineArmSeconds && ((traffic != null && traffic.ShootCars(p.pos, p.pos, w.Radius, 0, HitMode.Probe, null) >= 0) ||
                                                (peds != null && peds.ShootPeds(p.pos, p.pos, w.Radius, true, HitMode.Probe) >= 0)))
                { TargetHits++; Detonate(p, p.pos); }
                else if (p.life <= 0) Release(p);
                else Animate(p);
                return;
            }
            var a = p.pos;
            float full = p.speed * dt, len = full;
            bool wall = WallHit(a, p.dir, len, out float wallDist);
            if (wall) len = wallDist;
            var b = a + p.dir * len;
            bool blast = w.Splash > 0 || w.Kind == Kind.Flamethrower;
            float tc = traffic != null ? traffic.ShootCars(a, b, w.Radius, 0, HitMode.Probe, null) : -1;
            float tp = peds != null ? peds.ShootPeds(a, b, w.Radius, blast, HitMode.Probe) : -1;
            // A wall gun stands inside its block's low walls (HazardSystem.LineOfSight): those don't shield it (our design).
            var bGun = a + p.dir * Mathf.Min(full, len + GunWallGrace);
            float tg = hazards != null ? hazards.ShootGuns(a, bGun, w.Radius, 0, HitMode.Probe, null) : -1;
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
                if (w.Splash > 0) { Detonate(p, at); return; }
                if (which == 0) traffic.ShootCars(a, b, w.Radius, w.Damage, HitMode.Nearest, destroyed);
                else if (which == 1) peds.ShootPeds(a, b, w.Radius, blast, HitMode.Nearest);
                else hazards.ShootGuns(a, bGun, w.Radius, w.Damage, HitMode.Nearest, destroyed);
                Explode();
                Release(p);
                return;
            }
            if (wall) { WallHits++; if (w.Splash > 0) Detonate(p, b); else Release(p); return; }
            p.pos = b;
            if (p.life <= 0) { if (w.Splash > 0) Detonate(p, b); else Release(p); return; }
            Place(p);
        }

        /// <summary>Blast: every car, blimp, ped and wall gun within the weapon's splash radius takes its damage.</summary>
        void Detonate(Shot p, Vector3 at)
        {
            var w = Weapons[p.weapon];
            Blasts++;
            traffic?.ShootCars(at, at, w.Splash, w.Damage, HitMode.All, destroyed);
            peds?.ShootPeds(at, at, w.Splash, true, HitMode.All);
            hazards?.ShootGuns(at, at, w.Splash, w.Damage, HitMode.All, destroyed);
            Spawn(w.Kind == Kind.Plasma ? plasmaHit : explosion, at - Vector3.up * 1f, Vector3.forward, 2f);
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

        // ---------- Hostile shots ----------
        /// <summary>A hostile car's shot from <paramref name="from"/> along <paramref name="dir"/> (TrafficSystem.HostileFire).</summary>
        public static void FireEnemy(bool missile, Vector3 from, Vector3 dir)
        {
            var h = Instance;
            if (h == null || h.weaponAnim == null) return;
            var p = h.Take(missile ? h.weaponAnim[(int)Kind.Missile] : h.enemyBullet);
            p.enemy = true; p.missile = missile; p.age = 0;
            p.pos = from; p.dir = new Vector3(dir.x, 0, dir.z).normalized;
            p.speed = missile ? EnemyMissileSpeed : EnemyBulletSpeed;
            p.life = missile ? EnemyMissileLife : EnemyBulletLife;
            p.damage = missile ? h.MissileDamagePercent : h.BulletDamagePercent;
            h.Place(p);
            h.EnemyShots++;
            var clip = h.clips[(int)Kind.HoodGun];
            if (clip != null && h.source != null) h.source.PlayOneShot(clip, 0.4f);
        }

        void TickEnemy(Shot p, float dt, bool wrecked)
        {
            p.life -= dt;
            var a = p.pos;
            float len = p.speed * dt;
            bool wall = WallHit(a, p.dir, len, out float wallDist);
            if (wall) len = wallDist;
            var b = a + p.dir * len;
            var cab = rig.cab;
            if (!wrecked && TrafficSystem.SegmentT(a, b, cab.position, CabHitRadius, TrafficSystem.HitBand) >= 0)
            {
                EnemyHits++; EnemyDamagePercent += p.damage;
                if (rig.damage != null) rig.damage.ApplyDamage(p.damage, p.missile ? 0.8f : 0.15f);
                // The cab is the camera: a missile's blast shows a few metres ahead of the nose, on the floor (as mines do).
                if (p.missile) Spawn(explosion, cab.position + cab.Forward * 4f - Vector3.up * cab.tuning.rideHeight, Vector3.forward, 2f);
                if (p.missile) PlayBlast();
                Release(p);
                return;
            }
            p.pos = b;
            if (wall || p.life <= 0)
            {
                if (p.missile) { Spawn(explosion, b - Vector3.up * 1f, Vector3.forward, 2f); PlayBlast(); }
                Release(p);
                return;
            }
            Place(p);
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
            p.go.transform.SetPositionAndRotation(p.pos - Vector3.up * (Weapons[p.weapon].Kind == Kind.Mine && !p.enemy ? 0 : anim.bank.Size.y * 0.5f),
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
