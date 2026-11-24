using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine.Editor
{
    /// <summary>
    /// MAP + BLK → Unity scenes. All geometry comes from <see cref="DistrictMesh"/> / <see cref="DistrictLayout"/>; the only math
    /// added here is the metre scale in <see cref="QuarantineWorld"/>. Rendering decisions mirror src/Quarantine.Explorer/WorldRenderer.cs.
    /// Everything generated goes under Assets/_Imported (gitignored: it is derived from copyrighted game data).
    /// </summary>
    public static partial class DistrictImporter
    {
        public const string ImportRoot = "Assets/_Imported";
        public const string SceneDir = ImportRoot + "/Scenes";
        public const string ShaderName = "Quarantine/District";
        public const string SpawnName = "Spawn";
        public static readonly Color32 Sky = new Color32(24, 14, 34, 255); // Explorer RenderOptions.Sky

        public static string ScenePath(string stem) => $"{SceneDir}/District_{stem}.unity";

        // ---------- Menus ----------
        [MenuItem("Quarantine/Import/All Districts", priority = 0)] static void MenuAll() => ImportMenu(null);
        [MenuItem("Quarantine/Import/CITY (Old Kemo)", priority = 20)] static void MenuCity() => ImportMenu("CITY");
        [MenuItem("Quarantine/Import/KCITY (Downtown Core)", priority = 21)] static void MenuKcity() => ImportMenu("KCITY");
        [MenuItem("Quarantine/Import/PCITY (The Parklands)", priority = 22)] static void MenuPcity() => ImportMenu("PCITY");
        [MenuItem("Quarantine/Import/JCITY (The Projects)", priority = 23)] static void MenuJcity() => ImportMenu("JCITY");
        [MenuItem("Quarantine/Import/WCITY (The Wharf)", priority = 24)] static void MenuWcity() => ImportMenu("WCITY");
        [MenuItem("Quarantine/Import/SCITY (The Underground)", priority = 25)] static void MenuScity() => ImportMenu("SCITY");
        [MenuItem("Quarantine/Import/Import Settings", priority = 40)] static void MenuSettings() => Selection.activeObject = ImportSettings.Load();

        static void ImportMenu(string stem)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            GameData g = null;
            while (g == null)
            {
                try { g = QuarantinePaths.Open(); }
                catch (Exception e)
                {
                    if (!EditorUtility.DisplayDialog("Quarantine", $"Game data not found:\n{e.Message}\n\nPick the folder with SKIPIT.EXE?", "Browse...", "Cancel")) return;
                    string p = EditorUtility.OpenFolderPanel("Quarantine data folder", QuarantinePaths.DataPath, "");
                    if (string.IsNullOrEmpty(p)) return;
                    EditorPrefs.SetString(QuarantinePaths.PrefKey, p);
                }
            }
            try { Debug.Log(Import(g, stem, ImportSettings.Load())); }
            catch (Exception e) { Debug.LogException(e); EditorUtility.DisplayDialog("Quarantine import failed", e.Message, "OK"); }
            finally { EditorUtility.ClearProgressBar(); }
            if (File.Exists(ScenePath(stem ?? "KCITY"))) EditorSceneManager.OpenScene(ScenePath(stem ?? "KCITY"));
        }

        // ---------- Batch ----------
        /// <summary>-executeMethod Quarantine.Editor.DistrictImporter.ImportAllBatch [-dataPath dir] [-district STEM] [-uncombined] [-nomips]</summary>
        public static void ImportAllBatch()
        {
            try
            {
                var g = new GameData(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);
                var s = ScriptableObject.Instantiate(ImportSettings.Load()); // batch overrides never touch the asset
                if (Environment.GetCommandLineArgs().Contains("-uncombined")) s.uncombinedDebugTiles = true;
                if (Environment.GetCommandLineArgs().Contains("-nomips")) s.mipmaps = false;
                Debug.Log(Import(g, BatchArgs.Get("-district"), s));
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("Quarantine import failed: " + e); EditorApplication.Exit(1); }
        }

        // ---------- Import ----------
        public static string Import(GameData g, string stem, ImportSettings s)
        {
            var districts = g.GetDistricts().Where(d => stem == null || string.Equals(d.Stem, stem, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (districts.Length == 0) throw new ArgumentException($"no district '{stem}' in {g.Root}");
            float far = FarClip(g);
            var report = new StringBuilder($"Quarantine import ({(s.uncombinedDebugTiles ? "uncombined debug tiles" : $"{s.chunkSize}x{s.chunkSize} chunks")}, mipmaps {(s.mipmaps ? "on" : "off")}, far clip {far:0} m):\n");
            var total = Stopwatch.StartNew();
            for (int i = 0; i < districts.Length; i++)
                report.AppendLine(ImportDistrict(g, districts[i], s, far, i / (float)districts.Length, 1f / districts.Length));
            report.Append($"Total {total.Elapsed.TotalSeconds:0.0} s");
            return report.ToString();
        }

        /// <summary>Camera far clip: the diagonal of the largest district plus 25% (WCITY: 197×58 cells ≈ 6.6 km → 8.2 km).</summary>
        public static float FarClip(GameData g)
        {
            float max = 0;
            foreach (var d in g.GetDistricts())
            {
                var m = g.GetMap(d);
                max = Mathf.Max(max, QuarantineWorld.Metres(new Vector2(m.Width, m.Height).magnitude * DistrictLayout.CellSize));
            }
            return Mathf.Ceil(max * 1.25f / 100) * 100;
        }

        static void Progress(string text, float p)
        {
            if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("Quarantine import", text, p);
        }

        sealed class Ctx
        {
            public DistrictInfo d;
            public TextureFlagsDat flags;
            public ObjClassDat classes;
            public Dictionary<(int, int), int> surfaceLayers;
            public int surfaceMagenta;
            public Dictionary<(int, int), (int Layer, float Sx, float Sy)> billboardLayers;
            public int billboardMagenta;
            public Material surfaceMat, billboardMat;
            public ImportSettings s;
            public string meshDir;
            public int meshAssets, triangles, colliderTriangles, groups;
            public readonly int[] contactCounts = new int[10];
        }

        static string ImportDistrict(GameData g, DistrictInfo d, ImportSettings s, float far, float p0, float pw)
        {
            var sw = Stopwatch.StartNew();
            string dir = $"{ImportRoot}/{d.Stem}", scenePath = ScenePath(d.Stem);
            Progress($"{d.Stem}: cleaning", p0);
            AssetDatabase.DeleteAsset(dir);
            AssetDatabase.DeleteAsset(scenePath);
            EnsureFolder(dir + "/Meshes");
            EnsureFolder(SceneDir);

            Progress($"{d.Stem}: building faces", p0 + pw * 0.05f);
            var mesh = DistrictMesh.Load(g, d);
            var faces = mesh.BuildDistrict();
            var c = new Ctx { d = d, s = s, flags = g.GetTextureFlags(d), meshDir = dir + "/Meshes" };
            string obj = $"OBJ{d.Index}.DAT";
            c.classes = g.Has(obj) ? ObjClassDat.Load(g.PathOf(obj)) : null;
            double tFaces = sw.Elapsed.TotalSeconds;

            Progress($"{d.Stem}: textures", p0 + pw * 0.1f);
            var rgba = g.GetPalette(d).ToRgba32(index0Transparent: true);
            var surf = BuildSurfaceArray(g, d, rgba, s.mipmaps, out c.surfaceLayers, out c.surfaceMagenta);
            var used = faces.Where(f => f.Kind == FaceKind.Placement && f.Resolved).Select(f => (f.Bank, f.Image)).Distinct().ToList();
            var bb = BuildBillboardArray(g, d, rgba, used, s.mipmaps, out c.billboardLayers, out c.billboardMagenta);
            AssetDatabase.CreateAsset(surf, $"{dir}/{d.Stem}_Surfaces.asset");
            AssetDatabase.CreateAsset(bb, $"{dir}/{d.Stem}_Billboards.asset");
            var shader = Shader.Find(ShaderName) ?? throw new InvalidOperationException($"shader {ShaderName} not found");
            c.surfaceMat = new Material(shader) { name = d.Stem + "_Surfaces" };
            c.surfaceMat.SetTexture("_MainArr", surf);
            c.surfaceMat.SetFloat("_Cull", (float)CullMode.Back);
            c.surfaceMat.enableInstancing = false;
            c.billboardMat = new Material(shader) { name = d.Stem + "_Billboards" };
            c.billboardMat.SetTexture("_MainArr", bb);
            c.billboardMat.SetFloat("_Cull", (float)CullMode.Off);
            c.billboardMat.SetFloat("_Billboard", 1);
            c.billboardMat.EnableKeyword("_BILLBOARD");
            AssetDatabase.CreateAsset(c.surfaceMat, $"{dir}/{d.Stem}_Surfaces.mat");
            AssetDatabase.CreateAsset(c.billboardMat, $"{dir}/{d.Stem}_Billboards.mat");
            double tTex = sw.Elapsed.TotalSeconds;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("District_" + d.Stem);
            var dr = root.AddComponent<DistrictRoot>();
            dr.stem = d.Stem; dr.districtIndex = d.Index; dr.width = mesh.Map.Width; dr.height = mesh.Map.Height;
            dr.chunkSize = s.chunkSize; dr.uncombined = s.uncombinedDebugTiles;
            dr.mapWords = mesh.Map.Words.Select(w => (int)w).ToArray();
            var blk = g.GetBlk(d);
            dr.slotCounts = blk.Slots.SelectMany(sl => new[] { sl.Floors.Length, sl.Walls.Length, sl.Materials.Length, sl.Placements.Length }).ToArray();

            int cs = s.uncombinedDebugTiles ? 1 : s.chunkSize;
            var groups = faces.GroupBy(f => (f.CellX / cs, f.CellY / cs)).OrderBy(x => x.Key.Item2).ThenBy(x => x.Key.Item1).ToList();
            for (int i = 0; i < groups.Count; i++)
            {
                if (i % 16 == 0) Progress($"{d.Stem}: {(s.uncombinedDebugTiles ? "tile" : "chunk")} {i}/{groups.Count}", p0 + pw * (0.15f + 0.75f * i / groups.Count));
                var (gx, gy) = groups[i].Key;
                string name = s.uncombinedDebugTiles ? $"Tile_{gx}_{gy}_Block_{mesh.Map[gx, gy].BlockId}" : $"Chunk_{gx}_{gy}";
                var go = BuildGroup(c, name, gx, gy, groups[i].ToList());
                go.transform.SetParent(root.transform, false);
                if (s.uncombinedDebugTiles)
                {
                    var cell = mesh.Map[gx, gy];
                    var ti = go.AddComponent<TileInfo>();
                    ti.x = gx; ti.y = gy; ti.rawWord = $"0x{cell.Raw:X4}"; ti.blockId = cell.BlockId; ti.variant = cell.Variant;
                    ti.marker = cell.Marker; ti.latch = cell.Latch; ti.slot = BlkFile.SlotForBlockId(cell.BlockId);
                    ti.n0 = dr.SlotCount(ti.slot, 0); ti.n1 = dr.SlotCount(ti.slot, 1); ti.n2 = dr.SlotCount(ti.slot, 2); ti.n3 = dr.SlotCount(ti.slot, 3);
                }
            }
            c.groups = groups.Count;
            double tMesh = sw.Elapsed.TotalSeconds;

            // Spawn: the new-game spawn in KCITY, else an open street cell near the district centre (RoadSpawnPose).
            Vector3 camPos; Quaternion camRot;
            var spawnDistrict = Textures.Districts[DistrictLayout.NewGameSpawn.District];
            if (d.Stem == spawnDistrict.Stem) SpawnPose(mesh, out camPos, out camRot);
            else RoadSpawnPose(mesh, faces, out camPos, out camRot);
            var spawn = new GameObject(SpawnName);
            spawn.transform.SetPositionAndRotation(camPos, camRot);
            // The tracked Player prefab (cab, camera, cockpit, UI) at the spawn; it brings the MainCamera.
            var player = (GameObject)PrefabUtility.InstantiatePrefab(PlayerSetup.LoadOrBuild(), scene);
            player.transform.SetPositionAndRotation(camPos, camRot);
            player.GetComponentInChildren<Camera>().farClipPlane = far;
            new GameObject("Render Settings", typeof(QuarantineRenderSettings));

            Progress($"{d.Stem}: saving", p0 + pw * 0.92f);
            if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new IOException("could not save " + scenePath);
            if (!s.uncombinedDebugTiles) PrefabUtility.SaveAsPrefabAssetAndConnect(root, $"{dir}/District_{d.Stem}.prefab", InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            int files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Count(f => !f.EndsWith(".meta"));
            return $"  {d.Stem,-6} {mesh.Map.Width}x{mesh.Map.Height}: {faces.Count} faces → {c.groups} {(s.uncombinedDebugTiles ? "tiles" : "chunks")}, " +
                   $"{c.triangles} render tris, {c.colliderTriangles} collider tris, {c.meshAssets} mesh assets, {files} files; " +
                   $"layers {c.surfaceMagenta + 1} surface ({surf.width}x{surf.height}) + {c.billboardMagenta + 1} billboard ({bb.width}x{bb.height}); " +
                   $"placement colliders by class [{string.Join(",", c.contactCounts)}]; " +
                   $"{sw.Elapsed.TotalSeconds:0.0} s (faces {tFaces:0.0}, textures {tTex - tFaces:0.0}, meshes {tMesh - tTex:0.0}, save {sw.Elapsed.TotalSeconds - tMesh:0.0})";
        }

        public static Camera CreateCamera(string name, float far)
        {
            var cam = new GameObject(name).AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = far;
            cam.allowMSAA = true;
            cam.allowHDR = false;
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(QuarantineWorld.GameHorizontalFov, QuarantineWorld.GameAspect);
            return cam;
        }

        // ---------- Textures ----------
        static Color32[] ToColors(byte[] indices, int w, int h, byte[] rgba, int layerW, int layerH)
        {
            // Image top-left goes to the layer's top-left; Unity rows are bottom-up.
            var px = new Color32[layerW * layerH];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int s = indices[y * w + x] * 4;
                    px[(layerH - 1 - y) * layerW + x] = new Color32(rgba[s], rgba[s + 1], rgba[s + 2], rgba[s + 3]);
                }
            return px;
        }

        static Color32[] Fill(int n, Color32 c) { var a = new Color32[n]; for (int i = 0; i < n; i++) a[i] = c; return a; }
        static readonly Color32 Magenta = new Color32(255, 0, 255, 255);

        /// <summary>64×64 layers: floor atlas tiles 0–14 (key (−1, t)), every 64×64 frame of the 16 banks, then a magenta layer
        /// for unresolved refs. Repeat wrap (walls and floors tile). Same layer content as the Explorer's array.</summary>
        static Texture2DArray BuildSurfaceArray(GameData g, DistrictInfo d, byte[] rgba, bool mips, out Dictionary<(int, int), int> layers, out int magenta)
        {
            const int S = 64;
            var images = new List<Color32[]>();
            layers = new Dictionary<(int, int), int>();
            var floor = g.GetImg(d.FloorImg);
            for (int t = 0; t < 15; t++)
            {
                var px = new byte[S * S];
                for (int row = 0; row < S; row++)
                    Buffer.BlockCopy(floor.Indices, (t / 5 * S + row) * floor.ImageWidth + t % 5 * S, px, row * S, S);
                layers[(-1, t)] = images.Count;
                images.Add(ToColors(px, S, S, rgba, S, S));
            }
            for (int b = 0; b < d.Banks.Length; b++)
            {
                if (!g.Has(d.Banks[b])) continue;
                var spr = g.GetSprite(d.Banks[b]);
                for (int i = 0; i < spr.Frames.Count; i++)
                {
                    var f = spr.Frames[i];
                    if (f.Width != S || f.Height != S) continue; // walls only use 64×64 frames (checked for all 6 districts)
                    layers[(b, i)] = images.Count;
                    images.Add(ToColors(f.Pixels, S, S, rgba, S, S));
                }
            }
            magenta = images.Count;
            images.Add(Fill(S * S, Magenta));
            var arr = new Texture2DArray(S, S, images.Count, TextureFormat.RGBA32, mips) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, anisoLevel = 0, name = d.Stem + "_Surfaces" };
            for (int l = 0; l < images.Count; l++) arr.SetPixels32(images[l], l, 0);
            arr.Apply(mips, false); // stays readable for the Tile Inspector preview
            return arr;
        }

        /// <summary>Placement sprites: one layer per used frame, padded to the largest used frame (top-left aligned, per-frame
        /// UV scale in uv2), clamp wrap, plus a magenta layer. Separate from the 64×64 array so walls keep exact 64×64 mips.</summary>
        static Texture2DArray BuildBillboardArray(GameData g, DistrictInfo d, byte[] rgba, List<(int Bank, int Image)> used, bool mips,
            out Dictionary<(int, int), (int, float, float)> layers, out int magenta)
        {
            var frames = used.Select(k => (k, f: g.GetSprite(d.Banks[k.Bank]).Frames[k.Image])).ToList();
            int lw = Math.Max(1, frames.Count == 0 ? 1 : frames.Max(x => x.f.Width)), lh = Math.Max(1, frames.Count == 0 ? 1 : frames.Max(x => x.f.Height));
            layers = new Dictionary<(int, int), (int, float, float)>();
            var images = new List<Color32[]>();
            foreach (var (k, f) in frames)
            {
                layers[k] = (images.Count, f.Width / (float)lw, f.Height / (float)lh);
                images.Add(ToColors(f.Pixels, f.Width, f.Height, rgba, lw, lh));
            }
            magenta = images.Count;
            images.Add(Fill(lw * lh, Magenta));
            var arr = new Texture2DArray(lw, lh, images.Count, TextureFormat.RGBA32, mips) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0, name = d.Stem + "_Billboards" };
            for (int l = 0; l < images.Count; l++) arr.SetPixels32(images[l], l, 0);
            arr.Apply(mips, false);
            return arr;
        }

        // ---------- Geometry ----------
        sealed class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv0 = new List<Vector2>();
            public readonly List<Vector4> uv1 = new List<Vector4>();
            public readonly List<Vector2> uv2 = new List<Vector2>();
            public readonly List<int> tris = new List<int>();
            public readonly List<ChunkInfo.FaceRef> refs = new List<ChunkInfo.FaceRef>();
            public float maxHalfWidth;
            public bool Empty => tris.Count == 0;
        }

        /// <summary>OBJ%d.DAT contact class of a placement, or −1 (Explorer DistrictGpu.ContactClass).</summary>
        static int ContactClass(Ctx c, MeshFace f)
        {
            if (c.classes == null || f.Kind != FaceKind.Placement) return -1;
            int row = c.d.Index == 2 ? f.Bank - 6 : 0;
            return row >= 0 && row < c.classes.Rows.Count && f.Image < c.classes.Rows[row].Length ? c.classes.Rows[row][f.Image] : -1;
        }

        static bool NonSolid(Ctx c, MeshFace f) =>
            f.Kind == FaceKind.Wall && f.Bank >= 0 && f.Bank < TextureFlagsDat.Banks && f.Image < TextureFlagsDat.Images && c.flags.IsNonSolid(f.Bank, f.Image);

        static ChunkInfo.FaceRef Ref(Ctx c, MeshFace f, int firstTri, int layer, bool back)
        {
            byte fl = (byte)((f.Transparent ? ChunkInfo.FlagTransparent : 0) | (f.DoubleSided ? ChunkInfo.FlagDoubleSided : 0) |
                (back ? ChunkInfo.FlagBackFace : 0) | (f.Resolved ? 0 : ChunkInfo.FlagUnresolved) | (f.Animated ? ChunkInfo.FlagAnimated : 0) |
                (f.Ceiling ? ChunkInfo.FlagCeiling : 0));
            return new ChunkInfo.FaceRef
            {
                firstTriangle = firstTri, cellX = (short)f.CellX, cellY = (short)f.CellY, kind = (byte)f.Kind, slot = (short)f.Slot,
                record = (short)f.Record, bank = (short)f.Bank, image = (short)f.Image, layer = (short)layer,
                contactClass = (short)ContactClass(c, f), flags = fl,
            };
        }

        static void AddPolygon(Ctx c, Builder b, Builder col, MeshFace f, bool back)
        {
            int layer = f.Kind == FaceKind.Floor
                ? (c.surfaceLayers.TryGetValue((-1, f.Image), out int fl) ? fl : c.surfaceMagenta)
                : (f.Resolved && c.surfaceLayers.TryGetValue((f.Bank, f.Image), out int wl) ? wl : c.surfaceMagenta);
            // Same per-face shade as the Explorer (WorldRenderer AddPolygon).
            float shade = f.Kind == FaceKind.Floor ? (f.Ceiling ? 0.7f : 1f) : 0.65f + 0.35f * Mathf.Abs(f.Normal.X);
            b.refs.Add(Ref(c, f, b.tris.Count / 3, layer, back));
            int baseV = b.v.Count;
            var normal = QuarantineWorld.Direction(f.Normal);
            for (int i = 0; i < f.Vertices.Length; i++)
            {
                b.v.Add(QuarantineWorld.Position(f.Vertices[i]));
                b.n.Add(normal);
                b.uv0.Add(new Vector2(f.Uvs[i].X, f.Uvs[i].Y));
                b.uv1.Add(new Vector4(layer, shade, f.Transparent ? 1 : 0, 0));
            }
            var fan = DistrictLayout.UnityFan(f.Vertices.Length);
            foreach (int k in fan) b.tris.Add(baseV + k);

            if (col == null || back || NonSolid(c, f)) return; // PhysX mesh contacts are two-sided; one copy is enough
            int cb = col.v.Count;
            foreach (var p in f.Vertices) col.v.Add(QuarantineWorld.Position(p));
            foreach (int k in fan) col.tris.Add(cb + k);
        }

        static void AddBillboard(Ctx c, Builder b, MeshFace f)
        {
            var (layer, sx, sy) = f.Resolved && c.billboardLayers.TryGetValue((f.Bank, f.Image), out var l) ? l : (c.billboardMagenta, 1f, 1f);
            b.refs.Add(Ref(c, f, b.tris.Count / 3, layer, false));
            // Centre column; the vertex shader pushes each vertex along the camera's horizontal right by uv1.w (Explorer AddBillboard).
            var top = QuarantineWorld.Position(f.Center + new NVec3(0, 0, -f.Height / 2));
            var bottom = QuarantineWorld.Position(f.Center + new NVec3(0, 0, f.Height / 2));
            float hw = QuarantineWorld.Metres(f.Width / 2);
            b.maxHalfWidth = Mathf.Max(b.maxHalfWidth, hw);
            int baseV = b.v.Count;
            void V(Vector3 p, float u, float v, float side)
            {
                b.v.Add(p); b.uv0.Add(new Vector2(u, v)); b.uv1.Add(new Vector4(layer, 1, 1, side)); b.uv2.Add(new Vector2(sx, sy));
            }
            V(top, 0, 0, -hw); V(bottom, 0, 1, -hw); V(bottom, 1, 1, hw); V(top, 1, 0, hw);
            b.tris.AddRange(new[] { baseV, baseV + 2, baseV + 1, baseV, baseV + 3, baseV + 2 });
        }

        static Mesh ToMesh(string name, Builder b, bool billboard)
        {
            var m = new Mesh { name = name, indexFormat = b.v.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(b.v);
            if (b.n.Count == b.v.Count) m.SetNormals(b.n);
            if (b.uv0.Count == b.v.Count) m.SetUVs(0, b.uv0);
            if (b.uv1.Count == b.v.Count) m.SetUVs(1, b.uv1);
            if (billboard) m.SetUVs(2, b.uv2);
            m.SetTriangles(b.tris, 0, true);
            if (billboard)
            {
                var bounds = m.bounds; // vertices are the centre column; widen by the largest half-width
                bounds.Expand(new Vector3(2 * b.maxHalfWidth, 0, 2 * b.maxHalfWidth));
                m.bounds = bounds;
            }
            return m;
        }

        static GameObject BuildGroup(Ctx c, string name, int gx, int gy, List<MeshFace> faces)
        {
            var surf = new Builder();
            var bill = new Builder();
            var col = new Builder();
            var contacts = new List<(int Class, Vector3 Centre, Vector3 Size)>();
            foreach (var f in faces)
            {
                if (f.Kind == FaceKind.Placement)
                {
                    AddBillboard(c, bill, f);
                    int cls = ContactClass(c, f);
                    // Blocking: 4–6 slide, 7 stop, 8 stop & bounce. Trigger: 9 tree (slows). Not collided: 0 none, 1–3 jumps.
                    if (c.s.placementColliders && cls >= 4 && cls <= 9)
                        contacts.Add((cls, QuarantineWorld.Position(f.Center), new Vector3(QuarantineWorld.Metres(f.Width), QuarantineWorld.Metres(f.Height), QuarantineWorld.Metres(f.Width))));
                    continue;
                }
                AddPolygon(c, surf, col, f, false);
                // DistrictMesh emits one face for non-sectioned double-sided walls; the consumer adds the back (Explorer does the same).
                if (f.DoubleSided) AddPolygon(c, surf, null, f.BackFace(), true);
            }

            var go = new GameObject(name);
            var info = go.AddComponent<ChunkInfo>();
            info.chunkX = gx; info.chunkY = gy;
            var meshes = new List<Mesh>();
            if (!surf.Empty)
            {
                var m = ToMesh(name + "_Surfaces", surf, false);
                meshes.Add(m);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.surfaceMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                info.surfaces = go.GetComponent<MeshFilter>();
                info.surfaceFaces = surf.refs.ToArray();
                c.triangles += surf.tris.Count / 3;
            }
            if (!bill.Empty)
            {
                var m = ToMesh(name + "_Billboards", bill, true);
                meshes.Add(m);
                var child = new GameObject("Billboards");
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = m;
                var r = child.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.billboardMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                info.billboards = child.GetComponent<MeshFilter>();
                info.billboardFaces = bill.refs.ToArray();
                c.triangles += bill.tris.Count / 3;
            }
            if (!col.Empty)
            {
                var m = ToMesh(name + "_Collider", col, false);
                meshes.Add(m);
                go.AddComponent<MeshCollider>().sharedMesh = m;
                c.colliderTriangles += col.tris.Count / 3;
            }
            // shortcut: placement colliders are axis-aligned boxes sprite-width deep, one child per contact class
            // (Contact_<class>); replace with per-class shapes when driving physics needs them.
            foreach (var byClass in contacts.GroupBy(x => x.Class).OrderBy(x => x.Key))
            {
                var holder = new GameObject("Contact_" + byClass.Key);
                holder.transform.SetParent(go.transform, false);
                foreach (var (cls, centre, size) in byClass)
                {
                    var bc = holder.AddComponent<BoxCollider>();
                    bc.center = centre; bc.size = size; bc.isTrigger = cls == 9;
                    c.contactCounts[cls]++;
                }
            }
            // Combined mode: meshes are assets (one file per chunk). Debug tiles: meshes are embedded in the scene.
            if (!c.s.uncombinedDebugTiles && meshes.Count > 0)
            {
                string path = $"{c.meshDir}/{name}.asset";
                AssetDatabase.CreateAsset(meshes[0], path);
                for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], path);
                c.meshAssets++;
            }
            return go;
        }

        // ---------- Spawn ----------
        /// <summary>New-game camera pose: KCITY spawn, cab eye height above the supporting floor, heading east (Explorer SpawnCamera).</summary>
        static void SpawnPose(DistrictMesh m, out Vector3 pos, out Quaternion rot)
        {
            var sp = DistrictLayout.NewGameSpawn;
            float z = m.SupportZ(sp.Position.X, sp.Position.Y);
            pos = QuarantineWorld.Position(new NVec3(sp.Position.X, sp.Position.Y, z - DistrictLayout.CabRideHeight));
            rot = Quaternion.Euler(0, DistrictLayout.HeadingToUnityYaw(sp.Heading), 0);
        }

        /// <summary>Spawn for districts without a known start: the cell nearest the district centre whose 3×3 neighbourhood
        /// has no walls or placements and whose floor is at the district's most common (street) level; heading along the
        /// longest wall-free run of cells. Cab origin at ride height above that floor.</summary>
        static void RoadSpawnPose(DistrictMesh m, List<MeshFace> faces, out Vector3 pos, out Quaternion rot)
        {
            int w = m.Map.Width, h = m.Map.Height;
            var blocked = new bool[w, h];
            foreach (var f in faces) if (f.Kind != FaceKind.Floor) blocked[f.CellX, f.CellY] = true;
            bool Free(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && !blocked[x, y];
            var open = new List<(int X, int Y, float Z)>();
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    bool ok = true;
                    for (int dy = -1; dy <= 1 && ok; dy++) for (int dx = -1; dx <= 1 && ok; dx++) ok = Free(x + dx, y + dy);
                    if (!ok) continue;
                    var c = DistrictLayout.CellOrigin(x, y);
                    float z = m.SupportZ(c.X + 256, c.Y + 256);
                    if (z != 0) open.Add((x, y, z));
                }
            if (open.Count == 0)
            {
                // Tunnels (SCITY) have walls in every cell: fall back to cell centres at least 48 units (3 m) from any wall
                // or placement edge in the 3×3 neighbourhood.
                var byCell = faces.Where(f => f.Kind != FaceKind.Floor).GroupBy(f => (f.CellX, f.CellY)).ToDictionary(x => x.Key, x => x.ToList());
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = DistrictLayout.CellOrigin(x, y);
                        float cxp = c.X + 256, cyp = c.Y + 256, z = m.SupportZ(cxp, cyp);
                        if (z == 0) continue;
                        float clear = float.MaxValue;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (byCell.TryGetValue((x + dx, y + dy), out var list))
                                    foreach (var f in list)
                                    {
                                        if (f.Kind == FaceKind.Placement) { clear = Mathf.Min(clear, new Vector2(f.Center.X - cxp, f.Center.Y - cyp).magnitude - f.Width / 2); continue; }
                                        for (int i = 0, j = f.Vertices.Length - 1; i < f.Vertices.Length; j = i++)
                                            clear = Mathf.Min(clear, SegmentDistance(cxp, cyp, f.Vertices[j].X, f.Vertices[j].Y, f.Vertices[i].X, f.Vertices[i].Y));
                                    }
                        if (clear >= 48) open.Add((x, y, z));
                    }
            }
            if (open.Count == 0) throw new InvalidOperationException("no open street cell for a spawn");
            float street = open.GroupBy(o => o.Z).OrderByDescending(g => g.Count()).First().Key;
            var best = open.Where(o => o.Z == street).OrderBy(o => (o.X - w / 2f) * (o.X - w / 2f) + (o.Y - h / 2f) * (o.Y - h / 2f)).First();
            // Engine headings: 0 = +Y (south), 1440 = +X (east), 2880 = north, 4320 = west (DistrictLayout remarks).
            var dirs = new[] { (0, 1, 0), (1, 0, 1440), (0, -1, 2880), (-1, 0, 4320) };
            int Run((int, int, int) d) { int n = 0; while (Free(best.X + d.Item1 * (n + 1), best.Y + d.Item2 * (n + 1))) n++; return n; }
            int heading = dirs.OrderByDescending(Run).First().Item3;
            pos = QuarantineWorld.Position(new NVec3(best.X * DistrictLayout.CellSize + 256, best.Y * DistrictLayout.CellSize + 256, street - DistrictLayout.CabRideHeight));
            rot = Quaternion.Euler(0, DistrictLayout.HeadingToUnityYaw(heading), 0);
            Debug.Log($"Quarantine: {m.Map.Width}x{m.Map.Height} district spawn at open street cell ({best.X},{best.Y}), floor Z {street}, heading {heading} ({open.Count} open cells)");
        }

        static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
        {
            var ab = new Vector2(bx - ax, by - ay);
            var ap = new Vector2(px - ax, py - ay);
            float t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude) : 0;
            return (ap - ab * t).magnitude;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
