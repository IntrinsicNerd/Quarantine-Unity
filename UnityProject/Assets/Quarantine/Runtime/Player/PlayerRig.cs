using System;
using UnityEngine;
using Quarantine.Formats;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// The Player prefab's brain: reads the QuarantineControls actions, drives the hovercab or the free-fly camera, places the
    /// camera, and owns the settings. F1 free-fly on/off (cab stays put), F2 cab ↔ free-fly (leaving fly drops the cab where
    /// the camera is), F3 debug HUD, H original HUD ↔ clean, Esc settings menu, V cockpit ↔ chase camera, B (hold) look back.
    /// </summary>
    public sealed class PlayerRig : MonoBehaviour
    {
        public enum Mode { Cab, Fly }

        public InputActionAsset controls;
        public HovercabController cab;
        public Camera cam;
        public CockpitOverlay cockpit;

        public Mode mode = Mode.Cab;
        public GameSettings Settings { get; private set; }
        /// <summary>The pause menu. Open = paused: time stops (cab, traffic, peds, blimps, lighting rig), engines mute, music ducks.</summary>
        public bool MenuOpen
        {
            get => menuOpen;
            set { menuOpen = value; Time.timeScale = value ? 0f : 1f; }
        }
        bool menuOpen;
        public CabDamage damage;
        public bool DebugHud { get; set; }
        public float FlySpeed { get; private set; }
        public event Action Changed; // mode / HUD toggles, so the UI can refresh

        InputAction throttle, steer, move, look, upDown, fast, hop, scroll, toggleFly, toggleCab, toggleDebug, toggleHud, menu, lookBack, toggleView;
        float flyYaw, flyPitch;
        bool hopQueued;

        /// <summary>DOS projection: 160/256 across half the 320-pixel width, 100/256 across half the 200-pixel height.</summary>
        const float DosTanHalfH = 160f / 256f, DosTanHalfV = 100f / 256f;

        void Awake()
        {
            Settings = GameSettings.Load();
            FlySpeed = cab.tuning.flySpeed;
            if (damage == null && !cab.TryGetComponent(out damage)) damage = cab.gameObject.AddComponent<CabDamage>(); // not in the prefab
            damage.rig = this;
            if (!TryGetComponent<HazardSystem>(out var hazards)) hazards = gameObject.AddComponent<HazardSystem>(); // step 15, not in the prefab
            hazards.rig = this;
            if (!TryGetComponent<MapScreen>(out var mapScreen)) mapScreen = gameObject.AddComponent<MapScreen>(); // step 16, not in the prefab
            mapScreen.rig = this;
            if (!TryGetComponent<FareSystem>(out var fares)) fares = gameObject.AddComponent<FareSystem>(); // step 17, not in the prefab
            fares.rig = this;
            if (!TryGetComponent<WeaponSystem>(out var weapons)) weapons = gameObject.AddComponent<WeaponSystem>(); // step 18, not in the prefab
            weapons.rig = this;
            if (!TryGetComponent<Battery>(out var battery)) battery = gameObject.AddComponent<Battery>(); // 2026-11-28, not in the prefab
            battery.rig = this;
            if (!TryGetComponent<Wayfinder>(out var wayfinder)) wayfinder = gameObject.AddComponent<Wayfinder>(); // 2026-11-29, not in the prefab
            wayfinder.rig = this;
            if (!TryGetComponent<Ticker>(out var ticker)) ticker = gameObject.AddComponent<Ticker>(); // 2026-11-28, not in the prefab
            ticker.rig = this;
            if (!TryGetComponent<DriveBy>(out var driveBy)) driveBy = gameObject.AddComponent<DriveBy>(); // 2026-11-28, not in the prefab
            driveBy.rig = this;
            if (!TryGetComponent<Guidance>(out var guidance)) guidance = gameObject.AddComponent<Guidance>(); // step 23, not in the prefab
            guidance.rig = this;
            if (CampaignState.Active && !TryGetComponent<CampaignDirector>(out _)) gameObject.AddComponent<CampaignDirector>().rig = this; // step 24
            var map = controls.FindActionMap("Player", true);
            InputAction A(string n) => map.FindAction(n, true);
            throttle = A("Throttle"); steer = A("Steer"); move = A("Move"); look = A("Look"); upDown = A("UpDown");
            fast = A("Fast"); hop = A("Hop"); scroll = A("Scroll"); toggleFly = A("ToggleFly"); toggleCab = A("ToggleCab");
            toggleDebug = A("ToggleDebug"); toggleHud = A("ToggleHud"); menu = A("Menu");
            lookBack = A("LookBack"); toggleView = A("ToggleView");
            map.Enable();
        }

        void Start()
        {
            cab.EnsureProbe();
            // Both paths spawn the Player at the district's Spawn and the root never moves (the cab and camera are children).
            cab.Teleport(transform.position, transform.eulerAngles.y);
            try { var g = QuarantinePaths.Open(); cockpit.Load(g); landing = SeatPattern(g, 4); CabDamage.LoadArmourTable(g); }
            catch (Exception e) { Debug.LogWarning("Quarantine: no game data for the cockpit overlay (" + e.Message + "). Set the data folder via Quarantine > Import."); }
            ApplySettings();
        }

        void OnDestroy() { if (menuOpen) Time.timeScale = 1f; } // a switch or quit while paused must not leave time stopped

        /// <summary>Puts the cab back at this district's Spawn (pause ▸ Change district ▸ Back to Spawn).</summary>
        public void Respawn()
        {
            SetMode(Mode.Cab, false);
            cab.Teleport(transform.position, transform.eulerAngles.y);
        }

        public void ApplySettings()
        {
            Settings.Apply(cam);
            Changed?.Invoke();
        }

        void Update()
        {
            if (menu.WasPressedThisFrame()) { MenuOpen = !MenuOpen; Changed?.Invoke(); }
            if (!MenuOpen)
            {
                if (toggleDebug.WasPressedThisFrame()) { DebugHud = !DebugHud; Changed?.Invoke(); }
                if (toggleHud.WasPressedThisFrame())
                {
                    Settings.hud = Settings.hud == HudMode.Original ? HudMode.Clean : HudMode.Original;
                    Settings.Save(); Changed?.Invoke();
                }
                if (toggleFly.WasPressedThisFrame()) SetMode(mode == Mode.Fly ? Mode.Cab : Mode.Fly, false);
                if (toggleCab.WasPressedThisFrame()) SetMode(mode == Mode.Fly ? Mode.Cab : Mode.Fly, true);
                if (hop.WasPressedThisFrame() && !hopQueued && cab.hopState == 0) hopQueued = true; // free: the original's battery code never sees the hop
                if (toggleView.WasPressedThisFrame())
                {
                    Settings.view = Settings.view == CameraView.Cockpit ? CameraView.Chase : CameraView.Cockpit;
                    Settings.Save(); Changed?.Invoke();
                }
            }
            LookingBack = !MenuOpen && lookBack.IsPressed();
            // F1 / F2 / F3: look left / ahead / right (manual and reference card); plain F keys only (Ctrl+F are our debug keys).
            var kb = Keyboard.current;
            if (!MenuOpen && Time.timeScale > 0 && kb != null && !kb.ctrlKey.isPressed) // not while a shop or passenger screen has time stopped (F1-F7 are shop tabs)
            {
                int was = SideLook;
                if (kb.f1Key.wasPressedThisFrame) SideLook = -1;
                else if (kb.f2Key.wasPressedThisFrame) SideLook = 0;
                else if (kb.f3Key.wasPressedThisFrame) SideLook = 1;
                if (SideLook != was) Changed?.Invoke();
            }
            if (mode != Mode.Cab) SideLook = 0;
            // Enter = horn (sound 15, HORN.VOC), F10 = curse words (sound 34, UPYERS.VOC): the original's sound table DS:BF36.
            if (!MenuOpen && Time.timeScale > 0 && kb != null && mode == Mode.Cab)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Sfx.Play("HORN.VOC");
                if (kb.f10Key.wasPressedThisFrame) Sfx.Play("UPYERS.VOC");
            }
            Cursor.lockState = MenuOpen || !Application.isFocused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = MenuOpen;

            var input = new HovercabInput();
            if (mode == Mode.Cab && !MenuOpen && (damage == null || !damage.IsWrecked))
            {
                input.throttle = throttle.ReadValue<float>();
                input.steer = steer.ReadValue<float>();
                if (WheelInput.TryRead(Settings, out var ws, out var wt))
                {
                    // the wheel wins unless a key or the pad is pushed further (step 30)
                    if (Mathf.Abs(ws) >= Mathf.Abs(input.steer)) { input.steer = ws; input.direct = Settings.wheelDirect; }
                    if (Mathf.Abs(wt) > Mathf.Abs(input.throttle)) input.throttle = wt;
                }
                input.hop = hopQueued;
            }
            ApplyCabSettings();
            int hopBefore = cab.hopState;
            if (cab.Advance(Time.deltaTime, input) > 0) hopQueued = false;
            if (hopBefore > 0 && cab.hopState == 0 && landing != null && landStep == 0) { landStep = 1; landClock = 0; } // touchdown
            SeatTick(Time.deltaTime);
            if (mode == Mode.Fly && !MenuOpen) Fly(Time.unscaledDeltaTime);
        }

        public void SetMode(Mode m, bool dropCabAtCamera)
        {
            if (m == mode) return;
            if (m == Mode.Fly)
            {
                var e = cam.transform.eulerAngles;
                flyYaw = e.y; flyPitch = Mathf.DeltaAngle(0, e.x);
            }
            else if (dropCabAtCamera) cab.Teleport(cam.transform.position, flyYaw);
            mode = m;
            Changed?.Invoke();
        }

        void Fly(float dt)
        {
            var t = cab.tuning;
            var l = look.ReadValue<Vector2>();
            bool mouse = look.activeControl?.device is Mouse;
            var d = mouse ? l * t.mouseSensitivity : l * (t.gamepadLookSpeed * dt);
            flyYaw += d.x;
            flyPitch = Mathf.Clamp(flyPitch - d.y, -89f, 89f);
            float s = scroll.ReadValue<float>();
            if (Mathf.Abs(s) > 0.01f) FlySpeed = Mathf.Clamp(FlySpeed * (s > 0 ? 1.15f : 1 / 1.15f), 0.5f, 2000f);
            var rot = Quaternion.Euler(flyPitch, flyYaw, 0);
            var mv = move.ReadValue<Vector2>();
            var v = rot * new Vector3(mv.x, 0, mv.y) + Vector3.up * upDown.ReadValue<float>();
            float speed = FlySpeed * (fast.IsPressed() ? t.flyFastMultiplier : 1f);
            cam.transform.SetPositionAndRotation(cam.transform.position + v * (speed * dt), rot);
        }

        void LateUpdate() => PlaceCamera();

        /// <summary>Step 19 settings the cab reads per tick (bounce, handling). Called every frame; tests call it after changing settings.</summary>
        public void ApplyCabSettings()
        {
            cab.bounceOverride = Settings.bounce;
            cab.drift = Settings.handling == Handling.Original;
        }

        // ---------- Seat displacement (the hop's landing bump) ----------
        /// <summary>SKIPIT.EXE's vertical displacement patterns: 16-word rows at DS:8B90 (file 0x7D600 + 0x8B90), engine units,
        /// positive = down, 99 ends a row; row 4 plays on a hop's touchdown (Seabrook dos-assets.js / driving.js "landingOffsets",
        /// Apache-2.0). Read from the player's own EXE at run time; null without it.</summary>
        public static short[] SeatPattern(GameData g, int row)
        {
            try
            {
                if (g == null || !g.Has("SKIPIT.EXE")) return null;
                var b = System.IO.File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
                int o = 0x7D600 + 0x8B90 + row * 32;
                if (b.Length < o + 32) return null;
                var r = new short[16];
                for (int i = 0; i < 16; i++) r[i] = (short)(b[o + 2 * i] | b[o + 2 * i + 1] << 8);
                return r;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: no seat pattern (" + e.Message + ")"); return null; }
        }

        short[] landing;
        int landStep;
        float landClock;
        /// <summary>One pattern step per 1/18 s. shortcut: the original steps per frame with a frame-rate-scaled delay
        /// (driving.js: max(1, 12 / ticksPerSecond) ticks); its real frame rate is FORMATS/DECOMP follow-up 11.</summary>
        public const float SeatStepSeconds = 1f / 18f;
        /// <summary>The cockpit eye's current drop in metres (positive = down).</summary>
        public float SeatOffset => landStep > 0 && landing != null ? landing[landStep] / QuarantineWorld.EngineUnitsPerMetre : 0f;

        void SeatTick(float dt)
        {
            if (landStep == 0 || landing == null) return;
            landClock += dt;
            while (landClock >= SeatStepSeconds && landStep > 0)
            {
                landClock -= SeatStepSeconds;
                landStep++;
                if (landStep >= landing.Length || landing[landStep] == 99) landStep = 0;
            }
        }

        /// <summary>F1 / F2 / F3: -1 looking out of the left window, 0 ahead, 1 right (cockpit view). The dash hides; with a side arm
        /// the side view is the drive-by screen (<see cref="DriveBy"/>).</summary>
        public int SideLook { get; set; }
        /// <summary>The Original dash is showing this frame (cockpit view, looking ahead).</summary>
        public bool DashShown { get; private set; }
        DriveBy driveBy;

        /// <summary>Step 19: B held. The camera turns round (the dash and the rear inset hide meanwhile).</summary>
        public bool LookingBack { get; set; }
        /// <summary>Step 19 rear-view inset camera (null until the setting is first on).</summary>
        public Camera RearCamera { get; private set; }
        /// <summary>Draws only the inset's dark frame (clears a slightly larger rect, renders nothing).</summary>
        public Camera RearFrame { get; private set; }
        /// <summary>Step 19: the player's cab sprite, shown in the chase view only.</summary>
        public GameObject CabSprite { get; private set; }
        float chaseYaw = float.NaN;

        /// <summary>Rear inset in dash pixels (top-down): the top of the windscreen under the cables, clear of every readout and
        /// the radar (x 181-214, y 6-29) and left of the uzi (x 206+, y 72+). Our design.</summary>
        public static readonly RectInt RearInsetDash = new RectInt(124, 54, 72, 24);
        /// <summary>Rear inset in the Clean HUD: top centre, as a viewport rect.</summary>
        public static readonly Rect RearInsetClean = Rect.MinMaxRect(0.38f, 0.85f, 0.62f, 0.97f);

        /// <summary>Camera pose and projection for the current mode. Public so batch renders can call it outside play mode.</summary>
        public void PlaceCamera()
        {
            bool chase = mode == Mode.Cab && Settings.view == CameraView.Chase;
            if (mode == Mode.Cab && chase)
            {
                // Chase camera (our design): behind and above the cab, yaw lagging a little in play mode.
                float target = cab.transform.eulerAngles.y + (LookingBack ? 180f : 0f);
                chaseYaw = float.IsNaN(chaseYaw) || !Application.isPlaying || Mathf.Abs(Mathf.DeltaAngle(chaseYaw, target)) > 120f
                    ? target : Mathf.LerpAngle(chaseYaw, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
                var back = Quaternion.Euler(0, chaseYaw, 0) * Vector3.back;
                var focus = cab.transform.position + Vector3.up * 0.5f;
                var eye = focus + back * cab.tuning.chaseDistance + Vector3.up * cab.tuning.chaseHeight;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - back * 4f - eye));
            }
            else if (mode == Mode.Cab)
            {
                chaseYaw = float.NaN;
                cam.transform.SetPositionAndRotation(cab.transform.position - Vector3.up * SeatOffset, // eye = cab origin + seat bump (driving.js:485-488)
                    cab.transform.rotation * Quaternion.Euler(0, LookingBack ? 180 : SideLook * 90, 0));
            }
            PlaceCabSprite(chase);
            if (mode == Mode.Cab && damage != null && damage.Shake > 0 && Settings.screenShake)
            {
                // Impact shake, our design: smooth noise, up to 0.2 m and 3° at a full-strength hit.
                float k = damage.Shake * damage.Shake, t = Time.time * 25f;
                float nx = Mathf.PerlinNoise(t, 0.3f) - 0.5f, ny = Mathf.PerlinNoise(0.7f, t) - 0.5f, nr = Mathf.PerlinNoise(t, 5.1f) - 0.5f;
                cam.transform.SetPositionAndRotation(cam.transform.position + cam.transform.rotation * new Vector3(nx, ny, 0) * (0.4f * k),
                    cam.transform.rotation * Quaternion.Euler(ny * 6f * k, nx * 6f * k, nr * 6f * k));
            }
            bool dash = mode == Mode.Cab && !chase && !LookingBack && SideLook == 0 && Settings.hud == HudMode.Original && cockpit.Loaded;
            if (driveBy == null) TryGetComponent(out driveBy);
            bool door = driveBy != null && driveBy.DoorShown; // the original's side view: LDOOR35 framing, the same DOS projection
            cockpit.stretch = Settings.hudStretch;
            cockpit.SetVisible(dash);
            DashShown = dash;
            cockpit.UpdateBox(cam.aspect);
            cam.ResetProjectionMatrix();
            if (dash || door)
            {
                // The DOS framing under the dash: 64° across the dash width and 2·atan(100/256) ≈ 42.7° across the screen height,
                // so the window shows what the original showed (including its 1.2:1 pixel stretch).
                cam.fieldOfView = 2f * Mathf.Atan(DosTanHalfV) * Mathf.Rad2Deg;
                var p = cam.projectionMatrix;
                p.m00 = cockpit.BoxHalfWidth(cam.aspect) / DosTanHalfH;
                cam.projectionMatrix = p;
            }
            else cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(Mathf.Clamp(Settings.fov, 20f, 150f), 4f / 3f);
            PlaceRearCamera(mode == Mode.Cab && !chase && !LookingBack && SideLook == 0 && Settings.rearView, dash);
        }

        void PlaceCabSprite(bool show)
        {
            if (show && CabSprite == null && TryGetComponent<TrafficSystem>(out var traffic)) // null until traffic built its banks
                CabSprite = traffic.MakePlayerCab(cab.transform, cab.tuning.rideHeight);
            if (CabSprite != null && CabSprite.activeSelf != show) CabSprite.SetActive(show);
            if (show && CabSprite != null) CabSprite.GetComponent<DirectionalBillboard>().Face(cam.transform.position);
        }

        void PlaceRearCamera(bool show, bool dash)
        {
            if (!show) { if (RearCamera != null) RearCamera.enabled = RearFrame.enabled = false; return; }
            if (RearCamera == null)
            {
                Camera Make(string name)
                {
                    var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(transform, false);
                    return go.AddComponent<Camera>();
                }
                RearFrame = Make("Rear View Frame");
                RearFrame.clearFlags = CameraClearFlags.SolidColor;
                RearFrame.backgroundColor = new Color(0.16f, 0.16f, 0.16f);
                RearFrame.cullingMask = 0;
                RearCamera = Make("Rear View Camera");
            }
            var f = RearFrame;
            f.depth = cam.depth + 0.5f;
            f.rect = dash ? cockpit.DashToViewport(new RectInt(RearInsetDash.x - 2, RearInsetDash.y - 2, RearInsetDash.width + 4, RearInsetDash.height + 4), cam.aspect)
                          : Rect.MinMaxRect(RearInsetClean.xMin - 0.004f, RearInsetClean.yMin - 0.007f, RearInsetClean.xMax + 0.004f, RearInsetClean.yMax + 0.007f);
            f.targetTexture = cam.targetTexture;
            f.enabled = true;
            var rc = RearCamera;
            rc.CopyFrom(cam);
            rc.ResetProjectionMatrix();
            rc.cullingMask = cam.cullingMask & ~(1 << CockpitOverlay.OverlayLayer); // no dash inside the inset
            rc.depth = cam.depth + 1;                      // drawn after the main view, over its corner
            rc.fieldOfView = 30f;                          // our design: a narrow, mirror-like view
            rc.rect = dash ? cockpit.DashToViewport(RearInsetDash, cam.aspect) : RearInsetClean;
            rc.ResetAspect();
            rc.transform.SetPositionAndRotation(cab.transform.position, cab.transform.rotation * Quaternion.Euler(0, 180, 0));
            rc.enabled = true;
        }

        /// <summary>Batch/test hook: replaces the settings object (e.g. one loaded under a test prefix).</summary>
        public void UseSettings(GameSettings s) { Settings = s; }
    }
}
