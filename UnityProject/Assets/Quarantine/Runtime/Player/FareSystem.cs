using System;
using System.Collections.Generic;
using System.IO;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = System.Random;

namespace Quarantine
{
    /// <summary>
    /// Step 17 Free Roam fares (docs/TRAFFIC.md "Fares"). Stop next to a waving pedestrian and they get in: the passenger screen
    /// (the map screen with their BODA figure and their offer line from FARE.ENC) opens, a destination is picked on a lane of the
    /// same connected road island, and the dash shows DROP OFF, the distance and an arrow. Stop at the destination to be paid.
    /// No story fares, no unlocks, nothing fails. Text and art come from the player's files at runtime.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerRig, so Esc closing the screen can undo the pause menu the rig just opened
    public sealed class FareSystem : MonoBehaviour
    {
        public PlayerRig rig;

        /// <summary>The original boards when |speed| &lt; 10 (decomp, unit Likely engine units/s): 0.625 m/s, i.e. stopped.</summary>
        public const float StopSpeed = 10f / 8f; // |speed word| < 10 at 8 velocity units per m/s = 1.25 m/s (0x1FA7C; DECOMP_LOG follow-up 2 ▸ 7)
        /// <summary>Our design: the hailer within this many metres of the cab (the original: the cab in the hailer's marker cell).</summary>
        public const float PickupRadius = 8f;
        /// <summary>Our design: stop within half a cell (16 m) of the destination lane point.</summary>
        public const float DropRadius = 16f;
        /// <summary>Destination 8-49 cells away, straight line (the original's pick_fare_destination_marker_cell; from decomp, unverified).</summary>
        public const float MinCells = 8, MaxCells = 49;
        /// <summary>Our design: the tip for arriving within the time limit (fare timer on).</summary>
        public const float TipShare = 0.2f;
        public const float ScreenSeconds = 8f;
        /// <summary>Campaign: stopping this close to a waiting fare boards it even across the cell edge (see CampaignTick).</summary>
        public const float BesideFare = 4f;

        // ---------- State ----------
        public bool Riding { get; private set; }
        public Vector3 Destination { get; private set; }
        public FareSpeaker Speaker { get; private set; }
        public BodaFigure Figure { get; private set; }
        public int Price { get; private set; }
        public float Cells { get; private set; }
        public float Elapsed { get; private set; }
        public int LimitSeconds { get; private set; }
        public int Fares { get; private set; }
        public int Earned { get; private set; }
        public int LastPay { get; private set; }

        // passenger screen
        public bool ScreenOpen { get; private set; }
        public FareLine ScreenLine { get; private set; }
        public string ScreenText { get; private set; } = "";
        public List<string> ScreenLines { get; private set; } = new List<string>();
        public RectInt FigureRect { get; private set; }
        float screenTimer;

        static List<FareSpeaker> ambient;
        static FareRules rules;
        static MaskFont font;
        static GameData data;
        Random rng = new Random();
        (int W, int H, byte[] Px) portrait;
        /// <summary>The passenger's figure (BODA layers; map palette indices) for the dash's vidcom.</summary>
        public (int W, int H, byte[] Px) Portrait => portrait;
        public bool PortraitReady => portrait.Px != null && map != null && map.View != null;
        /// <summary>A portrait index in the map screen's palette (the passenger screen draws the same figure with it).</summary>
        public Color32 PortraitColour(int i) { var p = map.View.Palette; return new Color32(p.R(i), p.G(i), p.B(i), 255); }
        /// <summary>Passengers boarded so far (the vidcom redraws for each).</summary>
        public int Boardings { get; private set; }
        MapScreen map;
        TrafficSystem traffic;
        bool unavailable;

        GameSettings Settings => rig != null ? rig.Settings : null;
        public bool Enabled => Settings == null || Settings.fares;

        public void Seed(int seed) => rng = new Random(seed);

        /// <summary>Loads the fare text, rules and font. False (once, with a warning) without game data.</summary>
        public bool Load(GameData g = null)
        {
            if (ambient != null) return true;
            if (unavailable) return false;
            try
            {
                g ??= QuarantinePaths.Open();
                var a = FareText.Ambient(g);
                rules = FareRules.Read(File.ReadAllBytes(g.PathOf("GAME.ENC")));
                font = new MaskFont(g.GetSprite("FONT.SPR"));
                data = g;
                ambient = a;
                return true;
            }
            catch (Exception e) { unavailable = true; Debug.LogWarning("Quarantine: fares unavailable (" + e.Message + ")."); return false; }
        }

        int District => FindAnyObjectByType<DistrictRoot>()?.districtIndex ?? 1;

        void Update()
        {
            if (rig == null) return;
            if (CampaignState.Active) { PayoutTick(Time.unscaledDeltaTime); DashReadouts.Money = Riding ? RunningFare : CampaignState.Current.cash; }
            if (ScreenOpen) { ScreenInput(); return; }
            if (rig.MenuOpen || (map != null && map.IsOpen)) return;
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame && rig.mode == PlayerRig.Mode.Cab) Eject();
            Tick(Time.deltaTime);
        }

        /// <summary>One fare step: boarding, the ride clock, arrival. Called from Update; batch tests call it directly.</summary>
        public void Tick(float dt)
        {
            if (rig == null || rig.mode != PlayerRig.Mode.Cab) return;
            if (!Enabled) { if (Riding) Guidance.Clear(); Riding = false; return; } // switched off mid-ride: the passenger quietly leaves, unpaid
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            if (traffic == null || !traffic.Ready || traffic.peds == null) return;
            var cab = rig.cab;
            bool stopped = Mathf.Abs(cab.speed) < StopSpeed;
            HailNotice();
            if (CampaignState.Active) { CampaignTick(dt, stopped); return; }
            if (Riding)
            {
                Elapsed += dt;
                var d = Destination - cab.position; d.y = 0;
                if (stopped && d.magnitude < DropRadius) Arrive();
                return;
            }
            if (!stopped) return;
            foreach (var p in traffic.peds.peds)
            {
                if (!p.active || p.state != PedestrianSystem.State.Hail) continue;
                var d = p.pos - cab.position;
                if (Mathf.Abs(d.y) > 3 || d.x * d.x + d.z * d.z > PickupRadius * PickupRadius) continue;
                if (Board(p)) return;
            }
        }

        /// <summary>"PASSENGER PICKUP" on the ticker and a hail call. Campaign (the original's fare_waiting_hail_update 0x1F918,
        /// DECOMP_LOG "follow-up 2 ▸ 4", Verified): the moment the cab enters a waiting fare's map cell, queued (0x2FBDC(8)), with one of
        /// sounds 24–26 or 42 (0x4AB7A; our TAXI*.VOC set). Free Roam (our design): a hailer within <see cref="HailNoticeRange"/>,
        /// once per 20 s.</summary>
        void HailNotice()
        {
            if (Riding || traffic == null || traffic.peds == null) return;
            if (CampaignState.Active)
            {
                int cell = CellOf(rig.cab.position, out _, out _);
                if (cell == hailCell) return;
                hailCell = cell;
                foreach (var p in traffic.peds.peds)
                    if (p.active && p.fareMarker && p.markerCell == cell) { if (Ticker.Queue(Ticker.PassengerPickup)) Sfx.Play(HailCalls[rng.Next(HailCalls.Length)]); return; }
                return;
            }
            if (Time.time < nextHailNotice) return;
            foreach (var p in traffic.peds.peds)
            {
                if (!p.active || (p.state != PedestrianSystem.State.Hail && !p.fareMarker)) continue;
                var d = p.pos - rig.cab.position; d.y = 0;
                if (d.sqrMagnitude > HailNoticeRange * HailNoticeRange) continue;
                nextHailNotice = Time.time + 20f;
                if (Ticker.Queue(Ticker.PassengerPickup)) Sfx.Play(HailCalls[rng.Next(HailCalls.Length)]);
                return;
            }
        }
        public const float HailNoticeRange = 40f;
        static readonly string[] HailCalls = { "TAXI1.VOC", "TAXI2.VOC", "TAXI3.VOC", "TAXI4.VOC" };
        float nextHailNotice;
        int hailCell = -1;

        bool Board(PedestrianSystem.Ped p)
        {
            if (!Load()) return false;
            int district = District;
            if (district >= rules.RatePerCell.Length) return false; // SCITY: no fares (it has no peds either)
            if (!traffic.PickDestination(rig.cab.position, MinCells, MaxCells, rng, out var dest, out float cells)
                && !traffic.PickDestination(rig.cab.position, 2, MaxCells, rng, out dest, out cells)) return false; // a small island: shorter rides
            traffic.peds.Board(p);
            Speaker = ambient[rng.Next(ambient.Count)];      // the original: rand % 80 + 1 over FARE.ENC
            Figure = BodaFigure.Random(rng);
            portrait = Figure.Compose(n => data.GetSprite($"BODA{n}.SPR")); Boardings++;
            Destination = dest; Cells = cells;
            int c = Mathf.RoundToInt(cells);
            Price = rules.Price(district, c, rng.Next(16));
            LimitSeconds = rules.LimitSeconds(district, c, rng.Next(10));
            Elapsed = 0; Riding = true;
            Guidance.SetTarget(dest); // step 23
            OpenScreen(FareLine.Offer);
            return true;
        }

        void Arrive()
        {
            Riding = false;
            Guidance.Clear();
            bool timed = Settings != null && Settings.fareTimer;
            bool late = timed && Elapsed > LimitSeconds;
            int tip = timed && !late ? Mathf.RoundToInt(Price * TipShare) : 0;
            LastPay = Price + tip;
            DashReadouts.Money += LastPay;
            Earned += LastPay; Fares++;
            if (!late) Sfx.Play("THANKS.VOC");
            OpenScreen(late ? FareLine.Late : FareLine.Thanks); // late only changes the line: Free Roam never fails
        }

        // ---------- Campaign (step 25: the original's rules, docs/DECOMP_LOG.md "fares") ----------
        public enum Delivery { None, OnTime, Late, WrongPlace }
        /// <summary>The last stop with a passenger aboard: on time, late (decayed fare), or a fare cell that isn't the destination (nothing).</summary>
        public Delivery LastDelivery { get; private set; }
        public Vector2Int DestinationCell { get; private set; }
        /// <summary>What the passenger pays right now: the price, minus 10 per second past the limit (the dash shows this while riding).</summary>
        public int RunningFare => Riding ? FareRules.LateFare(Price, Mathf.FloorToInt(Elapsed), LimitSeconds) : 0;
        /// <summary>Paid but not yet counted into the cash (5 per original frame, 1 below 5).</summary>
        public int PendingPay { get; private set; }
        readonly FareDestinationScan destinations = new FareDestinationScan();
        int lastStopCell = -1;
        float payClock;

        int CellOf(Vector3 p, out int cx, out int cy)
        {
            var e = DistrictLayout.UnityToEngine(new System.Numerics.Vector3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
            cx = Mathf.FloorToInt(e.X / DistrictLayout.CellSize); cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            return cx + cy * (data != null ? data.GetMap(Textures.Districts[District]).Width : 1);
        }

        void CampaignTick(float dt, bool stopped)
        {
            if (Riding) Elapsed += dt;
            if (!stopped) { lastStopCell = -1; return; }
            if (!Load()) return;
            int cell = CellOf(rig.cab.position, out int cx, out int cy);
            if (Riding && ActiveJob != null)
            {
                var js = GetComponent<JobSystem>();
                if (cell == lastStopCell || js == null || !js.Active) return;
                lastStopCell = cell;
                if (ActiveJob.Kind == 7 && js.Record.InBox(cx, cy)) js.Delivered(Mathf.FloorToInt(Elapsed) > LimitSeconds);
                return;
            }
            if (Riding)
            {
                if (cell == lastStopCell) return; // one result per stop
                lastStopCell = cell;
                int marker = data.GetMap(Textures.Districts[District])[cx, cy].Marker;
                if (cx == DestinationCell.x && cy == DestinationCell.y) CampaignDeliver();
                else if (FareDestinationScan.IsFareMarker(marker)) LastDelivery = Delivery.WrongPlace; // state 4: nothing paid, the passenger stays
                return;
            }
            // Boarding: the cab stopped in a waiting fare's marker cell (update_waiting_fare_pickup 0x1FA7C).
            // shortcut: our waiting fares stand on walkway nodes, which can sit exactly on the cell's edge, so stopping right beside
            // the fare (within BesideFare) counts too.
            foreach (var p in traffic.peds.peds)
            {
                if (!p.active || !p.fareMarker) continue;
                var d = p.pos - rig.cab.position; d.y = 0;
                if (p.markerCell == cell || d.sqrMagnitude < BesideFare * BesideFare) { CampaignBoard(p, cx, cy); return; }
            }
        }

        bool CampaignBoard(PedestrianSystem.Ped p, int cx, int cy)
        {
            int district = District;
            if (district >= rules.RatePerCell.Length) return false;
            var st = CampaignState.Current;
            var map = data.GetMap(Textures.Districts[district]);
            var jobs = GetComponent<JobSystem>();
            if (st.fareCooldown < 0 && jobs != null && jobs.NextJob(data, district, out var job, out var rec, out bool useB))
                return CampaignBoardJob(p, cx, cy, jobs, job, rec, useB);
            if (!destinations.Pick(map, cx, cy, () => rng.Next(256), out int dx, out int dy)) { Debug.LogWarning("Quarantine: no fare destination 8-49 cells away"); return false; }
            traffic.peds.Board(p);
            // An ordinary fare: rand % 80 + 1 over FARE.ENC's 80 blocks.
            Speaker = ambient[rng.Next(ambient.Count)];
            Figure = BodaFigure.Random(rng);
            portrait = Figure.Compose(n => data.GetSprite($"BODA{n}.SPR")); Boardings++;
            float dist = Mathf.Sqrt((dx - cx) * (dx - cx) + (dy - cy) * (dy - cy));
            int d = Mathf.RoundToInt(dist);
            Cells = dist;
            DestinationCell = new Vector2Int(dx, dy);
            // Height: the cab's, since only the cell matters for delivery (guidance follows the cab's level).
            var c = QuarantineWorld.Position(new System.Numerics.Vector3(dx * DistrictLayout.CellSize + 256, dy * DistrictLayout.CellSize + 256, 0));
            Destination = new Vector3(c.x, rig.cab.position.y, c.z);
            Elapsed = 0;
            LimitSeconds = rules.CampaignLimitSeconds(district, d, rng.Next(10), st.fareGate, 0);
            Price = rules.Price(district, d, rng.Next(16));
            Riding = true; LastDelivery = Delivery.None;
            Guidance.SetTarget(Destination);
            OpenScreen(FareLine.Offer);
            return true;
        }

        /// <summary>Step 27: the passenger is the district's next special job (select_district_fare_record 0x45AA4): its A/B text,
        /// the record's box as the destination, the record's pay as the price, the kind's extra fare time; the cooldown goes to 1.</summary>
        bool CampaignBoardJob(PedestrianSystem.Ped p, int cx, int cy, JobSystem jobs, SpecialJob job, MissilRecord rec, bool useB)
        {
            var st = CampaignState.Current;
            int district = District;
            traffic.peds.Board(p);
            ActiveJob = job; jobB = useB; pendingJob = (jobs, district, rec);
            Speaker = job.Variant(useB);
            Figure = BodaFigure.Random(rng);
            portrait = Figure.Compose(n => data.GetSprite($"BODA{n}.SPR")); Boardings++;
            int dx = Mathf.FloorToInt(rec.BoxCentre.X), dy = Mathf.FloorToInt(rec.BoxCentre.Y);
            float dist = Mathf.Sqrt((dx - cx) * (dx - cx) + (dy - cy) * (dy - cy));
            Cells = dist;
            DestinationCell = new Vector2Int(dx, dy);
            var c = QuarantineWorld.Position(new System.Numerics.Vector3(rec.BoxCentre.X * DistrictLayout.CellSize, rec.BoxCentre.Y * DistrictLayout.CellSize, 0));
            Destination = new Vector3(c.x, rig.cab.position.y, c.z);
            Elapsed = 0;
            LimitSeconds = rules.CampaignLimitSeconds(district, Mathf.RoundToInt(dist), rng.Next(10), st.fareGate, 0) + JobRules.ExtraLimitSeconds(job.Kind, rec);
            Price = rec.Pay;
            st.fareCooldown = 1; // DS:AE38: after an offer, two ordinary fares come before the next job
            Riding = true; LastDelivery = Delivery.None;
            Guidance.SetTarget(Destination); // the job itself starts once the offer is accepted (Accept)
            OpenScreen(FareLine.Offer);
            return true;
        }

        /// <summary>Step 27: the job in progress (null for an ordinary fare), and whether its B text is used.</summary>
        public SpecialJob ActiveJob { get; private set; }
        bool jobB;
        (JobSystem jobs, int district, MissilRecord rec)? pendingJob;

        // ---------- Accept / decline (manual: "you are then offered the chance to accept or decline") ----------
        /// <summary>The offer screen is up and waiting for Y (accept) or N (decline).</summary>
        public bool AwaitingAnswer { get; private set; }
        public const string AnswerPrompt = "ACCEPT?  (Y)ES / (N)O";
        /// <summary>The last offer's text (the screen moves on to the accepted / refused reply).</summary>
        public string OfferText { get; private set; } = "";

        /// <summary>Y: the passenger's "accepted" reply, then the ride (and a special job's clock) starts.</summary>
        public void Accept()
        {
            if (!AwaitingAnswer) return;
            StartRide();
            CloseScreen();
            OpenScreen(FareLine.Accepted);
        }

        /// <summary>N: the "refused" reply; the passenger gets out and the fare is gone. The original (show_city_map, DS:138CC = 8)
        /// retires the passenger and clears the job with no penalty; a special job stays untaken (Verified).</summary>
        public void Decline()
        {
            if (!AwaitingAnswer) return;
            AwaitingAnswer = false;
            CloseScreen();
            OpenScreen(FareLine.Refused);
            DropPassenger();
        }

        /// <summary>E (manual / reference card: eject the passenger, cancel the fare or mission): the fare is lost. A drop job's E
        /// stays with JobSystem (it throws the package).</summary>
        public void Eject()
        {
            if (!Riding || AwaitingAnswer) return;
            var js = GetComponent<JobSystem>();
            if (ActiveJob != null && js != null && js.Active)
            {
                if (JobSystem.DropJob(ActiveJob.Kind)) return;
                js.Cancel("passenger ejected");
                return;
            }
            DropPassenger();
        }

        void StartRide()
        {
            Sfx.Play("CARDOOR.VOC");
            AwaitingAnswer = false;
            if (pendingJob.HasValue) { var p = pendingJob.Value; p.jobs.Begin(p.district, ActiveJob, p.rec, jobB); pendingJob = null; }
            Elapsed = 0;
        }

        void DropPassenger()
        {
            if (Riding) Sfx.Play("EJECT3.VOC");
            Riding = false; ActiveJob = null; pendingJob = null;
            Guidance.Clear();
        }

        /// <summary>Called by JobSystem when a job is won or lost: pay (the record's pay or 0), the success or failure line.</summary>
        public void EndJob(bool won, int pay)
        {
            var st = CampaignState.Current;
            Riding = false;
            Guidance.Clear();
            LastPay = pay; PendingPay += pay; Earned += pay; Fares++;
            st.fareCooldown--;
            LastDelivery = won ? Delivery.OnTime : Delivery.Late;
            st.Save();
            OpenScreen(won ? FareLine.Thanks : FareLine.Late);
            ActiveJob = null;
        }

        void CampaignDeliver()
        {
            var st = CampaignState.Current;
            bool late = Mathf.FloorToInt(Elapsed) > LimitSeconds;
            LastPay = RunningFare; // shortcut: a late special job pays 0 (step 27)
            Riding = false;
            Guidance.Clear();
            PendingPay += LastPay; Earned += LastPay; Fares++;
            st.fareCooldown--; // two ordinary fares between special jobs
            LastDelivery = late ? Delivery.Late : Delivery.OnTime;
            st.Save();
            if (!late) Sfx.Play("THANKS.VOC");
            OpenScreen(late ? FareLine.Late : FareLine.Thanks);
        }

        /// <summary>Counts paid fares into the campaign cash at the original's rate (originalFrameRate frames per second).</summary>
        public void PayoutTick(float dt)
        {
            if (PendingPay <= 0 || !CampaignState.Active) return;
            float frame = 1f / Mathf.Max(1f, traffic != null ? traffic.tuning.originalFrameRate : 20f);
            payClock += dt;
            while (payClock >= frame && PendingPay > 0)
            {
                payClock -= frame;
                int step = FareRules.PayStep(PendingPay);
                CampaignState.Current.cash += step; PendingPay -= step;
            }
            if (PendingPay == 0) { payClock = 0; CampaignState.Current.Save(); }
        }

        /// <summary>Tests: count the pending payout in at once.</summary>
        public void FlushPayout() { if (CampaignState.Active) { CampaignState.Current.cash += PendingPay; PendingPay = 0; CampaignState.Current.Save(); } }

        // ---------- Dash and map ----------
        /// <summary>Straight-line distance to the destination in km (the dash's "00.00KM").</summary>
        public float DistanceKm
        {
            get { var d = Destination - rig.cab.position; d.y = 0; return d.magnitude / 1000f; }
        }

        /// <summary>WAYP2 arrow 0-7 toward the destination: 0 = ahead, clockwise.</summary>
        public int Arrow => ArrowTo(Destination);

        public int ArrowTo(Vector3 p)
        {
            var d = p - rig.cab.position;
            float rel = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - rig.cab.yaw;
            return Mathf.RoundToInt(Mathf.Repeat(rel, 360f) / 45f) & 7;
        }

        public float DistanceKmTo(Vector3 p) { var d = p - rig.cab.position; d.y = 0; return d.magnitude / 1000f; }

        /// <summary>How far the wayfinder looks for a waiting fare (our design).</summary>
        public const float PickupSearch = 800f;

        /// <summary>The nearest person hailing a cab (Free Roam) or waiting fare (campaign) within <see cref="PickupSearch"/>.</summary>
        public bool NearestPickup(out Vector3 at)
        {
            at = default;
            if (rig == null || !Enabled) return false;
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            if (traffic == null || traffic.peds == null) return false;
            float best = PickupSearch * PickupSearch;
            bool found = false;
            foreach (var p in traffic.peds.peds)
            {
                if (!p.active || !(CampaignState.Active ? p.fareMarker : p.state == PedestrianSystem.State.Hail)) continue;
                var d = p.pos - rig.cab.position; d.y = 0;
                if (d.sqrMagnitude < best) { best = d.sqrMagnitude; at = p.pos; found = true; }
            }
            return found;
        }

        /// <summary>Seconds left on the fare timer (negative when late); only meaningful with the timer on.</summary>
        public float SecondsLeft => LimitSeconds - Elapsed;

        /// <summary>The riding passenger's text line (job text without its code digits), or null.</summary>
        public string RideLine(FareLine line)
        {
            if (!Riding) return null;
            if (ActiveJob != null) return ActiveJob.Line(jobB, line);
            return Speaker != null && (int)line < Speaker.Lines.Count ? Speaker.Lines[(int)line] : null;
        }

        // ---------- Passenger screen ----------
        void OpenScreen(FareLine line)
        {
            ScreenLine = line;
            ScreenText = ActiveJob != null ? ActiveJob.Line(jobB, line) : Speaker.Lines[(int)line]; // step 27: job text without its code digits
            if (ActiveJob != null && CampaignState.Active && CampaignState.Current.Dynamic) // the job hands over this campaign's own password
                ScreenText = PasswordGenerator.SwapInto(ScreenText, CampaignState.Current.passwords[District]);
            if (line == FareLine.Offer) OfferText = ScreenText;
            AwaitingAnswer = line == FareLine.Offer; // the prompt is drawn on its own bar (OnGUI): the passenger box only fits 4 lines
            map = map != null ? map : GetComponent<MapScreen>();
            if (map == null || !map.Load()) { ScreenOpen = false; if (AwaitingAnswer) StartRide(); return; } // no screen to answer on: accept
            ScreenOpen = true; screenTimer = ScreenSeconds;
            Time.timeScale = 0f;
            RenderScreen();
        }

        /// <summary>Composes the passenger screen into <see cref="MapScreen.Frame"/> (the map, the figure, the line).</summary>
        public void RenderScreen()
        {
            map.Render(px =>
            {
                var (lines, x, y) = map.View.DrawPassenger(px, portrait, font, ScreenText);
                ScreenLines = lines;
                FigureRect = new RectInt(x, y, portrait.W, portrait.H);
            }, passenger: true);
        }

        public void CloseScreen()
        {
            if (!ScreenOpen) return;
            ScreenOpen = false;
            if (rig == null || !rig.MenuOpen) Time.timeScale = 1f;
        }

        void ScreenInput()
        {
            screenTimer -= Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
            if (esc && rig.MenuOpen) { rig.MenuOpen = false; rig.ApplySettings(); } // the rig saw the same Esc: keep the pause menu shut
            if (AwaitingAnswer) // no timeout: the offer waits for an answer
            {
                // handle_city_map_input 0x51538 (follow-up 2 ▸ 8, Verified): Y, Space or Esc accepts, only N declines.
                if ((kb != null && (kb.yKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || esc)) || PadInput.Confirm) Accept();
                else if ((kb != null && kb.nKey.wasPressedThisFrame) || PadInput.Back) Decline();
                return;
            }
            bool any = (kb != null && kb.anyKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) || PadInput.AnyPressed;
            if (any || screenTimer <= 0) CloseScreen();
        }

        void OnDestroy() { if (ScreenOpen) Time.timeScale = 1f; }

        GUIStyle promptStyle;

        void OnGUI()
        {
            if (!ScreenOpen || map == null || map.Frame == null || Event.current.type != EventType.Repaint) return;
            float w = Mathf.Min(Screen.width, Screen.height * 4f / 3f), h = w * 3f / 4f;
            var c = GUI.color; GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), map.Frame, ScaleMode.StretchToFill, false);
            if (AwaitingAnswer)
            {
                // Accept or decline (manual), our wording and placement: an amber bar across the top of the screen.
                promptStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                promptStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.04f);
                promptStyle.normal.textColor = new Color(1f, 0.71f, 0.18f);
                var bar = new Rect(0, Screen.height * 0.02f, Screen.width, promptStyle.fontSize * 1.8f);
                GUI.color = new Color(0, 0, 0, 0.8f); GUI.DrawTexture(bar, Texture2D.whiteTexture); GUI.color = c;
                GUI.Label(bar, AnswerPrompt, promptStyle);
            }
            // Step 19 accessibility: the same line again in large text along the bottom (Off = only the original's pixel font).
            var size = rig != null && rig.Settings != null ? rig.Settings.subtitles : Subtitles.Off;
            if (size == Subtitles.Off || string.IsNullOrEmpty(ScreenText)) return;
            subtitleStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            subtitleStyle.fontSize = Mathf.RoundToInt(Screen.height * (size == Subtitles.Small ? 0.03f : size == Subtitles.Medium ? 0.045f : 0.06f));
            subtitleStyle.normal.textColor = Color.white;
            var text = new GUIContent(ScreenText.Replace('\n', ' '));
            float bw = Screen.width * 0.9f, bh = subtitleStyle.CalcHeight(text, bw) + subtitleStyle.fontSize * 0.5f;
            var box = new Rect((Screen.width - bw) / 2, Screen.height - bh - Screen.height * 0.03f, bw, bh);
            GUI.color = new Color(0, 0, 0, 0.75f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = c;
            GUI.Label(box, text, subtitleStyle);
        }
        GUIStyle subtitleStyle;
    }
}
