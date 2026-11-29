using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// Step 27 special jobs (the story missions): a job is a special fare = a FARE%d.ENC dialogue (A/B) + a MISSIL%d.IMG record + a
    /// fixed state machine per kind (docs/DECOMP_LOG.md "mission scripting"). <see cref="FareSystem"/> offers one as the next
    /// passenger when the cooldown is below 0; this component runs it: the per-kind setup, the 1 Hz job clock, the win and fail
    /// rules, E (drop) for bomb and box-drop runs, and the HUD job message. Winning pays the record's pay and advances the job
    /// index; failing sets bit 7 so the B text is offered next time. The district's last job stops fares and gives its password.
    /// </summary>
    public sealed class JobSystem : MonoBehaviour
    {
        public PlayerRig rig;
        public static JobSystem Instance { get; private set; }

        public bool Active { get; private set; }
        public SpecialJob Job { get; private set; }
        public MissilRecord Record { get; private set; }
        public bool UseB { get; private set; }
        public int District { get; private set; }
        /// <summary>Seconds left on the job clock (minutes:seconds, ticked once per second).</summary>
        public int ClockLeft { get; private set; }
        public int Spawned { get; private set; }
        public int Drops { get; private set; }
        public enum Result { None, Won, Failed }
        public Result LastResult { get; private set; }
        public string LastReason { get; private set; } = "";

        static readonly Dictionary<int, (List<SpecialJob> Jobs, List<MissilRecord> Recs)> data = new Dictionary<int, (List<SpecialJob>, List<MissilRecord>)>();
        float clockAcc, dropTimer;
        int killsAtStart;
        InputAction drop;
        TrafficSystem traffic;
        readonly System.Random rng = new System.Random();

        CampaignState State => CampaignState.Current;
        public int Kills => traffic != null && traffic.peds != null ? traffic.peds.JobKills - killsAtStart : 0;
        /// <summary>Kinds whose win is a kill count (6 decoded; 10, 12, 13 our stand-in, see Begin).</summary>
        public static bool KillJob(int kind) => kind == 6 || kind == 10 || kind == 12 || kind == 13;
        public static bool TargetJob(int kind) => kind == 1 || kind == 3 || kind == 8 || kind == 9;
        public static bool DropJob(int kind) => kind == 5 || kind == 11;

        void Awake() => Instance = this;
        void OnEnable() { drop = new InputAction("Drop", binding: "<Keyboard>/e"); drop.AddBinding("<Gamepad>/dpad/left"); drop.Enable(); }
        void OnDisable() { drop?.Dispose(); drop = null; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public static bool Load(GameData g, int district, out List<SpecialJob> jobs, out List<MissilRecord> recs)
        {
            jobs = null; recs = null;
            if (district < 0 || district >= Campaign.Districts) return false;
            if (!data.TryGetValue(district, out var d))
            {
                try { d = (SpecialJob.Load(g, district), MissilFile.Load(g, district)); data[district] = d; }
                catch (Exception e) { Debug.LogWarning($"Quarantine: special jobs for district {district} unavailable ({e.Message})."); return false; }
            }
            jobs = d.Jobs; recs = d.Recs;
            return true;
        }

        /// <summary>The district's next job (the progress byte's index; bit 7 = its B text), or false when all are done.</summary>
        public bool NextJob(GameData g, int district, out SpecialJob job, out MissilRecord rec, out bool useB)
        {
            job = null; rec = null; useB = false;
            if (!CampaignState.Active || !Load(g, district, out var jobs, out var recs)) return false;
            int p = State.jobProgress[district], i = JobRules.Index(p);
            if (i >= jobs.Count) return false;
            job = jobs[i]; useB = JobRules.UseB(p);
            if (job.Record >= recs.Count) return false;
            rec = recs[job.Record];
            return true;
        }

        // ---------- Start ----------
        /// <summary>start_special_job 0x45B9C: the job clock and the kind's setup.</summary>

        public void Begin(int district, SpecialJob job, MissilRecord rec, bool useB)
        {
            if (traffic == null && rig != null) traffic = rig.GetComponent<TrafficSystem>();
            Active = true; Job = job; Record = rec; UseB = useB; District = district;
            ClockLeft = JobRules.ClockSeconds(job.Kind); clockAcc = 0;
            Spawned = 0; Drops = 0; dropTimer = 0; LastResult = Result.None; LastReason = "";
            killsAtStart = traffic != null && traffic.peds != null ? traffic.peds.JobKills : 0;
            if (traffic == null) return;
            var centre = CellCentre(rec.BoxCentre.X, rec.BoxCentre.Y);
            traffic.SetJobBox(rec.X0, rec.X1, rec.Y0, rec.Y1);
            switch (job.Kind)
            {
                case 1: // one target vehicle from the first actor line, at the destination
                    if (rec.Actors.Count > 0) SpawnActor(rec.Actors[0], centre);
                    break;
                case 3: // every target vehicle of the record at its own cell
                    foreach (var a in rec.Actors) SpawnActor(a, CellCentre(a[0] + 0.5f, a[1] + 0.5f));
                    break;
                case 8: // the rival hover-boarder (type 11, job_spawn_hoverboy_rival, behaviour 0x13614: DECOMP_LOG follow-up 3 ▸ 3).
                    // Look: the record's first actor line's vehicle (else ENEMY.ENC kind 0). It flies (TrafficSystem.HoverboyTick). Hit points: DS:1314C = the record's
                    // value after the count (Values[7]; PCITY 350, JCITY 250; DECOMP_LOG follow-up 4), else 20.
                    { var a = rec.Actors.Count > 0 ? rec.Actors[0] : null; if (traffic.SpawnHoverboy(centre, a != null ? a[2] : 0, a != null ? a[3] : 0, rec.Values.Length > 7 ? rec.Values[7] : 20) != null) Spawned++; }
                    break;
                case 9: // DUMP A LUMP: 15 objects, 1 hp, at the fixed grid (DS:C6C2). shortcut: drawn as parked kind-0 vehicles.
                    foreach (var (x, y) in JobRules.LumpPositions())
                        if (traffic.SpawnJobTarget(Ground(QuarantineWorld.Position(new System.Numerics.Vector3(x, y, 0))), 0, 0, 0, 1, drives: false) != null) Spawned++;
                    break;
            }
            startHp = traffic.JobTargetHp;
            int msg = CountMessage(job.Kind);
            if (msg > 0) Ticker.Show(msg, CountLeft()); // the job's spawner shows its count with 0x2FBBC; it stays (follow-up 2 ▸ 4)
        }

        float startHp;

        /// <summary>The ticker count a job kind keeps on screen (0x2FBBC from its spawner, 0x2FD88 each frame): BOSS STRENGTH for the
        /// one-target kinds 1 and 8, TOILETS LEFT for DUMP A LUMP (9), ENEMIES LEFT for the other counting kinds; 0 = none.</summary>
        public static int CountMessage(int kind) => kind == 1 || kind == 8 ? Ticker.BossStrength : kind == 9 ? Ticker.ToiletsLeft
            : kind == 3 || KillJob(kind) ? Ticker.EnemiesLeft : 0;

        /// <summary>The number in the count message: the boss's hit points in percent, or what is left to destroy.</summary>
        int CountLeft()
        {
            if (Job.Kind == 1 || Job.Kind == 8) return startHp > 0 ? Mathf.CeilToInt(traffic.JobTargetHp * 100f / startHp) : 0;
            return KillJob(Job.Kind) ? Mathf.Max(0, JobRules.KillQuota(Job.Kind) - Kills) : traffic.JobTargetsAlive;
        }

        void SpawnActor(int[] a, Vector3 at)
        {
            // Actor line: x, y, ENEMY.ENC kind, variant/flag, heading (degrees), front gun, rear weapon, hit points, cruise.
            float yaw = DistrictLayout.HeadingToUnityYaw(a[4] * 16); // 5760 heading units per turn
            if (traffic.SpawnJobTarget(at, yaw, a[2], a[3], a[7], frontGun: a[5], rearWeapon: a[6]) != null) Spawned++;
        }

        Vector3 CellCentre(float cx, float cy) =>
            Ground(QuarantineWorld.Position(new System.Numerics.Vector3(cx * DistrictLayout.CellSize, cy * DistrictLayout.CellSize, 0)));

        static Vector3 Ground(Vector3 p)
        {
            // The street under a point: the lowest floor below a probe from high up (walls don't count: only upward hits).
            var hits = Physics.RaycastAll(new Vector3(p.x, 500, p.z), Vector3.down, 2000f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NaN;
            foreach (var h in hits) if (h.normal.y > 0.7f && (float.IsNaN(best) || h.point.y < best)) best = h.point.y;
            return new Vector3(p.x, float.IsNaN(best) ? p.y : best + 1f, p.z);
        }

        // ---------- Tick ----------
        void Update()
        {
            if (!Active || rig == null || Time.timeScale == 0) return;
            if (DropJob(Job.Kind) && drop != null && drop.WasPressedThisFrame() && rig.mode == PlayerRig.Mode.Cab) Drop();
            Tick(Time.deltaTime);
        }

        /// <summary>The job clock and the win checks (public: CampaignTest.JobsBatch drives it).</summary>
        public void Tick(float dt)
        {
            if (!Active) return;
            clockAcc += dt;
            while (clockAcc >= 1f && Active)
            {
                clockAcc -= 1f;
                if (--ClockLeft <= 0) { Fail(Job.Kind == 5 ? "the bomb went off in the cab" : "time up", Job.Kind == 5); return; }
            }
            if (TargetJob(Job.Kind) && Spawned > 0 && traffic != null && traffic.JobTargetsAlive == 0) { Win("targets destroyed"); return; }
            if (CountMessage(Job.Kind) > 0 && traffic != null) Ticker.SetNumber(CountMessage(Job.Kind), CountLeft());
            if (KillJob(Job.Kind))
            {
                if (Kills >= JobRules.KillQuota(Job.Kind)) { Win($"{Kills} kills"); return; }
                dropTimer -= dt;
                if (dropTimer <= 0 && Drops < JobRules.RingMaxDrops && traffic != null && traffic.peds != null)
                {
                    dropTimer = Mathf.Lerp(JobRules.RingDropMin, JobRules.RingDropMax, (float)rng.NextDouble());
                    if (SpawnThugNearBox()) Drops++;
                }
            }
        }

        /// <summary>A job thug on a random box cell, else on the nearest walkway cell around the box (rings out to 16 cells): many
        /// boxes are parks and yards with no walkway. shortcut: the original drops them from the sky anywhere in its spawn area.</summary>
        bool SpawnThugNearBox()
        {
            if (traffic.peds.SpawnJobThug(rng.Next(Record.X0, Record.X1 + 1), rng.Next(Record.Y0, Record.Y1 + 1))) return true;
            if (Ring(Mathf.RoundToInt(Record.BoxCentre.X), Mathf.RoundToInt(Record.BoxCentre.Y), 16)) return true;
            // Still none (parkland): near the cab, which is where the fight is anyway.
            var e = DistrictLayout.UnityToEngine(new System.Numerics.Vector3(rig.cab.position.x, rig.cab.position.y, rig.cab.position.z) * QuarantineWorld.EngineUnitsPerMetre);
            return Ring(Mathf.FloorToInt(e.X / DistrictLayout.CellSize), Mathf.FloorToInt(e.Y / DistrictLayout.CellSize), 6);
        }

        /// <summary>The first walkway cell that takes a thug in square rings around (cx, cy), out to <paramref name="radius"/>.</summary>
        bool Ring(int cx, int cy, int radius)
        {
            for (int r = 1; r <= radius; r++)
                for (int k = 0; k < 8 * r; k++)
                {
                    int side = k / (2 * r), o = k % (2 * r) - r;
                    int x = cx + (side == 0 ? o : side == 1 ? r : side == 2 ? -o : -r), y = cy + (side == 0 ? -r : side == 1 ? o : side == 2 ? r : -o);
                    if (traffic.peds.SpawnJobThug(x, y)) return true;
                }
            return false;
        }

        /// <summary>E (job_drop_package 0x3224C): the bomb or box lands just ahead of the cab; inside the box wins, outside loses.
        /// shortcut: the throw (cab velocity ÷ 8, speed 48 forward, −5 up) isn't simulated: it lands 3 m ahead.</summary>
        public void Drop()
        {
            if (!Active || !DropJob(Job.Kind) || rig == null) return;
            var at = rig.cab.position + rig.cab.Forward * 3f;
            var e = DistrictLayout.UnityToEngine(new System.Numerics.Vector3(at.x, at.y, at.z) * QuarantineWorld.EngineUnitsPerMetre);
            int cx = Mathf.FloorToInt(e.X / DistrictLayout.CellSize), cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            Ticker.Show(Ticker.PackageEjected);
            if (Record.InBox(cx, cy)) Win(Job.Kind == 5 ? "bomb in the box" : "dropped in the box");
            else Fail("dropped outside the box", false);
        }

        /// <summary>Kind 7: the cab stopped in the box (FareSystem). On time pays the record's pay; late pays nothing.</summary>
        /// <summary>Kind 7 delivered to the box. show_city_map (DECOMP_LOG "follow-up 2 ▸ 8", Verified): on time pays v4 and advances
        /// the job; late (past the fare limit, DS:138D6 = 6) pays 0 and runs fare_late_mark_special_alternate, so the job comes back
        /// with its B text: a failure, not a completion.</summary>
        public void Delivered(bool late) { if (late) Fail("delivered late", false); else Win("delivered"); }

        /// <summary>E with the job's passenger aboard: the job fails (reference card: "cancel fare/mission").</summary>
        public void Cancel(string reason) { if (Active) Fail(reason, false); }

        // ---------- Results ----------
        void Win(string reason, int? pay = null)
        {
            if (!Active) return;
            var st = State;
            st.jobProgress[District] = JobRules.Won(st.jobProgress[District]);
            if (Record.Last) { st.fareGate = 0; st.passwordKnown[District] = true; } // its success text holds the exit password
            End(Result.Won, reason, pay ?? Record.Pay);
            Ticker.Show(Ticker.MissionCompleted);
        }

        void Fail(string reason, bool bombInCab)
        {
            if (!Active) return;
            var st = State;
            st.jobProgress[District] = JobRules.Failed(st.jobProgress[District]);
            // 100 damage in the cab's 400-point scale (HazardSystem.CabHealthPoints).
            if (bombInCab && rig != null && rig.damage != null) rig.damage.ApplyDamage(JobRules.BombInCabDamage * 100f / HazardSystem.CabHealthPoints, 1f);
            End(Result.Failed, reason, 0);
            // The original queues text 3, MISSION COMMENCING, when the clock runs out (0x2FBDC(3); "TIME UP...MISSION FAILURE" is never
            // shown: Likely a slip in the original). Queued, so a count message still on screen keeps it away.
            if (reason == "time up") Ticker.Queue(Ticker.MissionCommencing);
        }

        void End(Result r, string reason, int pay)
        {
            Active = false; LastResult = r; LastReason = reason;
            if (traffic != null) traffic.ReleaseJobTargets();
            State.Save();
            var fares = rig != null ? rig.GetComponent<FareSystem>() : null;
            if (fares != null) fares.EndJob(r == Result.Won, pay);
        }

        // ---------- HUD ----------
        /// <summary>The on-screen job message: the job's "contents" line, the clock, and its progress. shortcut: the original's
        /// message texts 6–15 (DS:7156) aren't decoded, so the job's own dialogue line stands in.</summary>
        public string HudText
        {
            get
            {
                if (!Active) return "";
                string goal = TargetJob(Job.Kind) ? $"targets left {(traffic != null ? traffic.JobTargetsAlive : 0)}"
                    : KillJob(Job.Kind) ? $"kills {Kills}/{JobRules.KillQuota(Job.Kind)}"
                    : DropJob(Job.Kind) ? "E: drop in the box" : "deliver to the box";
                return $"{Job.Title}  {ClockLeft / 60:00}:{ClockLeft % 60:00}  {goal}\n{Job.Line(UseB, FareLine.Hurry)}";
            }
        }

        GUIStyle style;
        void OnGUI()
        {
            if (!Active || Event.current.type != EventType.Repaint) return;
            var fares = rig != null ? rig.GetComponent<FareSystem>() : null;
            if (fares != null && fares.ScreenOpen) return;
            style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, wordWrap = true };
            style.fontSize = Mathf.Max(12, Screen.height / 40);
            style.normal.textColor = new Color(1f, 0.85f, 0.3f);
            var r = new Rect(Screen.width * 0.15f, Screen.height * 0.08f, Screen.width * 0.7f, Screen.height * 0.15f);
            var c = GUI.color; GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, style.CalcHeight(new GUIContent(HudText), r.width)), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.Label(r, HudText, style);
        }
    }
}
