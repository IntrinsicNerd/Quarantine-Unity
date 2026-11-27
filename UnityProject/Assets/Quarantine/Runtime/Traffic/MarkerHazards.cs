using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    /// <summary>
    /// Map-marker hazards in the Original profile (docs/TRAFFIC.md "Marker hazards in Unity"): the marker 41 pop-up turret
    /// (type 3, 0x1CAEC) and the marker 50/53 low bomber (0x4ECDC). Spawned by TrafficSystem's marker scan; they fire only
    /// while GameSettings.enemyWeapons is on, and retire 6 cells from the cab like every actor.
    /// </summary>
    public sealed partial class HazardSystem
    {
        public sealed class Popup { public GameObject go; public DirectionalBillboard bb; public bool active; public int cell, x, y, state, step; public Vector3 pos; public float timer, stepTime; }
        public sealed class Bomber { public GameObject go; public DirectionalBillboard bb; public bool active, bombs; public int cell, x, y; public Vector3 pos, dir; public float life, dropTimer; }

        /// <summary>Invisible marker actors: the grenade trap (39) and the missile post (51/55).</summary>
        public sealed class Launcher { public bool active, post; public int cell, x, y, step; public Vector3 pos; public float timer; }
        public readonly List<Launcher> launchers = new List<Launcher>();
        public int TrapGrenades, PostMissiles;
        public readonly List<Popup> popups = new List<Popup>();
        public readonly List<Bomber> bombers = new List<Bomber>();
        /// <summary>Marker hazards spawned and what they released (tests, debug HUD).</summary>
        public int PopupsSpawned, BombersSpawned, PopupShots, BomberMines, BomberBombs;

        SpriteBank popupBank, bomberBank, wreckBank;
        public sealed class Wreck { public GameObject go; public DirectionalBillboard bb; public bool active, burning; public int cell, x, y; public Vector3 pos; public float life, sink, flicker; }
        public readonly List<Wreck> wrecks = new List<Wreck>();
        public int WrecksSpawned;
        TrafficSystem traffic;
        float StepSeconds => OriginalAi.TimerFrames(1, Fps) / Fps; // one 1/12 s animation step, in whole frames

        void InitMarkerHazards(GameData g, DistrictInfo d)
        {
            traffic = GetComponent<TrafficSystem>() ?? FindAnyObjectByType<TrafficSystem>();
            ReleaseMarkerHazards();
            if (popupBank != null) { Destroy(popupBank.Texture); popupBank = null; }
            if (bomberBank != null) { Destroy(bomberBank.Texture); bomberBank = null; }
            if (wreckBank != null) { Destroy(wreckBank.Texture); wreckBank = null; }
            var pal = g.GetPalette(d);
            var teal = new[] { 1 };
            // The pop-up turret draws PEDx3 17–23 (slot DS:133B4 = the district's third ped file), front-only.
            string ped3 = $"PED{OriginalAi.PedSeries(d.Index)}3.SPR";
            if (g.Has(ped3))
            {
                var f = g.GetSprite(ped3).Frames;
                if (f.Count >= OriginalAi.PopupFirstFrame + 7)
                    popupBank = VehicleSprites.Build("POPUP", f.GetRange(OriginalAi.PopupFirstFrame, 7), teal, pal, QuarantineWorld.Metres(1f));
                // Wrecks 31/32: PEDx3 26/27 (burning) and 28 (DS:56AC/56B0), front-only.
                if (f.Count > OriginalAi.WreckStillFrame)
                    wreckBank = VehicleSprites.Build("WRECK", f.GetRange(OriginalAi.WreckBurningFrameA, 3), teal, pal, QuarantineWorld.Metres(1f));
            }
            // The bomber and its bombs: EMISSILE 7–15 as 9 views (DS:63E8). shortcut: view 0 taken as frame 15 (its table
            // entry points into the neighbouring table), the rest 14..7.
            if (g.Has("EMISSILE.SPR"))
            {
                var f = g.GetSprite("EMISSILE.SPR").Frames;
                if (f.Count >= OriginalAi.BomberFirstViewFrame + OriginalAi.BomberViews)
                {
                    var nine = new List<SprFrame>();
                    for (int i = OriginalAi.BomberViews - 1; i >= 0; i--) nine.Add(f[OriginalAi.BomberFirstViewFrame + i]);
                    bomberBank = VehicleSprites.Build("EMISSILE-BOMB", nine, teal, pal, QuarantineWorld.Metres(0.75f));
                }
            }
        }

        public bool MarkerInUse(int cell)
        {
            foreach (var t in popups) if (t.active && t.cell == cell) return true;
            foreach (var b in bombers) if (b.active && b.cell == cell) return true;
            foreach (var l in launchers) if (l.active && l.cell == cell) return true;
            foreach (var w in wrecks) if (w.active && w.cell == cell) return true;
            return false;
        }

        GameObject NewBillboard(string name, out DirectionalBillboard bb)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            bb = go.AddComponent<DirectionalBillboard>();
            return go;
        }

        // ---------- Pop-up turret (marker 41) ----------
        /// <summary>marker_init_m41 (0x1DF98): at the cell corner + 224–287 units on each axis; waits 20 units, then the cycle.</summary>
        public bool SpawnPopupTurret(int x, int y, int cell)
        {
            if (map == null || popupBank == null) return false;
            Popup t = null;
            foreach (var q in popups) if (!q.active) { t = q; break; }
            if (t == null) { t = new Popup(); t.go = NewBillboard("Pop-up Turret", out t.bb); popups.Add(t); }
            t.cell = cell; t.x = x; t.y = y;
            t.pos = Ground(x * DistrictLayout.CellSize + 224 + rng.Next(64), y * DistrictLayout.CellSize + 224 + rng.Next(64));
            t.state = 1; t.step = 0; t.stepTime = 0;
            t.timer = OriginalAi.TimerFrames(OriginalAi.PopupFirstWaitUnits, Fps) / Fps;
            t.bb.Init(popupBank, 0, material);
            t.bb.fixedFrame = 0;
            t.go.transform.SetPositionAndRotation(t.pos, Quaternion.identity);
            t.go.SetActive(true);
            t.active = true;
            PopupsSpawned++;
            return true;
        }

        static readonly int[][] PopupTables = { null, null, OriginalAi.PopupRise, OriginalAi.PopupFire, OriginalAi.PopupHold, OriginalAi.PopupLower };

        void TickPopup(Popup t, float dt, bool armed)
        {
            var cab = rig.cab;
            if (t.state == 1)
            {
                t.bb.fixedFrame = 0;
                if (t.timer > 0) { t.timer -= dt; return; }
                if (!armed) return;
                var rel = t.pos - cab.position; var f = cab.Forward;
                float step = QuarantineWorld.Metres(OriginalAi.RelationStep);
                float depth = (rel.x * f.x + rel.z * f.z) / step, lat = (rel.x * f.z - rel.z * f.x) / step;
                if (Mathf.Abs(depth) < OriginalAi.PopupRange && Mathf.Abs(lat) < OriginalAi.PopupRange) { t.state = 2; t.step = 0; t.stepTime = 0; }
                return;
            }
            var table = PopupTables[t.state];
            t.stepTime += dt;
            while (t.stepTime >= StepSeconds && t.state != 1)
            {
                t.stepTime -= StepSeconds;
                int v = table[t.step];
                if (t.state == 3 && v == OriginalAi.PopupFireValue && armed)
                {
                    var muzzle = t.pos + Vector3.up * popupBank.Size.y * 0.6f;
                    FireEnemy(ShotKind.Bullet, muzzle, -cab.Forward, OriginalAi.BulletSpeed, traffic != null ? traffic.EnemyDamage(EnemyTables.BulletDamage) : 0);
                    PopupShots++;
                }
                if (++t.step < table.Length) continue;
                t.step = 0;
                if (++t.state > 5)
                {
                    t.state = 1;
                    t.timer = OriginalAi.TimerFrames(rng.Next(OriginalAi.PopupRestMinUnits, OriginalAi.PopupRestMaxUnits + 1), Fps) / Fps;
                }
                else table = PopupTables[t.state];
            }
            if (t.state != 1)
            {
                int v = table[Mathf.Min(t.step, table.Length - 1)];
                t.bb.fixedFrame = v == OriginalAi.PopupFireValue ? OriginalAi.PopupFireFrame - OriginalAi.PopupFirstFrame : v;
            }
        }

        // ---------- Low bomber (markers 50/53) ----------
        /// <summary>marker_init_m50_m53 (0x4EDF0): at the cell centre, 80–99 units up, heading toward the cab along a straight
        /// (COLLDAT 1: along y, 2: along x) or straight at it elsewhere.</summary>
        public bool SpawnBomber(int x, int y, int cell, int roadClass, bool bombs)
        {
            if (map == null || bomberBank == null) return false;
            Bomber b = null;
            foreach (var q in bombers) if (!q.active) { b = q; break; }
            if (b == null) { b = new Bomber(); b.go = NewBillboard("Low Bomber", out b.bb); bombers.Add(b); }
            b.cell = cell; b.x = x; b.y = y; b.bombs = bombs;
            var floor = Ground(x * DistrictLayout.CellSize + 256, y * DistrictLayout.CellSize + 256);
            b.pos = floor + Vector3.up * QuarantineWorld.Metres(OriginalAi.BomberMinHeight + rng.Next(OriginalAi.BomberHeightSpread));
            var to = rig.cab.position - b.pos; to.y = 0;
            // Engine +y is Unity −z (QuarantineWorld), engine +x is Unity +x.
            b.dir = roadClass == 1 ? new Vector3(0, 0, Mathf.Sign(to.z)) : roadClass == 2 ? new Vector3(Mathf.Sign(to.x), 0, 0) : to.normalized;
            if (b.dir == Vector3.zero) b.dir = Vector3.forward;
            b.life = OriginalAi.TimerFrames(OriginalAi.BomberLifeUnits, Fps) / Fps;
            b.dropTimer = 0;
            b.bb.Init(bomberBank, 0, material);
            b.go.transform.SetPositionAndRotation(b.pos, Quaternion.LookRotation(b.dir));
            b.go.SetActive(true);
            b.active = true;
            BombersSpawned++;
            return true;
        }

        void TickBomber(Bomber b, float dt, bool armed)
        {
            b.life -= dt;
            if (b.life <= 0) { b.active = false; b.go.SetActive(false); return; }
            b.pos += b.dir * QuarantineWorld.Metres(OriginalAi.BomberSpeed * OriginalAi.UnitsPerSecondPerSpeed) * dt;
            b.go.transform.SetPositionAndRotation(b.pos, Quaternion.LookRotation(b.dir));
            b.dropTimer -= dt;
            if (b.dropTimer > 0 || !armed) return;
            b.dropTimer = OriginalAi.TimerFrames(OriginalAi.BomberDropUnits, Fps) / Fps;
            var e = DistrictLayout.UnityToEngine(new NVec3(b.pos.x, b.pos.y, b.pos.z) * QuarantineWorld.EngineUnitsPerMetre);
            var floor = Ground(e.X, e.Y);
            if (!b.bombs)
            {
                DropEnemyMine(floor, traffic != null ? traffic.EnemyDamage(EnemyTables.DroppedMineDamage) : 0);
                BomberMines++;
                return;
            }
            var p = FireEnemy(ShotKind.Bomb, b.pos, Vector3.zero, 0, traffic != null ? traffic.EnemyDamage(OriginalAi.BombDamage) : 0);
            if (p == null) return;
            p.bb.Init(bomberBank, 0, material);
            p.counter = 0; p.vy = 0; p.floorY = floor.y; p.life = float.MaxValue;
            BomberBombs++;
        }

        // ---------- Wrecks (31/32) ----------
        public bool SpawnWreck(int x, int y, int cell, bool burning)
        {
            if (map == null || wreckBank == null) return false;
            Wreck w = null;
            foreach (var q in wrecks) if (!q.active) { w = q; break; }
            if (w == null) { w = new Wreck(); w.go = NewBillboard("Wreck", out w.bb); wrecks.Add(w); }
            w.cell = cell; w.x = x; w.y = y; w.burning = burning; w.sink = 0; w.flicker = 0;
            w.pos = Ground(x * DistrictLayout.CellSize + 128 + rng.Next(256), y * DistrictLayout.CellSize + 128 + rng.Next(256));
            w.life = OriginalAi.TimerFrames(OriginalAi.WreckLifeUnits, Fps) / Fps;
            w.bb.Init(wreckBank, 0, material);
            w.bb.fixedFrame = burning ? 0 : 2;
            w.go.transform.SetPositionAndRotation(w.pos, Quaternion.identity);
            w.go.SetActive(true);
            w.active = true;
            WrecksSpawned++;
            return true;
        }

        void TickWreck(Wreck w, float dt)
        {
            if (w.burning) { w.flicker += dt * Fps; w.bb.fixedFrame = (int)w.flicker & 1; } // toggles every frame
            w.life -= dt;
            if (w.life > 0) return;
            w.sink += Fps * dt; // 1 unit per frame
            if (w.sink > OriginalAi.WreckSinkUnits) { w.active = false; w.go.SetActive(false); return; }
            w.go.transform.position = w.pos - Vector3.up * QuarantineWorld.Metres(w.sink);
        }

        // ---------- Grenade trap (39) and missile post (51/55) ----------
        /// <summary>Marker 39 (0x4D0E8): only on COLLDAT class 1 or a class without bit 2. shortcut: placed at the cell
        /// centre; its own throw values (0x4D184) are not decoded, so it throws like a thug (flat or lob, at the cab).</summary>
        public bool SpawnTrap(int x, int y, int cell, int roadClass)
        {
            if (map == null || !OriginalAi.TrapAllowed(roadClass)) return false;
            var l = TakeLauncher(x, y, cell, false);
            l.pos = Ground(x * DistrictLayout.CellSize + 256, y * DistrictLayout.CellSize + 256);
            l.timer = OriginalAi.TrapFirstFrames / Fps;
            return true;
        }

        /// <summary>Markers 51/55 (0x4DF6C): 80 units up at the cell centre; first missile after 5 frames.</summary>
        public bool SpawnPost(int x, int y, int cell)
        {
            if (map == null) return false;
            var l = TakeLauncher(x, y, cell, true);
            l.pos = Ground(x * DistrictLayout.CellSize + 256, y * DistrictLayout.CellSize + 256) + Vector3.up * QuarantineWorld.Metres(OriginalAi.PostHeight);
            l.timer = OriginalAi.PostFirstUnits / Fps;
            return true;
        }

        Launcher TakeLauncher(int x, int y, int cell, bool post)
        {
            Launcher l = null;
            foreach (var q in launchers) if (!q.active) { l = q; break; }
            if (l == null) { l = new Launcher(); launchers.Add(l); }
            l.active = true; l.post = post; l.x = x; l.y = y; l.cell = cell; l.step = 0;
            return l;
        }

        void TickLauncher(Launcher l, float dt, bool armed)
        {
            var cab = rig.cab;
            l.timer -= dt;
            if (l.timer > 0 || !armed) return;
            if (l.post)
            {
                // 90° (engine +x = Unity +x) when the cab is east of the post, else 270°, plus the sweep (DS:C608).
                var dir = Quaternion.Euler(0, OriginalAi.PostSweep[l.step], 0) * new Vector3(cab.position.x > l.pos.x ? 1 : -1, 0, 0);
                FireEnemy(ShotKind.Homing, l.pos, dir, OriginalAi.PostMissileSpeed, traffic != null ? traffic.EnemyDamage(EnemyTables.MissileDamage) : 0);
                l.step = (l.step + 1) & 7;
                l.timer = OriginalAi.TimerFrames(OriginalAi.PostIntervalUnits, Fps) / Fps;
                PostMissiles++;
                return;
            }
            float fast = Mathf.Abs(cab.speed) * QuarantineWorld.EngineUnitsPerMetre / OriginalAi.UnitsPerSecondPerSpeed;
            var a = DistrictLayout.UnityToEngine(new NVec3(l.pos.x, l.pos.y, l.pos.z) * QuarantineWorld.EngineUnitsPerMetre);
            var c = DistrictLayout.UnityToEngine(new NVec3(cab.position.x, cab.position.y, cab.position.z) * QuarantineWorld.EngineUnitsPerMetre);
            if (!OriginalAi.TrapTriggered((int)a.X, (int)a.Y, (int)c.X, (int)c.Y, fast >= OriginalAi.TrapFastSpeed)) return;
            var (up, counter) = OriginalAi.GrenadeThrow(rng.Next(2) == 1, rng.Next(256), rng.Next(256));
            var to = cab.position - l.pos; to.y = 0;
            ThrowGrenade(l.pos, to, up, counter, traffic != null ? traffic.EnemyDamage(OriginalAi.GrenadeDamage) : 0);
            l.timer = OriginalAi.TimerFrames(OriginalAi.TrapWaitUnits, Fps) / Fps;
            TrapGrenades++;
        }

        void TickMarkerHazards(float dt, int cx, int cy)
        {
            if (rig == null || rig.cab == null) return;
            bool armed = Settings != null && Settings.enemyWeapons;
            foreach (var w in wrecks)
            {
                if (!w.active) continue;
                if (OriginalAi.Retire(w.x - cx, w.y - cy)) { w.active = false; w.go.SetActive(false); continue; }
                TickWreck(w, dt);
            }
            foreach (var l in launchers)
            {
                if (!l.active) continue;
                if (OriginalAi.Retire(l.x - cx, l.y - cy)) { l.active = false; continue; }
                TickLauncher(l, dt, armed);
            }
            foreach (var t in popups)
            {
                if (!t.active) continue;
                if (OriginalAi.Retire(t.x - cx, t.y - cy)) { t.active = false; t.go.SetActive(false); continue; }
                TickPopup(t, dt, armed);
            }
            foreach (var b in bombers)
            {
                if (!b.active) continue;
                CellOf(b.pos, out int bx, out int by);
                if (OriginalAi.Retire(bx - cx, by - cy)) { b.active = false; b.go.SetActive(false); continue; }
                TickBomber(b, dt, armed);
            }
        }

        public void ReleaseMarkerHazards()
        {
            foreach (var t in popups) { t.active = false; t.go.SetActive(false); }
            foreach (var b in bombers) { b.active = false; b.go.SetActive(false); }
            foreach (var l in launchers) l.active = false;
            foreach (var w in wrecks) { w.active = false; w.go.SetActive(false); }
        }
    }
}
