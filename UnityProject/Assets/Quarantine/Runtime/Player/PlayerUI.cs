using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.UIElements;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    /// <summary>UI Toolkit settings menu (Esc) and debug HUD (F3), built in code on the prefab's UIDocument.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class PlayerUI : MonoBehaviour
    {
        public PlayerRig rig;

        VisualElement menu;
        Label debug, hint, bench;
        DistrictRoot district;
        TrafficSystem traffic;
        float fpsTimer; int fpsFrames; float fps;
        WeaponSystem weapons;
        /// <summary>Step 23 Clean HUD overlay.</summary>
        public CleanHud Hud { get; private set; }
        const string KeyHintsToggle = "key-hints-toggle";
        const string Hint = "Esc pause · M map · Space hood guns · Ctrl/LMB special · Alt next weapon · F1/F2/F3 look left/ahead/right (side: Uzi + mouse aim) · Z hop · E eject · Y/N fare · B look back · V cockpit/chase · H HUD · C/X track · Ctrl+F1 fly · Ctrl+F5 hide hints";

        void Start() // not OnEnable: PlayerRig.Awake must have loaded the settings first
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            Hud = new CleanHud(rig); // step 23, first so every menu draws over it
            root.Add(Hud.Root);
            debug = new Label { name = "debug-hud" };
            debug.style.position = Position.Absolute; debug.style.left = 8; debug.style.top = 8;
            debug.style.color = Color.white; debug.style.backgroundColor = new Color(0, 0, 0, 0.6f);
            debug.style.paddingLeft = debug.style.paddingRight = 6; debug.style.paddingTop = debug.style.paddingBottom = 4;
            debug.style.fontSize = 13;
            root.Add(debug);
            hint = new Label(Hint);
            hint.style.position = Position.Absolute; hint.style.right = 8; hint.style.bottom = 6;
            hint.style.color = new Color(1, 1, 1, 0.5f); hint.style.fontSize = 11;
            root.Add(hint);
            bench = new Label { name = "benchmark-result" };
            bench.style.position = Position.Absolute; bench.style.left = 8; bench.style.bottom = 6;
            bench.style.color = Color.white; bench.style.backgroundColor = new Color(0, 0, 0, 0.6f);
            bench.style.paddingLeft = bench.style.paddingRight = 6; bench.style.paddingTop = bench.style.paddingBottom = 4;
            bench.style.fontSize = 14; bench.style.display = DisplayStyle.None;
            root.Add(bench);
            traffic = rig.GetComponent<TrafficSystem>();
            pause = Menus.Panel("pause-menu", "Paused");
            pause.Add(Menus.Button("Resume (Esc)", () => { rig.MenuOpen = false; Refresh(); }));
            pause.Add(Menus.Button("Map (Tab / M)", () => { rig.MenuOpen = false; Refresh(); rig.GetComponent<MapScreen>()?.Open(); }));
            pause.Add(Menus.Button("Music", () => Show(Page.Music)));
            if (!CampaignState.Active) pause.Add(Menus.Button("Change district", () => Show(Page.Districts))); // the campaign moves on by the exit gates
            else pause.Add(Menus.Button("Save / Load", () => Show(Page.Saves))); // step 28
            pause.Add(Menus.Button("Settings", () => Show(Page.Settings)));
            pause.Add(Menus.Button("Quit to title", FreeRoam.QuitToTitle));
            root.Add(pause);
            menu = BuildSettings(rig.Settings, () => { rig.ApplySettings(); rig.Settings.Save(); }, traffic, () => RunBenchmark(), () => Show(Page.Pause));
            menu.Q("settings-tab-Audio").Add(Menus.Button("Music track list", () => Show(Page.Music))); // in-game only (needs the MusicPlayer)
            root.Add(menu);
            rig.Changed += Refresh;
            Refresh();
        }

        public enum Page { Pause, Settings, Districts, Music, Saves }
        public Page CurrentPage { get; private set; }
        VisualElement pause, districts, musicPage, savesPage;

        /// <summary>Step 28: one row per slot (its summary, Save, Load); rebuilt each time it opens so the summaries are current.</summary>
        VisualElement BuildSaves()
        {
            var panel = Menus.Panel("saves-menu", "Save / Load", 560);
            bool wrecked = rig.damage != null && rig.damage.IsWrecked;
            foreach (var slot in CampaignSaves.Slots)
            {
                var l = new Label(CampaignSaves.Describe(slot)); l.style.color = Color.white; l.style.marginTop = 10;
                panel.Add(l);
                var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row;
                if (slot != CampaignSaves.Auto)
                {
                    var save = Menus.Button("Save here", () => { CampaignSaves.Save(slot, rig.damage != null ? rig.damage.Integrity : 100); Show(Page.Saves); });
                    save.SetEnabled(!wrecked);
                    save.style.flexGrow = 1; row.Add(save);
                }
                var load = Menus.Button("Load", () => CampaignSaves.Load(slot));
                load.SetEnabled(CampaignSaves.Exists(slot));
                load.style.flexGrow = 1; row.Add(load);
                panel.Add(row);
            }
            panel.Add(Menus.Button("Back", () => Show(Page.Pause)));
            return panel;
        }
        bool wasOpen;

        /// <summary>Switches the open pause menu to a page (the district page is built on first use: it reads the game data).</summary>
        public void Show(Page p)
        {
            if (p == Page.Districts && districts == null)
            {
                var here = FindAnyObjectByType<DistrictRoot>();
                districts = FreeRoam.DistrictSelect(here != null ? here.stem : null, FreeRoam.Go,
                    () => { rig.Respawn(); rig.MenuOpen = false; Refresh(); }, () => Show(Page.Pause));
                GetComponent<UIDocument>().rootVisualElement.Add(districts);
            }
            if (p == Page.Music && musicPage == null)
            {
                musicPage = MusicPage.Build(rig.GetComponent<MusicPlayer>(), rig.Settings, () => { rig.ApplySettings(); rig.Settings.Save(); }, () => Show(Page.Pause));
                GetComponent<UIDocument>().rootVisualElement.Add(musicPage);
            }
            if (p == Page.Saves)
            {
                savesPage?.RemoveFromHierarchy();
                savesPage = BuildSaves();
                GetComponent<UIDocument>().rootVisualElement.Add(savesPage);
            }
            CurrentPage = p;
            Refresh();
        }

        void OnDestroy() { if (rig != null) rig.Changed -= Refresh; }
        Page focusedPage;

        void Refresh()
        {
            if (menu == null) return;
            if (rig.MenuOpen && !wasOpen) CurrentPage = Page.Pause; // Esc always opens on the pause page
            if (rig.MenuOpen && (!wasOpen || CurrentPage != focusedPage))
            {
                focusedPage = CurrentPage;
                Menus.FocusFirst(CurrentPage switch { Page.Settings => menu, Page.Music => musicPage, Page.Saves => savesPage, Page.Districts => districts, _ => pause });
            }
            wasOpen = rig.MenuOpen;
            menu.style.display = rig.MenuOpen && CurrentPage == Page.Settings ? DisplayStyle.Flex : DisplayStyle.None;
            pause.style.display = rig.MenuOpen && CurrentPage == Page.Pause ? DisplayStyle.Flex : DisplayStyle.None;
            if (musicPage != null) musicPage.style.display = rig.MenuOpen && CurrentPage == Page.Music ? DisplayStyle.Flex : DisplayStyle.None;
            if (savesPage != null) savesPage.style.display = rig.MenuOpen && CurrentPage == Page.Saves ? DisplayStyle.Flex : DisplayStyle.None;
            if (districts != null) districts.style.display = rig.MenuOpen && CurrentPage == Page.Districts ? DisplayStyle.Flex : DisplayStyle.None;
            debug.style.display = rig.DebugHud ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The settings panel (pause menu and title screen). <paramref name="changed"/> applies and saves; a null
        /// <paramref name="benchmark"/> (title screen, no district loaded) hides the benchmark button.</summary>
        public static VisualElement BuildSettings(GameSettings s, System.Action changed, TrafficSystem traffic, System.Action benchmark, System.Action back)
        {
            // Tabbed: a fixed title + tab bar, one scrolling page per section, Back at the bottom. Each Section() starts a new tab
            // and everything added after it goes on that tab's page (named "settings-tab-<Section>").
            var root = new VisualElement { name = "settings-menu" };
            Menus.Style(root, 720);
            root.style.height = new Length(85, LengthUnit.Percent);
            root.Add(Menus.Heading("Settings"));
            var bar = new VisualElement(); bar.style.flexDirection = FlexDirection.Row; bar.style.flexWrap = Wrap.Wrap; bar.style.marginTop = 6; bar.style.marginBottom = 6;
            root.Add(bar);
            var pages = new System.Collections.Generic.List<(Button tab, ScrollView page)>();
            void Select(int i)
            {
                lastTab = i;
                for (int k = 0; k < pages.Count; k++)
                {
                    bool on = k == i;
                    pages[k].page.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                    pages[k].tab.EnableInClassList("q-tab--on", on);
                }
            }
            VisualElement panel = null;

            void Changed() => changed();
            void Section(string text)
            {
                var page = new ScrollView { name = "settings-tab-" + text }; page.style.flexGrow = 1;
                int i = pages.Count;
                var tab = new Button(() => Select(i)) { text = text }; tab.style.height = 28; tab.style.fontSize = 13; tab.style.marginRight = 2; tab.AddToClassList("q-tab");
                bar.Add(tab); root.Add(page); pages.Add((tab, page));
                panel = page;
            }

            Section("Display");
            var res = Screen.resolutions.Select(r => $"{r.width}x{r.height}").Distinct().Reverse().ToList();
            string cur = s.width > 0 ? $"{s.width}x{s.height}" : $"{Screen.width}x{Screen.height}";
            if (!res.Contains(cur)) res.Insert(0, cur);
            var resField = new DropdownField("Resolution", res, cur);
            resField.RegisterValueChangedCallback(e => { var p = e.newValue.Split('x'); s.width = int.Parse(p[0]); s.height = int.Parse(p[1]); Changed(); });
            panel.Add(resField);
            panel.Add(Enum("Window mode", s.fullScreenMode, v => { s.fullScreenMode = v; Changed(); }));
            panel.Add(Toggle("VSync", s.vSync, v => { s.vSync = v; Changed(); }));
            panel.Add(SliderI("Frame cap (0 = off)", s.frameCap, 0, 240, v => { s.frameCap = v; Changed(); }));

            Section("Camera");
            panel.Add(Slider("FOV (horizontal at 4:3, clean HUD / fly)", s.fov, 40, 120, v => { s.fov = v; Changed(); }));
            panel.Add(Slider("Draw distance (m)", s.drawDistance, 100, 20000, v => { s.drawDistance = v; Changed(); }));
            panel.Add(Enum("HUD", s.hud, v => { s.hud = v; Changed(); }));
            panel.Add(Toggle("Stretch dashboard to screen width", s.hudStretch, v => { s.hudStretch = v; Changed(); }));
            panel.Add(Slider("Dash radar range (m; original 44)", s.radarRange, 30, 500, v => { s.radarRange = v; Changed(); }));
            panel.Add(Toggle("Colour-blind radar (cars blue)", s.colourBlindRadar, v => { s.colourBlindRadar = v; Changed(); }));
            panel.Add(Enum("Camera view (V)", s.view, v => { s.view = v; Changed(); }));
            panel.Add(Toggle("Rear-view inset (cockpit view; B = look back)", s.rearView, v => { s.rearView = v; Changed(); }));

            // Step 23: the Clean HUD (shown when the dash is not) and route guidance.
            Section("HUD");
            panel.Add(Enum("Route guidance (to the fare destination)", s.guidance, v => { s.guidance = v; Changed(); }));
            var keyHints = Toggle("Show key hints (Ctrl+F5)", s.keyHints, v => { s.keyHints = v; Changed(); }); keyHints.name = KeyHintsToggle;
            panel.Add(keyHints);
            panel.Add(Slider("Clean HUD scale", s.hudScale, 0.5f, 2f, v => { s.hudScale = v; Changed(); }));
            panel.Add(Slider("Clean HUD opacity", s.hudOpacity, 0.2f, 1f, v => { s.hudOpacity = v; Changed(); }));
            var hs = s.hudShow;
            panel.Add(Toggle("Integrity bar", hs.integrity, v => { hs.integrity = v; Changed(); }));
            panel.Add(Toggle("Low-integrity warning", hs.warning, v => { hs.warning = v; Changed(); }));
            panel.Add(Toggle("Radar", hs.radar, v => { hs.radar = v; Changed(); }));
            panel.Add(Toggle("Compass heading", hs.compass, v => { hs.compass = v; Changed(); }));
            panel.Add(Toggle("Clock", hs.clock, v => { hs.clock = v; Changed(); }));
            panel.Add(Toggle("Speed", hs.speed, v => { hs.speed = v; Changed(); }));
            panel.Add(Toggle("Money", hs.money, v => { hs.money = v; Changed(); }));
            panel.Add(Toggle("Fare state", hs.fare, v => { hs.fare = v; Changed(); }));
            panel.Add(Toggle("Weapon and ammo", hs.weapon, v => { hs.weapon = v; Changed(); }));
            panel.Add(Toggle("Battery", hs.battery, v => { hs.battery = v; Changed(); }));
            panel.Add(Toggle("Passenger picture", hs.passenger, v => { hs.passenger = v; Changed(); }));

            Section("Graphics");
            panel.Add(Toggle("Fog", s.fog, v => { s.fog = v; Changed(); }));
            panel.Add(Slider("Fog distance (m)", s.fogDistance, 50, 5000, v => { s.fogDistance = v; Changed(); }));
            panel.Add(Toggle("Mipmaps", s.mipmaps, v => { s.mipmaps = v; Changed(); }));
            bool haveUpscaled = System.IO.Directory.Exists(System.IO.Path.Combine(Application.persistentDataPath, "Upscaled"));
            panel.Add(Toggle(haveUpscaled ? "Upscaled walls and floors (from the next district load)" : "Upscaled walls and floors (run tools/upscale_textures.ps1 first)",
                s.upscaledTextures, v => { s.upscaledTextures = v; Changed(); }));
            panel.Add(Toggle("Roof fill", s.roofFill, v => { s.roofFill = v; Changed(); }));
            panel.Add(Toggle("Distance darkening (Original mode)", s.depthShade, v => { s.depthShade = v; Changed(); }));
            var reach = Slider(ReachLabel(s.depthShadeReach), s.depthShadeReach, GameSettings.DosShadeReach, GameSettings.UnlimitedShadeReach, _ => { });
            reach.RegisterValueChangedCallback(e => { s.depthShadeReach = e.newValue; reach.label = ReachLabel(e.newValue); Changed(); });
            panel.Add(reach);
            panel.Add(Toggle("Sky panorama", s.skyPanorama, v => { s.skyPanorama = v; Changed(); }));
            panel.Add(Toggle("Animated walls", s.animatedWalls, v => { s.animatedWalls = v; Changed(); }));
            panel.Add(Slider("Render scale (above 1 = supersampling)", s.renderScale, 0.25f, 2f, v => { s.renderScale = v; Changed(); }));
            panel.Add(Enum("Anti-aliasing: MSAA", s.msaa, v => { s.msaa = v; Changed(); }));
            panel.Add(Enum("Anti-aliasing: post (TAA turns MSAA off)", s.postAA, v => { s.postAA = v; Changed(); }));
            panel.Add(Toggle("Smooth sprite and cut-out edges (needs MSAA)", s.smoothSprites, v => { s.smoothSprites = v; Changed(); }));
            panel.Add(Enum("Display filter", s.display, v => { s.display = v; Changed(); }));

            // Step 10b: Visual Mode + every EnhancedSettings toggle, greyed out in Original (where they are all ignored).
            var e = s.enhanced;
            var enhancedBox = new VisualElement();
            panel.Add(Enum("Visual mode", s.lighting, v => { s.lighting = v; enhancedBox.SetEnabled(s.IsEnhanced); Changed(); }));
            Section("Enhanced");
            panel.Add(enhancedBox);
            enhancedBox.SetEnabled(s.IsEnhanced);
            void Sub(string text) { var l = new Label(text); l.style.marginTop = 4; l.style.color = new Color(0.75f, 0.75f, 0.85f); enhancedBox.Add(l); }
            Sub("Post");
            enhancedBox.Add(Enum("Tonemapping", e.tonemap, v => { e.tonemap = v; Changed(); }));
            enhancedBox.Add(Enum("Colour grade", e.grade, v => { e.grade = v; Changed(); }));
            enhancedBox.Add(Toggle("Bloom", e.bloom, v => { e.bloom = v; Changed(); }));
            enhancedBox.Add(Toggle("Ambient occlusion (SSAO)", e.ssao, v => { e.ssao = v; Changed(); }));
            enhancedBox.Add(Toggle("Vignette", e.vignette, v => { e.vignette = v; Changed(); }));
            enhancedBox.Add(Toggle("Film grain", e.filmGrain, v => { e.filmGrain = v; Changed(); }));
            enhancedBox.Add(Toggle("Motion blur", e.motionBlur, v => { e.motionBlur = v; Changed(); }));
            enhancedBox.Add(Slider("Dashboard motion blur (0 = sharp dash)", e.dashMotionBlur, 0, 1, v => { e.dashMotionBlur = v; Changed(); }));
            enhancedBox.Add(Toggle("Chromatic aberration", e.chromaticAberration, v => { e.chromaticAberration = v; Changed(); }));
            enhancedBox.Add(Toggle("STP upscaler (render scale < 1)", e.upscaler, v => { e.upscaler = v; Changed(); }));
            Sub("Materials");
            enhancedBox.Add(Toggle("Emissive windows / signs", e.emissive, v => { e.emissive = v; Changed(); }));
            enhancedBox.Add(Slider("Normal map strength (0 = off)", e.normalStrength, 0, 2, v => { e.normalStrength = v; Changed(); }));
            enhancedBox.Add(Toggle("Roughness", e.roughness, v => { e.roughness = v; Changed(); }));
            Sub("Lighting");
            enhancedBox.Add(Enum("Time of day", e.timeOfDay, v => { e.timeOfDay = v; Changed(); }));
            enhancedBox.Add(Toggle("Street lights", e.streetLights, v => { e.streetLights = v; Changed(); }));
            enhancedBox.Add(Toggle("Headlights", e.headlights, v => { e.headlights = v; Changed(); }));
            enhancedBox.Add(Toggle("Shadows", e.shadows, v => { e.shadows = v; Changed(); }));
            Sub("Atmosphere");
            enhancedBox.Add(Toggle("Fog", e.fog, v => { e.fog = v; Changed(); }));
            enhancedBox.Add(Slider("Fog density", e.fogDensity, 0, 0.03f, v => { e.fogDensity = v; Changed(); }));
            enhancedBox.Add(Toggle("Volumetric light", e.volumetrics, v => { e.volumetrics = v; Changed(); }));
            enhancedBox.Add(Toggle("Rain", e.rain, v => { e.rain = v; Changed(); }));

            Section("Gameplay");
            panel.Add(Toggle("Battery (the red dash counter: parkland drains it, flat there costs integrity; off = unlimited)", s.battery, v => { s.battery = v; Changed(); }));
            panel.Add(Toggle("Drowning (water in the Park and the Wharf is deadly)", s.drowning, v => { s.drowning = v; Changed(); }));
            // Durability = 1 / damage taken (BACKLOG G1: frequent repairs). Stored as GameSettings.damageMultiplier.
            var dmgNames = new System.Collections.Generic.List<string> { "Fragile (½×)", "Normal (1×)", "Tough (2×)", "Very tough (4×)", "Tank (10×)", "Invulnerable" };
            float[] dmgValues = { 2, 1, 0.5f, 0.25f, 0.1f, 0 };
            int dmgIndex = System.Array.IndexOf(dmgValues, s.damageMultiplier);
            var dmg = new DropdownField("Cab durability", dmgNames, dmgIndex >= 0 ? dmgIndex : 1);
            dmg.RegisterValueChangedCallback(ev => { s.damageMultiplier = dmgValues[dmgNames.IndexOf(ev.newValue)]; Changed(); });
            panel.Add(dmg);
            panel.Add(Enum("Crash damage (Original = decoded)", s.crashDamage, v => { s.crashDamage = v; Changed(); }));
            // Step 19 (BACKLOG Q1, Q2).
            var bounceNames = new System.Collections.Generic.List<string> { "Original (25%)", "Medium (15%)", "Low (8%)", "Soft (0%)" };
            float[] bounceValues = { 0.25f, 0.15f, 0.08f, 0f };
            int bounceIndex = System.Array.IndexOf(bounceValues, s.bounce);
            var bounce = new DropdownField("Wall bounce", bounceNames, bounceIndex >= 0 ? bounceIndex : 0);
            bounce.RegisterValueChangedCallback(ev => { s.bounce = bounceValues[bounceNames.IndexOf(ev.newValue)]; Changed(); });
            panel.Add(bounce);
            panel.Add(Enum("Handling (Original = hover drift)", s.handling, v => { s.handling = v; Changed(); }));
            panel.Add(Toggle("Screen shake on impacts", s.screenShake, v => { s.screenShake = v; Changed(); }));
            panel.Add(Toggle("Dash flashes (low integrity)", s.flashes, v => { s.flashes = v; Changed(); }));
            panel.Add(Toggle("Pedestrian hits", s.pedHits, v => { s.pedHits = v; Changed(); }));
            panel.Add(Enum("Pedestrian hit rule (Original = decoded)", s.pedHitRule, v => { s.pedHitRule = v; Changed(); }));
            panel.Add(Enum("Gore", s.gore, v => { s.gore = v; Changed(); }));
            var fadeNames = new System.Collections.Generic.List<string> { "15 s", "30 s", "60 s", "120 s" };
            float[] fadeValues = { 15, 30, 60, 120 };
            int fadeIndex = System.Array.IndexOf(fadeValues, s.corpseSeconds);
            var fade = new DropdownField("Corpses fade after", fadeNames, fadeIndex >= 0 ? fadeIndex : 2);
            fade.RegisterValueChangedCallback(ev => { s.corpseSeconds = fadeValues[fadeNames.IndexOf(ev.newValue)]; Changed(); });
            panel.Add(fade);
            // Step 22 AI profiles, all live: TrafficSystem re-rolls hostile drivers on a change. Order = the AiProfile enum.
            var aiNames = new System.Collections.Generic.List<string> { "Calm", "Original", "Smart (our design)", "Gentle (no hostiles)" };
            var carAi = new DropdownField("Car AI", aiNames, Mathf.Clamp((int)s.carAi, 0, 3));
            carAi.RegisterValueChangedCallback(ev => { s.carAi = (AiProfile)aiNames.IndexOf(ev.newValue); Changed(); });
            panel.Add(carAi);
            var pedAi = new DropdownField("Pedestrian AI", aiNames, Mathf.Clamp((int)s.pedAi, 0, 3));
            pedAi.RegisterValueChangedCallback(ev => { s.pedAi = (AiProfile)aiNames.IndexOf(ev.newValue); Changed(); });
            panel.Add(pedAi);
            var shareNames = new System.Collections.Generic.List<string> { "Off", "10%", "30%", "50%", "100%" };
            float[] shareValues = { 0, 0.1f, 0.3f, 0.5f, 1f };
            int shareIndex = System.Array.IndexOf(shareValues, s.hostileShare);
            var share = new DropdownField("Hostile drivers (Original, Smart; the maximum in Reactive)", shareNames, shareIndex >= 0 ? shareIndex : 2);
            share.RegisterValueChangedCallback(ev => { s.hostileShare = shareValues[shareNames.IndexOf(ev.newValue)]; Changed(); });
            panel.Add(share);
            var srcNames = new System.Collections.Generic.List<string> { "Fixed", "Reactive (heat from your violence)" };
            var src = new DropdownField("Aggression source", srcNames, (int)s.aggressionSource);
            src.RegisterValueChangedCallback(ev => { s.aggressionSource = (AggressionSource)srcNames.IndexOf(ev.newValue); Changed(); });
            panel.Add(src);
            var quietNames = new System.Collections.Generic.List<string> { "10 s", "30 s", "60 s", "120 s" };
            float[] quietValues = { 10, 30, 60, 120 };
            int quietIndex = System.Array.IndexOf(quietValues, s.heatQuietSeconds);
            var quiet = new DropdownField("Heat: quiet time before it cools", quietNames, quietIndex >= 0 ? quietIndex : 1);
            quiet.RegisterValueChangedCallback(ev => { s.heatQuietSeconds = quietValues[quietNames.IndexOf(ev.newValue)]; Changed(); });
            panel.Add(quiet);
            var decayNames = new System.Collections.Generic.List<string> { "30 s", "60 s", "2 min", "5 min" };
            float[] decayValues = { 30, 60, 120, 300 };
            int decayIndex = System.Array.IndexOf(decayValues, s.heatDecaySeconds);
            var decay = new DropdownField("Heat: time to cool from full", decayNames, decayIndex >= 0 ? decayIndex : 2);
            decay.RegisterValueChangedCallback(ev => { s.heatDecaySeconds = decayValues[decayNames.IndexOf(ev.newValue)]; Changed(); });
            panel.Add(decay);
            panel.Add(Toggle("Enemy weapons (Original)", s.enemyWeapons, v => { s.enemyWeapons = v; Changed(); }));
            panel.Add(Toggle("Map-marker actors (Original)", s.markerActors, v => { s.markerActors = v; Changed(); }));
            var hazNames = new System.Collections.Generic.List<string> { "Auto (by Car AI)", "Off", "Mines only", "Mines + guns" };
            var haz = new DropdownField("Hazards", hazNames, (int)s.hazards);
            haz.RegisterValueChangedCallback(ev => { s.hazards = (Hazards)hazNames.IndexOf(ev.newValue); Changed(); });
            panel.Add(haz);
            panel.Add(Toggle("Fares (stop by a waving pedestrian)", s.fares, v => { s.fares = v; Changed(); }));
            panel.Add(Toggle("Fare timer (tip for being fast; never fails)", s.fareTimer, v => { s.fareTimer = v; Changed(); }));
            panel.Add(Enum("Fare subtitles (large text)", s.subtitles, v => { s.subtitles = v; Changed(); }));
            panel.Add(Toggle("Weapons", s.weapons, v => { s.weapons = v; Changed(); }));
            panel.Add(Enum("Ammo", s.ammo, v => { s.ammo = v; Changed(); }));

            panel.Add(Toggle("Campaign: passwords must be earned", s.requireEarnedPasswords, v => { s.requireEarnedPasswords = v; Changed(); }));
            panel.Add(Toggle("Campaign: new passwords every playthrough (applies to new campaigns)", s.dynamicPasswords, v => { s.dynamicPasswords = v; Changed(); }));

            Section("World");
            panel.Add(Toggle("Traffic", s.traffic, v => { s.traffic = v; Changed(); }));
            panel.Add(Slider("Traffic density (cars per road cell)", s.trafficDensity, 0, 0.5f, v => { s.trafficDensity = v; Changed(); }));
            panel.Add(Slider("Traffic radius (m, 0 = whole district)", s.trafficRadius, 0, 3000, v => { s.trafficRadius = v; Changed(); }));
            panel.Add(SliderI("Traffic max cars", s.trafficMaxCars, 0, 500, v => { s.trafficMaxCars = v; Changed(); }));
            panel.Add(Toggle("Show lane graph (Ctrl+F4)", traffic != null && traffic.showLanes, v => { if (traffic != null) traffic.showLanes = v; }));
            panel.Add(Toggle("Pedestrians", s.pedestrians, v => { s.pedestrians = v; Changed(); }));
            panel.Add(Slider("Pedestrian density (per walkway node)", s.pedDensity, 0, 0.3f, v => { s.pedDensity = v; Changed(); }));
            panel.Add(Slider("Pedestrian radius (m, 0 = whole district)", s.pedRadius, 0, 1000, v => { s.pedRadius = v; Changed(); }));
            panel.Add(SliderI("Pedestrian max", s.pedMax, 0, 1000, v => { s.pedMax = v; Changed(); }));

            Section("Wheel");
            WheelPage(panel, s, Changed);

            Section("Audio");
            panel.Add(Slider("Master volume", s.masterVolume, 0, 1, v => { s.masterVolume = v; Changed(); }));
            panel.Add(Slider("Effects volume", s.effectsVolume, 0, 1, v => { s.effectsVolume = v; Changed(); }));
            panel.Add(Slider("Music volume", s.musicVolume, 0, 1, v => { s.musicVolume = v; Changed(); }));
            panel.Add(Slider("Your own music: level", s.customMusicVolume, 0, 1, v => { s.customMusicVolume = v; Changed(); }));
            panel.Add(Toggle("Original soundtrack (CD tracks)", s.musicOriginal, v => { s.musicOriginal = v; Changed(); }));
            panel.Add(Toggle("Custom music (own folder)", s.musicCustom, v => { s.musicCustom = v; Changed(); }));
            panel.Add(Toggle("Shuffle", s.musicShuffle, v => { s.musicShuffle = v; Changed(); }));
            panel.Add(Toggle("Repeat one track", s.musicRepeatOne, v => { s.musicRepeatOne = v; Changed(); }));
            panel.Add(Text("CD image (.cue or its folder; empty = QUARANTINE_CD_DIR)", s.cdPath, v => { s.cdPath = v; Changed(); }));
            panel.Add(MusicPage.FolderList(s, Changed));

            if (benchmark != null)
            {
                Section("Benchmark");
                panel.Add(new Button(benchmark) { text = "Run benchmark (20 s spin with the current settings)" });
            }
            root.Add(Menus.Button("Back", back));
            Select(Mathf.Clamp(lastTab, 0, pages.Count - 1));
            return root;
        }

        static int lastTab; // reopen Settings on the tab you left

        /// <summary>Settings ▸ Wheel (step 30): calibrate a steering wheel and pedals, with a live readout.</summary>
        static void WheelPage(VisualElement panel, GameSettings s, System.Action changed)
        {
            Label Line() { var l = new Label(); l.style.color = Color.white; l.style.marginTop = 4; l.style.whiteSpace = WhiteSpace.Normal; panel.Add(l); return l; }
            panel.Add(new Label("Wheels that act as an Xbox pad already work. For any other wheel, press Set up and follow the prompts.") { style = { whiteSpace = WhiteSpace.Normal } });
            var status = Line();
            var prompt = Line(); prompt.style.color = new Color(1f, 0.85f, 0.3f);
            var live = Line();
            WheelCalibration cal = null;
            var skip = new Button(() => cal?.Skip()) { text = "Skip this step" };
            var cancel = new Button(() => cal = null) { text = "Cancel set-up" };
            var start = new Button(() => cal = new WheelCalibration(WheelInput.Sample())) { text = "Set up wheel (let go of the wheel and pedals first)" };
            var clear = new Button(() => { s.wheelSteer = new WheelAxis(); s.wheelThrottle = new WheelAxis(); s.wheelBrake = new WheelAxis(); changed(); }) { text = "Clear wheel" };
            panel.Add(start); panel.Add(skip); panel.Add(cancel); panel.Add(clear);
            panel.Add(Toggle("Direct steering (the cab follows the wheel at once; off = the original's key ramp)", s.wheelDirect, v => { s.wheelDirect = v; changed(); }));

            string Name(WheelAxis a) => a.Set ? a.path : "not set";
            float last = Time.realtimeSinceStartup;
            panel.schedule.Execute(() =>
            {
                float now = Time.realtimeSinceStartup, dt = now - last; last = now;
                if (cal != null)
                {
                    cal.Tick(WheelInput.Sample(), dt);
                    prompt.text = cal.Prompt;
                    if (cal.Done)
                    {
                        s.wheelSteer = cal.result[0]; s.wheelThrottle = cal.result[1]; s.wheelBrake = cal.result[2];
                        cal = null; changed();
                    }
                }
                else prompt.text = "";
                bool busy = cal != null;
                start.style.display = busy ? DisplayStyle.None : DisplayStyle.Flex;
                clear.style.display = busy ? DisplayStyle.None : DisplayStyle.Flex;
                skip.style.display = cancel.style.display = busy ? DisplayStyle.Flex : DisplayStyle.None;
                status.text = $"Steering: {Name(s.wheelSteer)}\nAccelerator: {Name(s.wheelThrottle)}\nBrake: {Name(s.wheelBrake)}";
                live.text = WheelInput.TryRead(s, out var st, out var th) ? $"Now: steer {st:+0.00;-0.00}, throttle {th:+0.00;-0.00}" : s.wheelSteer.Set ? "Wheel not connected." : "";
            }).Every(50);
        }

        /// <summary>Settings ▸ Run benchmark: closes the menu and runs <see cref="BenchmarkRunner"/> with the current settings;
        /// the result stays on screen (bottom left) and is appended to the runner's usual output file.</summary>
        public BenchmarkRunner RunBenchmark(float seconds = 20f, float warmup = 3f)
        {
            rig.MenuOpen = false; Refresh();
            var b = BenchmarkRunner.StartFromMenu(rig, seconds, warmup);
            bench.text = $"Benchmark running ({warmup + seconds:0} s)…";
            bench.style.display = DisplayStyle.Flex;
            b.Finished += r => bench.text = "Benchmark: " + r.Summary + "\n→ " + r.outPath;
            return b;
        }

        static string ReachLabel(float v) => v >= GameSettings.UnlimitedShadeReach ? "Darkening reach: unlimited" : v <= GameSettings.DosShadeReach + 0.5f ? "Darkening reach: original (108 m)" : $"Darkening reach: {v:0} m";

        static Toggle Toggle(string label, bool value, System.Action<bool> set)
        {
            var t = new Toggle(label) { value = value };
            t.RegisterValueChangedCallback(e => set(e.newValue));
            return t;
        }

        static TextField Text(string label, string value, System.Action<string> set)
        {
            var t = new TextField(label) { value = value, isDelayed = true }; // apply on Enter / focus loss, not per keystroke
            t.RegisterValueChangedCallback(e => set(e.newValue.Trim().Trim('"')));
            return t;
        }

        static Slider Slider(string label, float value, float lo, float hi, System.Action<float> set)
        {
            var f = new Slider(label, lo, hi) { value = value, showInputField = true };
            f.RegisterValueChangedCallback(e => set(e.newValue));
            return f;
        }

        static SliderInt SliderI(string label, int value, int lo, int hi, System.Action<int> set)
        {
            var f = new SliderInt(label, lo, hi) { value = value, showInputField = true };
            f.RegisterValueChangedCallback(e => set(e.newValue));
            return f;
        }

        static EnumField Enum<T>(string label, T value, System.Action<T> set) where T : System.Enum
        {
            var f = new EnumField(label, value);
            f.RegisterValueChangedCallback(e => set((T)e.newValue));
            return f;
        }

        void Update()
        {
            fpsFrames++; fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.25f) { fps = fpsFrames / fpsTimer; fpsFrames = 0; fpsTimer = 0; }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool ctrl = kb != null && kb.ctrlKey.isPressed; // Ctrl+F keys: plain F1-F7 belong to the shops (original keys)
            if (ctrl && rig.DebugHud && !rig.MenuOpen && traffic != null && kb.f4Key.wasPressedThisFrame) traffic.showLanes = !traffic.showLanes;
            if (ctrl && !rig.MenuOpen && kb.f5Key.wasPressedThisFrame)
            {
                rig.Settings.keyHints = !rig.Settings.keyHints; rig.Settings.Save();
                menu.Q<Toggle>(KeyHintsToggle)?.SetValueWithoutNotify(rig.Settings.keyHints);
            }
            if (rig.DebugHud) debug.text = DebugText();
            Hud.Update(Time.time);
            // Step 18: the selected weapon and its ammo, beside the key hints, while Weapons is on.
            if (weapons == null) weapons = rig.GetComponent<WeaponSystem>();
            string keys = rig.Settings.keyHints ? Hint : "";
            string h = weapons != null && (rig.Settings.weapons || weapons.Campaign) ? (keys.Length > 0 ? $"{weapons.HudLabel(rig.Settings)}   ·   {keys}" : weapons.HudLabel(rig.Settings)) : keys;
            if (hint.text != h) hint.text = h;
        }

        public string DebugText()
        {
            if (district == null) district = FindAnyObjectByType<DistrictRoot>();
            var p = rig.mode == PlayerRig.Mode.Cab ? rig.cab.position : rig.cam.transform.position;
            var e = DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
            int cx = Mathf.FloorToInt(e.X / DistrictLayout.CellSize), cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            var sb = new StringBuilder();
            sb.AppendLine($"FPS {fps:0}   mode {rig.mode}   HUD {rig.Settings.hud}");
            sb.AppendLine($"district {(district != null ? district.stem : "?")}   cell ({cx}, {cy})");
            if (district != null && district.mapWords != null && cx >= 0 && cy >= 0 && cx < district.width && cy < district.height)
            {
                var c = new MapCell((ushort)district.Word(cx, cy));
                int slot = BlkFile.SlotForBlockId(c.BlockId);
                sb.AppendLine($"BlockId {c.BlockId}   word 0x{c.Raw:X4}   variant {c.Variant}   marker {c.Marker}{(c.Latch ? "   latch" : "")}");
                sb.AppendLine($"BLK slot {slot}: floors {district.SlotCount(slot, 0)} walls {district.SlotCount(slot, 1)} mats {district.SlotCount(slot, 2)} placements {district.SlotCount(slot, 3)}");
            }
            else sb.AppendLine("outside the map");
            sb.AppendLine($"unity ({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) m");
            sb.AppendLine($"engine ({e.X:0}, {e.Y:0}, {e.Z:0})");
            if (rig.mode == PlayerRig.Mode.Cab)
                sb.Append($"speed {rig.cab.speed:0.0} m/s ({rig.cab.speed * 3.6f:0} km/h)   steer {rig.cab.steering:0.00}   hover {rig.cab.position.y - rig.cab.SupportY + rig.cab.tuning.rideHeight:0.00} m{(rig.cab.Airborne ? "   airborne" : "")}{(rig.cab.drift ? $"   drift {rig.cab.slip:0}°" : "")}");
            else
                sb.Append($"fly speed {rig.FlySpeed:0.#} m/s (scroll to change, Shift ×{rig.cab.tuning.flyFastMultiplier:0})");
            if (traffic != null)
            {
                sb.Append($"\ntraffic {(rig.Settings.traffic ? "on" : "off")}: {traffic.LiveCars}/{traffic.TargetCars} cars, avg {traffic.AverageSpeed:0.0} m/s, stuck respawns {traffic.StuckRespawns}, queued {traffic.Queued}, lanes {(traffic.showLanes ? "shown" : "hidden")} (Ctrl+F4)   {traffic.Status}");
                sb.Append($"\nAI cars {rig.Settings.carAi} / peds {rig.Settings.pedAi}, aggression {rig.Settings.aggressionSource}: heat {traffic.Heat.Value:0}/{AggressionHeat.Max:0} (quiet {traffic.Heat.Quiet:0} s), hostile share {traffic.EffectiveShare:P0}, self-defence hits {traffic.Heat.SelfDefence}");
            }
            if (traffic != null && traffic.peds != null)
            {
                var ped = traffic.peds;
                sb.Append($"\npeds {(rig.Settings.pedestrians ? "on" : "off")}: {ped.LivePeds}/{ped.TargetPeds}, fleeing {ped.Fleeing} (events {ped.FleeEvents}), hailing {ped.Hailing}, waiting to cross {ped.Waiting}   {ped.Status}");
                sb.Append($"\npeds hit {(rig.Settings.pedHits ? "on" : "off")}: killed {ped.Killed}, shoved {ped.Shoved}, corpses {ped.Corpses}/{PedestrianSystem.CorpseCap}");
            }
            var fare = rig.GetComponent<FareSystem>();
            if (fare != null)
                sb.Append($"\nfares {(rig.Settings.fares ? "on" : "off")}: done {fare.Fares}, earned ${fare.Earned}" +
                          (fare.Riding ? $", riding: {fare.Speaker?.Name} to {fare.DistanceKm:0.00} km (${fare.Price}, limit {fare.LimitSeconds} s, {fare.Elapsed:0} s)" : ""));
            var sfx = rig.GetComponent<QuarantineAudio>();
            var music = rig.GetComponent<MusicPlayer>();
            if (sfx != null) sb.Append($"\naudio: {sfx.Status}");
            if (music != null) sb.Append($"\nmusic: {music.Status}   {music.NowPlaying}");
            return sb.ToString();
        }
    }
}
