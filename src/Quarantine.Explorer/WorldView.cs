using System.Numerics;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>Top-down district grid: one square per MAP cell, with zoom (wheel), pan (drag) and overlays.</summary>
sealed class MapPane : Control
{
    public readonly MapFile Map;
    readonly BlkFile blk;
    readonly Func<RectangleF, Size, Bitmap?> texturedTopDown;
    public float Zoom = 6;          // pixels per cell
    public PointF Offset;           // screen position of cell (0,0)'s top-left corner
    public bool ShowIds, ShowBits, ShowGrid = true, Textured;
    public Point? Selected;
    Point? hover;
    Point dragFrom; bool dragged;
    bool userView; // until the user pans or zooms, keep the whole map fitted when the pane resizes
    Bitmap? texCache; (float, PointF, Size) texKey;

    public event Action<string>? HoverText;
    public event Action<int, int>? CellClicked;

    public MapPane(MapFile map, BlkFile blk, Func<RectangleF, Size, Bitmap?> texturedTopDown)
    {
        Map = map; this.blk = blk; this.texturedTopDown = texturedTopDown;
        DoubleBuffered = true;
        BackColor = Color.Black;
    }

    public void Fit()
    {
        if (Width < 10 || Height < 10) return;
        Zoom = Math.Max(1, Math.Min(Width / (float)Map.Width, Height / (float)Map.Height));
        Offset = new PointF((Width - Zoom * Map.Width) / 2, (Height - Zoom * Map.Height) / 2);
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (!userView) Fit(); }

    public void CentreOn(int x, int y, float zoom)
    {
        Zoom = zoom; userView = true;
        Offset = new PointF(Width / 2f - (x + 0.5f) * zoom, Height / 2f - (y + 0.5f) * zoom);
        Invalidate();
    }

    /// <summary>Stable colour per BlockId: a multiplicative hash, kept away from black.</summary>
    public static Color BlockColour(int id)
    {
        if (id == 0) return Color.Black;
        uint h = (uint)id * 2654435761u;
        return Color.FromArgb(60 + (int)(h >> 24) % 180, 60 + (int)(h >> 16 & 0xFF) % 180, 60 + (int)(h >> 8 & 0xFF) % 180);
    }

    Point CellAt(Point p) => new((int)Math.Floor((p.X - Offset.X) / Zoom), (int)Math.Floor((p.Y - Offset.Y) / Zoom));

    protected override void OnPaint(PaintEventArgs e)
    {
        var gr = e.Graphics;
        int x0 = Math.Max(0, (int)(-Offset.X / Zoom)), y0 = Math.Max(0, (int)(-Offset.Y / Zoom));
        int x1 = Math.Min(Map.Width, (int)((Width - Offset.X) / Zoom) + 1), y1 = Math.Min(Map.Height, (int)((Height - Offset.Y) / Zoom) + 1);
        RectangleF R(int x, int y) => new(Offset.X + x * Zoom, Offset.Y + y * Zoom, Zoom, Zoom);

        if (Textured)
        {
            // The GL renderer draws the floors straight down for exactly the visible window.
            var key = (Zoom, Offset, Size);
            if (texCache == null || texKey != key)
            {
                texCache?.Dispose();
                var world = new RectangleF(-Offset.X / Zoom * DistrictLayout.CellSize, -Offset.Y / Zoom * DistrictLayout.CellSize,
                    Width / Zoom * DistrictLayout.CellSize, Height / Zoom * DistrictLayout.CellSize);
                texCache = texturedTopDown(world, Size);
                texKey = key;
            }
            if (texCache != null) gr.DrawImageUnscaled(texCache, 0, 0);
        }
        else
        {
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    using var b = new SolidBrush(BlockColour(Map[x, y].BlockId));
                    gr.FillRectangle(b, R(x, y));
                }
        }
        if (ShowGrid && Zoom >= 4)
        {
            using var pen = new Pen(Color.FromArgb(90, 0, 0, 0));
            for (int x = x0; x <= x1; x++) gr.DrawLine(pen, Offset.X + x * Zoom, Offset.Y + y0 * Zoom, Offset.X + x * Zoom, Offset.Y + y1 * Zoom);
            for (int y = y0; y <= y1; y++) gr.DrawLine(pen, Offset.X + x0 * Zoom, Offset.Y + y * Zoom, Offset.X + x1 * Zoom, Offset.Y + y * Zoom);
        }
        if ((ShowIds || ShowBits) && Zoom >= 16)
        {
            using var font = new Font("Consolas", Math.Min(9f, Zoom / 4.2f));
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    var c = Map[x, y];
                    var r = R(x, y);
                    if (ShowIds && c.BlockId != 0) Outlined(gr, c.BlockId.ToString(), font, r.X + 1, r.Y + 1, Color.White);
                    // Variant as "v1..v3", marker as "m<n>"; zero values are left out to keep the grid readable.
                    if (ShowBits && c.Variant != 0) Outlined(gr, "v" + c.Variant, font, r.X + 1, r.Y + r.Height / 3, Color.Yellow);
                    if (ShowBits && c.Marker != 0) Outlined(gr, "m" + c.Marker, font, r.X + 1, r.Y + r.Height * 2 / 3, Color.Cyan);
                }
        }
        if (Selected is Point s)
            using (var pen = new Pen(Color.Red, 2)) gr.DrawRectangle(pen, Offset.X + s.X * Zoom, Offset.Y + s.Y * Zoom, Zoom, Zoom);
    }

    static void Outlined(Graphics gr, string s, Font f, float x, float y, Color c)
    {
        gr.DrawString(s, f, Brushes.Black, x + 1, y + 1);
        using var b = new SolidBrush(c);
        gr.DrawString(s, f, b, x, y);
    }

    protected override void OnMouseDown(MouseEventArgs e) { dragFrom = e.Location; dragged = false; Focus(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.None)
        {
            int dx = e.X - dragFrom.X, dy = e.Y - dragFrom.Y;
            if (dragged || Math.Abs(dx) + Math.Abs(dy) > 3)
            {
                dragged = userView = true;
                Offset = new PointF(Offset.X + dx, Offset.Y + dy);
                dragFrom = e.Location;
                Invalidate();
            }
            return;
        }
        var c = CellAt(e.Location);
        if (c == hover) return;
        hover = c;
        if (c.X < 0 || c.Y < 0 || c.X >= Map.Width || c.Y >= Map.Height) { HoverText?.Invoke(""); return; }
        var cell = Map[c.X, c.Y];
        int slot = BlkFile.SlotForBlockId(cell.BlockId);
        string blkText = slot < 0 ? "empty cell" : slot >= blk.Slots.Length ? $"slot {slot} out of range ({blk.Slots.Length} slots)"
            : $"slot {slot}: n0={blk.Slots[slot].Floors.Length} floors, n1={blk.Slots[slot].Walls.Length} walls, " +
              $"n2={blk.Slots[slot].Materials.Length} materials, n3={blk.Slots[slot].Placements.Length} placements";
        HoverText?.Invoke($"x {c.X}, y {c.Y}   raw 0x{cell.Raw:X4}   block {cell.BlockId}, variant {cell.Variant}, marker {cell.Marker}" +
                          $"{(cell.Latch ? ", latch" : "")}   BLK {blkText}");
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragged || e.Button != MouseButtons.Left) return;
        var c = CellAt(e.Location);
        if (c.X < 0 || c.Y < 0 || c.X >= Map.Width || c.Y >= Map.Height) return;
        Selected = c;
        Invalidate();
        CellClicked?.Invoke(c.X, c.Y);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        float old = Zoom; userView = true;
        Zoom = Math.Clamp(Zoom * (e.Delta > 0 ? 1.25f : 0.8f), 1, 96);
        // Keep the point under the cursor fixed.
        Offset = new PointF(e.X - (e.X - Offset.X) * Zoom / old, e.Y - (e.Y - Offset.Y) * Zoom / old);
        Invalidate();
    }
}

/// <summary>Shows the latest rendered frame and turns mouse/keyboard into camera moves.</summary>
sealed class View3D : Control
{
    public Bitmap? Frame;
    public Func<Bitmap?>? Renderer;
    public readonly Camera Cam = new();
    public Vector3 OrbitTarget;
    readonly HashSet<Keys> held = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    Point last;
    public event Action? CameraMoved;

    public View3D()
    {
        DoubleBuffered = true;
        BackColor = Color.Black;
        SetStyle(ControlStyles.Selectable, true);
        timer.Tick += (_, _) => Fly();
    }

    public void Redraw()
    {
        if (Renderer == null || Width < 8 || Height < 8) return;
        var old = Frame;
        Frame = Renderer();
        old?.Dispose();
        Invalidate();
        CameraMoved?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Frame == null) return;
        // Letterbox: frames may have a fixed aspect (game view 320×200).
        float s = Math.Min(Width / (float)Frame.Width, Height / (float)Frame.Height);
        int w = (int)(Frame.Width * s), h = (int)(Frame.Height * s);
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        e.Graphics.DrawImage(Frame, (Width - w) / 2, (Height - h) / 2, w, h);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Redraw(); }
    protected override bool IsInputKey(Keys k) => true;

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); last = e.Location; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        float dx = (e.X - last.X) * 0.005f, dy = (e.Y - last.Y) * 0.005f;
        last = e.Location;
        if (e.Button == MouseButtons.Right)
        {
            // Mouse right turns right: from east (90°) towards south (0°), i.e. the heading decreases.
            Cam.Heading -= dx;
            Cam.Pitch = Math.Clamp(Cam.Pitch - dy, -1.55f, 1.55f);
            Redraw();
        }
        else if (e.Button == MouseButtons.Left)
        {
            // Orbit: swing the camera around OrbitTarget at the same distance.
            float dist = Vector3.Distance(Cam.Pos, OrbitTarget);
            Cam.Heading -= dx;
            Cam.Pitch = Math.Clamp(Cam.Pitch - dy, -1.55f, 1.55f);
            Cam.Pos = OrbitTarget - Cam.Forward * dist;
            Redraw();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        float dist = Math.Max(16, Vector3.Distance(Cam.Pos, OrbitTarget));
        Cam.Pos += Cam.Forward * dist * (e.Delta > 0 ? 0.2f : -0.25f);
        Redraw();
    }

    protected override void OnKeyDown(KeyEventArgs e) { held.Add(e.KeyCode); timer.Start(); }
    protected override void OnKeyUp(KeyEventArgs e) { held.Remove(e.KeyCode); if (held.Count == 0) timer.Stop(); }
    protected override void OnLostFocus(EventArgs e) { held.Clear(); timer.Stop(); base.OnLostFocus(e); }

    void Fly()
    {
        float speed = (ModifierKeys & Keys.Shift) != 0 ? 120 : 16;
        var move = Vector3.Zero;
        if (held.Contains(Keys.W)) move += Cam.Forward;
        if (held.Contains(Keys.S)) move -= Cam.Forward;
        if (held.Contains(Keys.D)) move += Cam.Right;
        if (held.Contains(Keys.A)) move -= Cam.Right;
        if (held.Contains(Keys.E) || held.Contains(Keys.Space)) move += new Vector3(0, 0, -1);
        if (held.Contains(Keys.Q) || held.Contains(Keys.C)) move += new Vector3(0, 0, 1);
        if (move == Vector3.Zero) return;
        Cam.Pos += move * speed;
        OrbitTarget += move * speed;
        Redraw();
    }

    protected override void Dispose(bool disposing) { if (disposing) { timer.Dispose(); Frame?.Dispose(); } base.Dispose(disposing); }
}

/// <summary>MAP/BLK/BSP preview: map pane on top, 3D view below.</summary>
sealed class WorldView : UserControl
{
    public enum Mode { Block, Neighbourhood, District }

    readonly GameData g;
    DistrictGpu gpu = null!;
    MapPane map = null!;
    public readonly View3D View = new() { Dock = DockStyle.Fill };
    public readonly RenderOptions Options = new();
    readonly SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
    readonly Label hover = new() { Dock = DockStyle.Bottom, Height = 18, AutoEllipsis = true };
    readonly TextBox pose = new() { Dock = DockStyle.Bottom, ReadOnly = true, BorderStyle = BorderStyle.None };
    readonly ComboBox modeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    readonly CheckBox gameAspect = new() { Text = "320×200 view", AutoSize = true };
    readonly Action<string> logError;
    Scene? local;
    Point cell;

    public MapPane Map => map;
    public DistrictInfo District => gpu.District;

    public WorldView(GameData g, DistrictInfo d, Action<string> logError)
    {
        this.g = g; this.logError = logError;
        var mapBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        var viewBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        split.Panel1.Controls.Add(hover);
        split.Panel1.Controls.Add(mapBar);
        split.Panel2.Controls.Add(View);
        split.Panel2.Controls.Add(pose);
        split.Panel2.Controls.Add(viewBar);
        Controls.Add(split);

        mapBar.Controls.Add(Check("Block IDs", v => { map.ShowIds = v; map.Invalidate(); }));
        mapBar.Controls.Add(Check("Variant/marker", v => { map.ShowBits = v; map.Invalidate(); }));
        mapBar.Controls.Add(Check("Grid", v => { map.ShowGrid = v; map.Invalidate(); }, true));
        mapBar.Controls.Add(Check("Textured top-down", v => { map.Textured = v; map.Invalidate(); }));
        mapBar.Controls.Add(Button("Fit", () => map.Fit()));
        mapBar.Controls.Add(new Label { Text = "wheel: zoom, drag: pan, click: select cell", AutoSize = true, Padding = new Padding(0, 6, 0, 0) });

        modeBox.Items.AddRange(new object[] { Mode.Block, Mode.Neighbourhood, Mode.District });
        modeBox.SelectedIndex = 0;
        modeBox.SelectedIndexChanged += (_, _) => { BuildLocal(); ResetCamera(); };
        viewBar.Controls.Add(modeBox);
        viewBar.Controls.Add(Check("Wireframe", v => { Options.Wireframe = v; View.Redraw(); }));
        viewBar.Controls.Add(Check("Normals", v => { Options.Normals = v; View.Redraw(); }));
        viewBar.Controls.Add(Check("Labels", v => { Options.Labels = v; View.Redraw(); }));
        viewBar.Controls.Add(Check("Placements", v => { Options.Placements = v; View.Redraw(); }, true));
        viewBar.Controls.Add(Check("Contact classes", v => { Options.ClassColours = v; View.Redraw(); }));
        viewBar.Controls.Add(Check("Fog", v => { Options.Fog = v; View.Redraw(); }));
        gameAspect.CheckedChanged += (_, _) => View.Redraw();
        viewBar.Controls.Add(gameAspect);
        viewBar.Controls.Add(Button("Reset camera", ResetCamera));
        viewBar.Controls.Add(Button("Spawn view", SpawnView));
        viewBar.Controls.Add(new Label
        {
            Text = "left-drag orbit, right-drag look, WASD move (Q/E down/up, Shift fast), wheel dolly",
            AutoSize = true, Padding = new Padding(0, 6, 0, 0),
        });
        View.CameraMoved += () => pose.Text = $"camera (engine units): {View.Cam}   cell {cell.X},{cell.Y}   mode {modeBox.SelectedItem}";
        View.Renderer = RenderFrame;
        Load += (_, _) => { split.SplitterDistance = split.Height * 2 / 5; map.Fit(); };
        SetDistrict(d);
    }

    static CheckBox Check(string text, Action<bool> changed, bool on = false)
    {
        var c = new CheckBox { Text = text, AutoSize = true, Checked = on };
        c.CheckedChanged += (_, _) => changed(c.Checked);
        return c;
    }

    static Button Button(string text, Action click)
    {
        var b = new Button { Text = text, AutoSize = true };
        b.Click += (_, _) => click();
        return b;
    }

    void SetDistrict(DistrictInfo d)
    {
        gpu = DistrictGpu.Get(g, d);
        map?.Parent?.Controls.Remove(map);
        map?.Dispose();
        map = new MapPane(gpu.Mesh.Map, g.GetBlk(d), TopDown) { Dock = DockStyle.Fill };
        map.HoverText += t => hover.Text = t;
        map.CellClicked += (x, y) => SelectCell(x, y);
        split.Panel1.Controls.Add(map);
        map.BringToFront();
        map.Fit();
        // Start on the first non-empty cell nearest the middle of the map.
        var m = gpu.Mesh.Map;
        var start = Enumerable.Range(0, m.Width * m.Height).Select(i => new Point(i % m.Width, i / m.Width))
            .Where(p => m[p.X, p.Y].BlockId != 0)
            .OrderBy(p => Math.Abs(p.X - m.Width / 2) + Math.Abs(p.Y - m.Height / 2)).FirstOrDefault();
        SelectCell(start.X, start.Y);
    }

    Bitmap? TopDown(RectangleF world, Size size)
    {
        if (size.Width < 8 || size.Height < 8) return null;
        try
        {
            var cam = new Camera { Pos = new Vector3(world.X + world.Width / 2, world.Y + world.Height / 2, -20000), OrthoWidth = world.Width };
            return gpu.Render(gpu.WholeDistrict, cam, new RenderOptions { Walls = false, Placements = false, Sky = Color.Black }, size.Width, size.Height);
        }
        catch (Exception e) { logError("top-down render: " + e.Message); return null; }
    }

    public void SelectCell(int x, int y)
    {
        cell = new Point(x, y);
        map.Selected = cell;
        map.Invalidate();
        if ((Mode)modeBox.SelectedItem! == Mode.District)
        {
            // Keep the free-fly camera; just point the orbit at the clicked cell.
            View.OrbitTarget = CellCentre(x, y);
            View.Redraw();
            return;
        }
        BuildLocal();
        ResetCamera();
    }

    Vector3 CellCentre(int x, int y) =>
        new(x * DistrictLayout.CellSize + 256, y * DistrictLayout.CellSize + 256, gpu.SupportZ(x * 512 + 256, y * 512 + 256));

    void BuildLocal()
    {
        if (local != null) DistrictGpu.Delete(local);
        local = null;
        var mode = (Mode)modeBox.SelectedItem!;
        if (mode == Mode.District) return;
        var faces = new List<MeshFace>();
        int r = mode == Mode.Block ? 0 : 1;
        for (int y = cell.Y - r; y <= cell.Y + r; y++)
            for (int x = cell.X - r; x <= cell.X + r; x++)
                if (x >= 0 && y >= 0 && x < gpu.Mesh.Map.Width && y < gpu.Mesh.Map.Height) faces.AddRange(gpu.Mesh.BuildCell(x, y));
        try { local = gpu.BuildScene(faces, labels: mode == Mode.Block); }
        catch (Exception e) { logError("3D scene: " + e.Message); }
    }

    public void SetMode(Mode m) { modeBox.SelectedItem = m; }

    public void ResetCamera()
    {
        var mode = (Mode)modeBox.SelectedItem!;
        var s = mode == Mode.District ? gpu.WholeDistrict : local;
        if (s == null) return;
        gameAspect.Checked = false;
        View.Cam.HFovDeg = 70;
        View.Cam.OrthoWidth = 0;
        View.OrbitTarget = mode == Mode.District ? s.Centre : CellCentre(cell.X, cell.Y);
        float size = (s.Max - s.Min).Length();
        // Look down at 35° from the south-west so walls on two sides are visible.
        View.Cam.Heading = MathF.PI * 0.75f;
        View.Cam.Pitch = -0.6f;
        View.Cam.Pos = View.OrbitTarget - View.Cam.Forward * Math.Max(300, size * (mode == Mode.District ? 0.6f : 0.9f));
        View.Redraw();
    }

    void SpawnView()
    {
        var k = Textures.ForStem("KCITY")!;
        if (gpu.District != k) SetDistrict(k);
        modeBox.SelectedItem = Mode.District;
        var sp = DistrictLayout.NewGameSpawn;
        cell = new Point(sp.CellX, sp.CellY);
        map.Selected = cell;
        map.CentreOn(sp.CellX, sp.CellY, 24);
        var c = gpu.SpawnCamera();
        View.Cam.Pos = c.Pos; View.Cam.Heading = c.Heading; View.Cam.Pitch = c.Pitch; View.Cam.HFovDeg = c.HFovDeg; View.Cam.OrthoWidth = 0;
        View.OrbitTarget = c.Pos + c.Forward * 512;
        gameAspect.Checked = true; // redraws
        View.Redraw();
    }

    Bitmap? RenderFrame()
    {
        var mode = (Mode)modeBox.SelectedItem!;
        var s = mode == Mode.District ? gpu.WholeDistrict : local;
        if (s == null) return null;
        int w = View.Width, h = View.Height;
        if (gameAspect.Checked) { w = Math.Min(w, h * 8 / 5); h = w * 5 / 8; } // the game's 320×200 3D viewport
        try { return gpu.Render(s, View.Cam, Options, w, h); }
        catch (Exception e) { logError("3D render: " + e.Message); View.Renderer = null; return null; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && local != null) { DistrictGpu.Delete(local); local = null; }
        base.Dispose(disposing);
    }
}
