using System;
using System.Collections.Generic;
using System.Linq;
using Quarantine.Formats;
using UnityEditor;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine.Editor
{
    /// <summary>Quarantine ▸ Tile Classifier: every BlockId of a district with its COLLDAT auto tag, mask and cell count, editable
    /// per block (saved to the district's tracked <see cref="TileClassification"/>). Highlights tagged cells and the lane graph
    /// in the Scene view (cells / lanes within <see cref="drawRadius"/> of the scene camera).</summary>
    public sealed class TileClassifierWindow : EditorWindow
    {
        static readonly string[] TrafficDistricts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        [MenuItem("Quarantine/Tile Classifier", priority = 60)]
        static void Open() => GetWindow<TileClassifierWindow>("Tile Classifier");

        /// <summary>Creates (idempotent) the TrafficTuning asset and one TileClassification per traffic district, all linked.</summary>
        public static TrafficTuning EnsureAssets()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<TrafficTuning>(TrafficTuning.AssetPath);
            if (tuning == null) { tuning = CreateInstance<TrafficTuning>(); AssetDatabase.CreateAsset(tuning, TrafficTuning.AssetPath); }
            tuning.vehicleShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Quarantine/Shaders/Vehicle.shader");
            tuning.lineShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Quarantine/Shaders/DebugLines.shader");
            if (!AssetDatabase.IsValidFolder("Assets/Quarantine/Traffic")) AssetDatabase.CreateFolder("Assets/Quarantine", "Traffic");
            if (!AssetDatabase.IsValidFolder(TileClassification.Folder)) AssetDatabase.CreateFolder("Assets/Quarantine/Traffic", "Classification");
            foreach (var stem in TrafficDistricts)
            {
                string path = $"{TileClassification.Folder}/{stem}.asset";
                var c = AssetDatabase.LoadAssetAtPath<TileClassification>(path);
                if (c == null) { c = CreateInstance<TileClassification>(); c.stem = stem; AssetDatabase.CreateAsset(c, path); }
                if (!tuning.classifications.Contains(c)) tuning.classifications.Add(c);
            }
            foreach (var def in VehicleSprites.Types)
                if (!tuning.prefabs.Any(p => p.type == def.Name)) tuning.prefabs.Add(new TrafficTuning.PrefabSlot { type = def.Name });
            EditorUtility.SetDirty(tuning);
            AssetDatabase.SaveAssets();
            return tuning;
        }

        /// <summary>-executeMethod Quarantine.Editor.TileClassifierWindow.EnsureAssetsBatch</summary>
        public static void EnsureAssetsBatch()
        {
            try { EnsureAssets(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        sealed class Row { public int block, piece, cells, firstX, firstY; public RoadTag auto; public Texture2D thumb; }

        int districtIdx = 1;
        GameData data;
        DistrictInfo district;
        MapFile map;
        int[] page;
        TileClassification asset;
        TrafficMap tmap;
        List<Row> rows = new List<Row>();
        float[] cellY;
        List<Vector3[]> lanes = new List<Vector3[]>();
        Vector2 scroll;
        bool highlight = true, showLanes = true;
        float drawRadius = 400;
        string error;

        void OnEnable() => SceneView.duringSceneGui += OnScene;
        void OnDisable() { SceneView.duringSceneGui -= OnScene; foreach (var r in rows) if (r.thumb != null) DestroyImmediate(r.thumb); }

        void Load()
        {
            error = null;
            foreach (var r in rows) if (r.thumb != null) DestroyImmediate(r.thumb);
            rows.Clear(); lanes.Clear(); tmap = null;
            try
            {
                data = QuarantinePaths.Open();
                district = data.GetDistricts().First(d => d.Stem == TrafficDistricts[districtIdx]);
                map = data.GetMap(district);
                page = TrafficMap.CollPage(CollDat.Load(data.PathOf("COLLDAT.DAT")), district.Index);
                asset = EnsureAssets().Classification(district.Stem);
                var mesh = DistrictMesh.Load(data, district);
                var counts = new Dictionary<int, Row>();
                for (int y = 0; y < map.Height; y++)
                    for (int x = 0; x < map.Width; x++)
                    {
                        int b = map[x, y].BlockId;
                        if (!counts.TryGetValue(b, out var r)) counts[b] = r = new Row { block = b, firstX = x, firstY = y, piece = page != null && b < page.Length ? page[b] : 0 };
                        r.cells++;
                    }
                rows = counts.Values.OrderBy(r => r.block).ToList();
                var pal = data.GetPalette(district);
                foreach (var r in rows) { r.auto = TrafficMap.TagOf(r.piece); r.thumb = Thumb(mesh, pal, r.firstX, r.firstY); }
                cellY = new float[map.Width * map.Height];
                for (int y = 0; y < map.Height; y++)
                    for (int x = 0; x < map.Width; x++)
                        cellY[x + y * map.Width] = QuarantineWorld.Position(new NVec3(0, 0, mesh.SupportZ(x * 512 + 256, y * 512 + 256))).y;
                Reclassify(mesh);
            }
            catch (Exception e) { error = e.Message; }
        }

        void Reclassify(DistrictMesh mesh = null)
        {
            tmap = TrafficMap.Classify(map, page, asset.ToOverrides());
            var g = LaneGraph.Build(tmap, false, mesh != null ? mesh.SupportZ : (Func<float, float, float>)((x, y) => -cellY[(int)(x / 512) + (int)(y / 512) * map.Width] * 16));
            lanes.Clear();
            foreach (var e in g.Edges)
            {
                var a = g.Nodes[e.From]; var b = g.Nodes[e.To];
                Vector3 pa = QuarantineWorld.Position(new NVec3(a.X, a.Y, a.Z)) + Vector3.up * 0.3f, pb = QuarantineWorld.Position(new NVec3(b.X, b.Y, b.Z)) + Vector3.up * 0.3f;
                var dir = (pb - pa).normalized; var side = Vector3.Cross(Vector3.up, dir);
                var tip = Vector3.Lerp(pa, pb, 0.8f);
                lanes.Add(new[] { pa, pb, tip, tip - dir * 1.5f + side * 0.8f, tip, tip - dir * 1.5f - side * 0.8f });
            }
            SceneView.RepaintAll();
        }

        Texture2D Thumb(DistrictMesh mesh, Palette pal, int x, int y)
        {
            var faces = mesh.BuildCell(x, y);
            var floor = faces.FirstOrDefault(f => f.Kind == FaceKind.Floor && !f.Ceiling);
            if (floor != null)
            {
                var img = data.GetImg(district.FloorImg);
                var px = new byte[64 * 64];
                int t = floor.Image;
                for (int row = 0; row < 64; row++) Buffer.BlockCopy(img.Indices, (t / 5 * 64 + row) * img.ImageWidth + t % 5 * 64, px, row * 64, 64);
                return Hide(PaletteTextures.FromIndexed(px, 64, 64, pal, false));
            }
            var wall = faces.FirstOrDefault(f => f.Kind == FaceKind.Wall && f.Resolved);
            if (wall != null)
            {
                var spr = data.GetBank(district, wall.Bank);
                if (wall.Image < spr.Frames.Count) return Hide(PaletteTextures.FromFrame(spr.Frames[wall.Image], pal));
            }
            return null;
        }

        static Texture2D Hide(Texture2D t) { t.hideFlags = HideFlags.HideAndDontSave; return t; }

        static Color TagColour(RoadTag t) => t switch
        {
            RoadTag.Road => new Color(0.2f, 1f, 0.2f), RoadTag.Intersection => new Color(0.2f, 0.4f, 1f), RoadTag.Corner => new Color(1f, 1f, 0.2f),
            RoadTag.Junction => new Color(0.2f, 1f, 1f), RoadTag.Open => new Color(0.6f, 0.6f, 0.6f), RoadTag.Building => new Color(1f, 0.3f, 0.3f), _ => Color.clear,
        };

        void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            districtIdx = EditorGUILayout.Popup("District", districtIdx, TrafficDistricts);
            if (GUILayout.Button("Load", GUILayout.Width(60))) Load();
            if (GUILayout.Button("Create all assets", GUILayout.Width(120))) EnsureAssets();
            EditorGUILayout.EndHorizontal();
            EditorGUI.BeginChangeCheck();
            highlight = EditorGUILayout.Toggle("Highlight cells", highlight);
            showLanes = EditorGUILayout.Toggle("Show lanes", showLanes);
            drawRadius = EditorGUILayout.Slider("Scene draw radius (m)", drawRadius, 50, 3000);
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            var live = FindAnyObjectByType<TrafficSystem>();
            if (Application.isPlaying && live != null) live.showLanes = EditorGUILayout.Toggle("Play mode lane graph", live.showLanes);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (tmap == null) { EditorGUILayout.HelpBox("Pick a district and press Load (reads the game data folder).", MessageType.Info); return; }
            EditorGUILayout.LabelField($"{district.Stem}: {rows.Count} block ids, {asset.overrides.Count} overrides → {AssetDatabase.GetAssetPath(asset)}");

            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label("", GUILayout.Width(36)); GUILayout.Label("Block", GUILayout.Width(40)); GUILayout.Label("COLL", GUILayout.Width(36));
            GUILayout.Label("Auto", GUILayout.Width(80)); GUILayout.Label("Tag", GUILayout.Width(100)); GUILayout.Label("Mask (auto / N E S W)", GUILayout.Width(170));
            GUILayout.Label("Cells", GUILayout.Width(50));
            EditorGUILayout.EndHorizontal();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            bool changed = false;
            foreach (var r in rows)
            {
                int oi = asset.Find(r.block);
                var cur = oi >= 0 ? asset.overrides[oi] : new TileClassification.Entry { blockId = r.block, tag = r.auto, mask = -1 };
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(r.thumb, GUILayout.Width(32), GUILayout.Height(32));
                GUILayout.Label(r.block.ToString(), GUILayout.Width(40));
                GUILayout.Label(r.piece.ToString(), GUILayout.Width(36));
                GUILayout.Label(r.auto.ToString(), GUILayout.Width(80));
                var oldColour = GUI.color; if (oi >= 0) GUI.color = new Color(1f, 0.8f, 0.4f);
                var tag = (RoadTag)EditorGUILayout.EnumPopup(cur.tag, GUILayout.Width(100));
                GUI.color = oldColour;
                bool auto = GUILayout.Toggle(cur.mask < 0, "auto", GUILayout.Width(44));
                int mask = auto ? -1 : Math.Max(0, cur.mask);
                // When auto, show the mask the neighbours produced for the first cell of this block (read-only hint).
                int shown = auto ? tmap.Mask(r.firstX, r.firstY) : mask;
                using (new EditorGUI.DisabledScope(auto))
                    for (int s = 0; s < 4; s++)
                    {
                        bool on = GUILayout.Toggle((shown & 1 << s) != 0, "NESW"[s].ToString(), GUILayout.Width(28));
                        if (!auto) mask = on ? mask | 1 << s : mask & ~(1 << s);
                    }
                GUILayout.Label(r.cells.ToString(), GUILayout.Width(50));
                if (GUILayout.Button("Find", GUILayout.Width(40))) Frame(r.firstX, r.firstY);
                EditorGUILayout.EndHorizontal();
                if (tag != cur.tag || mask != cur.mask)
                {
                    Undo.RecordObject(asset, "Tile classification");
                    var e = new TileClassification.Entry { blockId = r.block, tag = tag, mask = mask };
                    bool isDefault = tag == r.auto && mask < 0;
                    if (oi >= 0) { if (isDefault) asset.overrides.RemoveAt(oi); else asset.overrides[oi] = e; }
                    else if (!isDefault) asset.overrides.Add(e);
                    changed = true;
                }
            }
            EditorGUILayout.EndScrollView();
            if (changed) { EditorUtility.SetDirty(asset); Reclassify(); }
            if (GUILayout.Button("Save")) { EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets(); }
        }

        void Frame(int x, int y)
        {
            var p = QuarantineWorld.Position(new NVec3(x * 512 + 256, y * 512 + 256, 0));
            p.y = cellY[x + y * map.Width];
            SceneView.lastActiveSceneView?.LookAt(p, Quaternion.Euler(60, 0, 0), 60);
        }

        void OnScene(SceneView view)
        {
            if (tmap == null || Event.current.type != EventType.Repaint) return;
            var cam = view.camera.transform.position;
            float r2 = drawRadius * drawRadius;
            if (highlight)
            {
                var quad = new Vector3[4];
                for (int y = 0; y < map.Height; y++)
                    for (int x = 0; x < map.Width; x++)
                    {
                        var tag = tmap.Tag(x, y);
                        if (tag == RoadTag.None) continue;
                        var a = QuarantineWorld.Position(new NVec3(x * 512 + 16, y * 512 + 16, 0));
                        var b = QuarantineWorld.Position(new NVec3(x * 512 + 496, y * 512 + 496, 0));
                        float h = cellY[x + y * map.Width] + 0.15f;
                        if ((new Vector3((a.x + b.x) / 2, h, (a.z + b.z) / 2) - cam).sqrMagnitude > r2) continue;
                        quad[0] = new Vector3(a.x, h, a.z); quad[1] = new Vector3(b.x, h, a.z); quad[2] = new Vector3(b.x, h, b.z); quad[3] = new Vector3(a.x, h, b.z);
                        var c = TagColour(tag);
                        Handles.DrawSolidRectangleWithOutline(quad, new Color(c.r, c.g, c.b, 0.25f), c);
                    }
            }
            if (showLanes)
            {
                Handles.color = Color.white;
                foreach (var l in lanes)
                    if ((l[0] - cam).sqrMagnitude < r2) Handles.DrawLines(l);
            }
        }
    }
}
