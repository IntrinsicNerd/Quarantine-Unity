using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Roadmap B1: the enemy cars' projectiles (docs/TRAFFIC.md "Original weapons", DECOMP_LOG "Vehicle weapons and attack
    /// modes"). Speeds, lives and damage are decoded; see each line for what is our design. Fired by TrafficSystem in the
    /// Original car profile; they run whatever the Hazards setting is.
    /// </summary>
    public sealed partial class HazardSystem
    {
        public enum ShotKind { Bullet, Rocket, Missile, Homing }

        public sealed class Shot
        {
            public GameObject go; public DirectionalBillboard bb; public bool active;
            public ShotKind kind; public Vector3 pos, dir; public float speedValue, life, blast = -1; public int points;
        }

        public readonly List<Shot> shots = new List<Shot>();
        /// <summary>Enemy shots fired, shots that hit the cab, and the damage points they did (tests, debug HUD).</summary>
        public int EnemyShots, EnemyHits, EnemyDamagePoints;

        // OUR DESIGN: the homing missile's turn rate, the hit radius around the cab, and the cab's hop when a rocket or a
        // dropped mine "bounces it up" (the original's numbers for these are not decoded).
        const float HomingTurnDegPerSecond = 90f, HitRadius = 2.5f, BounceSpeed = 6f;

        static float Fps => 20f; // shortcut: per-frame decay at TrafficTuning.originalFrameRate's default; read it if that is ever measured

        /// <summary>Fires an enemy projectile from <paramref name="from"/> along <paramref name="dir"/>. Speed in speed values
        /// (12·v engine units per second); damage in the cab's 400-point scale.</summary>
        public static void FireEnemy(ShotKind kind, Vector3 from, Vector3 dir, float speedValue, int damagePoints)
        {
            var h = Instance;
            if (h == null || h.map == null || h.tracerBank == null) return;
            Shot p = null;
            foreach (var q in h.shots) if (!q.active) { p = q; break; }
            if (p == null)
            {
                var go = new GameObject("Enemy Shot", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(h.transform, false);
                p = new Shot { go = go, bb = go.AddComponent<DirectionalBillboard>() };
                h.shots.Add(p);
            }
            // shortcut: the ETRACERS sprite stands in for rockets and missiles too; use EMISSILE.SPR once its frames are decoded.
            p.bb.Init(h.tracerBank, 0, h.material);
            p.kind = kind; p.pos = from; p.dir = new Vector3(dir.x, 0, dir.z).normalized; p.speedValue = speedValue; p.points = damagePoints;
            p.blast = -1; p.active = true;
            p.life = kind == ShotKind.Bullet ? OriginalAi.BulletLifeSeconds : kind == ShotKind.Rocket ? float.MaxValue : OriginalAi.MissileLifeFrames / Fps;
            p.go.transform.SetPositionAndRotation(from - Vector3.up * h.tracerBank.Size.y * 0.5f, Quaternion.LookRotation(p.dir + Vector3.forward * 1e-4f));
            p.go.SetActive(true);
            h.EnemyShots++;
            if (h.gunClip != null && h.source != null) h.source.PlayOneShot(h.gunClip, 0.4f);
        }

        /// <summary>Drops an enemy mine (rear weapon 5): lies 8.3 s, bounces the cab up for the district's damage word 9.</summary>
        public static void DropEnemyMine(Vector3 floorPos, int damagePoints)
        {
            var h = Instance;
            if (h == null || h.map == null || h.mineBank == null) return;
            Mine oldest = null; int n = 0;
            foreach (var m in h.mines) if (m.active && m.cell < 0 && m.blast < 0) { n++; oldest ??= m; }
            if (n >= DroppedCap) h.Release(oldest);
            var mine = h.TakeMine();
            h.Arm(mine, floorPos);
            mine.life = OriginalAi.DroppedMineSeconds; mine.points = damagePoints; mine.bounce = true;
        }

        void Bounce() { if (rig.cab.verticalSpeed < BounceSpeed) rig.cab.verticalSpeed = BounceSpeed; }

        void TickShots(float dt, bool wrecked)
        {
            var cab = rig.cab.position;
            foreach (var p in shots)
            {
                if (!p.active) continue;
                if (p.blast >= 0)
                {
                    p.blast += dt;
                    int f = Mathf.FloorToInt(p.blast * 15f);
                    if (f >= blastBank.Frames) { p.active = false; p.go.SetActive(false); } else p.bb.fixedFrame = f;
                    continue;
                }
                if (p.kind == ShotKind.Rocket) p.speedValue -= Fps * dt; // loses 1 speed value per frame
                if (p.kind == ShotKind.Homing)
                {
                    var to = cab - p.pos; to.y = 0;
                    if (to.sqrMagnitude > 0.01f) p.dir = Vector3.RotateTowards(p.dir, to.normalized, HomingTurnDegPerSecond * Mathf.Deg2Rad * dt, 0);
                }
                p.life -= dt;
                if (p.life <= 0 || p.speedValue <= 0) { End(p); continue; }
                float step = QuarantineWorld.Metres(p.speedValue * OriginalAi.UnitsPerSecondPerSpeed) * dt;
                var from = p.pos;
                bool wall = Physics.Raycast(from, p.dir, out var hit, step, rig.cab.mask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(rig.transform);
                var to2 = wall ? hit.point : from + p.dir * step;
                // Cab hit: the segment passes within HitRadius of the cab centre, at about its height.
                var ab = to2 - from; float t = Mathf.Clamp01(Vector3.Dot(cab - from, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                var closest = from + ab * t;
                p.pos = to2;
                p.go.transform.position = p.pos - Vector3.up * tracerBank.Size.y * 0.5f;
                if (!wrecked && Mathf.Abs(closest.y - cab.y) < 2.5f && new Vector2(closest.x - cab.x, closest.z - cab.z).sqrMagnitude < HitRadius * HitRadius)
                {
                    EnemyHits++; EnemyDamagePoints += p.points;
                    bool big = p.kind != ShotKind.Bullet;
                    if (rig.damage != null && p.points > 0) rig.damage.ApplyDamage(p.points * 100f / CabHealthPoints, big ? 0.8f : 0.15f);
                    if (p.kind == ShotKind.Rocket) Bounce();
                    if (big) { p.pos = cab + rig.cab.Forward * 4f; p.pos.y = cab.y - rig.cab.tuning.rideHeight; } // blast in view, as Detonate
                    End(p);
                }
                else if (wall) End(p);
            }
        }

        /// <summary>Bullets vanish; rockets and missiles explode (visual and sound only: no area damage is decoded).</summary>
        void End(Shot p)
        {
            if (p.kind == ShotKind.Bullet) { p.active = false; p.go.SetActive(false); return; }
            p.blast = 0;
            p.bb.Init(blastBank, 0, material);
            p.bb.fixedFrame = 0;
            p.go.transform.position = p.pos;
            var clip = blastClips.Length > 0 ? blastClips[rng.Next(blastClips.Length)] : null;
            if (clip != null && source != null) source.PlayOneShot(clip, 0.8f);
        }

        void ReleaseShots() { foreach (var p in shots) { p.active = false; p.go.SetActive(false); } }
    }
}
