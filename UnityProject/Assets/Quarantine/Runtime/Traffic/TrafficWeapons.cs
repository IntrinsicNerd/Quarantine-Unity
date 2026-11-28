using Quarantine.Formats;
using System.Collections.Generic;
using UnityEngine;

namespace Quarantine
{
    /// <summary>How a weapon query treats the targets it finds (WeaponSystem): only report the nearest, damage the nearest,
    /// or damage every target in reach (blasts).</summary>
    public enum HitMode { Probe, Nearest, All }

    /// <summary>
    /// Step 18 (docs/TRAFFIC.md "Weapons (step 18)"): cars and blimps as weapon targets, and hostile drivers firing back.
    /// OUR DESIGN: car and blimp hit points (the decomp puts cars at 10–56 in ENEMY.ENC; which of our sprite types is which
    /// ENEMY.ENC kind is not mapped yet), a destroyed car simply leaves the pool (the normal out-of-view refill respawns
    /// it later), a destroyed blimp comes back after <see cref="BlimpRespawnSeconds"/>.
    /// Hostile fire FROM DECOMP, UNVERIFIED (attack mode 3 "opportunist", DECOMP_LOG "Vehicle weapons and attack modes"):
    /// the zones, the 6.7 s rest, bullet speed/life, missile speed/life and the ENEMY.ENC damage words. Our design: every
    /// hostile car carries a front volley (5 bullets 0.1 s apart, as the decomp branch's B1 port) and a rear missile.
    /// </summary>
    public sealed partial class TrafficSystem
    {
        public const float CarHitPoints = 30f, BlimpHitPoints = 40f, BlimpRespawnSeconds = 60f;
        /// <summary>Vertical reach of a hit: the original's hit tests are flat boxes with a height band (our band).</summary>
        public const float HitBand = 2.5f;
        public int CarsDestroyed { get; private set; }
        public int BlimpsDestroyed { get; private set; }
        /// <summary>Hostile cars' shots (front volley bullets, rear missiles).</summary>
        public int HostileShots { get; private set; }

        // From decomp, unverified: 1 relation step = 32 engine units = 2 m; front-gun zone 6–24 steps deep within 2 laterally,
        // rear-weapon zone 3–18 deep within 4; 80 twelfths (6.7 s) rest after a shot.
        const float Step = 2f, FireRest = 80f / 12f;
        const int VolleyShots = 5; const float VolleyGap = 0.1f; // our design (the volley pattern DS:5B60 is not decoded)

        Vector3 Centre(Car c) => c.pos + Vector3.up * (tuning.hover + tuning.colliderSize.y / 2);

        /// <summary>Tests the horizontal segment a→b, widened by <paramref name="radius"/>, against live cars and blimps.
        /// Returns the segment fraction (0..1) of the nearest one touched, or -1. Nearest/All apply <paramref name="damage"/>
        /// hit points; each target brought to 0 is removed and its centre added to <paramref name="destroyed"/>.</summary>
        public float ShootCars(Vector3 a, Vector3 b, float radius, float damage, HitMode mode, List<Vector3> destroyed)
        {
            float best = -1; Car bestCar = null; Blimp bestBlimp = null;
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (!c.active) continue;
                var p = Centre(c);
                float t = SegmentT(a, b, p, radius + tuning.colliderSize.x / 2, HitBand);
                if (t < 0) continue;
                if (mode == HitMode.All) { DamageCar(c, damage, destroyed); continue; }
                if (best < 0 || t < best) { best = t; bestCar = c; }
            }
            if (blimpBank != null)
                for (int i = 0; i < blimps.Count; i++)
                {
                    var bl = blimps[i];
                    if (bl.dead > 0 || !bl.bb.gameObject.activeSelf) continue;
                    var p = bl.pos + Vector3.up * blimpBank.Size.y / 2;
                    float t = SegmentT(a, b, p, radius + blimpBank.Size.x / 3, blimpBank.Size.y / 2);
                    if (t < 0) continue;
                    if (mode == HitMode.All) { DamageBlimp(bl, damage, destroyed); continue; }
                    if (best < 0 || t < best) { best = t; bestCar = null; bestBlimp = bl; }
                }
            if (mode == HitMode.Nearest)
            {
                if (bestCar != null) DamageCar(bestCar, damage, destroyed);
                else if (bestBlimp != null) DamageBlimp(bestBlimp, damage, destroyed);
            }
            return best;
        }

        /// <summary>Fraction along a→b (horizontal) where p comes within <paramref name="r"/>, or -1; p must also be within
        /// <paramref name="band"/> of the segment's height. a == b is a sphere test (t = 0).</summary>
        public static float SegmentT(Vector3 a, Vector3 b, Vector3 p, float r, float band)
        {
            float abx = b.x - a.x, abz = b.z - a.z, apx = p.x - a.x, apz = p.z - a.z;
            float len = abx * abx + abz * abz, t = len > 1e-8f ? Mathf.Clamp01((apx * abx + apz * abz) / len) : 0;
            float dx = apx - abx * t, dz = apz - abz * t;
            if (dx * dx + dz * dz > r * r) return -1;
            return Mathf.Abs(Mathf.Lerp(a.y, b.y, t) - p.y) <= band ? t : -1;
        }

        void DamageCar(Car c, float damage, List<Vector3> destroyed)
        {
            CarAttacked(c, AggressionHeat.CarAttack); // step 22 heat (no-op unless Reactive)
            c.hp -= damage;
            if (c.hp > 0) return;
            destroyed?.Add(Centre(c));
            Heat.Add(Settings, AggressionHeat.CarWreck, Aggro(c));
            peds?.NoteWreck(Centre(c));
            CarsDestroyed++;
            Release(c, true); // the pool's out-of-view refill brings a new car later (job targets too: destroyed)
        }

        void DamageBlimp(Blimp b, float damage, List<Vector3> destroyed)
        {
            b.hp -= damage;
            if (b.hp > 0) return;
            destroyed?.Add(b.pos + Vector3.up * blimpBank.Size.y / 2);
            BlimpsDestroyed++;
            b.dead = BlimpRespawnSeconds;
            b.bb.gameObject.SetActive(false);
        }

        void ReviveBlimp(Blimp b, float dt)
        {
            b.dead -= dt;
            if (b.dead > 0) return;
            var n = nodePos[edgeFrom[eligible[rng.Next(eligible.Length)]]];
            b.pos = new Vector3(n.x, n.y + Mathf.Lerp(tuning.blimpAltitude.x, tuning.blimpAltitude.y, (float)rng.NextDouble()), n.z);
            b.hp = BlimpHitPoints;
            b.bb.gameObject.SetActive(Settings == null || Settings.traffic);
        }

        /// <summary>A hostile car's guns (step 18; the user asked that hostile cars shoot back). Runs in Original aggression
        /// whatever the player's Weapons setting is; Calm has no hostile cars, so no shots.</summary>
        void HostileFire(Car c, float dt)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null || HazardSystem.Instance == null) return;
            c.fireCool -= dt;
            if (c.burstLeft > 0)
            {
                c.burstTimer -= dt;
                if (c.burstTimer > 0) return;
                c.burstTimer = VolleyGap; c.burstLeft--;
                var dir = Quaternion.Euler(0, Mathf.Lerp(-1, 1, (float)hostileRng.NextDouble()), 0) * c.fwd;
                // Step 26: one enemy projectile system: the stand-in guns fire HazardSystem's decoded bullets (speed 64, ENEMY.ENC word 0).
                HazardSystem.FireEnemy(HazardSystem.ShotKind.Bullet, Muzzle(c, 1), dir, OriginalAi.BulletSpeed, EnemyDamage(EnemyTables.BulletDamage));
                HostileShots++;
                return;
            }
            if (c.fireCool > 0) return;
            var rel = c.pos - cab.position;
            if (Mathf.Abs(rel.y + cab.tuning.rideHeight) > 3f) return;
            var f = cab.Forward;
            float depth = (rel.x * f.x + rel.z * f.z) / Step, lat = Mathf.Abs(rel.x * f.z - rel.z * f.x) / Step;
            float same = Vector3.Dot(c.fwd, f);
            bool front = depth >= 6 && depth <= 24 && lat <= 2 && same < -0.7f      // ahead of the cab, oncoming
                      || depth <= -6 && depth >= -24 && lat <= 2 && same > 0.7f;    // behind the cab, same way
            bool rear = depth >= 3 && depth <= 18 && lat <= 4 && same > 0.7f;       // ahead of the cab, same way
            if (front) { c.burstLeft = VolleyShots; c.burstTimer = 0; }
            else if (rear) { HazardSystem.FireEnemy(HazardSystem.ShotKind.Missile, Muzzle(c, -1), -c.fwd, OriginalAi.MissileSpeed, EnemyDamage(EnemyTables.MissileDamage)); HostileShots++; }
            else return;
            c.fireCool = FireRest;
        }

        /// <summary>The nearest live blimp within 10° of <paramref name="fwd"/> seen from above and 120 m across (WeaponSystem's blimp aim,
        /// our design; further out a lifted missile would just miss what is ahead on the street).</summary>
        public bool BlimpAhead(Vector3 from, Vector3 fwd, out Vector3 aim)
        {
            aim = default;
            float best = float.MaxValue;
            if (blimpBank == null) return false;
            foreach (var b in blimps)
            {
                if (b.dead > 0 || !b.bb.gameObject.activeSelf) continue;
                var p = b.pos + Vector3.up * blimpBank.Size.y / 2;
                var h = new Vector3(p.x - from.x, 0, p.z - from.z);
                if (h.sqrMagnitude < 1 || h.magnitude > 120 || Vector3.Angle(h, new Vector3(fwd.x, 0, fwd.z)) > 10 || h.magnitude >= best) continue;
                best = h.magnitude; aim = p;
            }
            return best < float.MaxValue;
        }

        /// <summary>Live blimps (tests).</summary>
        public int LiveBlimps { get { int n = 0; foreach (var b in blimps) if (b.dead <= 0 && b.bb.gameObject.activeSelf) n++; return n; } }
        /// <summary>Blimp positions (tests aim the cab at one).</summary>
        public Vector3 BlimpPosition(int i) => blimps[i].pos;
        public int BlimpCount => blimps.Count;

        Vector3 Muzzle(Car c, int dir) => Centre(c) + c.fwd * (dir * (carLength / 2 + 1));
    }
}
