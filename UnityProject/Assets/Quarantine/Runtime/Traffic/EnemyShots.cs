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
        public enum ShotKind { Bullet, Rocket, Missile, Homing, Grenade, Bomb, SpinnerBomb, Shell }

        public sealed class Shot
        {
            public GameObject go; public DirectionalBillboard bb; public bool active;
            public ShotKind kind; public Vector3 pos, dir; public float speedValue, life, blast = -1; public int points;
            /// <summary>Grenades: upward speed (m/s), the thrower's floor, and the horizontal counter (speed = counter / 2).</summary>
            public float vy, floorY, counter;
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
        public static Shot FireEnemy(ShotKind kind, Vector3 from, Vector3 dir, float speedValue, int damagePoints)
        {
            var h = Instance;
            if (h == null || h.map == null || h.tracerBank == null) return null;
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
            p.blast = -1; p.active = true; p.counter = p.vy = 0;
            p.life = kind == ShotKind.Bullet ? OriginalAi.BulletLifeSeconds : kind == ShotKind.Rocket ? float.MaxValue : OriginalAi.MissileLifeFrames / Fps;
            p.go.transform.SetPositionAndRotation(from - Vector3.up * h.tracerBank.Size.y * 0.5f, Quaternion.LookRotation(p.dir + Vector3.forward * 1e-4f));
            p.go.SetActive(true);
            h.EnemyShots++;
            if (h.gunClip != null && h.source != null) h.source.PlayOneShot(h.gunClip, 0.4f);
            return p;
        }

        /// <summary>A pedestrian's grenade (0x4D2A0): from 15 units above <paramref name="floorPos"/>, horizontally along
        /// <paramref name="dir"/>. <paramref name="up"/> = upward speed in units per frame, <paramref name="counter"/> the
        /// horizontal counter (speed values = counter / 2, dropping 1 per frame).</summary>
        public static void ThrowGrenade(Vector3 floorPos, Vector3 dir, int up, int counter, int damagePoints)
        {
            var p = FireEnemy(ShotKind.Grenade, floorPos + Vector3.up * QuarantineWorld.Metres(OriginalAi.GrenadeStartHeight), dir, counter / 2f, damagePoints);
            if (p == null) return;
            p.counter = counter; p.vy = QuarantineWorld.Metres(up * Fps); p.floorY = floorPos.y; p.life = float.MaxValue;
        }

        /// <summary>A flyer's drop: SpinnerBomb (0x49778: falls at speed value 18, along <paramref name="dir"/> at
        /// <paramref name="speed"/> speed values) or Shell (0x21A38: <paramref name="speed"/> drops 1 per frame, starts 1 unit
        /// per frame upward and falls 1 more each frame up to 8). Flat damage points, not a district word.</summary>
        public static void DropFromFlyer(ShotKind kind, Vector3 from, Vector3 dir, float speed, float floorY, int damagePoints)
        {
            var p = FireEnemy(kind, from, dir, speed, damagePoints);
            if (p == null) return;
            p.counter = speed; p.floorY = floorY; p.life = float.MaxValue;
            p.vy = kind == ShotKind.Shell ? QuarantineWorld.Metres(Fps) : -QuarantineWorld.Metres(OriginalAi.SpinnerBombFallSpeed * OriginalAi.UnitsPerSecondPerSpeed);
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
                if (p.kind >= ShotKind.Grenade) { TickGrenade(p, cab, dt, wrecked); continue; }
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

        /// <summary>Grenade flight: the counter drops 1 per frame (speed = counter / 2), the fall speed grows 1 unit per frame
        /// every 1/12 s up to fps units per frame. It bursts on the floor (no damage found) or on the cab: within 48 units across
        /// and no more than 25 units above the floor.</summary>
        void TickGrenade(Shot p, Vector3 cab, float dt, bool wrecked)
        {
            // Horizontal: grenade counter / 2 (counter −1 per frame); shell counter (−1 per frame); spinner bomb its fixed speed.
            if (p.kind != ShotKind.SpinnerBomb && p.counter > 0) p.counter = Mathf.Max(0, p.counter - Fps * dt);
            float hs = p.kind == ShotKind.Grenade ? p.counter / 2f : p.kind == ShotKind.Bomb ? 0 : p.counter;
            float h = QuarantineWorld.Metres(hs * OriginalAi.UnitsPerSecondPerSpeed) * dt;
            // Grenade: +1 unit per frame every DS:F792 frames (1/12 s, rounded to whole frames), up to fps units per frame.
            // Bomb (0x4F07C): +1 unit per frame every frame, up to speed value 16. Shell: +1 per frame up to 8 units per frame.
            // Spinner bomb: a fixed fall.
            if (p.kind != ShotKind.SpinnerBomb)
            {
                float gravity = p.kind == ShotKind.Grenade ? Fps * Fps / OriginalAi.TimerFrames(1, Fps) : Fps * Fps;
                float cap = p.kind == ShotKind.Bomb ? OriginalAi.BombFallCapSpeed * OriginalAi.UnitsPerSecondPerSpeed
                          : p.kind == ShotKind.Shell ? OriginalAi.BlimpShellFallCap * Fps : Fps * Fps;
                p.vy = Mathf.Max(p.vy - QuarantineWorld.Metres(gravity) * dt, -QuarantineWorld.Metres(cap));
            }
            var next = p.pos + p.dir * h + Vector3.up * (p.vy * dt);
            if (Physics.Raycast(p.pos, next - p.pos, out var hit, (next - p.pos).magnitude, rig.cab.mask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(rig.transform))
                next = hit.point; // shortcut: a wall stops it where it hits; the original's grenade passes walls (no wall test found)
            p.pos = next;
            p.go.transform.position = p.pos - Vector3.up * tracerBank.Size.y * 0.5f;
            float half = QuarantineWorld.Metres(OriginalAi.GrenadeHitHalf);
            float cabFloor = cab.y - rig.cab.tuning.rideHeight;
            if (!wrecked && Mathf.Abs(p.pos.x - cab.x) < half && Mathf.Abs(p.pos.z - cab.z) < half && p.pos.y - cabFloor <= QuarantineWorld.Metres(OriginalAi.GrenadeHitHeight))
            {
                EnemyHits++; EnemyDamagePoints += p.points;
                if (rig.damage != null && p.points > 0) rig.damage.ApplyDamage(p.points * 100f / CabHealthPoints, 0.8f);
                p.pos = cab + rig.cab.Forward * 4f; p.pos.y = cabFloor;
                End(p);
            }
            else if (p.pos.y <= p.floorY) { p.pos.y = p.floorY; End(p); }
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
