using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Quarantine.Formats
{
    public enum FaceKind { Floor, Wall, Placement }

    /// <summary>
    /// One polygon of district geometry, in engine world units (see DistrictLayout for axes).
    /// <para><b>Winding:</b> Vertices are ordered so that cross(V1−V0, V2−V0) points along <see cref="Normal"/> (the visible side)
    /// in engine space. Triangulate as a fan from V0; for Unity use DistrictLayout.UnityFan, which reverses each triangle.</para>
    /// <para><b>UVs</b> are image-space repeat units: (0,0) = top-left texel of the image, u right, v down, 1.0 = one full image
    /// (wall/sprite frame, or the 64×64 floor tile). Values outside 0..1 repeat (sample with fract). Unity textures are
    /// bottom-up, so a consumer flips v (v' = 1 − v) or flips the texture rows.</para>
    /// </summary>
    public sealed class MeshFace
    {
        public FaceKind Kind { get; set; }
        public Vector3[] Vertices { get; set; } = new Vector3[0];
        public Vector2[] Uvs { get; set; } = new Vector2[0];
        /// <summary>Unit normal of the visible side, engine space.</summary>
        public Vector3 Normal { get; set; }
        /// <summary>Index into DistrictInfo.Banks for walls and placements; −1 for floors.</summary>
        public int Bank { get; set; } = -1;
        /// <summary>Frame in Bank, or for floors the floor atlas tile 0–14 (tile t is at (t%5*64, t/5*64) in the floor IMG).</summary>
        public int Image { get; set; }
        /// <summary>The back side is visible too. Draw it with <see cref="BackFace"/>, which mirrors u like cab-view.js:224.</summary>
        public bool DoubleSided { get; set; }
        /// <summary>Palette index 0 is see-through.</summary>
        public bool Transparent { get; set; }
        /// <summary>TEXTURE%d.DAT bit 2: the material cycles through an ANIM%d.DAT sequence; Bank/Image is the base frame.</summary>
        public bool Animated { get; set; }
        /// <summary>False when Bank/Image doesn't exist in the data (image 12/13 of a 12-image bank, CITY placements past
        /// OBJECTS.SPR, missing SPR file). Render magenta.</summary>
        public bool Resolved { get; set; } = true;
        /// <summary>Floor: true for a ceiling (faces down); see cab-view.js:222 (only drawn from below in the cab view).</summary>
        public bool Ceiling { get; set; }
        /// <summary>Roof fill from <see cref="DistrictMesh.BuildRoofs"/>: an upward floor the original never draws (its camera stays below roofs).</summary>
        public bool Roof { get; set; }

        public int CellX { get; set; }
        public int CellY { get; set; }
        /// <summary>BLK slot (BlockId − 1).</summary>
        public int Slot { get; set; }
        /// <summary>Index into Floors, Walls or Placements of the slot, by Kind.</summary>
        public int Record { get; set; }
        /// <summary>Material index within the variant (floors: record index; walls: floors + per-run materials). −1 for placements.</summary>
        public int Material { get; set; } = -1;
        public int Variant { get; set; }

        /// <summary>Placement only: billboard centre, world width and height. The sprite's bottom edge is Centre.Z + Height/2.
        /// Vertices hold a default quad facing −Y viewers; re-face it with <see cref="BillboardQuad"/>.</summary>
        public Vector3 Center { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }

        /// <summary>Camera-facing quad for a placement. cameraRight = engine-space right vector of the view (horizontal).
        /// Order TL, BL, BR, TR, matching Uvs (0,0),(0,1),(1,1),(1,0); front faces the camera. district-mesh.js:393-396.</summary>
        public Vector3[] BillboardQuad(Vector3 cameraRight)
        {
            var r = Vector3.Normalize(new Vector3(cameraRight.X, cameraRight.Y, 0)) * (Width / 2);
            var up = new Vector3(0, 0, -Height / 2);
            return new[] { Center - r + up, Center - r - up, Center + r - up, Center + r + up };
        }

        /// <summary>The same polygon seen from behind: reversed order, negated normal, u mirrored (cab-view.js:224).</summary>
        public MeshFace BackFace()
        {
            var f = (MeshFace)MemberwiseClone();
            int n = Vertices.Length;
            f.Vertices = new Vector3[n];
            f.Uvs = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                int j = i == 0 ? 0 : n - i;
                f.Vertices[i] = Vertices[j];
                f.Uvs[i] = new Vector2(-Uvs[j].X, Uvs[j].Y);
            }
            f.Normal = -Normal;
            return f;
        }
    }

    /// <summary>
    /// Builds district geometry from MAP + BLK, ported from reference/seabrook-quarantine/Qwebgpu/district-mesh.js:284-397
    /// (districtMesh) and district-worker.js:16-74 (readBlocks), 76-149 (BSP surface filter). MIT, Matt Seabrook.
    /// Not ported (renderer-only additions, not original geometry): roofPatches/enclosedRoofCells (chase-view roof infill),
    /// wallDepthLayers (z-fight bias), lights.
    /// </summary>
    public sealed class DistrictMesh
    {
        readonly DistrictInfo d;
        readonly BlkFile blk;
        readonly MapFile map;
        readonly TextureFlagsDat flags;
        readonly IReadOnlyList<SprFile?> banks;
        readonly bool[][]? bspSurfaces;

        /// <param name="banks">The 16 SPR banks of DistrictInfo.Banks, in order; null entries for missing files.</param>
        /// <param name="bsp">Optional. When it matches the BLK, surfaces the BSP builder dropped (failure leaves) are hidden,
        /// as district-worker.js:257-260 + district-mesh.js:292-293 do. Stale BSPs are ignored (everything drawn), as in the JS.</param>
        public DistrictMesh(DistrictInfo district, BlkFile blk, MapFile map, TextureFlagsDat flags, IReadOnlyList<SprFile?> banks, BspFile? bsp = null)
        {
            d = district; this.blk = blk; this.map = map; this.flags = flags; this.banks = banks;
            if (bsp != null && bsp.MatchesBlk)
            {
                bspSurfaces = new bool[blk.Slots.Length][];
                for (int i = 0; i < blk.Slots.Length; i++)
                {
                    var s = blk.Slots[i];
                    bspSurfaces[i] = new bool[s.Floors.Length + s.Walls.Length];
                    Mark(bspSurfaces[i], bsp.Roots[i]);
                }
            }
        }

        static void Mark(bool[] seen, BspNode? n)
        {
            for (; n != null && !n.IsFailureLeaf; n = n.Positive)
            {
                seen[n.Surface] = true;
                Mark(seen, n.Negative);
            }
        }

        public static DistrictMesh Load(GameData g, DistrictInfo d)
        {
            var blk = g.GetBlk(d);
            var sprs = new SprFile?[d.Banks.Length];
            for (int i = 0; i < sprs.Length; i++) sprs[i] = g.Has(d.Banks[i]) ? g.GetSprite(d.Banks[i]) : null;
            var bsp = g.Has(d.BspFile) ? BspFile.Load(g.PathOf(d.BspFile), blk) : null;
            return new DistrictMesh(d, blk, g.GetMap(d), g.GetTextureFlags(d), sprs, bsp);
        }

        public DistrictInfo District => d;
        public MapFile Map => map;

        public List<MeshFace> BuildDistrict()
        {
            var all = new List<MeshFace>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++) all.AddRange(BuildCell(x, y));
            return all;
        }

        /// <summary>TEXTURE%d.DAT flags for bank/image; 0 outside its 15×12 table (as the JS's zero-filled 16×14 array).</summary>
        int FlagsOf(int bank, int image) =>
            bank >= 0 && bank < TextureFlagsDat.Banks && image < TextureFlagsDat.Images ? flags.Flags[bank, image] : 0;

        SprFrame? Frame(int bank, int image)
        {
            var s = bank >= 0 && bank < banks.Count ? banks[bank] : null;
            return s != null && image >= 0 && image < s.Frames.Count ? s.Frames[image] : null;
        }

        /// <summary>Engine Z of the street-level floor under (x, y): of the upward floors covering the point, the one with the
        /// largest Z (Z is down, so physically the lowest). Returns 0 outside the map or where no floor covers the point.
        /// shortcut: always the lowest floor, so under a bridge you get the street; pass a hint height if decks matter.</summary>
        public float SupportZ(float x, float y)
        {
            int cx = (int)Math.Floor(x / DistrictLayout.CellSize), cy = (int)Math.Floor(y / DistrictLayout.CellSize);
            if (cx < 0 || cy < 0 || cx >= Map.Width || cy >= Map.Height) return 0;
            int key = cx + cy * Map.Width;
            if (!upFloors.TryGetValue(key, out var floors))
                upFloors[key] = floors = BuildCell(cx, cy).FindAll(f => f.Kind == FaceKind.Floor && !f.Ceiling).ToArray();
            float best = float.NaN;
            foreach (var f in floors)
                if (Inside(f.Vertices, x, y) && !(f.Vertices[0].Z <= best)) best = f.Vertices[0].Z;
            return float.IsNaN(best) ? 0 : best;
        }

        /// <summary>Upward floors per cell for <see cref="SupportZ"/> (callers sample thousands of points; BuildCell allocates).</summary>
        readonly Dictionary<int, MeshFace[]> upFloors = new Dictionary<int, MeshFace[]>();

        static bool Inside(Vector3[] v, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
                if ((v[i].Y > y) != (v[j].Y > y) && x <= (v[j].X - v[i].X) * (y - v[i].Y) / (v[j].Y - v[i].Y) + v[i].X) inside = !inside;
            return inside;
        }

        public List<MeshFace> BuildCell(int cellX, int cellY)
        {
            var faces = new List<MeshFace>();
            var cell = map[cellX, cellY];
            int slotIndex = BlkFile.SlotForBlockId(cell.BlockId);
            if (slotIndex < 0 || slotIndex >= blk.Slots.Length) return faces;
            var slot = blk.Slots[slotIndex];
            int variant = cell.Variant, stride = slot.VariantStride;
            var origin = DistrictLayout.CellOrigin(cellX, cellY);
            var inBsp = bspSurfaces?[slotIndex];

            MeshFace New(FaceKind kind, int record) => new MeshFace
            {
                Kind = kind, CellX = cellX, CellY = cellY, Slot = slotIndex, Record = record, Variant = variant,
            };

            // Floors: district-worker.js:32-40, district-mesh.js:295-317.
            for (int j = 0; j < slot.Floors.Length; j++)
            {
                var f = slot.Floors[j];
                int n = f.UsedVertexCount;
                if (n < 3 || j >= stride || (inBsp != null && !inBsp[j])) continue;
                int tile = slot.Material(variant, j).Image;
                int side = Math.Sign(f.VertexY(2) - f.VertexY(0));
                if (side == 0 || tile >= 15) continue;
                float period = (float)(DistrictLayout.FloorTexturePeriod * Math.Pow(2, f.TextureScale));
                int z = DistrictLayout.FloorZ(f.HeightByte), o = f.TextureOrientation;
                var face = New(FaceKind.Floor, j);
                face.Material = j; face.Image = tile; face.Ceiling = side < 0;
                face.Normal = new Vector3(0, 0, side > 0 ? -1 : 1);
                face.Vertices = new Vector3[n]; face.Uvs = new Vector2[n];
                for (int k = 0; k < n; k++)
                {
                    int vx = DistrictLayout.FloorVertexScale * f.VertexX(k), vy = DistrictLayout.FloorVertexScale * f.VertexY(k);
                    face.Vertices[k] = origin + new Vector3(vx, vy, z);
                    // Four rotations, block-local coords (district-mesh.js:310-312).
                    int u = o == 0 ? vx : o == 1 ? vy : o == 2 ? -vx : -vy;
                    int v = o == 0 ? vy : o == 1 ? -vx : o == 2 ? -vy : vx;
                    face.Uvs[k] = new Vector2(u / period, v / period);
                }
                faces.Add(Orient(face));
            }

            // Walls: district-worker.js:41-61, district-mesh.js:319-373.
            int material = slot.Floors.Length;
            for (int j = 0; j < slot.Walls.Length; j++)
            {
                var w = slot.Walls[j];
                int across = w.Sectioned ? w.Repeats : 1;
                int dx = w.Dx, dy = w.Dy, height = w.Span, z = w.BaseZ;
                bool visible = inBsp == null || inBsp[slot.Floors.Length + j];
                for (int k = 0; k < across && visible; k++)
                {
                    int steps = across == 1 ? w.Repeats : 1;
                    if (steps == 0 || height == 0 || (dx == 0 && dy == 0) || material + k >= stride) continue;
                    int ax = w.StartX + k * dx, ay = w.StartY + k * dy, bx = ax + steps * dx, by = ay + steps * dy;
                    var first = slot.Material(variant, material);
                    // The first material of the run decides two-sidedness (district-mesh.js:319).
                    bool twoSided = (FlagsOf(first.Bank, first.Image) & TextureFlagsDat.DoubleSided) != 0;
                    int sides = w.Sectioned && twoSided ? 2 : 1;
                    for (int s = 0; s < sides; s++)
                    {
                        // Sectioned runs: the front uses the materials in reverse order (district-worker.js:57, district-mesh.js:324).
                        int m = s == 1 ? material + k : material + across - 1 - k;
                        var pair = slot.Material(variant, m);
                        int bits = FlagsOf(pair.Bank, pair.Image);
                        var face = New(FaceKind.Wall, j);
                        face.Material = m; face.Bank = pair.Bank; face.Image = pair.Image;
                        face.Resolved = Frame(pair.Bank, pair.Image) != null;
                        face.Transparent = w.Sectioned ? bits != 0 : (bits & TextureFlagsDat.Transparent) != 0;
                        face.DoubleSided = !w.Sectioned && twoSided;
                        face.Animated = (bits & TextureFlagsDat.Animated) != 0;
                        int sign = s == 1 ? -1 : 1;
                        // Front normal (dy, −dx): cab-view.js:111,137 and the light normals at district-mesh.js:342.
                        face.Normal = Vector3.Normalize(new Vector3(sign * dy, -sign * dx, 0));
                        face.Vertices = new[]
                        {
                            origin + new Vector3(ax, ay, z - height), origin + new Vector3(bx, by, z - height),
                            origin + new Vector3(bx, by, z), origin + new Vector3(ax, ay, z),
                        };
                        face.Uvs = new Vector2[4];
                        for (int q = 0; q < 4; q++)
                        {
                            bool end = q == 1 || q == 2;
                            face.Uvs[q] = new Vector2((s == 1 ? end : !end) ? steps : 0, q >= 2 ? 1 : 0);
                        }
                        faces.Add(Orient(face));
                    }
                }
                material += across;
            }

            // Placements: district-worker.js:64-67, district-mesh.js:375-397.
            for (int j = 0; j < slot.Placements.Length; j++)
            {
                var p = slot.Placements[j];
                if (p.Scale <= 0) continue;
                int bank = d.PlacementBankIndex(p);
                var frame = Frame(bank, p.Image);
                var face = New(FaceKind.Placement, j);
                face.Bank = bank; face.Image = p.Image; face.Transparent = true;
                face.Resolved = frame != null;
                // shortcut: unresolved sprites get a 64×64 frame so they still show as a magenta box of plausible size.
                face.Width = (frame?.Width ?? 64) * p.Scale / (float)DistrictLayout.PlacementScaleDivisor;
                face.Height = (frame?.Height ?? 64) * p.Scale / (float)DistrictLayout.PlacementScaleDivisor;
                int px = (p.X >> 5) * DistrictLayout.PlacementSnap, py = (p.Y >> 5) * DistrictLayout.PlacementSnap;
                face.Center = origin + new Vector3(px, py, p.Z - face.Height / 2);
                face.Normal = new Vector3(0, -1, 0);
                face.Vertices = face.BillboardQuad(Vector3.UnitX);
                face.Uvs = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                faces.Add(face);
            }
            return faces;
        }

        // ---------- Roof fill: Seabrook Qwebgpu/district-mesh.js roofPatches + enclosedRoofCells (MIT) ----------
        readonly struct LocalRoof
        {
            public readonly int X0, Y0, X1, Y1, Z, Tile, Scale, Orientation;
            public LocalRoof(int x0, int y0, int x1, int y1, int z, FloorRecord f, int tile)
            { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; Z = z; Tile = tile; Scale = f.TextureScale; Orientation = f.TextureOrientation; }
            public LocalRoof(LocalRoof r, int x0, int y0, int x1, int y1) : this() { this = r; X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; }
        }

        readonly Dictionary<(int Slot, int Variant), List<LocalRoof>> roofCache = new Dictionary<(int, int), List<LocalRoof>>();

        /// <summary>
        /// Roof faces for the whole district, separate from <see cref="BuildCell"/> so walkways, lanes and <see cref="SupportZ"/>
        /// never see them. (1) Per block: its 512×512 footprint is cut at every floor/wall coordinate; a piece behind its nearest
        /// axis-aligned solid wall, below that wall's top and not already covered by a floor at or above it, gets a roof at the
        /// wall top with the nearest floor's texture. Only blocks whose floors are all axis-aligned quads take part.
        /// (2) Empty MAP cells in a component that doesn't reach the map edge are filled from a neighbour's roof on the shared
        /// edge, flooding outwards. Faces are upward floors with <see cref="MeshFace.Roof"/> set.
        /// </summary>
        public List<MeshFace> BuildRoofs()
        {
            var roofs = new List<MeshFace>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    foreach (var r in BlockRoofs(x, y)) roofs.Add(RoofFace(x, y, r));
            foreach (var (x, y, r) in EnclosedCellRoofs()) roofs.Add(RoofFace(x, y, new LocalRoof(r, 0, 0, DistrictLayout.CellSize, DistrictLayout.CellSize)));
            return roofs;
        }

        bool EmptyCell(int x, int y)
        {
            int s = BlkFile.SlotForBlockId(map[x, y].BlockId);
            return s < 0 || s >= blk.Slots.Length || blk.Slots[s].Floors.Length + blk.Slots[s].Walls.Length == 0;
        }

        List<LocalRoof> BlockRoofs(int cellX, int cellY)
        {
            var cell = map[cellX, cellY];
            int slotIndex = BlkFile.SlotForBlockId(cell.BlockId), variant = cell.Variant;
            if (slotIndex < 0 || slotIndex >= blk.Slots.Length) return new List<LocalRoof>();
            if (roofCache.TryGetValue((slotIndex, variant), out var cached)) return cached;
            var result = new List<LocalRoof>();
            roofCache[(slotIndex, variant)] = result;
            var slot = blk.Slots[slotIndex];
            int stride = slot.VariantStride, S = DistrictLayout.FloorVertexScale;
            var inBsp = bspSurfaces?[slotIndex];

            var floors = new List<(FloorRecord F, int X0, int Y0, int X1, int Y1, int Z, int Tile)>();
            for (int j = 0; j < slot.Floors.Length && j < stride; j++)
            {
                var f = slot.Floors[j];
                if (f.UsedVertexCount != 4 || (inBsp != null && !inBsp[j])) continue;
                for (int k = 0; k < 4; k++)
                {
                    int n = (k + 1) % 4;
                    if (f.VertexX(k) != f.VertexX(n) && f.VertexY(k) != f.VertexY(n)) return result; // a diagonal edge: no unambiguous footprint
                }
                int ax = S * f.VertexX(0), ay = S * f.VertexY(0), cx = S * f.VertexX(2), cy = S * f.VertexY(2);
                floors.Add((f, Math.Min(ax, cx), Math.Min(ay, cy), Math.Max(ax, cx), Math.Max(ay, cy), DistrictLayout.FloorZ(f.HeightByte), slot.Material(variant, j).Image));
            }
            if (floors.Count == 0) return result;

            var walls = new List<(int Ax, int Ay, int Bx, int By, int Top)>();
            var xs = new SortedSet<int> { 0, DistrictLayout.CellSize };
            var ys = new SortedSet<int> { 0, DistrictLayout.CellSize };
            void Cut(int x, int y) { if (x > 0 && x < DistrictLayout.CellSize) xs.Add(x); if (y > 0 && y < DistrictLayout.CellSize) ys.Add(y); }
            foreach (var f in floors) { Cut(f.X0, f.Y0); Cut(f.X1, f.Y1); }
            int material = slot.Floors.Length;
            for (int j = 0; j < slot.Walls.Length; j++)
            {
                var w = slot.Walls[j];
                int across = w.Sectioned ? w.Repeats : 1, side = material; // the run's first material decides solidity (wallFlags(sideMaterial))
                bool visible = inBsp == null || inBsp[slot.Floors.Length + j];
                var first = slot.Material(variant, side);
                bool solid = (FlagsOf(first.Bank, first.Image) & (TextureFlagsDat.Transparent | TextureFlagsDat.DoubleSided)) == 0;
                for (int k = 0; k < across; k++)
                {
                    int steps = across == 1 ? w.Repeats : 1;
                    if (steps <= 0 || w.Span == 0 || (w.Dx == 0 && w.Dy == 0)) continue;
                    int ax = w.StartX + k * w.Dx, ay = w.StartY + k * w.Dy, bx = ax + steps * w.Dx, by = ay + steps * w.Dy;
                    Cut(ax, ay); Cut(bx, by); // Seabrook cuts at every floor and solid-wall vertex; non-solid walls only add no roofs
                    if (!visible || !solid || material + k >= stride) continue;
                    walls.Add((ax, ay, bx, by, w.BaseZ - w.Span));
                }
                material += across;
            }

            var xa = xs.ToArray(); var ya = ys.ToArray();
            for (int i = 1; i < xa.Length; i++)
                for (int k = 1; k < ya.Length; k++)
                {
                    float x = (xa[i - 1] + xa[i]) / 2f, y = (ya[k - 1] + ya[k]) / 2f;
                    var floor = floors[0]; float nearest = float.PositiveInfinity;
                    foreach (var f in floors)
                    {
                        float ddx = Math.Max(0, Math.Max(f.X0 - x, x - f.X1)), ddy = Math.Max(0, Math.Max(f.Y0 - y, y - f.Y1));
                        if (ddx * ddx + ddy * ddy < nearest) { nearest = ddx * ddx + ddy * ddy; floor = f; }
                    }
                    float gap = float.PositiveInfinity; int top = 0; bool behind = false;
                    foreach (var w in walls)
                    {
                        int dx = w.Bx - w.Ax, dy = w.By - w.Ay;
                        if (dx != 0 && dy != 0) continue;
                        if ((dx != 0 && (x - w.Ax) * (x - w.Bx) > 0) || (dy != 0 && (y - w.Ay) * (y - w.By) > 0)) continue;
                        float g = Math.Abs(dx != 0 ? y - w.Ay : x - w.Ax);
                        if (g < gap || (g == gap && w.Top < top)) { gap = g; top = w.Top; behind = dx * (y - w.Ay) - dy * (x - w.Ax) > 0; }
                    }
                    if (!behind || top >= floor.Z) continue;
                    if (floors.Any(f => f.Z <= top && x >= f.X0 && x <= f.X1 && y >= f.Y0 && y <= f.Y1)) continue;
                    result.Add(new LocalRoof(xa[i - 1], ya[k - 1], xa[i], ya[k], top, floor.F, floor.Tile));
                }
            return result;
        }

        /// <summary>Empty cells enclosed by blocks, each with the roof it inherits (Seabrook enclosedRoofCells).</summary>
        IEnumerable<(int X, int Y, LocalRoof Roof)> EnclosedCellRoofs()
        {
            int w = map.Width, h = map.Height;
            var seen = new bool[w * h];
            // Edge roofs per neighbour side: 0 west (x = 0), 1 east (x = 512), 2 north (y = 0), 3 south (y = 512); the highest wins.
            LocalRoof? Edge(int x, int y, int side)
            {
                LocalRoof? best = null;
                foreach (var r in BlockRoofs(x, y))
                {
                    bool touches = side == 0 ? r.X0 == 0 : side == 1 ? r.X1 == DistrictLayout.CellSize : side == 2 ? r.Y0 == 0 : r.Y1 == DistrictLayout.CellSize;
                    if (touches && (best == null || r.Z < best.Value.Z)) best = r;
                }
                return best;
            }
            var dxs = new[] { -1, 1, 0, 0 }; var dys = new[] { 0, 0, -1, 1 };
            for (int start = 0; start < w * h; start++)
            {
                if (seen[start] || !EmptyCell(start % w, start / w)) continue;
                var component = new List<int> { start }; var seeds = new List<int>(); var assigned = new Dictionary<int, LocalRoof>();
                bool exterior = false;
                seen[start] = true;
                for (int j = 0; j < component.Count; j++)
                {
                    int c = component[j], cx = c % w, cy = c / w;
                    for (int side = 0; side < 4; side++)
                    {
                        int nx = cx + dxs[side], ny = cy + dys[side];
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) { exterior = true; continue; }
                        int n = nx + ny * w;
                        if (EmptyCell(nx, ny)) { if (!seen[n]) { seen[n] = true; component.Add(n); } continue; }
                        var roof = Edge(nx, ny, side ^ 1);
                        if (roof != null && !assigned.ContainsKey(c)) { assigned[c] = roof.Value; seeds.Add(c); }
                    }
                }
                if (exterior) continue;
                for (int j = 0; j < seeds.Count; j++)
                {
                    int c = seeds[j], cx = c % w, cy = c / w;
                    yield return (cx, cy, assigned[c]);
                    for (int side = 0; side < 4; side++)
                    {
                        int nx = cx + dxs[side], ny = cy + dys[side], n = nx + ny * w;
                        if (nx >= 0 && ny >= 0 && nx < w && ny < h && EmptyCell(nx, ny) && !assigned.ContainsKey(n)) { assigned[n] = assigned[c]; seeds.Add(n); }
                    }
                }
            }
        }

        MeshFace RoofFace(int cellX, int cellY, LocalRoof r)
        {
            var cell = map[cellX, cellY];
            var origin = DistrictLayout.CellOrigin(cellX, cellY);
            float period = (float)(DistrictLayout.FloorTexturePeriod * Math.Pow(2, r.Scale));
            var face = new MeshFace
            {
                Kind = FaceKind.Floor, Roof = true, CellX = cellX, CellY = cellY, Slot = BlkFile.SlotForBlockId(cell.BlockId), Record = -1,
                Variant = cell.Variant, Image = r.Tile, Normal = new Vector3(0, 0, -1),
            };
            var local = new[] { (r.X0, r.Y0), (r.X1, r.Y0), (r.X1, r.Y1), (r.X0, r.Y1) };
            face.Vertices = new Vector3[4]; face.Uvs = new Vector2[4];
            for (int k = 0; k < 4; k++)
            {
                var (vx, vy) = local[k];
                face.Vertices[k] = origin + new Vector3(vx, vy, r.Z);
                int o = r.Orientation;
                int u = o == 0 ? vx : o == 1 ? vy : o == 2 ? -vx : -vy, v = o == 0 ? vy : o == 1 ? -vx : o == 2 ? -vy : vx;
                face.Uvs[k] = new Vector2(u / period, v / period);
            }
            return Orient(face);
        }

        /// <summary>Reverse the polygon (keeping V0, so the fan gives the JS's triangles) if its winding disagrees with Normal.</summary>
        static MeshFace Orient(MeshFace f)
        {
            if (Vector3.Dot(AreaNormal(f.Vertices), f.Normal) >= 0) return f;
            var back = f.BackFace(); // reorders; undo its normal/u changes
            back.Normal = f.Normal;
            for (int i = 0; i < back.Uvs.Length; i++) back.Uvs[i] = new Vector2(-back.Uvs[i].X, back.Uvs[i].Y);
            return back;
        }

        /// <summary>Newell normal (twice the area), relative to V0 so world-sized coordinates keep float precision.</summary>
        public static Vector3 AreaNormal(Vector3[] v)
        {
            var n = Vector3.Zero;
            for (int i = 1; i + 1 < v.Length; i++) n += Vector3.Cross(v[i] - v[0], v[i + 1] - v[0]);
            return n;
        }
    }
}
