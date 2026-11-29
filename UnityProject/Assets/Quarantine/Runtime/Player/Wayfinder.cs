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

        /// <summary>The bay picked on the map (Campaign.BayType.None = automatic).</summary>
        public Campaign.BayType Picked { get; set; }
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
            if (CampaignState.Active && CampaignDirector.Instance != null)
            {
                var dir = CampaignDirector.Instance;
                bool done = CampaignState.Current.fareGate == 0; // the district's last job is won: head for the exit
                var want = done ? Campaign.BayType.Exit : Picked;
                if (want != Campaign.BayType.None && NearestBay(dir, want, out at)) { label = want == Campaign.BayType.Exit ? Exit : want == Campaign.BayType.Repair ? Repair : Weapon; return true; }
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

        /// <summary>The map's arrow keys with no passenger (select_directional_map_waypoint): cycles automatic → REPAIR → WEAPON.
        /// shortcut: the original picks a bay by direction on the map; here the arrows step through the two shop types.</summary>
        public void CycleBay(int step)
        {
            var order = new[] { Campaign.BayType.None, Campaign.BayType.Repair, Campaign.BayType.Weapons };
            int i = Array.IndexOf(order, Picked);
            Picked = order[((i + step) % order.Length + order.Length) % order.Length];
        }
    }
}
