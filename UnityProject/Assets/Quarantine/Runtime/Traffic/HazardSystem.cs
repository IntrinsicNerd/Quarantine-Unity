using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;
using Random = System.Random;

namespace Quarantine
{
    /// <summary>
    /// Step 15 map hazards (docs/TRAFFIC.md "Hazards (step 15)"). Mines come from MAP markers 1–3 (lane selector 0/1/2 from
    /// the EXE table at DS:5D64, lane positions from DS:614C) and wall guns from the per-district block list at DS:60E8,
    /// placed at the EXE's fixed edge offsets (Formats <see cref="HazardTables"/>). Like the original's scanner, a hazard is
    /// live only while its cell is within ±5 cells of the cab (the 11×11 actor window); a consumed mine comes back when its
    /// cell leaves and re-enters the window. Mine damage is ENEMY.ENC's per-district value. OUR DESIGN: the gun AI (turns to
    /// the cab within <see cref="gunRange"/> with line of sight and fires tracers with <see cref="hitChance"/>), gun damage,
    /// the explosion size and the 400-point health scale. Obeys GameSettings.EffectiveHazards live. Everything is pooled.
    /// </summary>
    public sealed partial class HazardSystem : MonoBehaviour
    {
        public PlayerRig rig;
        [Tooltip("Gun reach in metres (our design; 2.5 cells).")] public float gunRange = 80f;
        [Tooltip("Gun turn rate, degrees per second (our design).")] public float gunTurnRate = 120f;
        [Tooltip("Seconds between shots (our design).")] public float gunInterval = 0.6f;
        [Range(0, 1)] public float hitChance = 0.35f;
        [Tooltip("Integrity percent per tracer hit at multiplier 1 (our design).")] public float gunDamage = 1f;
        public float tracerSpeed = 120f;

        /// <summary>Cells either side of the cab cell that stay live (actor_outside_activation_range: ±5).</summary>
        public const int Window = 5;
        /// <summary>SB's cab health (Qwebgpu driving.js:26); mine damage is in these points. Unverified by us.</summary>
        public const float CabHealthPoints = 400f;
        /// <summary>Contact half extent (engine units 42 → m) and the height band (20 units) from district-hazards.js:46.</summary>
        static readonly float Contact = QuarantineWorld.Metres(42), ContactHeight = QuarantineWorld.Metres(20);
        const int DroppedCap = 20;
        static readonly float Grace = QuarantineWorld.Metres(180);

        public static HazardSystem Instance { get; private set; }

        public sealed class Mine { public GameObject go; public DirectionalBillboard bb; public bool active; public int cell = -1; public Vector3 pos; public float blast = -1;
            /// <summary>Enemy-dropped (B1): seconds left (-1 = forever), damage points (-1 = the map mine's), bounces the cab up.</summary>
            public float life = -1; public int points = -1; public bool bounce; }
        public sealed class Gun { public GameObject go; public DirectionalBillboard bb; public bool active; public int cell; public Vector3 pos; public float restYaw, yaw, cool, hp; public int shots; }
        public sealed class Tracer { public GameObject go; public DirectionalBillboard bb; public bool active, hit; public Vector3 pos, dir; public float left; }

        public readonly List<Mine> mines = new List<Mine>();
        public readonly List<Gun> guns = new List<Gun>();
        public readonly List<Tracer> tracers = new List<Tracer>();

        // ---------- Stats (tests, debug) ----------
        public string Status { get; private set; } = "not initialised";
        public int MineDamagePoints { get; private set; }
        public float MineDamagePercent => MineDamagePoints * 100f / CabHealthPoints;
        public int MineCells { get; private set; }
        public int GunCells { get; private set; }
        public int LiveMines { get { int n = 0; foreach (var m in mines) if (m.active && m.blast < 0) n++; return n; } }
        public int LiveGuns { get { int n = 0; foreach (var g in guns) if (g.active) n++; return n; } }
        public int MinesHit, ShotsFired, ShotsHit, ShotsBlocked;
        public float MaxFireDistance;
        /// <summary>What blocked the last shot's line of sight (debug).</summary>
        public string LastBlocker;
        /// <summary>Every cell a mine or gun has ever been spawned on (the full-sweep test).</summary>
        public readonly HashSet<int> SpawnedMineCells = new HashSet<int>(), SpawnedGunCells = new HashSet<int>();
        public (int X, int Y) CabCell => (cabX, cabY);
        public int MapWidth => map != null ? map.Width : 1;

        MapFile map;
        int[] collPage;
        HazardTables tables;
        DistrictMesh mesh;
        int district;
        readonly HashSet<int> consumed = new HashSet<int>(), destroyedGuns = new HashSet<int>();
        readonly Dictionary<int, Mine> mineAt = new Dictionary<int, Mine>();
        readonly Dictionary<int, Gun> gunAt = new Dictionary<int, Gun>();
        SpriteBank mineBank, blastBank, gunBank, tracerBank;
        Material material;
        AudioClip[] blastClips = new AudioClip[0];
        AudioClip gunClip;
        AudioSource source;
        Random rng = new Random(15);
        int cabX = int.MinValue, cabY = int.MinValue;
        Hazards shown = Hazards.Off;
        float time;
        bool subscribed;

        GameSettings Settings => rig != null ? rig.Settings : null;
        Hazards Mode => Settings != null ? Settings.EffectiveHazards : Hazards.Off;

        void Start()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
            try { Init(QuarantinePaths.Open()); }
            catch (Exception e) { Status = "off: " + e.Message; Debug.LogWarning("Quarantine hazards: " + e.Message); }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (subscribed) TrafficSystem.MineDropped -= DropMine;
            foreach (var b in new[] { mineBank, blastBank, gunBank, tracerBank, popupBank, bomberBank, wreckBank }) if (b != null) Destroy(b.Texture); // incl. the B2 marker-hazard banks
            if (material != null) Destroy(material);
            foreach (var c in blastClips) if (c != null) Destroy(c);
            if (gunClip != null) Destroy(gunClip);
        }

        /// <summary>Reads the tables and sprites for the scene's district. Safe to call again.</summary>
        public void Init(GameData g, int seed = 15)
        {
            Instance = this;
            if (!subscribed) { TrafficSystem.MineDropped += DropMine; subscribed = true; }
            rng = new Random(seed);
            var root = FindAnyObjectByType<DistrictRoot>() ?? throw new InvalidOperationException("no DistrictRoot in the scene");
            var d = Textures.Districts[root.districtIndex];
            district = d.Index;
            tables = HazardTables.ReadFromExe(System.IO.File.ReadAllBytes(g.PathOf("SKIPIT.EXE")));
            map = g.GetMap(d);
            collPage = TrafficMap.CollPage(CollDat.Load(g.PathOf("COLLDAT.DAT")), d.Index);
            mesh = DistrictMesh.Load(g, d);
            MineDamagePoints = HazardTables.MineDamage(EncFile.Load(g.PathOf("ENEMY.ENC")), d.Index);
            MineCells = GunCells = 0;
            foreach (var w in map.Words)
            {
                var c = new MapCell(w);
                if (c.Marker >= 1 && c.Marker <= 3) MineCells++;
                if (tables.GunSlot(district, c.BlockId) >= 0) GunCells++;
            }
            if (mineBank == null)
            {
                var traffic = GetComponent<TrafficSystem>();
                var shader = traffic != null && traffic.tuning != null && traffic.tuning.vehicleShader != null ? traffic.tuning.vehicleShader : Shader.Find("Quarantine/Vehicle");
                material = new Material(shader) { name = "Hazards", hideFlags = HideFlags.DontSave };
                var pal = g.GetPalette(d);
                var teal = new[] { 1 }; // teal ramp = original colours
                // Scales from SB's hazard quads (district-mesh.js:416): mine 0.5, gun/tracer 0.75 engine units per pixel. Blast: our 1.0.
                mineBank = VehicleSprites.Build("MINE1", g.GetSprite("MINE1.SPR").Frames, teal, pal, QuarantineWorld.Metres(0.5f));
                blastBank = VehicleSprites.Build("EXPLO", g.GetSprite("EXPLO.SPR").Frames, teal, pal, QuarantineWorld.Metres(1f));
                var gunFrames = g.GetSprite("TARGSPR2.SPR").Frames;
                gunBank = VehicleSprites.Build("TARGSPR2", gunFrames.GetRange(0, Math.Min(9, gunFrames.Count)), teal, pal, QuarantineWorld.Metres(0.75f));
                // ETRACERS: round (head-on) → long (side). 9 views as district-hazards.js:84 picks them: 0,1,2,3,3,3,2,1,0.
                var tf = g.GetSprite("ETRACERS.SPR").Frames;
                var nine = new List<SprFrame>();
                foreach (int i in new[] { 0, 1, 2, 3, 3, 3, 2, 1, 0 }) nine.Add(tf[i]);
                tracerBank = VehicleSprites.Build("ETRACERS", nine, teal, pal, QuarantineWorld.Metres(0.75f));
                blastClips = new[] { QuarantineAudio.Clip(g, "EXPLO1.VOC"), QuarantineAudio.Clip(g, "EXPLO2.VOC") };
                gunClip = QuarantineAudio.Clip(g, "HOODGUN.VOC");
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false; source.spatialBlend = 0;
            }
            InitMarkerHazards(g, d);
            ReleaseAll();
            consumed.Clear(); destroyedGuns.Clear(); SpawnedMineCells.Clear(); SpawnedGunCells.Clear();
            cabX = cabY = int.MinValue;
            Status = $"{d.Stem}: {MineCells} mine cells, {GunCells} gun cells (blocks {string.Join(",", tables.GunBlocks[district])}), mine damage {MineDamagePoints}/{CabHealthPoints} = {MineDamagePercent:0.#}%";
        }

        void Update()
        {
            if (map == null) return;
            Tick(Time.deltaTime);
        }

        // ---------- Tick ----------
        public void Tick(float dt)
        {
            if (map == null || rig == null || rig.cab == null) return;
            time += dt;
            var mode = Mode;
            if (mode != shown)
            {
                if (mode == Hazards.Off) ReleaseAll();
                else if (mode == Hazards.Mines) foreach (var g in guns) ReleaseGun(g);
                shown = mode; cabX = int.MinValue; // rescan
            }
            var cab = rig.cab.position;
            CellOf(cab, out int cx, out int cy);
            // Enemy weapons (B1) run whatever the hazard mode: only the map hazards are gated by it.
            if (mode != Hazards.Off && (cx != cabX || cy != cabY)) Rescan(cx, cy, mode);
            var damage = rig.damage;
            bool wrecked = damage != null && damage.IsWrecked;
            float floorY = cab.y - rig.cab.tuning.rideHeight;

            foreach (var m in mines)
            {
                if (!m.active) continue;
                if (m.blast >= 0)
                {
                    m.blast += dt;
                    int f = Mathf.FloorToInt(m.blast * 15f); // 15 fps, once (as CabDamage's wreck blast)
                    if (f >= blastBank.Frames) Release(m); else m.bb.fixedFrame = f;
                    continue;
                }
                if (m.life > 0 && (m.life -= dt) <= 0) { Release(m); continue; }
                if (m.cell < 0) // dropped: retire outside the window like the rest
                {
                    CellOf(m.pos, out int mx, out int my);
                    if (Mathf.Abs(mx - cx) > Window || Mathf.Abs(my - cy) > Window) { Release(m); continue; }
                }
                m.bb.fixedFrame = Mathf.FloorToInt(time * 6f) % mineBank.Frames; // our design: 6 fps cycle of MINE1's 3 frames
                if (!wrecked && Mathf.Abs(m.pos.x - cab.x) <= Contact && Mathf.Abs(m.pos.z - cab.z) <= Contact && Mathf.Abs(floorY - m.pos.y) <= ContactHeight)
                    Detonate(m, cab);
            }

            if (mode == Hazards.MinesAndGuns)
                foreach (var g in guns) if (g.active) TickGun(g, cab, wrecked, dt);
            foreach (var t in tracers)
            {
                if (!t.active) continue;
                float step = tracerSpeed * dt;
                t.pos += t.dir * Mathf.Min(step, t.left);
                t.left -= step;
                t.go.transform.position = t.pos - Vector3.up * tracerBank.Size.y * 0.5f;
                if (t.left > 0) continue;
                if (t.hit && damage != null && !damage.IsWrecked) { damage.ApplyDamage(gunDamage, 0.15f); ShotsHit++; }
                t.active = false; t.go.SetActive(false);
            }
            TickShots(dt, wrecked);
            TickMarkerHazards(dt, cx, cy);
        }

        void Rescan(int cx, int cy, Hazards mode)
        {
            // Retire beyond ±5; a consumed mine's cell is forgotten once it leaves, so it re-arms when it comes back.
            foreach (var m in mines) if (m.active && m.cell >= 0 && Outside(m.cell, cx, cy)) Release(m);
            foreach (var g in guns) if (g.active && Outside(g.cell, cx, cy)) ReleaseGun(g);
            consumed.RemoveWhere(c => Outside(c, cx, cy));
            destroyedGuns.RemoveWhere(c => Outside(c, cx, cy)); // like a consumed mine: back when the cell re-enters the window
            cabX = cx; cabY = cy;
            for (int y = Math.Max(0, cy - Window); y <= Math.Min(map.Height - 1, cy + Window); y++)
                for (int x = Math.Max(0, cx - Window); x <= Math.Min(map.Width - 1, cx + Window); x++)
                {
                    int cell = x + y * map.Width;
                    var c = map[x, y];
                    if (c.Marker >= 1 && c.Marker <= 3 && !mineAt.ContainsKey(cell) && !consumed.Contains(cell)) SpawnMine(x, y, c);
                    int slot = mode == Hazards.MinesAndGuns ? tables.GunSlot(district, c.BlockId) : -1;
                    if (slot >= 0 && !gunAt.ContainsKey(cell) && !destroyedGuns.Contains(cell)) SpawnGun(x, y, slot);
                }
        }

        bool Outside(int cell, int cx, int cy) => Mathf.Abs(cell % map.Width - cx) > Window || Mathf.Abs(cell / map.Width - cy) > Window;

        public static void CellOf(Vector3 p, out int x, out int y)
        {
            // Unity (x, y, z) = engine (x, −z, −y) / 16.
            x = Mathf.FloorToInt(p.x * QuarantineWorld.EngineUnitsPerMetre / DistrictLayout.CellSize);
            y = Mathf.FloorToInt(-p.z * QuarantineWorld.EngineUnitsPerMetre / DistrictLayout.CellSize);
        }

        Vector3 Ground(float ex, float ey)
        {
            float z = mesh.SupportZ(ex, ey);
            return QuarantineWorld.Position(new NVec3(ex, ey, z != 0 ? z : DistrictLayout.FloorZ(0)));
        }

        // ---------- Mines ----------
        void SpawnMine(int x, int y, MapCell c)
        {
            int lane = collPage != null && c.BlockId < collPage.Length ? collPage[c.BlockId] : 0;
            var (ox, oy) = tables.MinePosition(c.Marker, lane, rng.Next(2));
            int cell = x + y * map.Width;
            var m = TakeMine();
            m.cell = cell;
            Arm(m, Ground(x * DistrictLayout.CellSize + ox, y * DistrictLayout.CellSize + oy));
            mineAt[cell] = m;
            SpawnedMineCells.Add(cell);
        }

        /// <summary>Drops a mine at a Unity position (hostile cars, TrafficSystem.MineDropped). Ignored when mines are off.</summary>
        public static void DropMine(Vector3 position)
        {
            var h = Instance;
            if (h == null || h.map == null || h.Mode == Hazards.Off) return;
            Mine oldest = null; int n = 0;
            foreach (var m in h.mines) if (m.active && m.cell < 0 && m.blast < 0) { n++; oldest ??= m; }
            if (n >= DroppedCap) h.Release(oldest);
            h.Arm(h.TakeMine(), position);
        }

        void Arm(Mine m, Vector3 pos)
        {
            m.pos = pos; m.blast = -1; m.active = true; m.life = -1; m.points = -1; m.bounce = false;
            m.bb.Init(mineBank, 0, material);
            m.bb.fixedFrame = 0;
            m.go.transform.SetPositionAndRotation(pos, Quaternion.identity);
            m.go.SetActive(true);
        }

        Mine TakeMine()
        {
            foreach (var m in mines) if (!m.active) return m;
            var go = new GameObject("Mine", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            var nm = new Mine { go = go, bb = go.AddComponent<DirectionalBillboard>() };
            mines.Add(nm);
            return nm;
        }

        void Release(Mine m)
        {
            if (m.cell >= 0 && mineAt.TryGetValue(m.cell, out var at) && at == m) mineAt.Remove(m.cell);
            m.active = false; m.cell = -1; m.blast = -1;
            m.go.SetActive(false);
        }

        void Detonate(Mine m, Vector3 cab)
        {
            MinesHit++;
            if (m.cell >= 0) { consumed.Add(m.cell); mineAt.Remove(m.cell); m.cell = -1; }
            m.blast = 0;
            m.bb.Init(blastBank, 0, material);
            m.bb.fixedFrame = 0;
            // The cab is the camera: show the blast a few metres ahead of the nose, on the mine's floor (as CabDamage does).
            var at = cab + rig.cab.Forward * 4f; at.y = m.pos.y;
            m.go.transform.position = at;
            int points = m.points >= 0 ? m.points : MineDamagePoints;
            if (rig.damage != null && points > 0) rig.damage.ApplyDamage(points * 100f / CabHealthPoints, 0.8f);
            if (m.bounce) Bounce();
            var clip = blastClips[rng.Next(blastClips.Length)] ?? blastClips[0] ?? blastClips[1];
            if (clip != null && source != null) source.PlayOneShot(clip, 1f);
        }

        // ---------- Guns ----------
        void SpawnGun(int x, int y, int slot)
        {
            var (ox, oy, heading) = HazardTables.GunEdges[slot];
            Gun g = null;
            foreach (var q in guns) if (!q.active) { g = q; break; }
            if (g == null)
            {
                var go = new GameObject("Wall Gun", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                g = new Gun { go = go, bb = go.AddComponent<DirectionalBillboard>() };
                g.bb.Init(gunBank, 0, material);
                guns.Add(g);
            }
            g.cell = x + y * map.Width;
            g.pos = Ground(x * DistrictLayout.CellSize + ox, y * DistrictLayout.CellSize + oy);
            var dir = QuarantineWorld.Direction(new NVec3(Mathf.Sin(heading * Mathf.Deg2Rad), Mathf.Cos(heading * Mathf.Deg2Rad), 0));
            g.restYaw = g.yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            g.cool = gunInterval; g.hp = GunHitPoints;
            g.active = true;
            g.go.transform.SetPositionAndRotation(g.pos, Quaternion.Euler(0, g.yaw, 0));
            g.go.SetActive(true);
            gunAt[g.cell] = g;
            SpawnedGunCells.Add(g.cell);
        }

        void ReleaseGun(Gun g)
        {
            if (!g.active) return;
            gunAt.Remove(g.cell);
            g.active = false;
            g.go.SetActive(false);
        }

        Vector3 Muzzle(Gun g) => g.pos + Vector3.up * gunBank.Size.y * 0.6f;

        void TickGun(Gun g, Vector3 cab, bool wrecked, float dt)
        {
            var muzzle = Muzzle(g);
            var to = cab - muzzle;
            float dist = new Vector2(to.x, to.z).magnitude;
            bool inRange = !wrecked && dist <= gunRange;
            float want = inRange ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : g.restYaw;
            g.yaw = Mathf.MoveTowardsAngle(g.yaw, want, gunTurnRate * dt);
            g.go.transform.rotation = Quaternion.Euler(0, g.yaw, 0);
            g.cool -= dt;
            if (!inRange || g.cool > 0 || Mathf.Abs(Mathf.DeltaAngle(g.yaw, want)) > 10f) return;
            g.cool = gunInterval;
            if (!LineOfSight(muzzle, cab)) { ShotsBlocked++; return; }
            g.shots++;
            Fire(muzzle, cab, dist);
        }

        /// <summary>Gun blocks enclose the gun in low walls, so hits closer than <see cref="Grace"/> are ignored, as the original
        /// skips the wall test for a tracer's first 3 ticks (3 × 60 units, district-hazards.js:79).</summary>
        bool LineOfSight(Vector3 a, Vector3 b)
        {
            foreach (var h in Physics.RaycastAll(a, b - a, (b - a).magnitude, rig.cab.mask, QueryTriggerInteraction.Ignore))
                if (h.distance > Grace && !h.collider.transform.IsChildOf(rig.transform)) { LastBlocker = $"{h.collider.name} at {h.point} ({h.distance:0.0} m of {(b - a).magnitude:0.0})"; return false; }
            return true;
        }

        void Fire(Vector3 muzzle, Vector3 cab, float dist)
        {
            ShotsFired++;
            MaxFireDistance = Mathf.Max(MaxFireDistance, dist);
            bool hit = rng.NextDouble() < hitChance;
            var target = cab;
            if (!hit) { float a = (float)rng.NextDouble() * Mathf.PI * 2; target += new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (3f + 3f * (float)rng.NextDouble()); }
            Tracer t = null;
            foreach (var q in tracers) if (!q.active) { t = q; break; }
            if (t == null)
            {
                var go = new GameObject("Tracer", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                t = new Tracer { go = go, bb = go.AddComponent<DirectionalBillboard>() };
                t.bb.Init(tracerBank, 0, material);
                tracers.Add(t);
            }
            var d = target - muzzle;
            t.pos = muzzle; t.dir = d.normalized; t.left = d.magnitude; t.hit = hit; t.active = true;
            t.go.transform.SetPositionAndRotation(muzzle - Vector3.up * tracerBank.Size.y * 0.5f, Quaternion.LookRotation(new Vector3(t.dir.x, 0, t.dir.z) + Vector3.forward * 1e-4f));
            t.go.SetActive(true);
            if (gunClip != null && source != null) source.PlayOneShot(gunClip, 0.5f);
        }

        // ---------- Weapon hits (step 18) ----------
        /// <summary>Wall-gun hit points (our design).</summary>
        public const float GunHitPoints = 10f;
        public int GunsDestroyed { get; private set; }

        /// <summary>Live wall guns as weapon targets: same segment test and return value as TrafficSystem.ShootCars. A
        /// destroyed gun stays gone until its cell leaves the ±5 window and comes back.</summary>
        public float ShootGuns(Vector3 a, Vector3 b, float radius, float damage, HitMode mode, List<Vector3> destroyed)
        {
            if (gunBank == null) return -1;
            float best = -1; Gun bestGun = null;
            foreach (var g in guns)
            {
                if (!g.active) continue;
                float t = TrafficSystem.SegmentT(a, b, g.pos + Vector3.up * gunBank.Size.y * 0.5f, radius + gunBank.Size.x * 0.4f, TrafficSystem.HitBand + gunBank.Size.y * 0.5f);
                if (t < 0) continue;
                if (mode == HitMode.All) { DamageGun(g, damage, destroyed); continue; }
                if (best < 0 || t < best) { best = t; bestGun = g; }
            }
            if (mode == HitMode.Nearest && bestGun != null) DamageGun(bestGun, damage, destroyed);
            return best;
        }

        void DamageGun(Gun g, float damage, List<Vector3> destroyed)
        {
            g.hp -= damage;
            if (g.hp > 0) return;
            destroyed?.Add(g.pos + Vector3.up * gunBank.Size.y * 0.5f);
            GunsDestroyed++;
            destroyedGuns.Add(g.cell);
            ReleaseGun(g);
        }

        // ---------- Housekeeping ----------
        void ReleaseAll()
        {
            foreach (var m in mines) Release(m);
            foreach (var g in guns) ReleaseGun(g);
            foreach (var t in tracers) { t.active = false; t.go.SetActive(false); }
            ReleaseShots();
            ReleaseMarkerHazards();
            mineAt.Clear(); gunAt.Clear();
        }

        /// <summary>Faces every live sprite to a camera (batch renders; in play mode DirectionalBillboard.LateUpdate does it).</summary>
        public void FaceAll(Vector3 cam)
        {
            foreach (var m in mines) if (m.active) m.bb.Face(cam);
            foreach (var g in guns) if (g.active) g.bb.Face(cam);
            foreach (var t in tracers) if (t.active) t.bb.Face(cam);
            foreach (var p in shots) if (p.active) p.bb.Face(cam);
            foreach (var t in popups) if (t.active) t.bb.Face(cam);
            foreach (var b in bombers) if (b.active) b.bb.Face(cam);
            foreach (var w in wrecks) if (w.active) w.bb.Face(cam);
        }
    }
}
