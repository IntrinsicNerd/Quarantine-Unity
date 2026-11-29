using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.UIElements;

namespace Quarantine
{
    /// <summary>
    /// The only scene in a build (Scenes/Boot.unity, no game data). Asks for the Quarantine folder if it isn't known or valid,
    /// then builds the chosen district at runtime with <see cref="DistrictBuilder"/> (the editor importer's code) and drops the
    /// Player prefab at its spawn. Shows the title screen first (step 12); switching district reloads this scene (FreeRoam.Go).
    /// </summary>
    public sealed class QuarantineBoot : MonoBehaviour
    {
        public const string DistrictPrefKey = FreeRoam.LastDistrictKey;

        public Shader districtShader;
        public Shader skyShader;
        public GameObject playerPrefab;
        [Tooltip("Clears the screen behind the setup/loading UI; switched off once the Player (which has its own camera) spawns.")]
        public Camera loadingCamera;

        public static QuarantineBoot Instance { get; private set; }
        public string Stem { get; private set; }

        enum Phase { AskFolder, Title, Loading, Playing, Failed }
        Phase phase;
        string pathField = "", message = "", status = "";
        float progress;
        DistrictBuilder.Result result;

        void Awake() => Instance = this;

        void Start()
        {
            pathField = QuarantinePaths.DataPath;
            if (TryOpen(pathField, out var g)) Begin(g);
            else phase = Phase.AskFolder;
        }

        bool TryOpen(string path, out GameData g)
        {
            g = null;
            try
            {
                g = new GameData(path);
                if (g.GetDistricts().Length == 0) throw new System.IO.FileNotFoundException($"{path} has no district MAP/BLK files.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Quarantine: game data folder '{path}' not usable, asking for it: {e}");
                message = string.IsNullOrWhiteSpace(path) ? "Point this at your copy of Quarantine (the folder with SKIPIT.EXE)." : e.Message; return false;
            }
        }

        /// <summary>After the data folder is known: build the district <see cref="FreeRoam.Go"/> asked for, show the title, or (first
        /// boot) build straight away when the command line names a district, runs the benchmark or runs in batch mode (tests).</summary>
        void Begin(GameData g)
        {
            string stem = FreeRoam.PendingStem;
            bool title = FreeRoam.PendingTitle;
            FreeRoam.PendingStem = null; FreeRoam.PendingTitle = false;
            if (stem == null && !title)
            {
                var args = Environment.GetCommandLineArgs();
                int di = Array.IndexOf(args, "-district"); // command line wins (benchmarks); doesn't touch the saved choice
                if (di >= 0 && di + 1 < args.Length) stem = args[di + 1].ToUpperInvariant();
                else if (Arg("-menu") == "title") title = true;
                else if (BenchmarkRunner.Requested(out _, out _) || Application.isBatchMode || Array.IndexOf(args, "-screenshot") >= 0) stem = FreeRoam.LastDistrict;
                else title = true;
            }
            if (title) ShowTitle(g);
            else StartCoroutine(Load(g, stem));
        }

        IEnumerator Load(GameData g, string stem)
        {
            phase = Phase.Loading;
            var d = Array.Find(g.GetDistricts(), x => x.Stem == stem) ?? Textures.Districts[DistrictLayout.NewGameSpawn.District];
            Stem = d.Stem;
            result = new DistrictBuilder.Result();
            var opts = DistrictBuilder.Options.Default;
            opts.upscaled = GameSettings.Load().upscaledTextures; // S10-T06: the upscaled walls and floors, when the set exists
            var build = DistrictBuilder.Build(g, d, opts, districtShader, result, (t, p) => { status = t; progress = p; }, skyShader);
            while (true)
            {
                try { if (!build.MoveNext()) break; }
                catch (Exception e) { Debug.LogException(e); message = $"Could not build {d.Stem}: {e.Message}"; phase = Phase.Failed; yield break; }
                yield return null;
            }
            Debug.Log("Quarantine runtime build: " + result.Report);
            var player = Instantiate(playerPrefab, result.SpawnPosition, result.SpawnRotation);
            player.name = "Player";
            player.GetComponentInChildren<Camera>().farClipPlane = DistrictBuilder.FarClip(g);
            new GameObject("Render Settings", typeof(QuarantineRenderSettings));
            if (loadingCamera != null) loadingCamera.gameObject.SetActive(false);
            if (BenchmarkRunner.Requested(out float secs, out string benchOut))
            {
                var b = player.AddComponent<BenchmarkRunner>();
                b.rig = player.GetComponent<PlayerRig>(); b.seconds = secs; b.outPath = benchOut;
            }
            if (Arg("-screenshot") != null) StartCoroutine(Screenshot(Arg("-screenshot"), player.GetComponentInChildren<PlayerUI>()));
            phase = Phase.Playing;
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        /// <summary>Debug: <c>-screenshot file.png</c> saves one frame 5 s after the district loads (the player's own settings), then quits.
        /// For checking what a build draws against the editor. <c>-menu title|pause|settings</c> captures that menu instead;
        /// <c>-look left|right</c> a side view.</summary>
        static IEnumerator Screenshot(string path, PlayerUI ui = null)
        {
            yield return new WaitForSecondsRealtime(5f);
            string menu = Arg("-menu");
            string look = Arg("-look"); // left / right: a side view (F1 / F3)
            if (ui != null && look != null) { ui.rig.SideLook = look == "left" ? -1 : look == "right" ? 1 : 0; yield return new WaitForSecondsRealtime(0.5f); }
            if (ui != null && (menu == "pause" || menu == "settings"))
            {
                ui.rig.MenuOpen = true;
                ui.Show(PlayerUI.Page.Pause);
                if (menu == "settings") ui.Show(PlayerUI.Page.Settings);
                yield return new WaitForSecondsRealtime(0.5f);
            }
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        // ---------- Title screen (step 12, UI Toolkit on the Player prefab's panel settings) ----------
        Texture2D titleArt;
        GameSettings titleSettings;

        /// <summary>Title ▸ New campaign: the intro (step 28), then a new campaign in KCITY.</summary>
        public static void NewCampaign(GameData g) => Cutscene.PlayIntro(() => { var s = CampaignState.StartNew(g); FreeRoam.Go(s.Stem); });

        void ShowTitle(GameData g)
        {
            phase = Phase.Title;
            UnityEngine.Cursor.lockState = CursorLockMode.None; UnityEngine.Cursor.visible = true; // coming back from a district, the rig had locked it
            var doc = new GameObject("Title Screen").AddComponent<UIDocument>();
            doc.panelSettings = playerPrefab.GetComponentInChildren<UIDocument>(true).panelSettings;
            var root = doc.rootVisualElement;
            root.style.backgroundColor = Color.black;
            try { if (g.Has("TITLE.IMG")) { titleArt = CockpitOverlay.BuildTexture(g.GetImg("TITLE.IMG"), -1); titleArt.name = "TITLE.IMG (runtime)"; } } // never saved
            catch (Exception e) { Debug.LogWarning("Quarantine: no title art (" + e.Message + "); plain menu"); }
            if (titleArt != null)
            {
                // 320x200 shown at 4:3, the DOS 1.2:1 pixel aspect.
                var art = new Image { image = titleArt, scaleMode = ScaleMode.StretchToFill, name = "title-art" };
                art.style.position = Position.Absolute;
                root.Add(art);
                root.RegisterCallback<GeometryChangedEvent>(_ =>
                {
                    var r = root.contentRect;
                    float h = Mathf.Min(r.height, r.width * 3f / 4f), w = h * 4f / 3f;
                    art.style.width = w; art.style.height = h; art.style.left = (r.width - w) / 2; art.style.top = (r.height - h) / 2;
                });
            }

            var main = Menus.Panel("title-menu", "", 980);
            main.RemoveAt(0); // no heading: the art says Quarantine
            main.contentContainer.style.flexDirection = FlexDirection.Row; // one row under the logo
            main.contentContainer.style.justifyContent = Justify.SpaceBetween;
            main.style.top = new Length(91, LengthUnit.Percent);
            // Step 24: the campaign starts in KCITY with GAME.ENC's cash; Free Roam leaves it (its save stays for Continue).
            main.Add(Menus.Button("New campaign", () => { SetMode(GameMode.Campaign); NewCampaign(g); }));
            var contCampaign = Menus.Button("Continue campaign", () => { if (CampaignState.ContinueSaved()) { SetMode(GameMode.Campaign); FreeRoam.Go(CampaignState.Current.Stem); } });
            contCampaign.SetEnabled(CampaignState.HasSaved);
            main.Add(contCampaign);
            main.Add(Menus.Button("Free Roam", () => { CampaignState.End(); SetMode(GameMode.FreeRoam); Page("district-select"); }));
            string last = FreeRoam.LastDistrict;
            var lastInfo = Textures.ForStem(last);
            var cont = Menus.Button(lastInfo != null ? $"Continue ({System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(lastInfo.Name.ToLowerInvariant())})" : "Continue", () => { CampaignState.End(); SetMode(GameMode.FreeRoam); FreeRoam.Go(last); });
            cont.SetEnabled(lastInfo != null);
            main.Add(cont);
            main.Add(Menus.Button("Settings", () => Page("settings-menu")));
            main.Add(Menus.Button("Quit", Application.Quit));
            main.horizontalScrollerVisibility = ScrollerVisibility.Hidden; main.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            foreach (var c in main.contentContainer.Children()) { c.style.flexGrow = 1; c.style.marginLeft = c.style.marginRight = 3; } // each as wide as its text, the row filled
            root.Add(main);

            titleSettings = GameSettings.Load();
            root.Add(PlayerUI.BuildSettings(titleSettings, () => { titleSettings.Apply(loadingCamera); titleSettings.Save(); }, null, null, () => Page("title-menu")));
            root.Add(FreeRoam.DistrictSelect(null, FreeRoam.Go, null, () => Page("title-menu")));
            Page("title-menu");
            if (Arg("-screenshot") != null && Arg("-menu") == "title") StartCoroutine(Screenshot(Arg("-screenshot")));

            void SetMode(GameMode m) { var s = titleSettings ?? GameSettings.Load(); s.gameMode = m; s.Save(); }

            void Page(string name)
            {
                foreach (var c in root.Children())
                    if (c.name != "title-art") c.style.display = c.name == name ? DisplayStyle.Flex : DisplayStyle.None;
                Menus.FocusFirst(root.Q(name));
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (titleArt != null) Destroy(titleArt);
            if (result == null) return;
            foreach (var (_, meshes) in result.Groups) foreach (var m in meshes) Destroy(m);
            Destroy(result.Surfaces); Destroy(result.Billboards); Destroy(result.SurfaceMat); Destroy(result.BillboardMat);
            if (result.SkyTexture != null) Destroy(result.SkyTexture);
            if (result.SkyMaterial != null) Destroy(result.SkyMaterial);
        }

        // ---------- Screens (IMGUI: two simple screens, no assets) ----------
        void OnGUI()
        {
            if (phase == Phase.Playing || phase == Phase.Title) return;
            GUI.color = Color.white;
            var box = new Rect(Screen.width / 2f - 320, Screen.height / 2f - 110, 640, 220);
            GUI.Box(box, "");
            GUILayout.BeginArea(new Rect(box.x + 16, box.y + 12, box.width - 32, box.height - 24));
            GUILayout.Label("<size=20><b>Quarantine</b></size>", new GUIStyle(GUI.skin.label) { richText = true });
            if (phase == Phase.Loading)
            {
                GUILayout.Label(status);
                var bar = GUILayoutUtility.GetRect(100, 18, GUILayout.ExpandWidth(true));
                GUI.Box(bar, "");
                GUI.Box(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(progress), bar.height), "");
            }
            else
            {
                GUILayout.Label("This port needs your own copy of the original game. No game data ships with it.");
                GUILayout.Label("Quarantine folder (the one with SKIPIT.EXE, e.g. C:\\Q):");
                GUILayout.BeginHorizontal();
                pathField = GUILayout.TextField(pathField, GUILayout.ExpandWidth(true));
                if (Application.platform == RuntimePlatform.WindowsPlayer && GUILayout.Button("Browse…", GUILayout.Width(90)))
                {
                    string p = PickFolder("Pick your Quarantine folder");
                    if (!string.IsNullOrEmpty(p)) pathField = p;
                }
                GUILayout.EndHorizontal();
                if (message.Length > 0) GUILayout.Label("<color=#ff9a6a>" + message + "</color>", new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true });
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Use this folder", GUILayout.Height(28)) && TryOpen(pathField.Trim(), out var g))
                {
                    QuarantinePaths.Save(pathField.Trim());
                    message = "";
                    Begin(g);
                }
                if (GUILayout.Button("Quit", GUILayout.Width(90), GUILayout.Height(28))) Application.Quit();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        // ---------- Windows folder picker (shell32 SHBrowseForFolder; Unity players have no built-in one) ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct BrowseInfo
        {
            public IntPtr hwndOwner, pidlRoot;
            public string displayName, title;
            public uint flags;
            public IntPtr callback, lParam;
            public int image;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHBrowseForFolderW(ref BrowseInfo bi);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder path);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);

        public static string PickFolder(string title)
        {
            try
            {
                var bi = new BrowseInfo { title = title, displayName = new string('\0', 260), flags = 0x0001 | 0x0040 }; // RETURNONLYFSDIRS | NEWDIALOGSTYLE
                IntPtr pidl = SHBrowseForFolderW(ref bi);
                if (pidl == IntPtr.Zero) return null;
                var sb = new StringBuilder(1024);
                bool ok = SHGetPathFromIDListW(pidl, sb);
                CoTaskMemFree(pidl);
                return ok ? sb.ToString() : null;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: folder picker failed, type the path instead: " + e.Message); return null; }
        }
    }
}
