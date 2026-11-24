using System;
using System.Collections.Generic;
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
            float best = float.NaN;
            foreach (var f in BuildCell(cx, cy))
                if (f.Kind == FaceKind.Floor && !f.Ceiling && Inside(f.Vertices, x, y) && !(f.Vertices[0].Z <= best)) best = f.Vertices[0].Z;
            return float.IsNaN(best) ? 0 : best;
        }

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
