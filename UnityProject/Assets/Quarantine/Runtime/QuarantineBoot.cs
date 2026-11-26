using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Quarantine
{
    /// <summary>
    /// The only scene in a build (Scenes/Boot.unity, no game data). Asks for the Quarantine folder if it isn't known or valid,
    /// then builds the chosen district at runtime with <see cref="DistrictBuilder"/> (the editor importer's code) and drops the
    /// Player prefab at its spawn. Switching district reloads this scene.
    /// </summary>
    public sealed class QuarantineBoot : MonoBehaviour
    {
        public const string DistrictPrefKey = "Quarantine.District";

        public Shader districtShader;
        public GameObject playerPrefab;
        [Tooltip("Clears the screen behind the setup/loading UI; switched off once the Player (which has its own camera) spawns.")]
        public Camera loadingCamera;

        public static QuarantineBoot Instance { get; private set; }
        public string Stem { get; private set; }

        enum Phase { AskFolder, Loading, Playing, Failed }
        Phase phase;
        string pathField = "", message = "", status = "";
        float progress;
        DistrictBuilder.Result result;

        void Awake() => Instance = this;

        void Start()
        {
            pathField = QuarantinePaths.DataPath;
            if (TryOpen(pathField, out var g)) StartCoroutine(Load(g));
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
            catch (Exception e) { message = string.IsNullOrWhiteSpace(path) ? "Point this at your copy of Quarantine (the folder with SKIPIT.EXE)." : e.Message; return false; }
        }

        /// <summary>Reloads the boot scene and builds another district (the settings menu calls this).</summary>
        public void LoadDistrict(string stem)
        {
            PlayerPrefs.SetString(DistrictPrefKey, stem);
            PlayerPrefs.Save();
            SceneManager.LoadScene(gameObject.scene.buildIndex >= 0 ? gameObject.scene.buildIndex : 0);
        }

        IEnumerator Load(GameData g)
        {
            phase = Phase.Loading;
            var args = Environment.GetCommandLineArgs();
            int di = Array.IndexOf(args, "-district"); // command line wins (benchmarks); doesn't touch the saved choice
            string stem = di >= 0 && di + 1 < args.Length ? args[di + 1].ToUpperInvariant() : PlayerPrefs.GetString(DistrictPrefKey,Textures.Districts[DistrictLayout.NewGameSpawn.District].Stem);
            var d = Array.Find(g.GetDistricts(),x => x.Stem == stem) ?? Textures.Districts[DistrictLayout.NewGameSpawn.District];
            Stem = d.Stem;
            result = new DistrictBuilder.Result();
            var build = DistrictBuilder.Build(g, d, DistrictBuilder.Options.Default, districtShader, result, (t, p) => { status = t; progress = p; });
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
            phase = Phase.Playing;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (result == null) return;
            foreach (var (_, meshes) in result.Groups) foreach (var m in meshes) Destroy(m);
            Destroy(result.Surfaces); Destroy(result.Billboards); Destroy(result.SurfaceMat); Destroy(result.BillboardMat);
        }

        // ---------- Screens (IMGUI: two simple screens, no assets) ----------
        void OnGUI()
        {
            if (phase == Phase.Playing) return;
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
                    StartCoroutine(Load(g));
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

        static string PickFolder(string title)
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
