using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    /// <summary>
    /// MAP + BLK → an in-memory district GameObject (chunk meshes, colliders, texture arrays, materials) plus the spawn pose.
    /// Used by the runtime Boot loader and by the Editor importer (which saves the results as assets).
    /// All geometry comes from <see cref="DistrictMesh"/> / <see cref="DistrictLayout"/>; the only math added here is the
    /// metre scale in <see cref="QuarantineWorld"/>. Rendering decisions mirror src/Quarantine.Explorer/WorldRenderer.cs.
    /// </summary>
    public static class DistrictBuilder
    {
        public const string ShaderName = "Quarantine/District";
        public static readonly Color32 Sky = new Color32(24, 14, 34, 255); // Explorer RenderOptions.Sky

        [Serializable]
        public struct Options
        {
            public bool mipmaps, uncombinedDebugTiles, placementColliders;
            [Tooltip("Step 20: roofs on enclosed buildings (DistrictMesh.BuildRoofs). Built into separate 'Roofs' children so GameSettings.roofFill toggles them live.")]
            public bool roofFill;
            [Tooltip("Step 20: tag ANIM%d.DAT walls so WallAnimator can cycle them (GameSettings.animatedWalls pauses them live).")]
            public bool animatedWalls;
            public int chunkSize;
            [Tooltip("S10-T06: walls and floors from the upscaled set (tools/upscale_textures.ps1) when it exists; otherwise the originals.")]
            public bool upscaled;
            public static Options Default => new Options { mipmaps = true, placementColliders = true, chunkSize = 8, roofFill = true, animatedWalls = true };
        }

        public sealed class Result
        {
            public GameObject Root;
            public Texture2DArray Surfaces, Billboards;
            public Material SurfaceMat, BillboardMat;
            /// <summary>Step 20 sky (null without a sky shader; SkyTexture null for a flat sky).</summary>
            public Texture2D SkyTexture;
            public Material SkyMaterial;
            /// <summary>Per group, in build order: its name and the meshes it uses (surfaces, billboards, collider).</summary>
            public readonly List<(string Name, List<Mesh> Meshes)> Groups = new List<(string, List<Mesh>)>();
            public Vector3 SpawnPosition;
            public Quaternion SpawnRotation;
            public string Report;
        }

        /// <summary>Builds one district. Yields every 16 chunks so a loading screen can draw; the editor drains it with MoveNext.</summary>
        public static IEnumerator Build(GameData g, DistrictInfo d, Options s, Shader shader, Result result, Action<string, float> progress = null, Shader skyShader = null)
        {
            if (shader == null) throw new ArgumentNullException(nameof(shader), $"shader {ShaderName} missing");
            var sw = Stopwatch.StartNew();
            progress?.Invoke($"{d.Stem}: building faces", 0.05f);
            yield return null;
            var mesh = DistrictMesh.Load(g, d);
            var faces = mesh.BuildDistrict();
            if (s.roofFill) faces.AddRange(mesh.BuildRoofs());
            var c = new Ctx { d = d, s = s, flags = g.GetTextureFlags(d), result = result };
            string obj = $"OBJ{d.Index}.DAT";
            c.classes = g.Has(obj) ? ObjClassDat.Load(g.PathOf(obj)) : null;
            double tFaces = sw.Elapsed.TotalSeconds;

            progress?.Invoke($"{d.Stem}: textures", 0.1f);
            yield return null;
            var rgba = g.GetPalette(d).ToRgba32(index0Transparent: true);
            var surf = (s.upscaled ? BuildUpscaledSurfaceArray(g, d, rgba, s.mipmaps, out c.surfaceLayers, out c.surfaceMagenta) : null)
                ?? BuildSurfaceArray(g, d, rgba, s.mipmaps, out c.surfaceLayers, out c.surfaceMagenta);
            var used = faces.Where(f => f.Kind == FaceKind.Placement && f.Resolved).Select(f => (f.Bank, f.Image)).Distinct().ToList();
            var bb = BuildBillboardArray(g, d, rgba, used, s.mipmaps, out c.billboardLayers, out c.billboardMagenta);
            c.surfaceMat = new Material(shader) { name = d.Stem + "_Surfaces" };
            c.surfaceMat.SetTexture("_MainArr", surf);
            c.surfaceMat.SetFloat("_Cull", (float)CullMode.Back);
            c.surfaceMat.enableInstancing = false;
            c.billboardMat = new Material(shader) { name = d.Stem + "_Billboards" };
            c.billboardMat.SetTexture("_MainArr", bb);
            c.billboardMat.SetFloat("_Cull", (float)CullMode.Off);
            c.billboardMat.SetFloat("_Billboard", 1);
            c.billboardMat.EnableKeyword("_BILLBOARD");
            result.Surfaces = surf; result.Billboards = bb; result.SurfaceMat = c.surfaceMat; result.BillboardMat = c.billboardMat;
            // Step 20 animated walls: TEXTURE%d.DAT animated materials take ANIM%d.DAT rows in bank/image order (Seabrook district-mesh.js
            // "0x2BFDB numbers flagged materials in bank/image order"). Slots past the file's rows or the shader's 32 stay static.
            var anim = g.Has($"ANIM{d.Index}.DAT") ? AnimDat.Load(g.PathOf($"ANIM{d.Index}.DAT")) : null;
            var animMasks = new List<int>(); var animStart = new List<int> { 0 }; var animLayers = new List<int>();
            for (int bank = 0, ordinal = 0; bank < TextureFlagsDat.Banks && anim != null; bank++)
                for (int image = 0; image < TextureFlagsDat.Images; image++)
                {
                    if (!c.flags.IsAnimated(bank, image)) continue;
                    int row = ordinal++;
                    if (row >= anim.Sequences.Count || animMasks.Count >= WallAnimator.MaxSlots || anim.Sequences[row].Frames.Count == 0) continue;
                    c.animSlots[(bank, image)] = animMasks.Count;
                    animMasks.Add(anim.Sequences[row].Mask);
                    foreach (var (fb, fi) in anim.Sequences[row].Frames) animLayers.Add(c.surfaceLayers.TryGetValue((fb, fi), out int l) ? l : c.surfaceMagenta);
                    animStart.Add(animLayers.Count);
                }
            double tTex = sw.Elapsed.TotalSeconds;

            var root = new GameObject("District_" + d.Stem);
            result.Root = root;
            var dr = root.AddComponent<DistrictRoot>();
            dr.stem = d.Stem; dr.districtIndex = d.Index; dr.width = mesh.Map.Width; dr.height = mesh.Map.Height;
            dr.chunkSize = s.chunkSize; dr.uncombined = s.uncombinedDebugTiles;
            dr.mapWords = mesh.Map.Words.Select(w => (int)w).ToArray();
            var blk = g.GetBlk(d);
            dr.slotCounts = blk.Slots.SelectMany(sl => new[] { sl.Floors.Length, sl.Walls.Length, sl.Materials.Length, sl.Placements.Length }).ToArray();
            byte[] shadeRgb6 = new byte[3];
            try
            {
                var rp = DistrictRender.Load(g, d);
                shadeRgb6 = rp.ShadeRgb6;
                dr.shadeColor = new Color(rp.ShadeRgb6[0] / 63f, rp.ShadeRgb6[1] / 63f, rp.ShadeRgb6[2] / 63f);
                dr.shadeBands = rp.BandBlend;
                dr.panorama = rp.Panorama;
            }
            catch (Exception e) { Debug.LogWarning($"Quarantine: no depth shading / sky flag for {d.Stem}: {e.Message}"); }
            if (skyShader != null)
            {
                var pal = g.GetPalette(d).ToRgba32(index0Transparent: false);
                var sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sky.name = "Sky Panorama";
                UnityEngine.Object.DestroyImmediate(sky.GetComponent<Collider>()); // immediate: a 1 m collider round the camera would stop the cab
                sky.transform.SetParent(root.transform, false);
                var mr = sky.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                var mat = new Material(skyShader) { name = d.Stem + "_Sky" };
                if (dr.panorama && g.Has(d.SkyImg))
                {
                    result.SkyTexture = SkyPanorama.BuildTexture(g.GetImg(d.SkyImg), pal);
                    result.SkyTexture.name = d.Stem + "_Sky";
                    mat.SetTexture("_MainTex", result.SkyTexture);
                    mat.SetFloat("_UseTex", 1);
                }
                else { mat.SetFloat("_UseTex", 0); mat.SetColor("_Flat", SkyPanorama.FlatColour(pal, shadeRgb6)); }
                mr.sharedMaterial = mat;
                result.SkyMaterial = mat;
                sky.AddComponent<SkyPanorama>();
                dr.sky = sky;
            }

            int cs = s.uncombinedDebugTiles ? 1 : s.chunkSize;
            var groups = faces.GroupBy(f => (f.CellX / cs, f.CellY / cs)).OrderBy(x => x.Key.Item2).ThenBy(x => x.Key.Item1).ToList();
            for (int i = 0; i < groups.Count; i++)
            {
                if (i % 16 == 0)
                {
                    progress?.Invoke($"{d.Stem}: {(s.uncombinedDebugTiles ? "tile" : "chunk")} {i}/{groups.Count}", 0.15f + 0.8f * i / groups.Count);
                    yield return null;
                }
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
            dr.roofs = c.roofObjects.ToArray();
            var animator = root.AddComponent<WallAnimator>();
            animator.masks = animMasks.ToArray(); animator.frameStart = animStart.ToArray(); animator.frameLayers = animLayers.ToArray();
            double tMesh = sw.Elapsed.TotalSeconds;

            // Spawn: the new-game spawn in KCITY, else an open street cell near the district centre (RoadSpawnPose).
            var spawnDistrict = Textures.Districts[DistrictLayout.NewGameSpawn.District];
            if (d.Stem == spawnDistrict.Stem) SpawnPose(mesh, out result.SpawnPosition, out result.SpawnRotation);
            else RoadSpawnPose(mesh, faces, out result.SpawnPosition, out result.SpawnRotation);

            result.Report = $"{d.Stem,-6} {mesh.Map.Width}x{mesh.Map.Height}: {faces.Count} faces → {groups.Count} {(s.uncombinedDebugTiles ? "tiles" : "chunks")}, " +
                $"{c.triangles} render tris, {c.colliderTriangles} collider tris; " +
                $"layers {c.surfaceMagenta + 1} surface ({surf.width}x{surf.height}) + {c.billboardMagenta + 1} billboard ({bb.width}x{bb.height}); " +
                $"placement colliders by class [{string.Join(",", c.contactCounts)}]; " +
                $"build {sw.Elapsed.TotalSeconds:0.0} s (faces {tFaces:0.0}, textures {tTex - tFaces:0.0}, meshes {tMesh - tTex:0.0})";
            progress?.Invoke($"{d.Stem}: done", 1f);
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
            public Options s;
            public Result result;
            public int triangles, colliderTriangles;
            public readonly int[] contactCounts = new int[10];
            public readonly List<GameObject> roofObjects = new List<GameObject>();
            public readonly Dictionary<(int, int), int> animSlots = new Dictionary<(int, int), int>();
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

        // ---------- Upscaled surfaces (S10-T06) ----------
        /// <summary>Where tools/upscale_textures.ps1 writes the upscaled set: persistentDataPath/Upscaled/&lt;stem&gt;/ (outside the repo).</summary>
        public static string UpscaledFolder(string stem) => System.IO.Path.Combine(UpscaledRoot ?? System.IO.Path.Combine(Application.persistentDataPath, "Upscaled"), stem);
        /// <summary>Tests: another folder than persistentDataPath/Upscaled.</summary>
        public static string UpscaledRoot;
        public const int UpscaledSize = 256;

        /// <summary>The same layers as <see cref="BuildSurfaceArray"/> at 256×256, each the centre third of the upscaler's 3 × 3 tiled
        /// output (f{tile}.png, b{bank}_{frame}.png; SurfaceExport), bilinear. A layer without its file is the original, scaled up
        /// by 4 nearest-neighbour. Null when the district has no upscaled folder.</summary>
        public static Texture2DArray BuildUpscaledSurfaceArray(GameData g, DistrictInfo d, byte[] rgba, bool mips, out Dictionary<(int, int), int> layers, out int magenta)
        {
            layers = null; magenta = -1;
            string dir = UpscaledFolder(d.Stem);
            if (!System.IO.Directory.Exists(dir)) return null;
            const int S = 64, U = UpscaledSize;
            var images = new List<Color32[]>();
            layers = new Dictionary<(int, int), int>();
            var load = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            int found = 0;
            Color32[] Layer(byte[] indices, string file)
            {
                var path = System.IO.Path.Combine(dir, file);
                if (System.IO.File.Exists(path) && load.LoadImage(System.IO.File.ReadAllBytes(path)) && load.width >= 3 && load.height >= 3)
                {
                    found++;
                    var src = load.GetPixels32();
                    int w = load.width, third = w / 3, h3 = load.height / 3;
                    var o = new Color32[U * U];
                    for (int y = 0; y < U; y++)
                        for (int x = 0; x < U; x++)
                            o[y * U + x] = src[(h3 + y * h3 / U) * w + third + x * third / U]; // rows are bottom-up in both
                    return o;
                }
                var small = ToColors(indices, S, S, rgba, S, S);
                var big = new Color32[U * U];
                for (int y = 0; y < U; y++) for (int x = 0; x < U; x++) big[y * U + x] = small[(y * S / U) * S + x * S / U];
                return big;
            }
            var floor = g.GetImg(d.FloorImg);
            for (int t = 0; t < 15; t++)
            {
                var px = new byte[S * S];
                for (int row = 0; row < S; row++)
                    Buffer.BlockCopy(floor.Indices, (t / 5 * S + row) * floor.ImageWidth + t % 5 * S, px, row * S, S);
                layers[(-1, t)] = images.Count;
                images.Add(Layer(px, $"f{t:00}.png"));
            }
            for (int b = 0; b < d.Banks.Length; b++)
            {
                if (!g.Has(d.Banks[b])) continue;
                var spr = g.GetSprite(d.Banks[b]);
                for (int i = 0; i < spr.Frames.Count; i++)
                {
                    var f = spr.Frames[i];
                    if (f.Width != S || f.Height != S) continue;
                    layers[(b, i)] = images.Count;
                    images.Add(Layer(f.Pixels, $"b{b:00}_{i:000}.png"));
                }
            }
            UnityEngine.Object.DestroyImmediate(load);
            magenta = images.Count;
            images.Add(Fill(U * U, Magenta));
            var arr = new Texture2DArray(U, U, images.Count, TextureFormat.RGBA32, mips) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4, name = d.Stem + "_Surfaces_Upscaled" };
            for (int l = 0; l < images.Count; l++) arr.SetPixels32(images[l], l, 0);
            arr.Apply(mips, false);
            Debug.Log($"Quarantine: {d.Stem} upscaled surfaces: {found} of {images.Count - 1} from {dir}");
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
            int animSlot = f.Kind == FaceKind.Wall && f.Animated && c.s.animatedWalls && c.animSlots.TryGetValue((f.Bank, f.Image), out int slot) ? slot : -1;
            var fan = DistrictLayout.UnityFan(f.Vertices.Length);
            // Step 20: a wall image the bank doesn't have (images 12/13 of 12-entry banks) isn't drawn, as Seabrook does; the debug-tiles
            // import keeps the magenta marker. Its collider stays (the wall is still solid).
            if (f.Resolved || f.Kind != FaceKind.Wall || c.s.uncombinedDebugTiles)
            {
                b.refs.Add(Ref(c, f, b.tris.Count / 3, layer, back));
                int baseV = b.v.Count;
                var normal = QuarantineWorld.Direction(f.Normal);
                for (int i = 0; i < f.Vertices.Length; i++)
                {
                    b.v.Add(QuarantineWorld.Position(f.Vertices[i]));
                    b.n.Add(normal);
                    b.uv0.Add(new Vector2(f.Uvs[i].X, f.Uvs[i].Y));
                    b.uv1.Add(new Vector4(layer, shade, f.Transparent ? 1 : 0, animSlot + 1)); // w: animated wall slot + 1 (District.shader QuarantineAnimTex)
                }
                foreach (int k in fan) b.tris.Add(baseV + k);
            }

            if (col == null || back || NonSolid(c, f) || f.Roof) return; // PhysX mesh contacts are two-sided; one copy is enough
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
            var roof = new Builder();
            var bill = new Builder();
            var col = new Builder();
            var contacts = new List<(int Class, Vector3 Centre, Vector3 Size)>();
            foreach (var f in faces)
            {
                if (f.Kind == FaceKind.Placement)
                {
                    // Step 20: a sprite the bank doesn't have (the 14 CITY placements past OBJECTS.SPR) isn't drawn, as Seabrook does;
                    // the debug-tiles import keeps the magenta marker. Whether KOBJECTS.SPR is the real bank is still open (FORMATS.md).
                    if (!f.Resolved && !c.s.uncombinedDebugTiles) continue;
                    AddBillboard(c, bill, f);
                    int cls = ContactClass(c, f);
                    // Blocking: 4–6 slide, 7 stop, 8 stop & bounce. Trigger: 9 tree (slows). Not collided: 0 none, 1–3 jumps.
                    if (c.s.placementColliders && cls >= 4 && cls <= 9)
                        contacts.Add((cls, QuarantineWorld.Position(f.Center), new Vector3(QuarantineWorld.Metres(f.Width), QuarantineWorld.Metres(f.Height), QuarantineWorld.Metres(f.Width))));
                    continue;
                }
                if (f.Roof) { AddPolygon(c, roof, null, f, false); continue; }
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
            if (!roof.Empty)
            {
                var m = ToMesh(name + "_Roofs", roof, false);
                meshes.Add(m);
                var child = new GameObject("Roofs");
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = m;
                var r = child.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.surfaceMat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                c.roofObjects.Add(child);
                c.triangles += roof.tris.Count / 3;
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
            if (meshes.Count > 0) c.result.Groups.Add((name, meshes));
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
    }
}
