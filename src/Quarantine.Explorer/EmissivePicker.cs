using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>Step 10b emissive config: palette indices that glow, per district ("*" = default). Indices only, no art, so it is committed
/// at UnityProject/Assets/Quarantine/Settings/Resources/EmissivePalette.json and read at runtime by Runtime/Enhanced/MaterialsFx.cs (editor import and Boot build alike).</summary>
sealed class EmissiveConfig
{
    public sealed class Set { public string district { get; set; } = "*"; public List<int> indices { get; set; } = new(); }
    public List<Set> sets { get; set; } = new();

    public const string RepoRelative = "UnityProject/Assets/Quarantine/Settings/Resources/EmissivePalette.json";

    /// <summary>The repo copy, found by walking up from the exe; null when the Explorer runs outside the repo.</summary>
    public static string? DefaultPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "UnityProject"))) return Path.Combine(dir.FullName, RepoRelative);
        return null;
    }

    public static EmissiveConfig Load(string? path)
    {
        if (path == null || !File.Exists(path)) return new EmissiveConfig();
        return JsonSerializer.Deserialize<EmissiveConfig>(File.ReadAllText(path)) ?? new EmissiveConfig();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        foreach (var s in sets) s.indices.Sort();
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>The district's own set, else the default set.</summary>
    public HashSet<int> For(string stem) =>
        new((sets.FirstOrDefault(s => s.district == stem) ?? sets.FirstOrDefault(s => s.district == "*"))?.indices ?? new List<int>());

    public void Put(string district, IEnumerable<int> indices)
    {
        sets.RemoveAll(s => s.district == district);
        sets.Add(new Set { district = district, indices = indices.Distinct().OrderBy(i => i).ToList() });
        sets.Sort((a, b) => a.district == "*" ? -1 : b.district == "*" ? 1 : string.CompareOrdinal(a.district, b.district));
    }

    /// <summary>Default guess: indices that are bright and saturated (neon, signs, lamps) or near-white warm (bulbs), used by at
    /// least a few texels in the district's art, and not index 0 (transparent) or an unused magenta slot.</summary>
    public static List<int> Propose(Palette pal, long[] usage)
    {
        var list = new List<int>();
        for (int i = 1; i < 256; i++)
        {
            int r = pal.R(i), g = pal.G(i), b = pal.B(i);
            int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
            double sat = mx == 0 ? 0 : (mx - mn) / (double)mx;
            bool magenta = r == 255 && g == 0 && b == 255;
            bool neon = mx >= 230 && sat >= 0.75;
            bool bulb = mx >= 245 && r >= g && g >= b && sat >= 0.15; // warm white/yellow light
            if (!magenta && (neon || bulb) && usage[i] >= 4) list.Add(i);
        }
        return list;
    }
}

/// <summary>Every surface texture (floor tiles + all bank frames) of one district as indexed images.</summary>
static class DistrictArt
{
    public sealed record Tex(string Name, byte[] Indices, int W, int H);

    public static List<Tex> All(GameData g, DistrictInfo d)
    {
        var list = new List<Tex>();
        var floor = g.GetImg(d.FloorImg);
        for (int t = 0; t < 15; t++)
        {
            var px = new byte[64 * 64];
            for (int row = 0; row < 64; row++) Buffer.BlockCopy(floor.Indices, (t / 5 * 64 + row) * floor.ImageWidth + t % 5 * 64, px, row * 64, 64);
            list.Add(new Tex($"floor {t}", px, 64, 64));
        }
        for (int b = 0; b < d.Banks.Length; b++)
        {
            if (!g.Has(d.Banks[b])) continue;
            var spr = g.GetSprite(d.Banks[b]);
            for (int i = 0; i < spr.Frames.Count; i++)
                list.Add(new Tex($"{b}:{i}", spr.Frames[i].Pixels, spr.Frames[i].Width, spr.Frames[i].Height));
        }
        return list;
    }

    public static long[] Usage(List<Tex> art)
    {
        var n = new long[256];
        foreach (var t in art) foreach (var p in t.Indices) n[p]++;
        return n;
    }

    /// <summary>Contact sheet: chosen indices in full colour, everything else as dim grey (index 0 = black).</summary>
    public static Bitmap Sheet(List<Tex> art, Palette pal, HashSet<int> chosen, int columns = 12, int cell = 132)
    {
        int rows = (art.Count + columns - 1) / columns;
        var bmp = new Bitmap(columns * cell, Math.Max(1, rows) * cell, PixelFormat.Format32bppArgb);
        using var gr = Graphics.FromImage(bmp);
        gr.Clear(Color.FromArgb(40, 0, 40));
        using var font = new Font("Consolas", 7f);
        for (int k = 0; k < art.Count; k++)
        {
            var t = art[k];
            using var img = Highlight(t, pal, chosen);
            float s = Math.Min(2f, Math.Min((cell - 4f) / t.W, (cell - 14f) / t.H));
            int x = k % columns * cell + 2, y = k / columns * cell + 12;
            Pixels.DrawNearest(gr, img, new Rectangle(x, y, Math.Max(1, (int)(t.W * s)), Math.Max(1, (int)(t.H * s))));
            gr.DrawString(t.Name, font, Brushes.White, x, y - 11);
        }
        return bmp;
    }

    static Bitmap Highlight(Tex t, Palette pal, HashSet<int> chosen)
    {
        var bmp = new Bitmap(Math.Max(1, t.W), Math.Max(1, t.H), PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var row = new int[t.W];
        for (int y = 0; y < t.H; y++)
        {
            for (int x = 0; x < t.W; x++)
            {
                int i = t.Indices[y * t.W + x];
                int r = pal.R(i), g = pal.G(i), b = pal.B(i);
                if (i == 0) r = g = b = 0;
                else if (!chosen.Contains(i)) r = g = b = (r * 30 + g * 59 + b * 11) / 400; // ~25% grey
                row[x] = unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
            }
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, t.W);
        }
        bmp.UnlockBits(data);
        return bmp;
    }

    /// <summary>CLI: --emissive-sheet STEM out.png (uses the saved config, or the proposal when the district has none).</summary>
    public static int SheetCommand(string[] args)
    {
        try
        {
            var g = DataFolder.TryAuto(out var error) ?? throw new InvalidOperationException("no data folder: " + error);
            var d = Textures.ForStem(args[1]) ?? throw new ArgumentException("unknown district " + args[1]);
            var art = All(g, d);
            var pal = g.GetPalette(d);
            var cfg = EmissiveConfig.Load(EmissiveConfig.DefaultPath());
            var chosen = cfg.sets.Count > 0 ? cfg.For(d.Stem) : new HashSet<int>(EmissiveConfig.Propose(pal, Usage(art)));
            using var sheet = Sheet(art, pal, chosen);
            sheet.Save(args[2], ImageFormat.Png);
            Console.WriteLine($"{d.Stem}: {art.Count} textures, indices [{string.Join(",", chosen.OrderBy(i => i))}] -> {args[2]}");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}

/// <summary>Palette ▸ Emissive picker: click swatches to toggle which indices glow; the sheet shows every texture with the chosen
/// indices in colour. Save writes EmissivePalette.json (the default set "*" or a per-district override).</summary>
sealed class EmissivePickerForm : Form
{
    const int Sw = 22;
    readonly GameData g;
    readonly ComboBox district = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    readonly CheckBox overrideBox = new() { Text = "Per-district override (else edits the default \"*\" set)", AutoSize = true };
    readonly Panel swatches = new() { Width = 16 * Sw + 2, Height = 16 * Sw + 2 };
    readonly PictureBox sheet = new() { SizeMode = PictureBoxSizeMode.AutoSize };
    readonly Label status = new() { AutoSize = true };
    readonly string? path = EmissiveConfig.DefaultPath();
    EmissiveConfig cfg;
    HashSet<int> chosen = new();
    Palette pal = null!;
    List<DistrictArt.Tex> art = new();

    DistrictInfo D => g.GetDistricts()[district.SelectedIndex];

    public EmissivePickerForm(GameData g)
    {
        this.g = g;
        cfg = EmissiveConfig.Load(path);
        Text = "Emissive picker - " + (path ?? "(repo not found: Save asks for a file)");
        Size = new Size(1700, 1000);
        foreach (var d in g.GetDistricts()) district.Items.Add($"{d.Stem} ({d.Name})");

        var propose = new Button { Text = "Propose defaults", AutoSize = true };
        var clear = new Button { Text = "Clear", AutoSize = true };
        var save = new Button { Text = "Save", AutoSize = true };
        var lamps = new Button { Text = "Propose lamp fixtures", AutoSize = true };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34 };
        top.Controls.AddRange(new Control[] { Pixels.Label("District"), district, overrideBox, propose, clear, save, lamps, status });
        var left = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 16 * Sw + 12, FlowDirection = FlowDirection.TopDown };
        left.Controls.Add(swatches);
        left.Controls.Add(new Label { Text = "Click a swatch to toggle it.\nWhite frame = glows.\nHover for index/RGB/texel count.", AutoSize = true });
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(sheet);
        Controls.Add(scroll);
        Controls.Add(left);
        Controls.Add(top);

        var tip = new ToolTip();
        swatches.Paint += (_, e) => PaintSwatches(e.Graphics);
        swatches.MouseClick += (_, e) =>
        {
            int i = e.Y / Sw * 16 + e.X / Sw;
            if (i < 0 || i > 255) return;
            if (!chosen.Remove(i)) chosen.Add(i);
            Refresh2();
        };
        long[] usage = new long[256];
        swatches.MouseMove += (_, e) =>
        {
            int i = Math.Clamp(e.Y / Sw, 0, 15) * 16 + Math.Clamp(e.X / Sw, 0, 15);
            tip.SetToolTip(swatches, $"{i}: #{pal.R(i):X2}{pal.G(i):X2}{pal.B(i):X2}, {usage[i]} texels");
        };
        district.SelectedIndexChanged += (_, _) =>
        {
            art = DistrictArt.All(g, D);
            usage = DistrictArt.Usage(art);
            pal = g.GetPalette(D);
            overrideBox.Checked = cfg.sets.Any(s => s.district == D.Stem);
            chosen = cfg.For(D.Stem);
            Refresh2();
        };
        propose.Click += (_, _) => { chosen = new HashSet<int>(EmissiveConfig.Propose(pal, usage)); Refresh2(); };
        clear.Click += (_, _) => { chosen.Clear(); Refresh2(); };
        save.Click += (_, _) => Save();
        lamps.Click += (_, _) =>
        {
            string? lp = LampProposal.DefaultPath();
            if (lp == null) { status.Text = "Repo not found; use --propose-lamps <out.json>."; return; }
            var c = LampProposal.Propose(g, cfg);
            LampProposal.Save(c, lp);
            status.Text = $"{c.lamps.Count} lamp fixtures saved to {lp} (uses the saved emissive set).";
        };
        district.SelectedIndex = Math.Max(0, Array.FindIndex(g.GetDistricts(), d => d.Stem == "KCITY"));
    }

    void PaintSwatches(Graphics gr)
    {
        for (int i = 0; i < 256; i++)
        {
            var r = new Rectangle(i % 16 * Sw, i / 16 * Sw, Sw - 1, Sw - 1);
            using var b = new SolidBrush(Color.FromArgb(pal.R(i), pal.G(i), pal.B(i)));
            gr.FillRectangle(b, r);
            if (chosen.Contains(i)) { gr.DrawRectangle(Pens.White, r); gr.DrawRectangle(Pens.Black, Rectangle.Inflate(r, -1, -1)); }
        }
    }

    void Refresh2()
    {
        swatches.Invalidate();
        var old = sheet.Image;
        sheet.Image = DistrictArt.Sheet(art, pal, chosen);
        old?.Dispose();
        status.Text = $"{chosen.Count} indices: {string.Join(",", chosen.OrderBy(i => i))}";
    }

    void Save()
    {
        string? p = path;
        if (p == null)
        {
            using var dlg = new SaveFileDialog { FileName = "EmissivePalette.json", Filter = "JSON|*.json" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            p = dlg.FileName;
        }
        if (overrideBox.Checked) cfg.Put(D.Stem, chosen);
        else { cfg.Put("*", chosen); }
        if (!overrideBox.Checked) cfg.sets.RemoveAll(s => s.district == D.Stem);
        cfg.Save(p);
        status.Text = $"Saved {p}. Re-import the districts in Unity to rebuild the emissive arrays.";
    }
}

/// <summary>Step 10b street lights: auto-picks lamp-like placement sprites (tall and thin, with a glowing head over a thin pole) and
/// writes UnityProject/Assets/Quarantine/Settings/Resources/LampFixtures.json (district + bank:image ids only). Runtime/Enhanced/LightingStreetLights.cs spawns point lights there.</summary>
static class LampProposal
{
    public sealed class Lamp { public string district { get; set; } = ""; public int bank { get; set; } public int image { get; set; } }
    public sealed class Config { public List<Lamp> lamps { get; set; } = new(); }

    public static string? DefaultPath() => EmissiveConfig.DefaultPath() is string p ? Path.Combine(Path.GetDirectoryName(p)!, "LampFixtures.json") : null;

    /// <summary>Opaque bbox at least 1.8× taller than wide; ≥ 6 "light" texels (see <see cref="LightIndices"/>) in its top 30%; the lower half
    /// has few light texels (signs and lit doors glow all over) and is a pole (average opaque run ≤ 70% of the bbox width, or ≤ 10 px wide).</summary>
    public static bool LooksLikeLamp(SprFrame f, HashSet<int> glow)
    {
        int x0 = f.Width, x1 = -1, y0 = f.Height, y1 = -1;
        for (int y = 0; y < f.Height; y++)
            for (int x = 0; x < f.Width; x++)
                if (f.Pixels[y * f.Width + x] != 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        if (x1 < 0) return false;
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        if (h < 1.8f * w || h < 30) return false;
        int topGlow = 0, lowGlow = 0, lowOpaque = 0, lowRows = 0;
        for (int y = y0; y <= y1; y++)
        {
            bool top = y < y0 + h * 0.3f, low = y >= y0 + h / 2;
            if (low) lowRows++;
            for (int x = x0; x <= x1; x++)
            {
                int i = f.Pixels[y * f.Width + x];
                if (i == 0) continue;
                if (top && glow.Contains(i)) topGlow++;
                if (low) { lowOpaque++; if (glow.Contains(i)) lowGlow++; }
            }
        }
        return topGlow >= 6 && lowGlow <= Math.Max(4, topGlow / 4) && (w <= 10 || lowOpaque <= 0.7f * w * lowRows);
    }

    /// <summary>The emissive set plus bright saturated colours and near-whites: lamp heads are often white tubes, which are not in the
    /// emissive set (white is common on painted highlights).</summary>
    public static HashSet<int> LightIndices(Palette pal, HashSet<int> glow)
    {
        var set = new HashSet<int>(glow);
        for (int i = 1; i < 256; i++)
        {
            int r = pal.R(i), g = pal.G(i), b = pal.B(i), mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
            double sat = mx == 0 ? 0 : (mx - mn) / (double)mx;
            if (!(r == 255 && g == 0 && b == 255) && ((mx >= 200 && sat >= 0.6) || (mx >= 235 && sat <= 0.25))) set.Add(i);
        }
        return set;
    }

    public static Config Propose(GameData g, EmissiveConfig cfg, Action<string>? log = null)
    {
        var result = new Config();
        foreach (var d in g.GetDistricts())
        {
            var glow = LightIndices(g.GetPalette(d), cfg.For(d.Stem));
            var used = DistrictMesh.Load(g, d).BuildDistrict().Where(f => f.Kind == FaceKind.Placement && f.Resolved && f.Bank >= 0)
                .GroupBy(f => (f.Bank, f.Image)).ToDictionary(x => x.Key, x => x.Count());
            foreach (var ((bank, image), n) in used.OrderBy(x => x.Key))
            {
                if (bank >= d.Banks.Length || !g.Has(d.Banks[bank])) continue;
                var frames = g.GetSprite(d.Banks[bank]).Frames;
                if (image >= frames.Count || !LooksLikeLamp(frames[image], glow)) continue;
                result.lamps.Add(new Lamp { district = d.Stem, bank = bank, image = image });
                log?.Invoke($"{d.Stem} {bank}:{image} ({frames[image].Width}x{frames[image].Height}, {n} placements)");
            }
        }
        return result;
    }

    public static void Save(Config c, string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(c, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>CLI: --propose-lamps [out.json] (default: the repo's LampFixtures.json).</summary>
    public static int Command(string[] args)
    {
        try
        {
            var g = DataFolder.TryAuto(out var error) ?? throw new InvalidOperationException("no data folder: " + error);
            string path = args.Length > 1 ? args[1] : DefaultPath() ?? throw new InvalidOperationException("repo not found; pass an output path");
            var c = Propose(g, EmissiveConfig.Load(EmissiveConfig.DefaultPath()), Console.WriteLine);
            Save(c, path);
            Console.WriteLine($"{c.lamps.Count} lamp fixtures -> {path}");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
