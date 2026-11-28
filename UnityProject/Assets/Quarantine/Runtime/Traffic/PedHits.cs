using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 14: the cab hitting pedestrians (docs/TRAFFIC.md "Hits (step 14)"). No colliders: each tick every live ped is
    /// tested against the cab's swept footprint (a capsule from last tick's position to this one), inside the ped loop that
    /// already runs. Slow = shoved along its walkway and cowers; faster = a corpse (death frames 18–21); very fast = gibs
    /// (77–82) or the PEDH4 body explosion. Corpses and splats are pooled (cap 30) and fade after GameSettings.corpseSeconds.
    /// Cars never sense corpses (they are not in the ped grid). Thresholds and timings are our design.
    /// </summary>
    public sealed partial class PedestrianSystem
    {
        // Our design (prompt 14): speeds in m/s of the cab's motion.
        public const float ShoveSpeed = 8f, GibSpeed = 20f, CrowdFleeRadius = 20f; // 8 m/s ~ 29 km/h: raised from 3 after playtest (slow bumps were nearly impossible)
        const float MaxHitSpeed = 120f;    // the cab tops out near 68 m/s; more is a teleport
        /// <summary>The original's gib speed: velocity 181 (8 per m/s) in 0x1DCD4 (DECOMP_LOG "follow-up 1–5").</summary>
        public const float OriginalGibSpeed = 181f / 8f;
        bool OriginalRule => Settings == null || Settings.pedHitRule == Rules.Original;
        const float MinShoveSpeed = 0.5f;  // a parked cab doesn't shove peds walking into it
        const float PedRadius = 0.35f, PedHeight = 1.7f, ShoveDistance = 0.6f, StumbleSeconds = 0.6f;
        const float FallFps = 8f, GibFps = 12f, FadeSeconds = 1f;
        public const int CorpseCap = 30;

        public enum Kind { Fall, Gibs, Explode, Reduced }

        public sealed class Corpse
        {
            public GameObject go, splat;
            public DirectionalBillboard bb;
            public bool active;
            public Kind kind;
            public float t0, size;
            public Vector3 pos;
        }

        public readonly List<Corpse> corpses = new List<Corpse>();
        public int Killed { get; private set; }
        public int Shoved { get; private set; }
        public int Corpses { get { int n = 0; foreach (var c in corpses) if (c.active) n++; return n; } }
        /// <summary>Where the last ped died (QuarantineAudio screams there).</summary>
        public Vector3 LastKillPos { get; private set; }

        SpriteBank explosion;
        Mesh[] splatMeshes;
        Material splatMaterial;

        void BuildGore(GameData g, Palette pal, float mpp)
        {
            explosion = PedSprites.BuildExplosion(g, pal, mpp);
            // Our design: the splat is a dark red blob in two of the district palette's own colours (no new art), an
            // irregular vertex-coloured fan drawn with the debug-lines shader just above the floor.
            Color32 dark = Nearest(pal, 40, 0, 0), mid = Nearest(pal, 80, 4, 4);
            var r = new System.Random(5);
            splatMeshes = new Mesh[3];
            for (int m = 0; m < splatMeshes.Length; m++)
            {
                const int n = 14;
                var v = new Vector3[n + 1]; var c = new Color32[n + 1]; var tri = new int[n * 3];
                v[0] = Vector3.zero; c[0] = dark;
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2 / n, rad = 0.5f * (0.55f + 0.45f * (float)r.NextDouble());
                    v[i + 1] = new Vector3(Mathf.Sin(a) * rad, 0, Mathf.Cos(a) * rad);
                    c[i + 1] = i % 3 == 0 ? dark : mid;
                    tri[i * 3] = 0; tri[i * 3 + 1] = i + 1; tri[i * 3 + 2] = (i + 1) % n + 1;
                }
                splatMeshes[m] = new Mesh { name = "Splat " + m, hideFlags = HideFlags.DontSave, vertices = v, colors32 = c, triangles = tri };
            }
            splatMaterial = new Material(tuning.lineShader != null ? tuning.lineShader : Shader.Find("Quarantine/DebugLines"))
                { name = "Splats", hideFlags = HideFlags.DontSave, renderQueue = 2460 }; // after the floor and sprites, before the cockpit
        }

        static Color32 Nearest(Palette pal, int r, int g, int b)
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 1; i < Palette.Count; i++)
            {
                int dr = pal.R(i) - r, dg = pal.G(i) - g, db = pal.B(i) - b, d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = i; }
            }
            return new Color32(pal.R(best), pal.G(best), pal.B(best), 255);
        }

        void DestroyGore()
        {
            if (explosion != null) Destroy(explosion.Texture);
            if (splatMeshes != null) foreach (var m in splatMeshes) Destroy(m);
            if (splatMaterial != null) Destroy(splatMaterial);
        }

        /// <summary>Tests one live ped against the cab's swept footprint; shoves or kills it. True = killed (released).</summary>
        bool TryHit(Ped p, Vector3 from, Vector3 to, float v)
        {
            if (v < MinShoveSpeed) return false;
            var ct = rig.cab.tuning;
            float foot = to.y - ct.rideHeight; // the floor under the cab
            if (foot + ct.bodyClearance > p.pos.y + PedHeight || foot + ct.bodySize.y < p.pos.y) return false; // over or under
            // Shortcut: the box body as a capsule (radius = half width) swept along the move; corners are rounded off.
            var f = rig.cab.Forward;
            float hx = ct.bodySize.x * 0.5f, reach = Mathf.Max(0, ct.bodySize.z * 0.5f - hx), rad = hx + PedRadius;
            if (DistSqXZ(p.pos, from - f * reach, to + f * reach) > rad * rad) return false;
            bool orig = OriginalRule;
            if (!orig && v < ShoveSpeed) { if (p.state != State.Stumble) Shove(p, to); return false; }
            Kill(p, v);
            if (orig) rig.cab.speed *= 0.5f; // the original halves the cab's speed on every pedestrian hit
            return true;
        }

        static float DistSqXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            float abx = b.x - a.x, abz = b.z - a.z, apx = p.x - a.x, apz = p.z - a.z;
            float len = abx * abx + abz * abz, t = len > 1e-8f ? Mathf.Clamp01((apx * abx + apz * abz) / len) : 0;
            float dx = apx - abx * t, dz = apz - abz * t;
            return dx * dx + dz * dz;
        }

        /// <summary>Slow hit: pushed along its walkway away from the cab (stays on the graph, so never into a wall), cowers,
        /// then walks on.</summary>
        void Shove(Ped p, Vector3 cab)
        {
            Shoved++;
            var dir = nodePos[p.to] - nodePos[p.from];
            float sign = dir.x * (p.pos.x - cab.x) + dir.z * (p.pos.z - cab.z) >= 0 ? 1 : -1;
            p.s = Mathf.Clamp(p.s + sign * ShoveDistance, 0, edgeLen[p.edge]);
            p.state = State.Stumble; p.timer = StumbleSeconds; p.pending = -1;
            UpdatePos(p);
        }

        void Kill(Ped p, float v)
        {
            Killed++;
            if (p.jobTarget) JobKills++; // step 27
            if (traffic != null) traffic.Heat.Add(Settings, AggressionHeat.PedKill, Aggro(p)); // step 22 (no-op unless Reactive)
            LastKillPos = p.pos;
            bool full = Settings == null || Settings.gore == Gore.Full;
            var c = NextCorpse();
            c.kind = !full ? Kind.Reduced : v < (OriginalRule ? OriginalGibSpeed : GibSpeed) ? Kind.Fall : explosion != null && rng.NextDouble() < 0.5 ? Kind.Explode : Kind.Gibs;
            c.pos = p.pos; c.t0 = clock; c.active = true;
            c.go.SetActive(true);
            c.go.transform.SetPositionAndRotation(p.pos, Quaternion.identity); // front-only frames: no facing
            c.bb.scale = 1;
            if (c.kind == Kind.Explode) c.bb.Init(explosion, 0, material);
            else c.bb.Init(p.bb.Bank, p.bb.Colour, material);
            c.bb.fixedFrame = CorpseFrame(c, 0);
            c.size = 1.1f + 0.6f * (float)rng.NextDouble();
            c.splat.SetActive(full);
            c.splat.GetComponent<MeshFilter>().sharedMesh = splatMeshes[rng.Next(splatMeshes.Length)];
            c.splat.transform.SetPositionAndRotation(p.pos + Vector3.up * 0.05f, Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0));
            c.splat.transform.localScale = Vector3.one * c.size;
            Release(p);
            // The crowd within 20 m runs (the cab flee code), however slow the cab.
            float r2 = CrowdFleeRadius * CrowdFleeRadius;
            for (int i = 0; i < peds.Count; i++)
            {
                var q = peds[i];
                if (!q.active) continue;
                var d = q.pos - c.pos;
                if (Mathf.Abs(d.y) < 6 && d.x * d.x + d.z * d.z < r2) StartFlee(q, c.pos);
            }
            NoteWreck(c.pos);
        }

        /// <summary>Step 18: weapon hits. Any hit kills (our design); a blast (missile, plasma, flame, mine) gibs or explodes
        /// the ped, a bullet drops it (the step 14 fall). Same segment test and return value as TrafficSystem.ShootCars.</summary>
        public float ShootPeds(Vector3 a, Vector3 b, float radius, bool blast, HitMode mode)
        {
            float best = -1; Ped bestPed = null;
            for (int i = 0; i < peds.Count; i++)
            {
                var p = peds[i];
                if (!p.active) continue;
                float t = TrafficSystem.SegmentT(a, b, p.pos + Vector3.up * (PedHeight / 2), radius + PedRadius, TrafficSystem.HitBand);
                if (t < 0) continue;
                if (mode == HitMode.All) { Kill(p, blast ? MaxHitSpeed : ShoveSpeed + 1); continue; }
                if (best < 0 || t < best) { best = t; bestPed = p; }
            }
            if (mode == HitMode.Nearest && bestPed != null) Kill(bestPed, blast ? MaxHitSpeed : ShoveSpeed + 1);
            return best;
        }

        /// <summary>The frame for a corpse <paramref name="age"/> seconds old; -1 = nothing left to show (gibs flew apart).</summary>
        public int CorpseFrame(Corpse c, float age)
        {
            switch (c.kind)
            {
                case Kind.Fall: return PedSprites.Death + Mathf.Min(PedSprites.DeathFrames - 1, (int)(age * FallFps));
                case Kind.Gibs: { int i = (int)(age * GibFps); return i < PedSprites.GibFrames ? PedSprites.Gib + i : -1; }
                case Kind.Explode: { int i = (int)(age * GibFps); return i < explosion.Frames ? i : -1; }
                default: return PedSprites.Corpse;
            }
        }

        Corpse NextCorpse()
        {
            Corpse oldest = null;
            foreach (var c in corpses)
            {
                if (!c.active) return c;
                if (oldest == null || c.t0 < oldest.t0) oldest = c;
            }
            if (corpses.Count >= CorpseCap) { Hide(oldest); return oldest; } // cap: recycle the oldest
            var go = new GameObject("Corpse " + corpses.Count, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            var splat = new GameObject("Splat", typeof(MeshFilter), typeof(MeshRenderer));
            splat.transform.SetParent(transform, false);
            var mr = splat.GetComponent<MeshRenderer>();
            mr.sharedMaterial = splatMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            var nc = new Corpse { go = go, splat = splat, bb = go.AddComponent<DirectionalBillboard>() };
            corpses.Add(nc);
            return nc;
        }

        void Hide(Corpse c)
        {
            c.active = false;
            c.go.SetActive(false);
            c.splat.SetActive(false);
        }

        void ClearCorpses() { foreach (var c in corpses) Hide(c); }

        void TickCorpses()
        {
            float life = Settings?.corpseSeconds ?? 60f;
            foreach (var c in corpses)
            {
                if (!c.active) continue;
                float age = clock - c.t0;
                if (age > life) { Hide(c); continue; }
                int frame = CorpseFrame(c, age);
                if (frame < 0) { if (c.go.activeSelf) c.go.SetActive(false); }
                else c.bb.fixedFrame = frame;
                // Our design: "fade" = shrink into the floor over the last second (the sprite shaders are alpha-cut).
                float k = Mathf.Clamp01((life - age) / FadeSeconds);
                if (k < 1)
                {
                    if (c.go.activeSelf) { c.bb.scale = k; c.bb.Init(c.bb.Bank, c.bb.Colour, material); }
                    c.splat.transform.localScale = Vector3.one * (c.size * k);
                }
            }
        }

        void FaceCorpses(Vector3 cameraPos)
        {
            foreach (var c in corpses) if (c.active && c.go.activeSelf) c.bb.Face(cameraPos);
        }
    }
}
