using System.Drawing.Imaging;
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
            foreach (var (png, item) in items)
            {
                int before = form.ErrorCount;
                form.ShowItem(item);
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
        }
        catch (Exception e) { failures++; report.Add("FAIL " + e); }
        report.Add(failures == 0 ? "PASS" : $"{failures} failure(s)");
        File.WriteAllLines(Path.Combine(outDir, "selftest.txt"), report);
        foreach (var l in report) Console.WriteLine(l);
        return failures == 0 ? 0 : 1;
    }

    static int DistinctColours(Bitmap b, Rectangle r)
    {
        var set = new HashSet<int>();
        for (int y = r.Top; y < r.Bottom; y += 2)
            for (int x = r.Left; x < r.Right; x += 2) set.Add(b.GetPixel(x, y).ToArgb());
        return set.Count;
    }
}
