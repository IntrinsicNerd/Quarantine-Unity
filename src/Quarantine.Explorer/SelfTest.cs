using System.Drawing.Imaging;
using System.Numerics;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>Hidden "--selftest &lt;outdir&gt;": opens each pane type off-screen, saves each as a PNG, exit 0 if nothing failed.
/// Write outdir outside the repo: the PNGs show game art.</summary>
static class SelfTest
{
    public static int Run(string outDir)
    {
        var report = new List<string>();
        int failures = 0;
        try
        {
            var g = DataFolder.TryAuto(out var error) ?? throw new InvalidOperationException("no data folder: " + error);
            Directory.CreateDirectory(outDir);
            var k = Textures.ForStem("KCITY")!;
            var items = new (string png, Item item)[]
            {
                ("spr_WALL1", new Item("file", "WALL1.SPR")),
                ("spr_COPYFONT_planar", new Item("file", "COPYFONT.SPR")),
                ("img_TITLE", new Item("file", "TITLE.IMG")),
                ("palette_KFLOOR", new Item("palette", "KFLOOR.IMG", k)),
                ("textures_KCITY", new Item("textures", "KCITY", k)),
                ("voc_HORN", new Item("file", "HORN.VOC")),
                ("enc_FARE", new Item("file", "FARE.ENC")),
                ("fli_TITLE", new Item("file", "TITLE.FLI")),
                ("map_KCITY", new Item("file", "KCITY.MAP")),
            };
            using var form = new MainForm(g) { StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000), ShowInTaskbar = false };
            form.Show();

            void Capture(string png, int before)
            {
                Application.DoEvents();
                using var bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                string path = Path.Combine(outDir, png + ".png");
                bmp.Save(path, ImageFormat.Png);
                // Count colours inside the center pane only (the window chrome alone has hundreds).
                var pane = form.PreviewPane;
                var r = pane.RectangleToScreen(pane.ClientRectangle);
                r.Offset(-form.Location.X, -form.Location.Y); // DrawToBitmap of a Form starts at the window's top-left
                int colours = DistinctColours(bmp, Rectangle.Intersect(r, new Rectangle(Point.Empty, bmp.Size)));
                bool ok = form.ErrorCount == before && colours > 1;
                if (!ok) failures++;
                report.Add($"{(ok ? "ok  " : "FAIL")} {png}.png  {colours} colours  {form.ErrorCount - before} errors");
            }

            foreach (var (png, item) in items)
            {
                int before = form.ErrorCount;
                form.ShowItem(item);
                Capture(png, before);
            }

            // Map pane with all overlays, zoomed on the spawn so the numbers are drawn (they need >= 16 px per cell).
            var wv = form.PreviewPane.Controls.OfType<WorldView>().Single();
            int e0 = form.ErrorCount;
            wv.SelectCell(DistrictLayout.NewGameSpawn.CellX, DistrictLayout.NewGameSpawn.CellY);
            wv.Options.Labels = true;
            wv.View.Redraw();
            wv.Map.ShowIds = wv.Map.ShowBits = true;
            wv.Map.CentreOn(DistrictLayout.NewGameSpawn.CellX, DistrictLayout.NewGameSpawn.CellY, 28);
            Capture("map_KCITY_overlays", e0);
            wv.Map.Textured = true;
            wv.Map.Invalidate();
            Capture("map_KCITY_textured", e0);

            WorldShots(g, outDir, report, ref failures);
        }
        catch (Exception e) { failures++; report.Add("FAIL " + e); }
        report.Add(failures == 0 ? "PASS" : $"{failures} failure(s)");
        File.WriteAllLines(Path.Combine(outDir, "selftest.txt"), report);
        foreach (var l in report) Console.WriteLine(l);
        return failures == 0 ? 0 : 1;
    }

    /// <summary>3D renders through the headless path (DrawToBitmap can't see GL, so these come straight from the FBO).</summary>
    static void WorldShots(GameData g, string outDir, List<string> report, ref int failures)
    {
        var shots = new List<(string Name, Func<Bitmap> Render)>();
        var sp = DistrictLayout.NewGameSpawn;
        var kc = DistrictGpu.Get(g, Textures.ForStem("KCITY")!);

        Bitmap Local(int radius, RenderOptions o)
        {
            var faces = new List<MeshFace>();
            for (int y = sp.CellY - radius; y <= sp.CellY + radius; y++)
                for (int x = sp.CellX - radius; x <= sp.CellX + radius; x++) faces.AddRange(kc.Mesh.BuildCell(x, y));
            var s = kc.BuildScene(faces, labels: true);
            try { return kc.Render(s, Oblique(s.Centre, (s.Max - s.Min).Length() * 0.9f), o, 1024, 768); }
            finally { DistrictGpu.Delete(s); }
        }
        shots.Add(("3d_KCITY_block", () => Local(0, new RenderOptions { Labels = true })));
        shots.Add(("3d_KCITY_block_wire_normals", () => Local(0, new RenderOptions { Wireframe = true, Normals = true })));
        shots.Add(("3d_KCITY_neighbourhood", () => Local(1, new RenderOptions())));
        shots.Add(("3d_KCITY_neighbourhood_classes", () => Local(1, new RenderOptions { ClassColours = true })));
        shots.Add(("3d_KCITY_spawn_320x200", () => kc.Render(kc.WholeDistrict, kc.SpawnCamera(), new RenderOptions(), 320, 200)));

        foreach (var d in g.GetDistricts())
        {
            var dg = DistrictGpu.Get(g, d);
            var m = dg.Mesh.Map;
            // Face statistics: a debugging aid for "is that hole missing data or a renderer bug?".
            var all = dg.Mesh.BuildDistrict();
            var classes = all.Where(f => f.Kind == FaceKind.Placement).GroupBy(dg.ContactClass).OrderBy(x => x.Key)
                .Select(x => $"{x.Key}×{x.Count()}");
            report.Add($"info {d.Stem}: floors {all.Count(f => f.Kind == FaceKind.Floor)} (ceilings {all.Count(f => f.Ceiling)}), " +
                       $"walls {all.Count(f => f.Kind == FaceKind.Wall)}, placements {all.Count(f => f.Kind == FaceKind.Placement)}, " +
                       $"unresolved {all.Count(f => !f.Resolved)}, contact classes [{string.Join(" ", classes)}]");
            // Same district without the BSP surface filter, to tell BSP-dropped surfaces from absent ones.
            var noBsp = new DistrictMesh(d, g.GetBlk(d), m, g.GetTextureFlags(d), d.Banks.Select(b => g.Has(b) ? g.GetSprite(b) : null).ToList()).BuildDistrict();
            report.Add($"info {d.Stem} without BSP filter: floors {noBsp.Count(f => f.Kind == FaceKind.Floor)}, walls {noBsp.Count(f => f.Kind == FaceKind.Wall)}");
            float worldW = m.Width * DistrictLayout.CellSize, worldH = m.Height * DistrictLayout.CellSize;
            int w = 2048, h = (int)(w * worldH / worldW);
            var centre = new Vector3(worldW / 2, worldH / 2, 0);
            shots.Add(($"3d_{d.Stem}_top", () => dg.Render(dg.WholeDistrict, new Camera { Pos = centre - new Vector3(0, 0, 20000), OrthoWidth = worldW }, new RenderOptions(), w, h)));
            shots.Add(($"3d_{d.Stem}_oblique", () => dg.Render(dg.WholeDistrict, Oblique(centre, Math.Max(worldW, worldH) * 0.8f), new RenderOptions(), 1600, 1000)));
        }

        foreach (var (name, render) in shots)
        {
            try
            {
                using var bmp = render();
                bmp.Save(Path.Combine(outDir, name + ".png"), ImageFormat.Png);
                int colours = DistinctColours(bmp, new Rectangle(Point.Empty, bmp.Size));
                bool ok = colours > 1;
                if (!ok) failures++;
                report.Add($"{(ok ? "ok  " : "FAIL")} {name}.png  {colours} colours");
            }
            catch (Exception e) { failures++; report.Add($"FAIL {name}: {e.Message}"); }
        }
    }

    /// <summary>Looking down 35° at target from the south-west.</summary>
    static Camera Oblique(Vector3 target, float distance)
    {
        var c = new Camera { Heading = MathF.PI * 0.75f, Pitch = -0.6f, HFovDeg = 70 };
        c.Pos = target - c.Forward * distance;
        return c;
    }

    static int DistinctColours(Bitmap b, Rectangle r)
    {
        var set = new HashSet<int>();
        for (int y = r.Top; y < r.Bottom; y += 2)
            for (int x = r.Left; x < r.Right; x += 2) set.Add(b.GetPixel(x, y).ToArgb());
        return set.Count;
    }
}
