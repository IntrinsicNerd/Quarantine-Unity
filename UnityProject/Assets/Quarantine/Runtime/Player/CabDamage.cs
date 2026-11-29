using System;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Cab integrity. <see cref="GameSettings.crashDamage"/> Original (default): the decoded rule (resolve_player_wall_contact 0x260C8,
    /// vehicle_hits_cab 0x14A6C; DECOMP_LOG "follow-up 1–5"): a head-on wall hit (travel within 45° of the wall normal) above velocity 48
    /// (6 m/s; 8 velocity units per m/s) costs velocity >> 7 points of 400, a glancing one nothing; cars cost points only on a side
    /// hit (<see cref="TrafficSystem.CabCarDamage"/>). Ours (step 13's design): every
    /// <see cref="HovercabController.Impact"/> with a closing speed (speed × cos of the angle to the contact normal) over
    /// <see cref="deadzone"/> costs 100 · ((closing − deadzone) / (fullSpeed − deadzone))^exponent percent, times
    /// <see cref="GameSettings.damageMultiplier"/> (0 = invulnerable). A scrape along a wall has almost no closing speed, so
    /// it costs nothing. At 0 the cab is wrecked: EXPLO.SPR plays just ahead of the nose (the cab is the camera), input stops,
    /// and after <see cref="wreckDelay"/> the cab respawns at the district Spawn with 100% (Free Roam). In a campaign
    /// <see cref="CampaignDirector"/> clears <see cref="respawnOnWreck"/>: the cab stays wrecked and the game-over screen shows (step 28).
    /// </summary>
    public sealed class CabDamage : MonoBehaviour
    {
        public PlayerRig rig;
        [Range(0, 100)] public float Integrity = 100;
        [Tooltip("Closing speed (m/s) below which a hit does nothing (scrapes, parking bumps). Our design.")]
        public float deadzone = 5f;
        [Tooltip("Closing speed (m/s) whose hit would take 100% at multiplier 1. Our design: a head-on hit at the 68 m/s top speed takes ~85%.")]
        public float fullSpeed = 75f;
        public float exponent = 1.5f;
        public float wreckDelay = 2f;
        [Tooltip("Respawn at the Spawn after a wreck (Free Roam). Off: stay wrecked (campaign game over, step 28).")]
        public bool respawnOnWreck = true;

        /// <summary>Impact strength 0..1 (independent of the damage multiplier, so feedback stays when invulnerable).</summary>
        public event Action<float> Hit;
        public event Action Wrecked;
        public bool IsWrecked => wreckTimer > 0;
        /// <summary>Camera shake amount 0..1, decaying (PlayerRig reads it when GameSettings.screenShake).</summary>
        public float Shake { get; private set; }
        public int Wrecks { get; private set; }

        HovercabController cab;
        TrafficSystem traffic;
        float wreckTimer, wreckAge;
        DirectionalBillboard blast;

        void OnEnable() => Bind();
        void OnDisable() { if (cab != null) cab.Impact -= OnImpact; }
        void OnDestroy() { if (blast != null) { Destroy(blast.Bank.Texture); Destroy(blast.gameObject); } }

        /// <summary>Subscribes to the cab (OnEnable does it in play mode; edit-mode batch tests call it).</summary>
        public void Bind()
        {
            if (cab == null) cab = GetComponent<HovercabController>();
            if (rig == null) rig = GetComponentInParent<PlayerRig>();
            cab.Impact -= OnImpact;
            cab.Impact += OnImpact;
        }

        /// <summary>Damage in percent for a closing speed at multiplier 1.</summary>
        public float Loss(float closing) => closing <= deadzone ? 0 : 100f * Mathf.Pow((closing - deadzone) / (fullSpeed - deadzone), exponent);

        void OnImpact(Collider other, Vector3 normal, Vector3 relativeVelocity)
        {
            if (IsWrecked) return;
            float closing = -Vector3.Dot(relativeVelocity, normal);
            if (rig != null && rig.Settings != null && rig.Settings.crashDamage == Rules.Original)
            {
                if (traffic == null && rig != null) traffic = rig.GetComponent<TrafficSystem>();
                float strength = Mathf.Clamp01(closing / 68f);
                if (traffic != null && traffic.CabCarDamage(other, cab.Forward, out int carPoints))
                {
                    if (carPoints > 0) ApplyDamage(carPoints * 100f / HazardSystem.CabHealthPoints, strength);
                    return;
                }
                float v = relativeVelocity.magnitude;
                if (v <= 0 || closing / v <= 0.7071f) return; // glancing: within 45° of the wall face
                int wallPoints = (int)(v * 8) >> 7;              // nothing at or below velocity 48 either: 48 >> 7 = 0
                if (wallPoints > 0) ApplyDamage(wallPoints * 100f / HazardSystem.CabHealthPoints, strength);
                return;
            }
            if (closing <= deadzone) return;
            ApplyDamage(Loss(closing), Mathf.Clamp01((closing - deadzone) / (fullSpeed - deadzone)));
        }

        /// <summary>Takes <paramref name="percent"/> (at multiplier 1) with a hit of <paramref name="strength"/> 0..1 (shake, sound).
        /// Impacts use it; so do mines and gun hits (step 15, HazardSystem).</summary>
        public void ApplyDamage(float percent, float strength)
        {
            if (IsWrecked) return;
            Shake = Mathf.Max(Shake, strength);
            percent = Armour(percent);
            float mult = rig != null && rig.Settings != null ? rig.Settings.damageMultiplier : 1f;
            Integrity = Mathf.Clamp(Integrity - percent * mult, 0, 100);
            Hit?.Invoke(strength);
            if (Integrity <= 0) Wreck();
        }

        /// <summary>The original's damage routine 0x31F88 (DECOMP_LOG "follow-up 1"): while the armour's points (repair shop row 2,
        /// <c>repairStock[2]</c>) last they take the hit, and the integrity only loses points >> shift, the shift per armour type from the
        /// table at DS:8C34 (0, 1, 2, 3: steel halves, titanium quarters, plastisteel eighths). Points are of 400. Verified (follow-up 2
        /// ▸ 9): the armour loses the hit's full points; the blow that wears it through is still shifted (the excess isn't carried);
        /// after that the integrity takes every hit in full. Campaign only.</summary>
        public static float Armour(float percent)
        {
            if (!CampaignState.Active || percent <= 0) return percent;
            var st = CampaignState.Current;
            if (st.repairStock[2] <= 0 || st.armourType <= 0) return percent;
            float points = percent * HazardSystem.CabHealthPoints / 100f;
            int shift = st.armourType < ArmourShift.Length ? ArmourShift[st.armourType] : 0;
            st.repairStock[2] = Mathf.Max(0, st.repairStock[2] - Mathf.CeilToInt(points));
            if (st.repairStock[2] == 0) st.armourType = 0; // worn through
            return points / (1 << shift) * 100f / HazardSystem.CabHealthPoints;
        }

        /// <summary>DS:8C34 per armour type, read from the player's SKIPIT.EXE (0, 1, 2, 3); this default until then.</summary>
        public static int[] ArmourShift = { 0, 1, 2, 3 };

        /// <summary>Reads DS:8C34 (file 0x7D600 + 0x8C34) from the player's EXE.</summary>
        public static void LoadArmourTable(GameData g)
        {
            try
            {
                if (g == null || !g.Has("SKIPIT.EXE")) return;
                var b = System.IO.File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
                int o = 0x7D600 + 0x8C34;
                var r = new int[4];
                for (int i = 0; i < 4; i++) r[i] = Mathf.Clamp((short)(b[o + 2 * i] | b[o + 2 * i + 1] << 8), 0, 8);
                ArmourShift = r;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: armour table not read (" + e.Message + ")"); }
        }

        void Wreck(bool blast = true)
        {
            Wrecks++;
            wreckTimer = wreckDelay; wreckAge = 0;
            cab.speed = 0; cab.shove = Vector3.zero;
            if (blast) ShowBlast();
            Wrecked?.Invoke();
        }

        /// <summary>The original (<c>update_player_vertical_motion</c> 0x316C0, DECOMP_LOG "follow-up 2 ▸ 3", Verified): when the cab
        /// settles on its floor (not hopping) in a COLLDAT class 16 cell (the Park's lake and river, the Wharf's channel) it starts to
        /// sink, 2 engine units per frame with no way out (the drift stops; driving goes on), and once it is 50 units under, the run
        /// ends with the case-file screens (FOLDERF5, FOLDERF6) without the screen cracks. Bridges and piers are road cells.</summary>
        public bool Drowned { get; private set; }
        public int Drownings { get; private set; }
        public bool Sinking { get; private set; }
        public const float SinkUnitsPerFrame = 2, SinkDepthUnits = 50;

        void CheckWater(float dt)
        {
            if (IsWrecked || rig == null || rig.Settings == null || !rig.Settings.drowning || rig.mode != PlayerRig.Mode.Cab) return;
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            if (traffic == null) return;
            if (!Sinking)
            {
                if (cab.Airborne || cab.hopState != 0 || traffic.CellClass(cab.position) != TrafficSystem.WaterClass) return;
                Sinking = true; cab.slip = 0;
            }
            // raw frames at the original's frame rate (DECOMP_LOG "Timing")
            cab.sinkOffset += SinkUnitsPerFrame * traffic.tuning.originalFrameRate * dt / QuarantineWorld.EngineUnitsPerMetre;
            if (cab.sinkOffset < SinkDepthUnits / QuarantineWorld.EngineUnitsPerMetre) return;
            Drowned = true; Drownings++;
            Integrity = 0;
            Wreck(false);
        }

        void Update() => Step(Time.deltaTime);

        /// <summary>Advances shake decay, the blast animation and the respawn timer (Update; batch tests call it directly).</summary>
        public void Step(float dt)
        {
            Shake = Mathf.MoveTowards(Shake, 0, 2.5f * dt);
            CheckWater(dt);
            if (!IsWrecked) return;
            wreckAge += dt;
            if (blast != null && blast.gameObject.activeSelf)
            {
                int f = Mathf.FloorToInt(wreckAge * 15f); // 15 fps, once (our design)
                if (f >= blast.Bank.Frames) blast.gameObject.SetActive(false);
                else { blast.fixedFrame = f; if (rig != null && rig.cam != null) blast.Face(rig.cam.transform.position); }
            }
            if (!respawnOnWreck) return; // campaign: stays wrecked under the game-over screen
            wreckTimer -= dt;
            if (wreckTimer > 0) return;
            wreckTimer = 0;
            if (blast != null) blast.gameObject.SetActive(false);
            if (rig != null) rig.Respawn();
            Integrity = 100; Drowned = Sinking = false; cab.sinkOffset = 0;
        }

        void ShowBlast()
        {
            try
            {
                if (blast == null)
                {
                    var traffic = rig != null ? rig.GetComponent<TrafficSystem>() : null;
                    var root = FindAnyObjectByType<DistrictRoot>();
                    if (traffic == null || traffic.VehicleMaterial == null || root == null) return; // no sprite material: sound only
                    var g = QuarantinePaths.Open();
                    var bank = VehicleSprites.Build("EXPLO", g.GetSprite("EXPLO.SPR").Frames, new[] { 1 } /* teal ramp = no recolour */,
                        g.GetPalette(Textures.Districts[root.districtIndex]), QuarantineWorld.Metres(traffic.tuning.unitsPerPixel));
                    var go = new GameObject("Wreck Blast", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                    blast = go.AddComponent<DirectionalBillboard>();
                    blast.Init(bank, 0, traffic.VehicleMaterial);
                }
                // The cab is the camera, so the blast goes a few metres ahead of the nose, on the floor.
                blast.transform.SetPositionAndRotation(cab.position + cab.Forward * 4f - Vector3.up * cab.tuning.rideHeight, Quaternion.identity);
                blast.fixedFrame = 0;
                blast.gameObject.SetActive(true);
                if (rig != null && rig.cam != null) blast.Face(rig.cam.transform.position);
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: no wreck blast sprite (" + e.Message + ")"); }
        }
    }
}
