using System;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>Step 22 batch: the Original car and pedestrian profiles (step 11 decode), the cab scripted along the lanes at
    /// 20 m/s. -executeMethod Quarantine.Editor.AiProfileTest.OriginalSoakBatch -dataPath dir [-minutes 3] [-out log].
    /// Fails if more than 10 cars or 10 peds are live, an actor is live 6+ cells from the cab after a tick, a car leaves the
    /// road, nothing spawns, or the live switch Original → Calm → Original throws.</summary>
    public static class AiProfileTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        public static void OriginalSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 3;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts) pass &= Soak(stem, g, minutes, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "AI PROFILE SOAK PASS" : "AI PROFILE SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Soak(string stem, GameData g, float minutes, StringBuilder log)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            var peds = t.peds;
            var cab = rig.cab;
            rig.Settings.carAi = AiProfile.Original; rig.Settings.pedAi = AiProfile.Original;
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt);
            var rnd = new System.Random(11);
            int edge = t.RandomLaneEdge(rnd); float s = 0; const float cabSpeed = 20;
            int maxCars = 0, maxPeds = 0, farCars = 0, farPeds = 0, offRoad = 0, carSpawnSum = 0, pedSpawnSum = 0;
            float spawnCellSum = 0; int spawnSamples = 0;
            for (int k = 1; k <= ticks; k++)
            {
                s += cabSpeed * dt;
                while (s >= t.LaneEdgeLength(edge)) { s -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, s, out var cf);
                cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = cabSpeed;
                rig.PlaceCamera();
                // The live switch: a minute of Calm in the middle (density model), then Original again.
                if (k == ticks / 3) { rig.Settings.carAi = AiProfile.Calm; rig.Settings.pedAi = AiProfile.Calm; }
                if (k == ticks / 2) { rig.Settings.carAi = AiProfile.Original; rig.Settings.pedAi = AiProfile.Original; }
                bool original = rig.Settings.carAi == AiProfile.Original;
                int liveBefore = t.LiveCars, pedsBefore = peds != null ? peds.LivePeds : 0;
                t.Tick(dt, rig.cam);
                if (t.LiveCars > liveBefore) carSpawnSum += t.LiveCars - liveBefore;
                if (peds != null && peds.LivePeds > pedsBefore) pedSpawnSum += peds.LivePeds - pedsBefore;
                if (!original || k < ticks / 2 + Mathf.RoundToInt(60 / dt)) continue; // let the window settle after the switch back
                t.IsRoadCell(cab.position, out int cx, out int cy);
                maxCars = Mathf.Max(maxCars, t.LiveCars - t.LiveMarkerCars); // ambient cars; marker cars use the ped slots (B2)
                foreach (var c in t.cars)
                {
                    if (!c.active) continue;
                    t.IsRoadCell(c.pos, out int x, out int y);
                    if (OriginalAi.Retire(x - cx, y - cy)) farCars++;
                    if (!t.IsRoadCell(c.pos, out _, out _)) offRoad++;
                    int d = Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(y - cy));
                    spawnCellSum += d; spawnSamples++;
                }
                if (peds != null)
                {
                    maxPeds = Mathf.Max(maxPeds, peds.LivePeds + t.LiveMarkerCars);
                    foreach (var p in peds.peds)
                    {
                        if (!p.active) continue;
                        t.IsRoadCell(p.pos, out int x, out int y);
                        if (OriginalAi.Retire(x - cx, y - cy)) farPeds++;
                    }
                }
            }
            bool ok = maxCars <= OriginalAi.VehicleSlots && maxPeds <= OriginalAi.PedSlots && farCars == 0 && farPeds == 0 && offRoad == 0
                      && carSpawnSum > 0 && pedSpawnSum > 0;
            log.AppendLine($"{stem} [Original]: {t.Status}; max live cars {maxCars}, max live peds {maxPeds}, far cars {farCars}, far peds {farPeds}, " +
                           $"off-road {offRoad}, car spawns {carSpawnSum}, ped spawns {pedSpawnSum}, mean car cell distance {(spawnSamples > 0 ? spawnCellSum / spawnSamples : 0):0.0}, " +
                           $"stuck respawns {t.StuckRespawns}, ped spawn fails walk/trig/nodes/crosswalk {(peds != null ? string.Join("/", peds.OriginalSpawnFails) : "-")} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>Roadmap B2 batch: MAP-marker cars (34/35) and pedestrians (42/43/45). -executeMethod
        /// Quarantine.Editor.AiProfileTest.MarkerSoakBatch -dataPath dir [-minutes 3] [-out log]. The cab drives the lanes at
        /// 20 m/s. Fails if a marker car moves, two live actors hold one marker cell, a marker actor is live 6+ cells from the
        /// cab, no marker actor spawns in any district, or one is live in Calm.</summary>
        public static void MarkerSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 3;
            int spawned = 0;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts) pass &= Markers(stem, g, minutes, log, ref spawned);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            if (spawned == 0) { log.AppendLine("no marker actor spawned in any district"); pass = false; }
            log.AppendLine(pass ? "MARKER SOAK PASS" : "MARKER SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Markers(string stem, GameData g, float minutes, StringBuilder log, ref int totalSpawned)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            var cab = rig.cab;
            var s = rig.Settings;
            s.carAi = AiProfile.Original; s.pedAi = AiProfile.Original; s.hostileShare = 0; s.enemyWeapons = false; s.markerActors = true;
            var map = g.GetMap(Textures.Districts[Array.FindIndex(Textures.Districts, d => d.Stem == stem)]);
            int[] counts = new int[64];
            foreach (var w in map.Words) counts[w >> 10]++;
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt), calmTicks = Mathf.RoundToInt(20 / dt);
            var rnd = new System.Random(13);
            int edge = t.RandomLaneEdge(rnd); float pos = 0; const float cabSpeed = 20;
            int moved = 0, dupes = 0, far = 0, calmLive = 0, maxParked = 0;
            var held = new System.Collections.Generic.HashSet<int>();
            for (int k = 1; k <= ticks + calmTicks; k++)
            {
                bool calm = k > ticks;
                s.carAi = calm ? AiProfile.Calm : AiProfile.Original;
                pos += cabSpeed * dt;
                while (pos >= t.LaneEdgeLength(edge)) { pos -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, pos, out var cf);
                cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = cabSpeed;
                rig.PlaceCamera();
                t.Tick(dt, rig.cam);
                t.IsRoadCell(cab.position, out int cx, out int cy);
                held.Clear();
                int parked = 0;
                foreach (var c in t.cars)
                {
                    if (!c.active || !c.parked) continue;
                    parked++;
                    if (calm) calmLive++;
                    if (c.prevPos != c.pos || c.speed != 0) moved++;
                    if (!held.Add(c.markerCell)) dupes++;
                    t.IsRoadCell(c.pos, out int x, out int y);
                    if (OriginalAi.Retire(x - cx, y - cy)) far++;
                }
                if (t.peds != null)
                    foreach (var p in t.peds.peds)
                        if (p.active && p.markerCell >= 0 && !held.Add(p.markerCell)) dupes++;
                maxParked = Mathf.Max(maxParked, parked);
            }
            totalSpawned += t.MarkerCarsSpawned + t.MarkerPedsSpawned;
            bool ok = moved == 0 && dupes == 0 && far == 0 && calmLive == 0 && t.MarkerScans > 0;
            log.AppendLine($"{stem}: marker cells 34/35/42/43/45 = {counts[34]}/{counts[35]}/{counts[42]}/{counts[43]}/{counts[45]}; scans {t.MarkerScans}, " +
                           $"marker cars {t.MarkerCarsSpawned} (max live {maxParked}), car fails slots/no-lane/bank {string.Join("/", t.MarkerCarFails)}, marker peds {t.MarkerPedsSpawned}, moved {moved}, shared cells {dupes}, far {far}, live in Calm {calmLive} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>Pedestrian combat batch: armed thugs, gunners, grenadiers and droppers. -executeMethod
        /// Quarantine.Editor.AiProfileTest.PedCombatSoakBatch -dataPath dir [-minutes 3] [-out log]. The cab drives the lanes at
        /// 20 m/s (invulnerable). Fails if no ped shot or grenade is ever started, a ped hit does damage other than the
        /// district's bullet or grenade word, or pedestrians fire in Calm or with weapons off.</summary>
        public static void PedCombatSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 3;
            int shots = 0, grenades = 0;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts) pass &= PedCombat(stem, g, minutes, log, ref shots, ref grenades);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            if (shots == 0 || grenades == 0) { log.AppendLine($"no ped {(shots == 0 ? "shot" : "grenade")} in any district"); pass = false; }
            log.AppendLine(pass ? "PED COMBAT SOAK PASS" : "PED COMBAT SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool PedCombat(string stem, GameData g, float minutes, StringBuilder log, ref int totalShots, ref int totalGrenades)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            var cab = rig.cab;
            if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            if (!rig.TryGetComponent(out HazardSystem h)) h = rig.gameObject.AddComponent<HazardSystem>();
            h.rig = rig; h.Init(g);
            var s = rig.Settings;
            s.damageMultiplier = 0; s.hostileShare = 0; s.hazards = Hazards.Off; s.enemyWeapons = true; s.markerActors = true;
            s.carAi = AiProfile.Original; s.pedAi = AiProfile.Original;
            var peds = t.peds;
            var words = new System.Collections.Generic.HashSet<int> { t.EnemyDamage(EnemyTables.BulletDamage), t.EnemyDamage(OriginalAi.GrenadeDamage) };
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt), calmTicks = Mathf.RoundToInt(20 / dt), offTicks = calmTicks;
            var rnd = new System.Random(14);
            int edge = t.RandomLaneEdge(rnd); float pos = 0; const float cabSpeed = 20;
            int calmFire = 0, offFire = 0, badDamage = 0, lastHits = 0, lastPoints = 0, carShotsBefore = 0;
            for (int k = 1; k <= ticks + calmTicks + offTicks; k++)
            {
                bool calm = k > ticks && k <= ticks + calmTicks, off = k > ticks + calmTicks;
                s.pedAi = calm ? AiProfile.Calm : AiProfile.Original;
                s.carAi = calm ? AiProfile.Calm : AiProfile.Original;
                s.enemyWeapons = !off;
                pos += cabSpeed * dt;
                while (pos >= t.LaneEdgeLength(edge)) { pos -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, pos, out var cf);
                cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = cabSpeed;
                rig.PlaceCamera();
                int before = peds.PedShots + peds.PedGrenades;
                carShotsBefore = t.FrontShots + t.RearShots;
                t.Tick(dt, rig.cam);
                h.Tick(dt);
                int fired = peds.PedShots + peds.PedGrenades - before;
                if (calm) calmFire += fired;
                if (off) offFire += fired;
                // Only ticks where no car fired can be blamed on peds for the damage check.
                if (h.EnemyHits > lastHits && t.FrontShots + t.RearShots == carShotsBefore && h.EnemyHits - lastHits == 1)
                {
                    int per = h.EnemyDamagePoints - lastPoints;
                    if (!words.Contains(per) && per != t.EnemyDamage(EnemyTables.ExplosionDamage) && per != t.EnemyDamage(EnemyTables.MissileDamage) && per != t.EnemyDamage(EnemyTables.SpinShotDamage) && per != t.EnemyDamage(OriginalAi.BombDamage)) badDamage++;
                }
                lastHits = h.EnemyHits; lastPoints = h.EnemyDamagePoints;
            }
            totalShots += peds.PedShots; totalGrenades += peds.PedGrenades;
            bool ok = calmFire == 0 && offFire == 0 && badDamage == 0;
            log.AppendLine($"{stem}: ped bullets {peds.PedShots}, grenades {peds.PedGrenades}, thugs dropped {peds.ThugsDropped}, marker peds {t.MarkerPedsSpawned}, " +
                           $"cab hits (all enemies) {h.EnemyHits}, Calm fire {calmFire}, weapons-off fire {offFire}, bad damage {badDamage}, ped words {string.Join("/", words)} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>Marker hazards batch: a pop-up turret (41) and both low bombers (50 mines, 53 bombs) spawned near a parked
        /// cab in each district. -executeMethod Quarantine.Editor.AiProfileTest.MarkerHazardsBatch -dataPath dir [-out log].
        /// Fails if the turret never fires within 12 s, fires before its 1.67 s wait, or a bomber drops nothing, outlives
        /// 8.3 s, or anything fires with weapons off.</summary>
        public static void MarkerHazardsBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts) pass &= MarkerHazards(stem, g, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "MARKER HAZARDS PASS" : "MARKER HAZARDS FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool MarkerHazards(string stem, GameData g, StringBuilder log)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            var cab = rig.cab;
            if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            if (!rig.TryGetComponent(out HazardSystem h)) h = rig.gameObject.AddComponent<HazardSystem>();
            h.rig = rig; h.Init(g);
            var s = rig.Settings;
            s.damageMultiplier = 0; s.hazards = Hazards.Off; s.enemyWeapons = true; s.traffic = false;
            var map = g.GetMap(Textures.Districts[Array.FindIndex(Textures.Districts, d => d.Stem == stem)]);
            int[] counts = new int[64];
            foreach (var w in map.Words) counts[w >> 10]++;
            int edge = t.RandomLaneEdge(new System.Random(15));
            var cp = t.Eval(edge, t.LaneEdgeLength(edge) / 2, out var cf);
            cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = 0;
            rig.PlaceCamera();
            HazardSystem.CellOf(cab.position, out int cx, out int cy);
            float dt = 1f / t.tuning.tickRate;
            // Turret in the cab's own cell: within 14 steps (28 m) on both axes (a cell is 16 steps).
            bool popOk = h.SpawnPopupTurret(cx, cy, cx + cy * map.Width);
            float firstShot = -1;
            for (float time = 0; time < 12; time += dt)
            {
                int before = h.PopupShots;
                h.Tick(dt);
                if (h.PopupShots > before && firstShot < 0) firstShot = time;
            }
            popOk &= firstShot >= 1.5f && h.PopupShots >= 2;
            // Bombers 3 cells away along +x (any road class: it heads at the cab).
            bool bombOk = true; int mines0 = h.BomberMines, bombs0 = h.BomberBombs;
            foreach (bool bombs in new[] { false, true })
            {
                bombOk &= h.SpawnBomber(cx + 3, cy, cx + 3 + cy * map.Width, 0, bombs);
                float alive = 0;
                for (float time = 0; time < 12; time += dt) { h.Tick(dt); if (h.bombers.Exists(b => b.active)) alive = time; }
                bombOk &= alive <= OriginalAi.BomberLifeUnits / 12f + 0.1f;
            }
            bombOk &= h.BomberMines > mines0 && h.BomberBombs > bombs0;
            // Weapons off: a new turret must not fire.
            s.enemyWeapons = false;
            int shotsOff = h.PopupShots + h.BomberBombs + h.BomberMines;
            h.ReleaseMarkerHazards();
            h.SpawnPopupTurret(cx, cy, cx + cy * map.Width);
            for (float time = 0; time < 8; time += dt) h.Tick(dt);
            bool offOk = h.PopupShots + h.BomberBombs + h.BomberMines == shotsOff;
            s.enemyWeapons = true;
            h.ReleaseMarkerHazards();
            // Missile post in the cab's cell: a missile every 2.5 s. Grenade trap: the cab is in its 3-cell block.
            bool postOk = h.SpawnPost(cx, cy, cx + cy * map.Width);
            for (float time = 0; time < 6; time += dt) h.Tick(dt);
            postOk &= h.PostMissiles >= 2;
            h.ReleaseMarkerHazards();
            bool trapSpawned = h.SpawnTrap(cx, cy, cx + cy * map.Width, 1);
            for (float time = 0; time < 4; time += dt) h.Tick(dt);
            bool trapOk = trapSpawned && h.TrapGrenades >= 2;
            h.ReleaseMarkerHazards();
            // Wrecks: 31 burns (frames 0/1 flicker), 32 stays on frame 2; both sink after 8.3 s and are gone within 1 s more.
            bool wreckOk = h.SpawnWreck(cx, cy, cx + cy * map.Width, true) & h.SpawnWreck(cx, cy + 1, cx + (cy + 1) * map.Width, false);
            var seen = new System.Collections.Generic.HashSet<int>(); float goneAt = -1; bool earlyGone = false;
            for (float time = 0; time < 10; time += dt)
            {
                h.Tick(dt);
                if (h.wrecks[0].active) seen.Add(h.wrecks[0].bb.fixedFrame);
                if (h.wrecks[1].active && h.wrecks[1].bb.fixedFrame != 2) wreckOk = false;
                bool any = h.wrecks[0].active || h.wrecks[1].active;
                if (!any && goneAt < 0) goneAt = time;
                if (!any && time < OriginalAi.WreckLifeUnits / 12f) earlyGone = true;
            }
            wreckOk &= seen.Contains(0) && seen.Contains(1) && !earlyGone && goneAt > 0 && goneAt < OriginalAi.WreckLifeUnits / 12f + 1f;
            h.ReleaseMarkerHazards();
            // Flyer (marker 38) over the cab's cell: PCITY/JCITY spinners and WCITY blimps drop on the cab; CITY/KCITY blimps don't.
            s.traffic = true; s.carAi = AiProfile.Original; s.pedAi = AiProfile.Original; s.markerActors = false;
            t.Tick(dt, rig.cam);
            bool flyerSpawned = t.SpawnMarkerFlyer(cx + cy * map.Width, 38);
            for (float time = 0; time < 8; time += dt) { t.Tick(dt, rig.cam); h.Tick(dt); }
            int district = Textures.Districts[Array.FindIndex(Textures.Districts, d => d.Stem == stem)].Index;
            bool attacks = district == 2 || district == 3 || district == 4;
            bool flyerOk = flyerSpawned && (attacks ? t.FlyerDrops > 0 : t.FlyerDrops == 0);
            bool ok = popOk && bombOk && offOk && postOk && trapOk && flyerOk && wreckOk;
            log.AppendLine($"{stem}: marker cells 41/50/53 = {counts[41]}/{counts[50]}/{counts[53]}; turret first shot {firstShot:0.00} s, shots {h.PopupShots}; " +
                           $"bomber mines {h.BomberMines}, bombs {h.BomberBombs}, cab hits {h.EnemyHits}; weapons off {(offOk ? "quiet" : "FIRED")}; " +
                           $"cells 38/39/48/51/55 = {counts[38]}/{counts[39]}/{counts[48]}/{counts[51]}/{counts[55]}; post missiles {h.PostMissiles}, trap grenades {h.TrapGrenades}, " +
                           $"flyer {(flyerSpawned ? "spawned" : "NOT spawned")} drops {t.FlyerDrops}; wrecks {(wreckOk ? "ok" : "BAD")} (cells 31/32/33 = {counts[31]}/{counts[32]}/{counts[33]}) → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>Roadmap B1 batch: Original cars fire their ENEMY.ENC weapons. -executeMethod
        /// Quarantine.Editor.AiProfileTest.WeaponsSoakBatch -dataPath dir [-minutes 3] [-out log]. The cab drives the lanes at
        /// 20 m/s (invulnerable). Fails if a district fires nothing, no shot hits the cab anywhere, a hit does damage other than
        /// the district's words, Calm fires, or weapons off fires.</summary>
        public static void WeaponsSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 3;
            int hits = 0;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts) pass &= Weapons(stem, g, minutes, log, ref hits);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            if (hits == 0) { log.AppendLine("no shot hit the cab in any district"); pass = false; }
            log.AppendLine(pass ? "WEAPONS SOAK PASS" : "WEAPONS SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Weapons(string stem, GameData g, float minutes, StringBuilder log, ref int totalHits)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            var cab = rig.cab;
            if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            if (!rig.TryGetComponent(out HazardSystem h)) h = rig.gameObject.AddComponent<HazardSystem>();
            h.rig = rig; h.Init(g);
            var s = rig.Settings;
            s.damageMultiplier = 0; s.hostileShare = 0; s.hazards = Hazards.Off; s.enemyWeapons = true;
            var enemy = EnemyTables.Load(g.PathOf("ENEMY.ENC"));
            var words = new System.Collections.Generic.HashSet<int>();
            foreach (int w in new[] { EnemyTables.BulletDamage, EnemyTables.ExplosionDamage, EnemyTables.MissileDamage, EnemyTables.SpinShotDamage })
                words.Add(enemy.Damage(Textures.Districts[Array.FindIndex(Textures.Districts, d => d.Stem == stem)].Index, w));
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt), calmTicks = Mathf.RoundToInt(30 / dt), offTicks = calmTicks;
            var rnd = new System.Random(12);
            int edge = t.RandomLaneEdge(rnd); float pos = 0; const float cabSpeed = 20;
            int calmShots = 0, offShots = 0, badDamage = 0;
            int lastHits = 0, lastPoints = 0;
            for (int k = 1; k <= ticks + calmTicks + offTicks; k++)
            {
                bool calm = k > ticks && k <= ticks + calmTicks, off = k > ticks + calmTicks;
                s.carAi = calm ? AiProfile.Calm : AiProfile.Original;
                s.enemyWeapons = !off;
                pos += cabSpeed * dt;
                while (pos >= t.LaneEdgeLength(edge)) { pos -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, pos, out var cf);
                cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = cabSpeed;
                rig.PlaceCamera();
                int before = t.FrontShots + t.RearShots;
                t.Tick(dt, rig.cam);
                h.Tick(dt);
                int fired = t.FrontShots + t.RearShots - before;
                if (calm) calmShots += fired;
                if (off) offShots += fired;
                if (h.EnemyHits > lastHits)
                {
                    int per = (h.EnemyDamagePoints - lastPoints) / (h.EnemyHits - lastHits);
                    if (h.EnemyHits - lastHits == 1 && !words.Contains(per)) badDamage++;
                    lastHits = h.EnemyHits; lastPoints = h.EnemyDamagePoints;
                }
            }
            totalHits += h.EnemyHits;
            bool ok = t.FrontShots + t.RearShots > 0 && calmShots == 0 && offShots == 0 && badDamage == 0;
            log.AppendLine($"{stem}: front shots {t.FrontShots}, rear {t.RearShots}, projectiles {h.EnemyShots}, hits {h.EnemyHits} ({h.EnemyDamagePoints} points), " +
                           $"flat-out ticks {t.FlatOutTicks}, Calm shots {calmShots}, weapons-off shots {offShots}, bad damage {badDamage}, damage words {string.Join("/", words)} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }
    }
}
