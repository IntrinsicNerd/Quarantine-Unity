using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Quarantine
{
    public enum HudMode { Original, Clean }
    /// <summary>The Visual Mode (step 10b). Original must render exactly as before 10b; every EnhancedSettings effect is ignored in it.</summary>
    public enum LightingPreset { Original, Enhanced }
    public enum Tonemap { Neutral, ACES }
    public enum ColorGrade { OriginalIsh, NeonNoir, Smog }
    public enum DisplayFilter { None, CRT, VGA }
    /// <summary>Hardware multisampling (samples per pixel): smooths polygon edges.</summary>
    public enum Msaa { Off = 1, MSAA2x = 2, MSAA4x = 4, MSAA8x = 8 }
    /// <summary>Post-process anti-aliasing on the camera (URP). TAA can't combine with MSAA (URP turns MSAA off for it).</summary>
    public enum PostAA { Off, FXAA, SMAALow, SMAAMedium, SMAAHigh, TAA }
    public enum TimeOfDay { Day, Dusk, Night }
    /// <summary>Step 12. Free Roam: every district open, no missions. A later Campaign adds its own rules; gameplay features read this.</summary>
    public enum GameMode { FreeRoam, Campaign }
    /// <summary>Step 14. Reduced = corpse frame only, no gibs or splat.</summary>
    public enum Gore { Full, Reduced }
    /// <summary>Step 15 (BACKLOG Q4). Calm = the step 08 AI; Original = a share of drivers chase, ram and drop mines.</summary>
    public enum Aggression { Calm, Original }
    /// <summary>Step 22. Fixed = the hostile share is the slider; Reactive = it follows heat (AggressionHeat, our design).</summary>
    public enum AggressionSource { Fixed, Reactive }
    /// <summary>Step 15. Auto = Mines + guns with Car AI Original or Smart, Off in Calm and Gentle.</summary>
    public enum Hazards { Auto, Off, Mines, MinesAndGuns }
    public enum Ammo { Limited, Unlimited }
    /// <summary>Step 19 (BACKLOG Q2). Arcade = the step 07 grip (default, the user likes it); Original = the cab drifts.</summary>
    public enum Handling { Arcade, Original }
    /// <summary>Which rule a gameplay system follows: the one decoded from SKIPIT.EXE, or our earlier design.</summary>
    public enum Rules { Original, Ours }
    /// <summary>Step 19. Chase = third person behind the cab sprite (CAB1SPR).</summary>
    public enum CameraView { Cockpit, Chase }
    /// <summary>Step 19: the fare line again as large text under the passenger screen. Off = only the original's pixel font.</summary>
    public enum Subtitles { Off, Small, Medium, Large }

    /// <summary>Step 10b per-effect toggles. Contract shared by the post/retro lane and the lighting/materials lane:
    /// read <see cref="GameSettings.enhanced"/> in a <see cref="GameSettings.Applied"/> handler; never write here from effect code.</summary>
    [Serializable]
    public sealed class EnhancedSettings
    {
        // Post-processing (URP Volume)
        public Tonemap tonemap = Tonemap.Neutral;
        public ColorGrade grade = ColorGrade.OriginalIsh;
        public bool bloom = true, ssao = true, vignette = true, filmGrain, motionBlur, chromaticAberration;
        /// <summary>How much of the motion blur reaches the Original dash (0 = none, 1 = as the scene; user: full blur made the
        /// wayfinder unreadable).</summary>
        [Range(0, 1)] public float dashMotionBlur = 0.3f;
        public bool upscaler = true;            // STP when render scale < 1
        // Materials (import-time derived maps)
        public bool emissive = true;
        [Range(0, 2)] public float normalStrength = 0.5f;   // 0 = off
        public bool roughness = true;
        // Lighting
        public TimeOfDay timeOfDay = TimeOfDay.Night;
        public bool streetLights = true, headlights = true, shadows = true;
        // Atmosphere
        public bool fog = true;
        public float fogDensity = 0.004f;
        public bool volumetrics, rain;
    }

    /// <summary>Player-facing settings. One JSON blob in PlayerPrefs under <c>prefix + "Settings"</c>; everything applies live.</summary>
    [Serializable]
    public sealed class GameSettings
    {
        public const string DefaultPrefix = "Quarantine.";
        public const string MipBiasProperty = "_QuarantineMipBias";
        public const string AlphaToMaskProperty = "_QuarantineAlphaToMask";
        public const string EnhancedKeyword = "QUARANTINE_ENHANCED";
        public const string DepthShadeKeyword = "QUARANTINE_DEPTHSHADE";

        public GameMode gameMode = GameMode.FreeRoam;
        // Display
        public int width, height;              // 0 = keep the current resolution
        public FullScreenMode fullScreenMode = FullScreenMode.FullScreenWindow;
        public bool vSync = true;
        public int frameCap;                    // 0 = unlimited
        // Camera
        [Tooltip("Horizontal FOV at 4:3 (Hor+ on wider screens). 64 = the DOS renderer (2·atan(160/256)).")]
        public float fov = 64f;
        public float drawDistance = 10000f;
        public HudMode hud = HudMode.Original;
        public bool hudStretch;                 // false = pillarbox the 4:3 dash
        public bool keyHints = true;            // the key-hint line along the bottom (Ctrl+F5 toggles)
        // Look
        public bool fog;
        public float fogDistance = 400f;
        public bool mipmaps = true;
        /// <summary>S10-T06: walls and floors from tools/upscale_textures.ps1's set (persistentDataPath/Upscaled), on the next district load.</summary>
        public bool upscaledTextures = false;
        [Tooltip("Step 20: roofs on enclosed buildings (Seabrook's infill). The original never shows roofs (its camera stays below them).")]
        public bool roofFill = true;
        [Tooltip("Step 20: Original mode darkens with distance toward the district's DATA%d.DAT colour, like the DOS 16 palette remaps.")]
        public bool depthShade = true;
        [Tooltip("Metres at which distance darkening is complete. 108 = the DOS renderer (band 63 at 4·depth/110, 16 units per metre); UnlimitedShadeReach or more = no darkening (unlimited view).")]
        public float depthShadeReach = DosShadeReach;
        public const float DosShadeReach = 63f * 110f / 64f;
        /// <summary>The reach slider's top: unlimited, i.e. no distance darkening at all.</summary>
        public const float UnlimitedShadeReach = 5000f;
        [Tooltip("Step 20: the district's *SKY.IMG panorama behind the city (SCITY: flat colour). Off = the plain dark sky.")]
        public bool skyPanorama = true;
        [Tooltip("Step 20: wall textures cycle through their ANIM%d.DAT frames on the original's clock. Off = first frame.")]
        public bool animatedWalls = true;
        public float renderScale = 1f;          // > 1 = supersampling (URP's ceiling is 2: 4 samples per pixel)
        // Anti-aliasing (2026-11-28 user request: as much as possible). MSAA 4x is what every build had before.
        public Msaa msaa = Msaa.MSAA4x;
        public PostAA postAA = PostAA.Off;
        public bool smoothSprites = false;      // alpha-to-coverage on cut-out sprites and walls (needs MSAA)
        public LightingPreset lighting = LightingPreset.Original;   // the Visual Mode
        public EnhancedSettings enhanced = new EnhancedSettings();
        public DisplayFilter display = DisplayFilter.None;          // retro filter, works in either Visual Mode
        // World (pedestrians: step 09)
        public bool traffic = true, pedestrians = true;
        [Tooltip("Cars per road cell (TRAFFIC.md: Calm ≈ 1/8, Original ≈ 1/3).")]
        public float trafficDensity = 0.125f;
        [Tooltip("Cars live within this many metres of the camera; 0 = the whole district.")]
        public float trafficRadius;
        public int trafficMaxCars = 150;
        [Tooltip("Peds per walkway node within the radius (a road cell has about 4-8 nodes).")]
        public float pedDensity = 0.05f;
        [Tooltip("Peds live within this many metres of the camera (they are too small to see much further).")]
        public float pedRadius = 250f;
        public int pedMax = 150;
        // Free Roam gameplay (step 13)
        public float damageMultiplier = 1f;     // 0 = invulnerable; Settings "Cab durability" offers 2 / 1 / 0.5 / 0.25 / 0.1 / 0
        [Tooltip("Crash damage: Original = the decoded rule (walls cost speed/16 points of 400 head-on, nothing glancing; cars only on side hits). Ours = step 13's curve.")]
        public Rules crashDamage = Rules.Original;
        public bool screenShake = true, flashes = true;
        // Pedestrian hits (step 14). Off = the cab passes through peds, as before.
        public bool pedHits = true;
        [Tooltip("Pedestrian hits: Original = the decoded rule (every contact kills and halves the cab's speed; gibs from 22.6 m/s). Ours = step 14's shove under 8 m/s, gibs over 20 m/s.")]
        public Rules pedHitRule = Rules.Original;
        public Gore gore = Gore.Full;
        public float corpseSeconds = 60f;      // corpses and splats fade after this; at most 30 at once
        // Hostile traffic and hazards (step 15)
        [Tooltip("Step 15 setting, read only to migrate old saves into carAi.")]
        public Aggression aggression = Aggression.Calm;
        public float hostileShare = 0.3f;       // share of hostile drivers in Original
        public Hazards hazards = Hazards.Auto;
        public bool enemyWeapons = true;        // roadmap B1: Original cars fire their ENEMY.ENC weapons
        public bool markerActors = true;
        /// <summary>Step 24 (our design, user request): the exit gate refuses every code until the district's password has
        /// been unlocked in play (its last job won, step 27). Off = any code works, as in the original.</summary>
        public bool requireEarnedPasswords = false;
        /// <summary>New campaigns get their own generated exit passwords (PasswordGenerator; user request 2026-11-28): the special
        /// jobs hand them over in place of the original ones, and the original passwords and codes don't open the gates.</summary>
        public bool dynamicPasswords = false;        // roadmap B2: MAP-marker cars and pedestrians in the Original car profile
        public Hazards EffectiveHazards => hazards != Hazards.Auto ? hazards : carAi == AiProfile.Original || carAi == AiProfile.Smart ? Hazards.MinesAndGuns : Hazards.Off;
        // AI profiles (step 22): "Traffic aggression" became Car AI.
        public AiProfile carAi = AiProfile.Original, pedAi = AiProfile.Original; // first launch = the original game (2026-11-28 user)
        public int aiVersion;                   // 0 = saved before step 22 (migrate aggression)
        // Reactive aggression (step 22, our design): heat from violence drives the hostile share; it decays after a quiet time.
        public AggressionSource aggressionSource = AggressionSource.Fixed;
        public float heatQuietSeconds = 30f, heatDecaySeconds = 120f; // decay = seconds from full heat to 0
        // Audio
        public float masterVolume = 1f, effectsVolume = 0.8f, musicVolume = 0.6f;
        /// <summary>Extra level for your own music files, on top of the music volume (user: they play much louder than the CD).</summary>
        public float customMusicVolume = 0.45f;
        /// <summary>Settings migrations: 1 = Free Roam weapons default on (saves from before 2026-11-28 had them off).</summary>
        public int settingsVersion;
        public MusicSource musicSource = MusicSource.CD; // legacy (before step 21): migrated into the two toggles on Load
        // Music jukebox (step 21): both on = one combined library, both off = no music
        public bool musicOriginal = true, musicCustom = false;
        public bool musicShuffle = false, musicRepeatOne = false;
        public List<string> musicExcluded = new List<string>(); // track keys ("cd:02", "file:<full path>"), never played
        public List<MusicFolder> musicFolders = new List<MusicFolder>(); // custom music: any number of folders (albums), each scanned with its subfolders
        // Map and radar (step 16)
        public float radarRange = 44f;         // m, dash radar radius: the original's ~700 units (relative position >> 6 within ±11 px)
        // Steering wheel (step 30, our design): calibrated axes (Settings ▸ Wheel); direct = the cab follows the wheel with no ramp
        public WheelAxis wheelSteer = new WheelAxis(), wheelThrottle = new WheelAxis(), wheelBrake = new WheelAxis();
        public bool wheelDirect = true;
        public bool colourBlindRadar;          // step 29: cars blue instead of red on both radars (red/yellow is the hard pair for red-green colour blindness)
        // Free Roam fares (step 17): no story, nothing fails
        public bool fares = true;              // off = hailers do not wave and nobody gets in
        public bool fareTimer = false;         // on = a timer with a tip for arriving fast
        // Weapons sandbox (step 18): guessed stats until the originals are decoded
        public bool battery = true;
        public bool drowning = true;           // landing in Park / Wharf water ends the run (the original's "Case Closed")            // off-road battery power (the dash's red counter); off = unlimited
        public bool weapons = true;            // Free Roam starts with every weapon (user request 2026-11-28)
        public Ammo ammo = Ammo.Limited;
        // Quality-of-life toggles (step 19). Defaults are the original game's.
        public float bounce = 0.25f;           // head-on wall rebound (BACKLOG Q1): 0.25 = the original (driving.js:467) … 0 = soft
        public Handling handling = Handling.Original; // first launch = the original game (2026-11-28 user)
        public bool rearView = false;          // rear camera inset (cockpit view only); B = hold to look back
        public CameraView view = CameraView.Cockpit; // V switches
        public Subtitles subtitles = Subtitles.Off;
        // Clean HUD and route guidance (step 23)
        public float hudScale = 1f, hudOpacity = 0.9f;
        public CleanHudElements hudShow = new CleanHudElements();
        public GuidanceStyle guidance = GuidanceStyle.Off; // off by default
        [Tooltip("CD image: a .cue file or the folder holding it (BIN/CUE with audio tracks). Empty = %QUARANTINE_CD_DIR%.")]
        public string cdPath = "";
        public string musicFolder = ""; // legacy single folder (before musicFolders): moved into the list on Load

        [NonSerialized] public string prefix = DefaultPrefix;

        /// <summary>Raised at the end of every <see cref="Apply"/>; step-10b effects subscribe and read the settings.</summary>
        public static event Action<GameSettings, Camera> Applied;

        public bool IsEnhanced => lighting == LightingPreset.Enhanced;

        public static GameSettings Load(string prefix = DefaultPrefix)
        {
            var s = new GameSettings();
            string json = PlayerPrefs.GetString(prefix + "Settings", "");
            if (json.Length > 0)
            {
                try
                {
                    JsonUtility.FromJsonOverwrite(json, s);
                    if (!json.Contains("\"musicOriginal\"")) // saved before step 21: map the old single source onto the toggles
                    { s.musicOriginal = s.musicSource == MusicSource.CD; s.musicCustom = s.musicSource == MusicSource.Folder; }
                    if (!string.IsNullOrWhiteSpace(s.musicFolder))
                    {
                        if (!s.musicFolders.Exists(f => f.path == s.musicFolder)) s.musicFolders.Add(new MusicFolder { path = s.musicFolder });
                        s.musicFolder = "";
                    }
                }
                catch (Exception e) { Debug.LogWarning("Quarantine: settings reset, could not read them: " + e.Message); }
            }
            s.prefix = prefix;
            CommandLineOverrides(s);
            if (s.settingsVersion < 1) { s.weapons = true; s.settingsVersion = 1; } // the old default kept Free Roam unarmed
            if (s.aiVersion < 1) { if (s.aggression == Aggression.Original) s.carAi = AiProfile.Original; s.aiVersion = 1; }
            return s;
        }

        /// <summary>Debug: <c>-settingsJson '{"msaa":8}'</c> overrides fields for this run only (screenshots, benchmarks of a
        /// setting); the settings are then never saved.</summary>
        public static void CommandLineOverrides(GameSettings s)
        {
            var args = Environment.GetCommandLineArgs();
            int oi = Array.IndexOf(args, "-settingsJson");
            if (oi < 0 || oi + 1 >= args.Length) return;
            try { JsonUtility.FromJsonOverwrite(args[oi + 1], s); s.prefix = ""; Debug.Log("Quarantine: settings overridden for this run: " + args[oi + 1]); }
            catch (Exception e) { Debug.LogWarning("Quarantine: -settingsJson ignored: " + e.Message); }
        }

        public void Save()
        {
            if (prefix.Length == 0) return; // -settingsJson run: keep the player's saved settings as they were
            PlayerPrefs.SetString(prefix + "Settings", JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        static UniversalRenderPipelineAsset runtimeUrp;

        /// <summary>Applies everything that isn't read per frame by <see cref="PlayerRig"/> (FOV, HUD).</summary>
        public void Apply(Camera cam)
        {
            if (width > 0 && height > 0 && (Screen.width != width || Screen.height != height || Screen.fullScreenMode != fullScreenMode))
                Screen.SetResolution(width, height, fullScreenMode);
            else if (Screen.fullScreenMode != fullScreenMode) Screen.fullScreenMode = fullScreenMode;
            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = frameCap > 0 ? frameCap : -1;

            if (cam != null) cam.farClipPlane = Mathf.Max(10f, drawDistance);
            foreach (var rs in UnityEngine.Object.FindObjectsByType<QuarantineRenderSettings>())
            {
                rs.fog = fog;
                rs.fogEnd = Mathf.Max(1f, fogDistance);
                rs.fogStart = rs.fogEnd * 0.25f;
                rs.Apply();
            }
            bool shadeOn = false;
            foreach (var dr in UnityEngine.Object.FindObjectsByType<DistrictRoot>())
            {
                foreach (var roof in dr.roofs) if (roof != null && roof.activeSelf != roofFill) roof.SetActive(roofFill);
                if (dr.sky != null && dr.sky.activeSelf != skyPanorama) dr.sky.SetActive(skyPanorama);
                var wa = dr.GetComponent<WallAnimator>();
                if (wa != null && wa.animate != animatedWalls) wa.SetAnimate(animatedWalls);
                if (dr.shadeBands != null && dr.shadeBands.Length == 64)
                {
                    Shader.SetGlobalColor("_QuarantineShadeColor", dr.shadeColor);
                    Shader.SetGlobalFloatArray("_QuarantineShadeBands", dr.shadeBands);
                    Shader.SetGlobalFloat("_QuarantineShadeScale", depthShadeReach >= UnlimitedShadeReach ? 0f : 63f / Mathf.Max(10f, depthShadeReach)); // 0 = band 0 = no blend
                    shadeOn = depthShade;
                }
            }
            if (shadeOn && lighting == LightingPreset.Original) Shader.EnableKeyword(DepthShadeKeyword); else Shader.DisableKeyword(DepthShadeKeyword);
            // The arrays carry baked mips; "off" pins sampling to level 0 with a large negative bias (District.shader).
            Shader.SetGlobalFloat(MipBiasProperty, mipmaps ? 0f : -16f);
            if (lighting == LightingPreset.Enhanced) Shader.EnableKeyword(EnhancedKeyword); else Shader.DisableKeyword(EnhancedKeyword);

            // Render scale lives on the URP asset; change a runtime copy so the tracked asset never gets dirtied.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                if (urp != runtimeUrp)
                {
                    var original = QualitySettings.renderPipeline;
                    runtimeUrp = UnityEngine.Object.Instantiate(urp);
                    runtimeUrp.name = urp.name + " (runtime)";
                    QualitySettings.renderPipeline = runtimeUrp;
                    // Quality settings are a project asset in the editor: put the tracked URP asset back when play mode ends.
                    Application.quitting += () => { QualitySettings.renderPipeline = original; runtimeUrp = null; };
                }
                runtimeUrp.renderScale = Mathf.Clamp(renderScale, 0.25f, 2f);
                runtimeUrp.msaaSampleCount = (int)msaa;
            }
            if (cam != null) cam.allowMSAA = msaa != Msaa.Off;
            // District.shader / Vehicle.shader: coverage from a smoothed alpha instead of a hard clip. Only with MSAA (and not TAA,
            // which turns MSAA off); without it the hard clip stays.
            Shader.SetGlobalFloat(AlphaToMaskProperty, smoothSprites && msaa != Msaa.Off && postAA != PostAA.TAA ? 1f : 0f);
            Applied?.Invoke(this, cam);
        }
    }

    /// <summary>Step 23: which Clean HUD elements are shown (all on by default).</summary>
    [Serializable] public sealed class CleanHudElements { public bool integrity = true, speed = true, compass = true, money = true, clock = true, fare = true, weapon = true, radar = true, warning = true, battery = true, passenger = true; }

    /// <summary>One custom music folder (step 21): an album or a whole collection; off = kept in the list but not played.</summary>
    [Serializable] public sealed class MusicFolder { public string path = ""; public bool enabled = true; }
}
