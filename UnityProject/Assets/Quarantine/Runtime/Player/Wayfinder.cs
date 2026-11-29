using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// The dash wayfinder's target and label (draw_cockpit_wayfinder 0x2E4E0; DECOMP_LOG follow-up 2 ▸ 7):
    /// a fare's destination (DROP OFF) or a job's target / destination (its job label); with no passenger the bay picked on the map
    /// (REPAIR / WEAPON), EXIT once the district's jobs are done, else a waiting fare (PICK UP). T moves a destroy-targets job's
    /// wayfinder to the next live target (0x2FE20). Labels are the EXE's DS:7114 strings, read at run time.
    /// Our design: the label per job kind (by name), PICK UP = the nearest waiting fare (the original takes the last one updated).
    /// </summary>
    public sealed class Wayfinder : MonoBehaviour
    {
        public PlayerRig rig;
        public static Wayfinder Instance { get; private set; }

        public const int ForHire = 0, Repair = 1, Weapon = 2, PickUp = 3, Exit = 4, GangJob = 5, HitCar = 6, Package = 7, BombJob = 8,
            DropOff = 9, FlyBoss = 10, MadMob = 11, Zombies = 12, Toilets = 13, Football = 14, ZooMob = 15;
        public static string[] Labels { get; private set; } =
            { "FOR HIRE", " REPAIR ", " WEAPON ", "PICK  UP", "  EXIT  ", "GANG JOB", "HIT CAR ", "PACKAGE ", "BOMB JOB", "DROP OFF", "FLY BOSS", "MAD MOB!", "ZOMBIES!", "TOILETS!", "FOOTBALL", "ZOO MOB!" };

        /// <summary>The bay picked on the map (Campaign.BayType.None = automatic) and where it is.</summary>
        public Campaign.BayType Picked { get; set; }
        public Vector3 PickedAt { get; private set; }
        public int TargetIndex { get; private set; }

        FareSystem fares;
        TrafficSystem traffic;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Reads DS:7114's 16 label strings from the player's EXE.</summary>
        public static void LoadLabels(GameData g)
        {
            try
            {
                if (g == null || !g.Has("SKIPIT.EXE")) return;
                var b = System.IO.File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
                const int Data = 0x7D600;
                var r = new string[16];
                for (int i = 0; i < 16; i++)
                {
                    int p = BitConverter.ToInt32(b, Data + 0x7114 + 4 * i), end = Array.IndexOf(b, (byte)0, Data + p);
                    r[i] = System.Text.Encoding.ASCII.GetString(b, Data + p, Math.Min(8, end - Data - p));
                }
                Labels = r;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine wayfinder labels: " + e.Message); }
        }

        /// <summary>Job kind → label, as the EXE writes DS:7156 for each kind (see below).</summary>
        public static int JobLabel(int kind) => kind switch
        {
            // Who writes DS:7156 (DECOMP_LOG "follow-up 3 ▸ 5"): start_special_job (1 HIT CAR, 5 BOMB JOB, 7 and 11 PACKAGE),
            // show_city_map (3 GANG JOB, ordinary fares DROP OFF) and the job spawners (8 FLY BOSS, 10 FOOTBALL, 12 ZOMBIES!,
            // 13 ZOO MOB!; 9 TOILETS! and 6 MAD MOB! are Likely: their values sit in registers set earlier).
            1 => HitCar, 3 => GangJob, 5 => BombJob, 7 => Package, 8 => FlyBoss, 9 => Toilets, 6 => MadMob, 10 => Football,
            11 => Package, 12 => Zombies, 13 => ZooMob, _ => DropOff,
        };

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.tKey.wasPressedThisFrame && rig != null && !rig.MenuOpen && Time.timeScale > 0) NextTarget();
        }

        /// <summary>T: the next live target of a destroy-targets job (state 1 in the original).</summary>
        public void NextTarget()
        {
            var js = JobSystem.Instance;
            if (js == null || !js.Active || !JobSystem.TargetJob(js.Job.Kind)) return;
            TargetIndex++;
        }

        /// <summary>Where the wayfinder points and its label (index into <see cref="Labels"/>); false = nothing (FOR HIRE).</summary>
        public bool Resolve(out Vector3 at, out int label)
        {
            at = default; label = ForHire;
            if (rig == null) return false;
            if (fares == null) fares = rig.GetComponent<FareSystem>();
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            if (fares != null && fares.Riding)
            {
                var js = JobSystem.Instance;
                if (fares.ActiveJob != null && js != null && js.Active)
                {
                    label = JobLabel(fares.ActiveJob.Kind);
                    at = fares.Destination;
                    if (JobSystem.TargetJob(fares.ActiveJob.Kind) && traffic != null)
                    {
                        var live = new List<Vector3>();
                        foreach (var c in traffic.cars) if (c.active && c.jobTarget) live.Add(c.pos);
                        if (live.Count > 0) at = live[((TargetIndex % live.Count) + live.Count) % live.Count];
                    }
                    return true;
                }
                at = fares.Destination; label = DropOff;
                return true;
            }
            if (CampaignState.Active && Director != null)
            {
                var dir = Director;
                bool done = CampaignState.Current.fareGate == 0; // the district's last job is won: head for the exit
                if (Picked != Campaign.BayType.None) { at = PickedAt; label = LabelOf(Picked); return true; }
                if (done && NearestBay(dir, Campaign.BayType.Exit, out at)) { label = Exit; return true; }
            }
            if (fares != null && fares.NearestPickup(out at)) { label = PickUp; return true; }
            return false;
        }

        bool NearestBay(CampaignDirector dir, Campaign.BayType type, out Vector3 at)
        {
            at = default; float best = float.MaxValue; bool found = false;
            for (int i = 0; dir.FindBayFace(type, i, out var c, out var n); i++)
            {
                var d = c - rig.cab.position; d.y = 0;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; at = c + n * 4f; found = true; }
            }
            return found;
        }

        CampaignDirector Director => CampaignDirector.Instance != null ? CampaignDirector.Instance : rig != null ? rig.GetComponent<CampaignDirector>() : null;

        static int LabelOf(Campaign.BayType t) => t == Campaign.BayType.Exit ? Exit : t == Campaign.BayType.Repair ? Repair : Weapon;

        /// <summary>The map's arrow keys with no passenger (select_directional_map_waypoint 0x517D4, follow-up 3 ▸ 5, Verified): from the
        /// current pick (or the cab), the nearest bay of any kind (repair, weapons, exit) whose bearing on the map lies in the arrow's
        /// 90° sector: right 315–45°, down 45–135°, left 135–225°, up 225–315° (map y runs down). <paramref name="arrow"/>: x right, y up.</summary>
        public bool PickToward(Vector2Int arrow)
        {
            var dir = Director;
            if (dir == null || rig == null || rig.cab == null) return false;
            var from = Picked != Campaign.BayType.None ? PickedAt : rig.cab.position;
            float want = arrow.x > 0 ? 0 : arrow.x < 0 ? 180 : arrow.y > 0 ? 270 : 90;
            float best = float.MaxValue; bool found = false;
            foreach (var type in new[] { Campaign.BayType.Repair, Campaign.BayType.Weapons, Campaign.BayType.Exit })
                for (int i = 0; dir.FindBayFace(type, i, out var c, out var n); i++)
                {
                    var at = c + n * 4f;
                    var d = at - from; d.y = 0;
                    if (d.sqrMagnitude < 1f) continue; // the current pick
                    float a = Mathf.Repeat(Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg, 360f); // map: +x right, +y down = Unity −z
                    if (Mathf.Abs(Mathf.DeltaAngle(a, want)) >= 45f || d.sqrMagnitude >= best) continue;
                    best = d.sqrMagnitude; Picked = type; PickedAt = at; found = true;
                }
            return found;
        }
    }
}
