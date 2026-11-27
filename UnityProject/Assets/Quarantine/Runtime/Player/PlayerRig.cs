using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// The Player prefab's brain: reads the QuarantineControls actions, drives the hovercab or the free-fly camera, places the
    /// camera, and owns the settings. F1 free-fly on/off (cab stays put), F2 cab ↔ free-fly (leaving fly drops the cab where
    /// the camera is), F3 debug HUD, H original HUD ↔ clean, Esc settings menu.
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

        InputAction throttle, steer, move, look, upDown, fast, hop, scroll, toggleFly, toggleCab, toggleDebug, toggleHud, menu;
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
            if (CampaignState.Active && !TryGetComponent<CampaignDirector>(out _)) gameObject.AddComponent<CampaignDirector>().rig = this; // step 24
            var map = controls.FindActionMap("Player", true);
            InputAction A(string n) => map.FindAction(n, true);
            throttle = A("Throttle"); steer = A("Steer"); move = A("Move"); look = A("Look"); upDown = A("UpDown");
            fast = A("Fast"); hop = A("Hop"); scroll = A("Scroll"); toggleFly = A("ToggleFly"); toggleCab = A("ToggleCab");
            toggleDebug = A("ToggleDebug"); toggleHud = A("ToggleHud"); menu = A("Menu");
            map.Enable();
        }

        void Start()
        {
            cab.EnsureProbe();
            // Both paths spawn the Player at the district's Spawn and the root never moves (the cab and camera are children).
            cab.Teleport(transform.position, transform.eulerAngles.y);
            try { cockpit.Load(QuarantinePaths.Open()); }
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
                if (hop.WasPressedThisFrame()) hopQueued = true;
            }
            Cursor.lockState = MenuOpen || !Application.isFocused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = MenuOpen;

            var input = new HovercabInput();
            if (mode == Mode.Cab && !MenuOpen && (damage == null || !damage.IsWrecked))
            {
                input.throttle = throttle.ReadValue<float>();
                input.steer = steer.ReadValue<float>();
                input.hop = hopQueued;
            }
            if (cab.Advance(Time.deltaTime, input) > 0) hopQueued = false;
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

        /// <summary>Camera pose and projection for the current mode. Public so batch renders can call it outside play mode.</summary>
        public void PlaceCamera()
        {
            if (mode == Mode.Cab) cam.transform.SetPositionAndRotation(cab.transform.position, cab.transform.rotation); // eye = cab origin (driving.js:485-488)
            if (mode == Mode.Cab && damage != null && damage.Shake > 0 && Settings.screenShake)
            {
                // Impact shake, our design: smooth noise, up to 0.2 m and 3° at a full-strength hit.
                float k = damage.Shake * damage.Shake, t = Time.time * 25f;
                float nx = Mathf.PerlinNoise(t, 0.3f) - 0.5f, ny = Mathf.PerlinNoise(0.7f, t) - 0.5f, nr = Mathf.PerlinNoise(t, 5.1f) - 0.5f;
                cam.transform.SetPositionAndRotation(cam.transform.position + cam.transform.rotation * new Vector3(nx, ny, 0) * (0.4f * k),
                    cam.transform.rotation * Quaternion.Euler(ny * 6f * k, nx * 6f * k, nr * 6f * k));
            }
            bool dash = mode == Mode.Cab && Settings.hud == HudMode.Original && cockpit.Loaded;
            cockpit.stretch = Settings.hudStretch;
            cockpit.SetVisible(dash);
            cockpit.UpdateBox(cam.aspect);
            cam.ResetProjectionMatrix();
            if (dash)
            {
                // The DOS framing under the dash: 64° across the dash width and 2·atan(100/256) ≈ 42.7° across the screen height,
                // so the window shows what the original showed (including its 1.2:1 pixel stretch).
                cam.fieldOfView = 2f * Mathf.Atan(DosTanHalfV) * Mathf.Rad2Deg;
                var p = cam.projectionMatrix;
                p.m00 = cockpit.BoxHalfWidth(cam.aspect) / DosTanHalfH;
                cam.projectionMatrix = p;
            }
            else cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(Mathf.Clamp(Settings.fov, 20f, 150f), 4f / 3f);
        }

        /// <summary>Batch/test hook: replaces the settings object (e.g. one loaded under a test prefix).</summary>
        public void UseSettings(GameSettings s) { Settings = s; }
    }
}
