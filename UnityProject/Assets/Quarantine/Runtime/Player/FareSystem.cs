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
        public const float StopSpeed = 10f / QuarantineWorld.EngineUnitsPerMetre;
        /// <summary>Our design: the hailer within this many metres of the cab (the original: the cab in the hailer's marker cell).</summary>
        public const float PickupRadius = 8f;
        /// <summary>Our design: stop within half a cell (16 m) of the destination lane point.</summary>
        public const float DropRadius = 16f;
        /// <summary>Destination 8-49 cells away, straight line (the original's pick_fare_destination_marker_cell; from decomp, unverified).</summary>
        public const float MinCells = 8, MaxCells = 49;
        /// <summary>Our design: the tip for arriving within the time limit (fare timer on).</summary>
        public const float TipShare = 0.2f;
        public const float ScreenSeconds = 8f;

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
            if (ScreenOpen) { ScreenInput(); return; }
            if (rig.MenuOpen || (map != null && map.IsOpen)) return;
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
            portrait = Figure.Compose(n => data.GetSprite($"BODA{n}.SPR"));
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
            OpenScreen(late ? FareLine.Late : FareLine.Thanks); // late only changes the line: Free Roam never fails
        }

        // ---------- Dash and map ----------
        /// <summary>Straight-line distance to the destination in km (the dash's "00.00KM").</summary>
        public float DistanceKm
        {
            get { var d = Destination - rig.cab.position; d.y = 0; return d.magnitude / 1000f; }
        }

        /// <summary>WAYP2 arrow 0-7 toward the destination: 0 = ahead, clockwise.</summary>
        public int Arrow
        {
            get
            {
                var d = Destination - rig.cab.position;
                float rel = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - rig.cab.yaw;
                return Mathf.RoundToInt(Mathf.Repeat(rel, 360f) / 45f) & 7;
            }
        }

        /// <summary>Seconds left on the fare timer (negative when late); only meaningful with the timer on.</summary>
        public float SecondsLeft => LimitSeconds - Elapsed;

        // ---------- Passenger screen ----------
        void OpenScreen(FareLine line)
        {
            ScreenLine = line;
            ScreenText = Speaker.Lines[(int)line];
            map = map != null ? map : GetComponent<MapScreen>();
            if (map == null || !map.Load()) { ScreenOpen = false; return; }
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
            bool any = (kb != null && kb.anyKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
            if (any || screenTimer <= 0) CloseScreen();
        }

        void OnDestroy() { if (ScreenOpen) Time.timeScale = 1f; }

        void OnGUI()
        {
            if (!ScreenOpen || map == null || map.Frame == null || Event.current.type != EventType.Repaint) return;
            float w = Mathf.Min(Screen.width, Screen.height * 4f / 3f), h = w * 3f / 4f;
            var c = GUI.color; GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), map.Frame, ScaleMode.StretchToFill, false);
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
