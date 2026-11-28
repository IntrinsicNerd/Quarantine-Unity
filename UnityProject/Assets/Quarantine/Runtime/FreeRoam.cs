using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Quarantine
{
    /// <summary>
    /// Step 12 Free Roam: district switching, the last district (for Continue) and the district-select page shared by the title
    /// screen and the pause menu. Switching is a single-mode scene load, so Unity destroys everything of the old district
    /// (district root, Player with its traffic, peds, audio and music, lighting rig); the OnDestroy handlers free the runtime
    /// meshes, textures, materials and clips, and <see cref="MaterialsFx.Release"/> drops the Enhanced clones.
    /// </summary>
    public static class FreeRoam
    {
        public const string LastDistrictKey = "Quarantine.District";
        public const string ImportedSceneDir = "Assets/_Imported/Scenes"; // DistrictImporter.SceneDir (editor only)
        const int BootSceneIndex = 0; // Boot is the only build scene (BuildTool)

        /// <summary>What the Boot scene does when it next starts: build this district, or show the title when null and
        /// <see cref="PendingTitle"/> is set. Both null/false on the first boot (Boot decides from the command line).</summary>
        public static string PendingStem;
        public static bool PendingTitle;

        public static string LastDistrict => PlayerPrefs.GetString(LastDistrictKey, "");

        /// <summary>Unloads the current district and loads <paramref name="stem"/> at its Spawn: through the Boot scene's
        /// runtime build, or (editor, when an imported district scene is playing) by loading the imported scene.</summary>
        public static void Go(string stem)
        {
            PlayerPrefs.SetString(LastDistrictKey, stem);
            PlayerPrefs.Save();
            Time.timeScale = 1;
#if UNITY_EDITOR
            if (QuarantineBoot.Instance == null && LoadEditorScene(stem)) return;
#endif
            PendingStem = stem; PendingTitle = false;
            SceneManager.LoadScene(BootSceneIndex);
        }

        public static void QuitToTitle()
        {
            Time.timeScale = 1;
            PendingStem = null; PendingTitle = true;
            SceneManager.LoadScene(BootSceneIndex);
        }

#if UNITY_EDITOR
        /// <summary>Editor path: plays the imported District_STEM scene (not in the build list, so the editor API loads it).</summary>
        public static bool LoadEditorScene(string stem)
        {
            string path = $"{ImportedSceneDir}/District_{stem}.unity";
            if (!System.IO.File.Exists(path)) return false;
            PlayerPrefs.SetString(LastDistrictKey, stem);
            Time.timeScale = 1;
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            return true;
        }
#endif

        // ---------- District select ----------
        static readonly Dictionary<string, Texture2D> thumbs = new Dictionary<string, Texture2D>();

        /// <summary>Top-down map of a district from its MAP grid, coloured by the traffic classification (roads, open ground,
        /// buildings). Built once per district per session (6 small textures, never saved). Row 0 of the MAP is drawn at the top;
        /// shortcut: orientation not checked against the in-game KEMOMAP screens, compare when the map screen is ported.</summary>
        public static Texture2D Thumbnail(GameData g, DistrictInfo d)
        {
            if (thumbs.TryGetValue(d.Stem, out var t) && t != null) return t;
            var map = g.GetMap(d);
            var tm = TrafficMap.Classify(map, TrafficMap.CollPage(CollDat.Load(g.PathOf("COLLDAT.DAT")), d.Index));
            var px = new Color32[map.Width * map.Height];
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    var tag = tm.Tag(x, y);
                    px[(map.Height - 1 - y) * map.Width + x] =
                        map[x, y].BlockId == 0 ? new Color32(12, 8, 18, 255) :
                        TrafficMap.IsRoadTag(tag) ? new Color32(120, 120, 135, 255) :
                        tag == RoadTag.Building ? new Color32(230, 190, 90, 255) :
                        new Color32(60, 90, 70, 255);
                }
            t = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = d.Stem + " thumbnail", hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(false, true);
            thumbs[d.Stem] = t;
            return t;
        }

        /// <summary>The district-select page: one row per district (thumbnail, in-game name, stem). <paramref name="toSpawn"/>
        /// (pause menu only) adds "Back to Spawn" for the current district without rebuilding it.</summary>
        public static VisualElement DistrictSelect(string current, Action<string> pick, Action toSpawn, Action back)
        {
            var panel = Menus.Panel("district-select", "Choose a district", 560);
            GameData g = null;
            try { g = QuarantinePaths.Open(); }
            catch (Exception e) { panel.Add(new Label("No game data: " + e.Message)); }
            foreach (var d in Textures.Districts)
            {
                var row = new Button(() => pick(d.Stem)) { name = "district-" + d.Stem };
                row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center;
                row.style.height = 76; row.style.marginTop = 4;
                var img = new Image { scaleMode = ScaleMode.ScaleToFit };
                img.style.width = 160; img.style.height = 68; img.style.marginRight = 12;
                try { if (g != null && g.Has(d.MapFile)) img.image = Thumbnail(g, d); }
                catch (Exception e) { Debug.LogWarning($"Quarantine: no thumbnail for {d.Stem}: {e.Message}"); }
                row.Add(img);
                var name = new Label($"<b>{d.Name}</b>   <color=#9a9ab0>{d.Stem}{(d.Stem == current ? "  (current)" : "")}</color>");
                name.style.fontSize = 16;
                row.Add(name);
                panel.Add(row);
            }
            if (toSpawn != null) panel.Add(Menus.Button("Back to Spawn (this district)", toSpawn));
            panel.Add(Menus.Button("Back", back));
            return panel;
        }
    }

    /// <summary>Tiny shared look for the step-12 menus (UI Toolkit, built in code like <see cref="PlayerUI"/>).</summary>
    public static class Menus
    {
        public static ScrollView Panel(string name, string title, float width = 360)
        {
            var panel = new ScrollView { name = name };
            Style(panel, width);
            var l = new Label(title);
            l.style.fontSize = 20; l.style.unityFontStyleAndWeight = FontStyle.Bold; l.style.color = Color.white; l.style.marginBottom = 6;
            panel.Add(l);
            return panel;
        }

        /// <summary>The menu box look: centred, dark, padded.</summary>
        public static void Style(VisualElement panel, float width)
        {
            panel.style.position = Position.Absolute;
            panel.style.left = new Length(50, LengthUnit.Percent); panel.style.top = new Length(50, LengthUnit.Percent);
            panel.style.translate = new Translate(new Length(-50, LengthUnit.Percent), new Length(-50, LengthUnit.Percent));
            panel.style.width = width; panel.style.maxHeight = new Length(90, LengthUnit.Percent);
            panel.style.backgroundColor = new Color(0.08f, 0.06f, 0.12f, 0.94f);
            panel.style.paddingLeft = panel.style.paddingRight = panel.style.paddingTop = panel.style.paddingBottom = 12;
        }

        /// <summary>Step 29: with a gamepad connected, focuses the first button of a page that just became visible (next frame,
        /// once it can take focus), so the d-pad / stick can move through it.</summary>
        public static void FocusFirst(VisualElement page)
        {
            if (page != null && UnityEngine.InputSystem.Gamepad.current != null) page.schedule.Execute(() => page.Q<Button>()?.Focus());
        }

        public static Button Button(string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.style.height = 32; b.style.marginTop = 6; b.style.fontSize = 15;
            return b;
        }
    }
}
