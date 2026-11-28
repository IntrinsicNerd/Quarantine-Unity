using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Pedestrian combat in the Original profile (docs/TRAFFIC.md "Pedestrian combat", DECOMP_LOG "pedestrian combat"):
    /// armed thugs (0x1B7EC) shoot or throw grenades at the cab, marker 36 gunners (type 5) fire every 2.5 s, marker 44
    /// grenadiers (type 9) throw when the cab is near, and marker 37/40 droppers drop thugs from above. Projectiles are
    /// HazardSystem's (bullets: damage word 0; grenades: word 7). Gated by GameSettings.enemyWeapons.
    /// </summary>
    public sealed partial class PedestrianSystem
    {
        /// <summary>Bullets and grenades started by pedestrians, and thugs dropped (tests, debug HUD).</summary>
        public int PedShots, PedGrenades, ThugsDropped;

        // shortcut: per-frame sequences run at TrafficTuning.originalFrameRate's default; read it if that is ever measured.
        const float CombatFps = 20f;
        // OUR DESIGN: a dropped thug falls at the grenade's gravity (1 unit per frame each 1/12 s, a whole frame at 20 fps:
        // 25 m/s²); the type-6 fall rate is not decoded.
        static readonly float Gravity = QuarantineWorld.Metres(CombatFps * CombatFps / OriginalAi.TimerFrames(1, CombatFps));

        sealed class Dropper { public bool active, near; public int cell, x, y; public float timer; }
        readonly List<Dropper> droppers = new List<Dropper>();
        public int LiveDroppers { get { int n = 0; foreach (var d in droppers) if (d.active) n++; return n; } }

        bool CombatOn => Profile.originalWindow && Settings != null && Settings.enemyWeapons && HazardSystem.Instance != null && rig != null && rig.cab != null && rig.cab.tuning != null;

        /// <summary>Step 22 Reactive: armed thugs turn on the cab only from this much heat (our design); Fixed = always.</summary>
        const float ThugHeat = 0.3f;
        bool ThugsAngry => !AggressionHeat.Reactive(Settings) || (traffic != null && traffic.Heat.Level(Settings, Profile.id) >= ThugHeat);

        /// <summary>Aggro'd toward the cab (a fighting ped: gunner, grenadier, or a thug that is angry): hitting it is self-defence.</summary>
        bool Aggro(Ped p) => p.seq != 0 || (p.combat != OriginalAi.PedCombat.None && CombatOn && (p.combat != OriginalAi.PedCombat.Thug || ThugsAngry));

        /// <summary>The cab's relation to a point: depth and lateral in relation steps (32 units, + depth = in front of the
        /// cab), and the heading of <paramref name="fwd"/> against the cab's, snapped to 90° (0 same, 2 oncoming).</summary>
        void Relation(Vector3 pos, Vector3 fwd, out float depth, out float lateral, out int heading)
        {
            var cab = rig.cab;
            var rel = pos - cab.position; var f = cab.Forward;
            float step = QuarantineWorld.Metres(OriginalAi.RelationStep);
            depth = (rel.x * f.x + rel.z * f.z) / step; lateral = (rel.x * f.z - rel.z * f.x) / step;
            float a = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, b = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            heading = Mathf.RoundToInt(Mathf.DeltaAngle(a, b) / 90f) & 3;
        }

        /// <summary>One ped's combat this tick. True while it is busy (falling, shooting, throwing), so it does not walk.</summary>
        bool Combat(Ped p, float dt)
        {
            if (p.drop > 0)
            {
                p.dropVel += Gravity * dt;
                p.drop = Mathf.Max(0, p.drop - p.dropVel * dt);
                if (p.drop == 0 && rig != null && rig.cab != null) Face(p, rig.cab.position); // lands facing the cab (type 6 → 8)
                return true;
            }
            if (p.combat == OriginalAi.PedCombat.None || !CombatOn) { p.seq = 0; return false; }
            if (p.seq != 0) { RunSequence(p, dt); return p.seq != 0 || p.combat != OriginalAi.PedCombat.Thug; }
            p.combatTimer -= dt;
            if (p.combatTimer > 0) return false;
            Relation(p.pos, p.fwd, out float depth, out float lateral, out int heading);
            switch (p.combat)
            {
                case OriginalAi.PedCombat.Thug:
                    if (!ThugsAngry) return false;
                    var attack = OriginalAi.ThugDecide(depth, lateral, heading, rng.Next(8));
                    if (attack == OriginalAi.PedAttack.None) return false;
                    bool longRest = attack == OriginalAi.PedAttack.Shoot && depth < 0;
                    p.combatTimer = longRest ? Random(OriginalAi.ThugRestLongMin, OriginalAi.ThugRestLongMax) : Random(OriginalAi.ThugRestShortMin, OriginalAi.ThugRestShortMax);
                    StartSequence(p, attack == OriginalAi.PedAttack.Shoot ? 1 : 2);
                    return true;
                case OriginalAi.PedCombat.Gunner:
                    StartSequence(p, 1);
                    return true;
                default: // grenadier
                    if (!OriginalAi.GrenadierInRange(depth, lateral)) return false;
                    StartSequence(p, 2);
                    return true;
            }
        }

        float Random(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        void StartSequence(Ped p, int seq) { p.seq = seq; p.seqTime = 0; p.seqFrame = 0; }

        void RunSequence(Ped p, float dt)
        {
            p.seqTime += dt;
            if (p.seq == 3) { if (p.seqTime >= OriginalAi.AfterThrowSeconds) p.seq = 0; return; }
            var table = p.seq == 1 ? OriginalAi.ShootSequence : OriginalAi.GrenadeSequence;
            int upTo = Mathf.Min(table.Length, Mathf.FloorToInt(p.seqTime * CombatFps) + 1);
            for (; p.seqFrame < upTo; p.seqFrame++)
            {
                if (p.seq == 1 && table[p.seqFrame] == 1) Shoot(p);
                if (p.seq == 2 && p.seqFrame == OriginalAi.GrenadeReleaseFrame) Throw(p);
            }
            if (p.seqFrame < table.Length) return;
            if (p.seq == 2) { p.seq = 3; p.seqTime = 0; return; }
            p.seq = 0;
            if (p.combat == OriginalAi.PedCombat.Gunner) p.combatTimer = OriginalAi.GunnerRestSeconds;
        }

        /// <summary>0x1D588: a bullet from the ped along the cab's heading + 180° (back down the cab's line; not aimed).</summary>
        void Shoot(Ped p)
        {
            var cab = rig.cab;
            Face(p, cab.position);
            HazardSystem.FireEnemy(HazardSystem.ShotKind.Bullet, p.pos + Vector3.up * 1f, -cab.Forward, OriginalAi.BulletSpeed,
                traffic != null ? traffic.EnemyDamage(EnemyTables.BulletDamage) : 0);
            PedShots++;
        }

        /// <summary>0x1F040 frame 4: a grenade aimed at the cab, flat or lobbed (half each).</summary>
        void Throw(Ped p)
        {
            var cab = rig.cab;
            Face(p, cab.position);
            var (up, counter) = OriginalAi.GrenadeThrow(rng.Next(2) == 1, rng.Next(256), rng.Next(256));
            var dir = cab.position - p.pos; dir.y = 0;
            HazardSystem.ThrowGrenade(p.pos, dir, up, counter, traffic != null ? traffic.EnemyDamage(OriginalAi.GrenadeDamage) : 0);
            PedGrenades++;
        }

        void Face(Ped p, Vector3 target)
        {
            var d = target - p.pos; d.y = 0;
            if (d.sqrMagnitude > 1e-4f) p.fwd = d.normalized;
        }

        // ---------- Droppers (markers 37/40) ----------
        /// <summary>Marker 40 drops a thug every 30 frames; marker 37 every 15–30 frames while the cab is within 17 steps.</summary>
        public bool AddDropper(int x, int y, bool near)
        {
            if (!Profile.originalWindow || x < 0 || y < 0 || x >= cellMap.Width || y >= cellMap.Height) return false;
            Dropper d = null;
            foreach (var q in droppers) if (!q.active) { d = q; break; }
            if (d == null) { d = new Dropper(); droppers.Add(d); }
            d.active = true; d.near = near; d.x = x; d.y = y; d.cell = x + y * cellMap.Width; d.timer = 0;
            return true;
        }

        void TickDroppers(float dt)
        {
            if (droppers.Count == 0) return;
            int cx = CellOfPos(traffic != null ? traffic.CabOrCamera() : CameraPos(), out int cy);
            foreach (var d in droppers)
            {
                if (!d.active) continue;
                if (OriginalAi.Retire(d.x - cx, d.y - cy)) { d.active = false; continue; }
                if (!CombatOn) continue;
                d.timer -= dt;
                if (d.timer > 0) continue;
                if (d.near)
                {
                    d.timer = rng.Next(OriginalAi.Dropper37MinFrames, OriginalAi.Dropper37MaxFrames + 1) / CombatFps;
                    // Within 17 relation steps of the cell, on both axes (shortcut: measured in whole cells).
                    float cells = OriginalAi.Dropper37Range * OriginalAi.RelationStep / DistrictLayout.CellSize;
                    if (Mathf.Abs(d.x - cx) > cells || Mathf.Abs(d.y - cy) > cells) continue;
                }
                else d.timer = OriginalAi.Dropper40Frames / CombatFps;
                var ped = SpawnInCell(d.x, d.y, OriginalAi.MarkerActor.ArmedThug, -1);
                if (ped == null) continue;
                ped.drop = QuarantineWorld.Metres(OriginalAi.DropHeight); ped.dropVel = 0;
                Place(ped, 1);
                ThugsDropped++;
            }
        }

        void ClearDroppers() { foreach (var d in droppers) d.active = false; }
    }
}
