using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Media;
using System.Runtime.InteropServices;
using Quarantine.Export;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>Palette indices → Bitmap, drawn directly (no dependency on Export.Render).</summary>
static class Pixels
{
    public static Bitmap ToBitmap(byte[] indices, int w, int h, Palette pal, bool index0Transparent)
    {
        var bmp = new Bitmap(Math.Max(w, 1), Math.Max(h, 1), PixelFormat.Format32bppArgb);
        if (w == 0 || h == 0) return bmp;
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var row = new int[w];
        var rgb = pal.Rgb;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = indices[y * w + x];
                row[x] = index0Transparent && i == 0 ? 0 : unchecked((int)0xFF000000) | rgb[i * 3] << 16 | rgb[i * 3 + 1] << 8 | rgb[i * 3 + 2];
            }
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, w);
        }
        bmp.UnlockBits(data);
        return bmp;
    }

    public static void Checkerboard(Graphics g, Rectangle r, int cell = 8)
    {
        g.FillRectangle(Brushes.White, r);
        for (int y = r.Top; y < r.Bottom; y += cell)
            for (int x = r.Left + ((y - r.Top) / cell % 2) * cell; x < r.Right; x += cell * 2)
                g.FillRectangle(Brushes.LightGray, x, y, Math.Min(cell, r.Right - x), Math.Min(cell, r.Bottom - y));
    }

    public static void DrawNearest(Graphics g, Image img, Rectangle dest)
    {
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(img, dest);
    }

    /// <summary>Default palette (district index) for a file: the district whose bank table lists it (so WALL1 → FLOOR, not WFLOOR),
    /// else by name prefix: K→KFLOOR, P→PFLOOR, J→JFLOOR, W→WFLOOR, S→SFLOOR, else FLOOR.</summary>
    public static int DistrictForName(string fileName) =>
        Textures.Districts.FirstOrDefault(d => d.Banks.Contains(fileName, StringComparer.OrdinalIgnoreCase))?.Index
        ?? char.ToUpperInvariant(fileName[0]) switch { 'K' => 1, 'P' => 2, 'J' => 3, 'W' => 4, 'S' => 5, _ => 0 };

    public static ComboBox PaletteCombo(int selected)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        foreach (var d in Textures.Districts) c.Items.Add($"{d.FloorImg} ({d.Name})");
        c.SelectedIndex = selected;
        return c;
    }

    public static Label Label(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 7, 3, 0) };
}

/// <summary>A zoomed, nearest-neighbour view of one indexed image with a checkerboard behind transparent pixels.</summary>
sealed class ZoomView : Control
{
    byte[] indices = Array.Empty<byte>();
    int w, h, zoom = 4;
    Palette? pal;
    Bitmap? bmp;
    public event Action<string>? Hover;

    public ZoomView() { DoubleBuffered = true; }

    public void SetImage(byte[] idx, int width, int height, Palette palette, bool index0Transparent)
    {
        indices = idx; w = width; h = height; pal = palette;
        bmp?.Dispose();
        bmp = Pixels.ToBitmap(idx, w, h, palette, index0Transparent);
        UpdateSize();
    }

    public int Zoom { get => zoom; set { zoom = value; UpdateSize(); } }

    void UpdateSize() { Size = new Size(Math.Max(w * zoom, 1), Math.Max(h * zoom, 1)); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (bmp == null) return;
        var r = new Rectangle(0, 0, w * zoom, h * zoom);
        Pixels.Checkerboard(e.Graphics, r);
        Pixels.DrawNearest(e.Graphics, bmp, r);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int x = e.X / zoom, y = e.Y / zoom;
        if (pal == null || x < 0 || y < 0 || x >= w || y >= h) return;
        int i = indices[y * w + x];
        Hover?.Invoke($"x={x}  y={y}  index={i}  RGB=({pal.R(i)}, {pal.G(i)}, {pal.B(i)})");
    }

    protected override void Dispose(bool disposing) { if (disposing) bmp?.Dispose(); base.Dispose(disposing); }
}

/// <summary>Zoom control + scrollable ZoomView + hover readout. Used by IMG directly and inside the SPR preview.</summary>
sealed class IndexedView : UserControl
{
    public readonly ZoomView View = new();
    public readonly FlowLayoutPanel Bar = new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 20, Text = "hover over the image" };
    readonly NumericUpDown zoomBox = new() { Minimum = 1, Maximum = 16, Width = 50 };

    public IndexedView(int zoom)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = SystemColors.ControlDark };
        scroll.Controls.Add(View);
        zoomBox.Value = zoom; View.Zoom = zoom;
        zoomBox.ValueChanged += (_, _) => View.Zoom = (int)zoomBox.Value;
        View.Hover += s => status.Text = s;
        Bar.Controls.Add(Pixels.Label("Zoom"));
        Bar.Controls.Add(zoomBox);
        Controls.Add(scroll);
        Controls.Add(status);
        Controls.Add(Bar);
    }
}

sealed class ImgPreview : UserControl
{
    public ImgPreview(ImgFile img)
    {
        var v = new IndexedView(3) { Dock = DockStyle.Fill };
        v.View.SetImage(img.Indices, img.ImageWidth, img.ImageHeight, img.Palette, false);
        v.Bar.Controls.Add(Pixels.Label($"{img.ImageWidth}×{img.ImageHeight}, own palette"));
        Controls.Add(v);
    }
}

sealed class ZzzPreview : UserControl
{
    public ZzzPreview(Zzz z)
    {
        var v = new IndexedView(3) { Dock = DockStyle.Fill };
        v.View.SetImage(z.Pixels, Zzz.Width, Zzz.Height, Palette.FromVga6(z.Palette6), false);
        Controls.Add(v);
    }
}

/// <summary>SPR bank: layout toggle, palette choice, frame strip, frame stepper, playback, big zoomed view.</summary>
sealed class SprPreview : UserControl
{
    readonly SprFile spr;
    readonly GameData g;
    readonly IndexedView view = new(6) { Dock = DockStyle.Fill };
    readonly ComboBox layoutBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80 };
    readonly ComboBox paletteBox;
    readonly NumericUpDown frameBox = new() { Minimum = 0, Width = 60 };
    readonly CheckBox play = new() { Text = "Play", AutoSize = true, Appearance = Appearance.Button };
    readonly TrackBar fps = new() { Minimum = 1, Maximum = 30, Value = 8, Width = 120, TickStyle = TickStyle.None };
    readonly Label fpsLabel = Pixels.Label("8 fps");
    readonly StripView strip = new();
    readonly System.Windows.Forms.Timer timer = new();
    readonly Action<int, int> highlightBytes;
    Bitmap[] thumbs = Array.Empty<Bitmap>();

    public SprPreview(GameData g, string fileName, SprFile spr, Action<int, int> highlightBytes)
    {
        this.g = g; this.spr = spr; this.highlightBytes = highlightBytes;
        var known = SprFile.KnownLayout(fileName);
        layoutBox.Items.AddRange(new object[] { "Linear", "Planar" });
        layoutBox.SelectedIndex = known == SprLayout.Planar ? 1 : 0;
        paletteBox = Pixels.PaletteCombo(Pixels.DistrictForName(fileName));
        frameBox.Maximum = Math.Max(0, spr.Frames.Count - 1);

        var bar = view.Bar;
        bar.Controls.Add(Pixels.Label("Layout"));
        bar.Controls.Add(layoutBox);
        bar.Controls.Add(Pixels.Label(known == null ? "(unknown: judge by eye)" : "(known)"));
        bar.Controls.Add(Pixels.Label("Palette"));
        bar.Controls.Add(paletteBox);
        bar.Controls.Add(Pixels.Label($"Frame (of {spr.Frames.Count})"));
        bar.Controls.Add(frameBox);
        bar.Controls.Add(play);
        bar.Controls.Add(fps);
        bar.Controls.Add(fpsLabel);

        var stripHost = new Panel { Dock = DockStyle.Top, Height = 92, AutoScroll = true, BackColor = SystemColors.ControlDark };
        stripHost.Controls.Add(strip);
        strip.FrameClicked += i => frameBox.Value = i;

        Controls.Add(view);
        Controls.Add(stripHost);

        layoutBox.SelectedIndexChanged += (_, _) => Rebuild();
        paletteBox.SelectedIndexChanged += (_, _) => Rebuild();
        frameBox.ValueChanged += (_, _) => ShowFrame();
        fps.ValueChanged += (_, _) => { timer.Interval = 1000 / fps.Value; fpsLabel.Text = $"{fps.Value} fps"; };
        play.CheckedChanged += (_, _) => timer.Enabled = play.Checked;
        timer.Interval = 1000 / fps.Value;
        timer.Tick += (_, _) => { if (spr.Frames.Count > 0) frameBox.Value = (frameBox.Value + 1) % spr.Frames.Count; };
        Rebuild();
    }

    Palette CurrentPalette => g.GetPalette(Textures.Districts[paletteBox.SelectedIndex]);

    byte[] FramePixels(SprFrame f)
    {
        // Planar needs width % 4 == 0; other frames are shown linear (can't be planar as the reference describes it).
        if (layoutBox.SelectedIndex == 1 && f.Width % 4 == 0) return f.Deplanarize();
        return f.Pixels;
    }

    void Rebuild()
    {
        foreach (var t in thumbs) t.Dispose();
        var pal = CurrentPalette;
        thumbs = spr.Frames.Select(f => Pixels.ToBitmap(FramePixels(f), f.Width, f.Height, pal, true)).ToArray();
        strip.SetThumbs(thumbs);
        ShowFrame();
    }

    void ShowFrame()
    {
        if (spr.Frames.Count == 0) return;
        int i = (int)frameBox.Value;
        var f = spr.Frames[i];
        view.View.SetImage(FramePixels(f), f.Width, f.Height, CurrentPalette, true);
        strip.Selected = i;
        if (!play.Checked)
        {
            int offset = 1 + 2 * spr.Frames.Count + spr.Frames.Take(i).Sum(x => x.Width * x.Height);
            highlightBytes(offset, f.Width * f.Height);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); foreach (var t in thumbs) t.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>Horizontal strip of frame thumbnails (fit to 64 px tall, nearest-neighbour); click picks a frame.</summary>
sealed class StripView : Control
{
    const int H = 64, Gap = 4;
    Bitmap[] thumbs = Array.Empty<Bitmap>();
    Rectangle[] boxes = Array.Empty<Rectangle>();
    int selected;
    public event Action<int>? FrameClicked;

    public StripView() { DoubleBuffered = true; }
    public int Selected { get => selected; set { selected = value; Invalidate(); } }

    public void SetThumbs(Bitmap[] t)
    {
        thumbs = t;
        boxes = new Rectangle[t.Length];
        int x = Gap;
        for (int i = 0; i < t.Length; i++)
        {
            // Integer upscale (max 4×) keeps pixels square; tall frames shrink to fit.
            float s = t[i].Height > H ? (float)H / t[i].Height : Math.Min(4, H / Math.Max(t[i].Height, 1));
            boxes[i] = new Rectangle(x, Gap, Math.Max((int)(t[i].Width * s), 2), Math.Max((int)(t[i].Height * s), 2));
            x += boxes[i].Width + Gap;
        }
        Size = new Size(x, H + Gap * 2);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        for (int i = 0; i < thumbs.Length; i++)
        {
            Pixels.Checkerboard(e.Graphics, boxes[i], 4);
            Pixels.DrawNearest(e.Graphics, thumbs[i], boxes[i]);
            if (i == selected) e.Graphics.DrawRectangle(new Pen(Color.Yellow, 2), Rectangle.Inflate(boxes[i], 1, 1));
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = Array.FindIndex(boxes, b => b.Contains(e.Location));
        if (i >= 0) FrameClicked?.Invoke(i);
    }
}

/// <summary>16×16 swatches with index labels.</summary>
sealed class PaletteView : Control
{
    const int Cell = 36;
    readonly Palette pal;
    public PaletteView(Palette pal) { this.pal = pal; DoubleBuffered = true; Size = new Size(Cell * 16 + 1, Cell * 16 + 1); }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var font = new Font("Consolas", 7f);
        for (int i = 0; i < 256; i++)
        {
            var r = new Rectangle(i % 16 * Cell, i / 16 * Cell, Cell, Cell);
            var c = Color.FromArgb(pal.R(i), pal.G(i), pal.B(i));
            using (var b = new SolidBrush(c)) e.Graphics.FillRectangle(b, r);
            e.Graphics.DrawRectangle(Pens.Black, r);
            e.Graphics.DrawString(i.ToString(), font, c.GetBrightness() > 0.5f ? Brushes.Black : Brushes.White, r.X + 2, r.Y + 2);
        }
    }
}

/// <summary>Every wall/object bank image of a district (labelled bank:image) plus the floor atlas tiles (floor:i).</summary>
sealed class TexturesView : Control
{
    const int Cell = 64, LabelH = 14, Cols = 12, Pad = 6, HeaderH = 18;
    readonly List<(string text, int y)> headers = new();
    readonly List<(Bitmap bmp, string label, Rectangle r)> cells = new();

    public TexturesView(GameData g, DistrictInfo d, Action<string> log)
    {
        DoubleBuffered = true;
        var pal = g.GetPalette(d);
        int y = Pad;
        void Section(string title, IList<(Bitmap, string)> items)
        {
            headers.Add((title, y));
            y += HeaderH;
            for (int i = 0; i < items.Count; i++)
            {
                var (bmp, label) = items[i];
                cells.Add((bmp, label, new Rectangle(Pad + i % Cols * (Cell + Pad), y + i / Cols * (Cell + LabelH + Pad), Cell, Cell)));
            }
            y += (items.Count + Cols - 1) / Cols * (Cell + LabelH + Pad) + Pad;
        }

        for (int b = 0; b < d.Banks.Length; b++)
        {
            var items = new List<(Bitmap, string)>();
            try
            {
                // Bank SPRs are linear (SprFile.KnownLayout; district-worker.js reads them row-major).
                var spr = g.GetBank(d, b);
                for (int i = 0; i < spr.Frames.Count; i++)
                    items.Add((Pixels.ToBitmap(spr.Frames[i].Pixels, spr.Frames[i].Width, spr.Frames[i].Height, pal, true), $"{b}:{i}"));
            }
            catch (Exception e) { log($"Textures {d.Stem} bank {b} ({d.Banks[b]}): {e.Message}"); }
            Section($"bank {b}: {d.Banks[b]}", items);
        }

        var floor = g.GetImg(d.FloorImg);
        var tiles = new List<(Bitmap, string)>();
        for (int t = 0; t < 15; t++)
        {
            var px = new byte[64 * 64];
            int ox = t % 5 * 64, oy = t / 5 * 64;
            for (int row = 0; row < 64; row++)
                Buffer.BlockCopy(floor.Indices, (oy + row) * floor.ImageWidth + ox, px, row * 64, 64);
            tiles.Add((Pixels.ToBitmap(px, 64, 64, pal, false), $"floor:{t}"));
        }
        Section($"floor atlas: {d.FloorImg} (5×3 tiles of 64×64)", tiles);
        Size = new Size(Pad + Cols * (Cell + Pad), y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var gr = e.Graphics;
        using var bold = new Font(Font, FontStyle.Bold);
        foreach (var (text, y) in headers) gr.DrawString(text, bold, Brushes.Black, Pad, y);
        foreach (var (bmp, label, r) in cells)
        {
            // Fit inside the cell, keeping aspect (object sprites vary in size).
            float s = Math.Min(1f * Cell / bmp.Width, 1f * Cell / bmp.Height);
            if (bmp.Width <= Cell && bmp.Height <= Cell) s = Math.Max(1, (int)s);
            var dest = new Rectangle(r.X, r.Y, Math.Max(1, (int)(bmp.Width * s)), Math.Max(1, (int)(bmp.Height * s)));
            Pixels.Checkerboard(gr, dest, 4);
            Pixels.DrawNearest(gr, bmp, dest);
            gr.DrawString(label, Font, Brushes.Black, r.X, r.Bottom);
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) foreach (var c in cells) c.bmp.Dispose(); base.Dispose(disposing); }
}

/// <summary>VOC: waveform + play/stop via an in-memory WAV.</summary>
sealed class VocPreview : UserControl
{
    readonly Voc voc;
    SoundPlayer? player;

    public VocPreview(Voc voc, Action<string> log)
    {
        this.voc = voc;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var playBtn = new Button { Text = "Play", AutoSize = true };
        var stopBtn = new Button { Text = "Stop", AutoSize = true };
        bar.Controls.Add(playBtn);
        bar.Controls.Add(stopBtn);
        bar.Controls.Add(Pixels.Label($"{voc.SampleRate} Hz, {voc.Pcm8Unsigned.Length} samples, {(voc.SampleRate > 0 ? voc.Pcm8Unsigned.Length / (double)voc.SampleRate : 0):0.00} s, {voc.Blocks.Count} blocks"));
        var wave = new WaveView(voc.Pcm8Unsigned) { Dock = DockStyle.Fill };
        playBtn.Click += (_, _) =>
        {
            try
            {
                player?.Stop();
                player = new SoundPlayer(new MemoryStream(MakeWav()));
                player.Play();
            }
            catch (Exception e) { log($"VOC play: {e.Message}"); }
        };
        stopBtn.Click += (_, _) => player?.Stop();
        Controls.Add(wave);
        Controls.Add(bar);
    }

    byte[] MakeWav()
    {
        try { return Wav.Encode(voc.SampleRate, voc.Pcm8Unsigned); }
        catch (NotImplementedException) { return SimpleWav(voc.SampleRate, voc.Pcm8Unsigned); }
    }

    /// <summary>Standard 44-byte RIFF header + 8-bit unsigned mono PCM (fallback until Export's Wav lands).</summary>
    static byte[] SimpleWav(int rate, byte[] pcm)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + pcm.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate); w.Write((short)1); w.Write((short)8);
        w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm);
        return ms.ToArray();
    }

    protected override void Dispose(bool disposing) { if (disposing) player?.Dispose(); base.Dispose(disposing); }

    sealed class WaveView : Control
    {
        readonly byte[] pcm;
        public WaveView(byte[] pcm) { this.pcm = pcm; DoubleBuffered = true; BackColor = Color.Black; ResizeRedraw = true; }

        protected override void OnPaint(PaintEventArgs e)
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            e.Graphics.DrawLine(Pens.DimGray, 0, h / 2, w, h / 2);
            if (pcm.Length == 0 || w == 0) return;
            for (int x = 0; x < w; x++)
            {
                int a = (int)((long)pcm.Length * x / w), b = Math.Max(a + 1, (int)((long)pcm.Length * (x + 1) / w));
                int lo = 255, hi = 0;
                for (int i = a; i < b && i < pcm.Length; i++) { lo = Math.Min(lo, pcm[i]); hi = Math.Max(hi, pcm[i]); }
                e.Graphics.DrawLine(Pens.LimeGreen, x, h - 1 - hi * (h - 1) / 255, x, h - 1 - lo * (h - 1) / 255);
            }
        }
    }
}
