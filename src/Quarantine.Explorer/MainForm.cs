using System.Diagnostics;
using System.Text;
using Quarantine.Export;
using Quarantine.Formats;

namespace Quarantine.Explorer;

/// <summary>A tree entry: a game file, or a virtual per-district Palette / Textures node.</summary>
sealed record Item(string Kind, string Name, DistrictInfo? District = null);

sealed class MainForm : Form
{
    const int HexLimit = 64 * 1024, HexLine = 76; // chars per hex line incl. '\n' ("XXXXXXXX  " + 16×"hh " + " " + 16 ASCII)

    GameData g;
    readonly TreeView tree = new() { Dock = DockStyle.Fill, HideSelection = false };
    readonly TextBox search = new() { Dock = DockStyle.Top, PlaceholderText = "Search files…" };
    readonly Panel preview = new() { Dock = DockStyle.Fill };
    readonly PropertyGrid props = new() { Dock = DockStyle.Fill, ToolbarVisible = false, HelpVisible = false };
    readonly RichTextBox hex = new() { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, Font = new Font("Consolas", 9f), BackColor = SystemColors.Window, DetectUrls = false };
    readonly Label hexNote = new() { Dock = DockStyle.Top, Height = 18 };
    readonly TextBox log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f) };
    readonly SplitContainer rows = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
    readonly SplitContainer cols = new() { Dock = DockStyle.Fill };
    readonly SplitContainer centerRight = new() { Dock = DockStyle.Fill };
    readonly SplitContainer propsHex = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };

    Item? current;
    object? parsed;
    bool warnedParse;

    /// <summary>Errors logged so far (the self-test fails if any).</summary>
    public int ErrorCount { get; private set; }
    /// <summary>The center pane (the self-test renders it).</summary>
    public Control PreviewPane => preview;

    public MainForm(GameData g)
    {
        this.g = g;
        Text = "Quarantine Explorer";
        Size = new Size(1600, 1000);

        var menu = new MenuStrip();
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add("Change data folder…", null, (_, _) => ChangeFolder());
        file.DropDownItems.Add("E&xit", null, (_, _) => Close());
        var export = new ToolStripMenuItem("&Export");
        export.DropDownItems.Add("Export selected", null, (_, _) => { if (current?.Kind == "file") RunExport(current.Name, o => Exporter.ExportFile(this.g, current.Name, o, Log)); });
        var ofType = new ToolStripMenuItem("Export all of type");
        foreach (var t in Exporter.Types.Where(t => t != "all"))
            ofType.DropDownItems.Add(t.ToUpperInvariant(), null, (_, _) => RunExport($"all {t}", o => Exporter.ExportAll(this.g, t, o, Log)));
        export.DropDownItems.Add(ofType);
        export.DropDownItems.Add("Export everything", null, (_, _) => RunExport("everything", o => Exporter.ExportAll(this.g, "all", o, Log)));
        export.DropDownItems.Add(new ToolStripSeparator());
        export.DropDownItems.Add("Copy JSON of selected", null, (_, _) => { var j = Json(); if (j != null) { Clipboard.SetText(j); Log($"JSON of {current!.Name} copied ({j.Length} chars)."); } });
        export.DropDownItems.Add("Open output folder", null, (_, _) => OpenOutDir());
        // GUI for the CLI tools (CLAUDE.md rule 4): inventory, validate, nrg2cue.
        var tools = new ToolStripMenuItem("&Tools");
        tools.DropDownItems.Add("Inventory report…", null, (_, _) => InventoryReport());
        tools.DropDownItems.Add("Validate all files", null, (_, _) => ValidateAll());
        tools.DropDownItems.Add("Split Nero CD image (.nrg) to cue/bin…", null, (_, _) => SplitNrg());
        menu.Items.Add(file);
        menu.Items.Add(export);
        menu.Items.Add(tools);
        var palette = new ToolStripMenuItem("&Palette");
        palette.DropDownItems.Add("Emissive picker…", null, (_, _) => new EmissivePickerForm(this.g).Show(this));
        menu.Items.Add(palette);
        MainMenuStrip = menu;

        var dump = new Button { Text = "Dump to JSON (debug)", Dock = DockStyle.Top, Height = 26 };
        dump.Click += (_, _) => DumpJson();
        propsHex.Panel1.Controls.Add(props);
        propsHex.Panel1.Controls.Add(dump);
        propsHex.Panel2.Controls.Add(hex);
        propsHex.Panel2.Controls.Add(hexNote);
        centerRight.Panel1.Controls.Add(preview);
        centerRight.Panel2.Controls.Add(propsHex);
        cols.Panel1.Controls.Add(tree);
        cols.Panel1.Controls.Add(search);
        cols.Panel2.Controls.Add(centerRight);
        rows.Panel1.Controls.Add(cols);
        rows.Panel2.Controls.Add(log);
        Controls.Add(rows);
        Controls.Add(menu);

        Load += (_, _) =>
        {
            rows.SplitterDistance = rows.Height - 150;
            cols.SplitterDistance = 240;
            centerRight.SplitterDistance = centerRight.Width - 470;
            propsHex.SplitterDistance = propsHex.Height / 2;
        };
        search.TextChanged += (_, _) => BuildTree();
        tree.AfterSelect += (_, e) => { if (e.Node?.Tag is Item it) ShowItem(it); };
        BuildTree();
        Log($"Data folder: {g.Root} ({g.FileNames.Count()} files)");
    }

    // ---------- log ----------

    public void Log(string msg)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(msg)); return; }
        log.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
    }

    void LogError(string msg) { ErrorCount++; Log("ERROR " + msg); }

    // ---------- tree ----------

    void BuildTree()
    {
        string f = search.Text.Trim();
        bool Match(string s) => f == "" || s.Contains(f, StringComparison.OrdinalIgnoreCase);
        tree.BeginUpdate();
        tree.Nodes.Clear();
        foreach (var grp in g.FileNames.Where(Match).GroupBy(n => Path.GetExtension(n).TrimStart('.') is { Length: > 0 } e ? e : "(none)").OrderBy(x => x.Key))
        {
            var node = tree.Nodes.Add($"{grp.Key} ({grp.Count()})");
            foreach (var n in grp) node.Nodes.Add(new TreeNode(n) { Tag = new Item("file", n) });
        }
        var pals = new TreeNode("Palettes");
        var texs = new TreeNode("Textures");
        var dists = new TreeNode("Districts (map + 3D)");
        foreach (var d in Textures.Districts.Where(d => g.Has(d.FloorImg)))
        {
            string p = $"{d.FloorImg} ({d.Name})", t = $"{d.Stem} ({d.Name})";
            if (Match(p) || Match("palette")) pals.Nodes.Add(new TreeNode(p) { Tag = new Item("palette", p, d) });
            if (Match(t) || Match("textures")) texs.Nodes.Add(new TreeNode(t) { Tag = new Item("textures", t, d) });
            if ((Match(t) || Match("districts")) && g.Has(d.MapFile) && g.Has(d.BlkFile)) dists.Nodes.Add(new TreeNode(t) { Tag = new Item("district", t, d) });
        }
        if (pals.Nodes.Count > 0) tree.Nodes.Add(pals);
        if (texs.Nodes.Count > 0) tree.Nodes.Add(texs);
        if (dists.Nodes.Count > 0) tree.Nodes.Add(dists);
        if (f != "") tree.ExpandAll();
        tree.EndUpdate();
    }

    void ChangeFolder()
    {
        var ng = DataFolder.Choose(forcePicker: true);
        if (ng == null) return;
        g = ng;
        BuildTree();
        Log($"Data folder: {g.Root} ({g.FileNames.Count()} files)");
    }

    // ---------- selection ----------

    /// <summary>Parses via Exporter.Parse, falling back to direct Formats calls while that is not implemented.</summary>
    object Parse(string name)
    {
        string ext = Path.GetExtension(name).ToUpperInvariant();
        if (ext == ".SPR") return g.GetSprite(name); // cached; previews need the typed object anyway
        try { return Exporter.Parse(g, name); }
        catch (NotImplementedException)
        {
            if (!warnedParse) { warnedParse = true; Log("warning: Exporter.Parse not implemented yet; using direct Formats parsers."); }
        }
        string p = g.PathOf(name);
        switch (ext)
        {
            case ".IMG": using (var f = File.OpenRead(p)) return ImgFile.IsImagex(f) ? g.GetImg(name) : RawData.Load(p);
            case ".VOC": return Voc.Load(p);
            case ".ENC": return EncFile.Load(p);
            case ".FLI": return Fli.Load(p);
            case ".MAP": return MapFile.Load(p);
            case ".BLK": return BlkFile.Load(p);
            case ".BSP": return BspFile.Load(p, BlkFile.Load(g.PathOf(Path.ChangeExtension(name, ".BLK"))));
            case ".DAT": return DatTables.Load(p);
            case ".ZZZ": return Zzz.Load(p);
            case ".KPG": return Kpg.Load(p);
            case ".GAM": return Gam.Load(p);
            default: return RawData.Load(p);
        }
    }

    public void ShowItem(Item it)
    {
        current = it;
        parsed = null;
        foreach (Control c in preview.Controls.Cast<Control>().ToArray()) c.Dispose();
        Control view;
        try
        {
            switch (it.Kind)
            {
                case "palette":
                    parsed = g.GetPalette(it.District!);
                    SetHex(it.District!.FloorImg);
                    Highlight(0x0D, 768); // IMAGEX global colour table
                    view = Scrolled(new PaletteView((Palette)parsed));
                    break;
                case "district":
                    parsed = it.District;
                    SetHex(it.District!.MapFile);
                    view = new WorldView(g, it.District!, LogError);
                    break;
                case "textures":
                    parsed = it.District;
                    SetHex(null);
                    view = Scrolled(new TexturesView(g, it.District!, LogError));
                    break;
                default:
                    SetHex(it.Name);
                    parsed = Parse(it.Name);
                    view = MakePreview(it.Name, parsed);
                    break;
            }
        }
        catch (Exception e)
        {
            LogError($"{it.Name}: {e.GetType().Name}: {e.Message}");
            view = new Label { Text = $"Could not open {it.Name}:\n{e.Message}", Dock = DockStyle.Fill, ForeColor = Color.DarkRed };
        }
        props.SelectedObject = parsed == null ? null : new ObjectView(parsed);
        view.Dock = DockStyle.Fill;
        preview.Controls.Add(view);
    }

    Control MakePreview(string name, object o)
    {
        switch (o)
        {
            case SprFile s: return new SprPreview(g, name, s, Highlight);
            case ImgFile img: return new ImgPreview(img);
            case Zzz z: return new ZzzPreview(z);
            case Voc v: return new VocPreview(v, LogError);
            case EncFile e: return TextView(EncText(e));
            case Fli f: return FliPreview(name, f);
            case MapFile or BlkFile or BspFile:
                return new WorldView(g, Textures.ForStem(Path.GetFileNameWithoutExtension(name))
                    ?? throw new InvalidOperationException($"{name} is not a district file"), LogError);
            default:
                return new Label { Text = $"No preview for {o.GetType().Name}: see the properties and hex view.", Padding = new Padding(12) };
        }
    }

    static Panel Scrolled(Control c)
    {
        var p = new Panel { AutoScroll = true };
        p.Controls.Add(c);
        return p;
    }

    static TextBox TextView(string text) => new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10f),
        Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n"),
    };

    static string EncText(EncFile e)
    {
        var sb = new StringBuilder();
        switch (e.Kind)
        {
            case EncKind.FareText:
                foreach (var l in e.Lines) sb.AppendLine(l);
                break;
            case EncKind.PasswordTable:
                sb.AppendLine("record   field0  field1  field2  field3   (XOR 0x5555 removed)");
                for (int r = 0; r < e.Passwords.Length; r++)
                    sb.AppendLine($"{r,6}   " + string.Join("  ", e.Passwords[r].Select(v => $"0x{v:X4}")));
                break;
            case EncKind.PlainWords:
                sb.AppendLine($"{e.Words.Length} u16 words (plain, little-endian):");
                for (int i = 0; i < e.Words.Length; i += 8)
                    sb.AppendLine($"{i,5}: " + string.Join(" ", e.Words.Skip(i).Take(8).Select(v => $"{v,5}")));
                if (e.Trailing.Length > 0) sb.AppendLine($"trailing byte(s): {BitConverter.ToString(e.Trailing)}");
                break;
            default:
                sb.AppendLine($"No decoding known for this ENC ({e.Raw.Length} bytes); see the hex view.");
                break;
        }
        return sb.ToString();
    }

    Control FliPreview(string name, Fli f)
    {
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, Padding = new Padding(12) };
        p.Controls.Add(new Label
        {
            AutoSize = true,
            Text = $"{(f.Magic == Fli.MagicFli ? "FLI" : "FLC")}  {f.Width}×{f.Height}, depth {f.Depth}\n" +
                   $"{f.FrameCount} frames declared, {f.Frames.Count} found (incl. ring frame)\n" +
                   $"speed {f.Speed} ({(f.Magic == Fli.MagicFli ? "1/70 s" : "ms")} per frame), {f.FileLength} bytes, {f.TrailingBytes} trailing",
        });
        var btn = new Button { Text = "Export to MP4 and open", AutoSize = true };
        btn.Click += (_, _) => RunExport(name, o =>
        {
            var r = Exporter.ExportFile(g, name, o, Log);
            var mp4 = Directory.EnumerateFiles(o, Path.GetFileNameWithoutExtension(name) + "*.mp4", SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (mp4 != null) Process.Start(new ProcessStartInfo(mp4) { UseShellExecute = true });
            else Log($"No MP4 for {name} found under {o}.");
            return r;
        });
        p.Controls.Add(btn);
        return p;
    }

    // ---------- hex ----------

    byte[] hexBytes = Array.Empty<byte>();

    void SetHex(string? fileName)
    {
        if (fileName == null) { hexBytes = Array.Empty<byte>(); hex.Text = ""; hexNote.Text = "(virtual node: no file)"; return; }
        long len = new FileInfo(g.PathOf(fileName)).Length;
        using (var f = g.Open(fileName))
        {
            hexBytes = new byte[Math.Min(len, HexLimit)];
            f.ReadExactly(hexBytes);
        }
        hexNote.Text = $"{fileName}: {len:N0} bytes" + (len > HexLimit ? $" (showing the first {HexLimit / 1024} KB)" : "");
        var sb = new StringBuilder(hexBytes.Length / 16 * HexLine + HexLine);
        for (int o = 0; o < hexBytes.Length; o += 16)
        {
            sb.Append(o.ToString("X8")).Append("  ");
            for (int i = 0; i < 16; i++) sb.Append(o + i < hexBytes.Length ? hexBytes[o + i].ToString("X2") + " " : "   ");
            sb.Append(' ');
            for (int i = 0; i < 16; i++) sb.Append(o + i < hexBytes.Length ? (hexBytes[o + i] is >= 32 and < 127 ? (char)hexBytes[o + i] : '.') : ' ');
            sb.Append('\n');
        }
        hex.Text = sb.ToString();
    }

    /// <summary>Highlights bytes [offset, offset+length) in the hex column and scrolls to them.</summary>
    void Highlight(int offset, int length)
    {
        hex.SelectAll();
        hex.SelectionBackColor = hex.BackColor;
        int end = Math.Min(offset + length, hexBytes.Length);
        if (offset >= hexBytes.Length) { hexNote.Text += $"  [selection @0x{offset:X} is past the hex view limit]"; return; }
        for (int line = offset / 16; line * 16 < end; line++)
        {
            int a = Math.Max(offset, line * 16) % 16, b = Math.Min(end, line * 16 + 16) - line * 16; // byte columns [a, b)
            hex.Select(line * HexLine + 10 + a * 3, (b - a) * 3 - 1);
            hex.SelectionBackColor = Color.Gold;
        }
        hex.Select(offset / 16 * HexLine, 0);
        hex.ScrollToCaret();
    }

    // ---------- export ----------

    string? OutDir()
    {
        try { return Exporter.DefaultOutDir(); }
        catch (NotImplementedException) { Log("Export is not implemented yet (Quarantine.Export)."); return null; }
    }

    // shortcut: GameData's cache isn't thread-safe; browsing during a background export could race. Lock GameData if it bites.
    void RunExport(string what, Func<string, ExportResult> work)
    {
        var outDir = OutDir();
        if (outDir == null) return;
        Log($"Exporting {what} to {outDir} …");
        Task.Run(() => work(outDir)).ContinueWith(t =>
        {
            if (t.Exception != null)
            {
                var e = t.Exception.GetBaseException();
                if (e is NotImplementedException) Log("Export is not implemented yet (Quarantine.Export).");
                else LogError($"export {what}: {e.Message}");
                return;
            }
            Log($"Exported {what}: {t.Result.FilesWritten} files, {t.Result.Errors.Count} errors.");
            foreach (var err in t.Result.Errors) LogError(err);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    void InventoryReport()
    {
        using var dlg = new SaveFileDialog { Filter = "Markdown|*.md", FileName = "DATA_INVENTORY.md" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        RunTool("inventory", () =>
        {
            var files = Inventory.Scan(g.Root);
            File.WriteAllText(dlg.FileName, Inventory.ToMarkdown(g.Root, files));
            return $"{files.Count} files -> {dlg.FileName}";
        });
    }

    // Same rule as `Quarantine.Cli validate`: non-data files are skipped, everything else must parse.
    void ValidateAll() => RunTool("validate", () =>
    {
        int pass = 0, skipped = 0, fail = 0;
        foreach (var f in g.FileNames)
        {
            if (!Exporter.IsDataFormat(f)) { skipped++; continue; }
            try { Exporter.Parse(g, f); pass++; }
            catch (Exception e) { fail++; BeginInvoke(() => LogError($"{f}: {e.Message}")); }
        }
        return $"{pass} parsed, {skipped} skipped (not data), {fail} failed";
    });

    void SplitNrg()
    {
        using var open = new OpenFileDialog { Filter = "Nero image|*.nrg" };
        if (open.ShowDialog(this) != DialogResult.OK) return;
        using var dir = new FolderBrowserDialog { Description = "Folder for the cue/bin files" };
        if (dir.ShowDialog(this) != DialogResult.OK) return;
        RunTool("nrg2cue", () => "wrote " + NrgImage.SplitToCue(open.FileName, dir.SelectedPath));
    }

    void RunTool(string what, Func<string> work)
    {
        Log($"{what} …");
        Task.Run(work).ContinueWith(t =>
        {
            if (t.Exception != null) LogError($"{what}: {t.Exception.GetBaseException().Message}");
            else Log($"{what}: {t.Result}");
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    string? Json()
    {
        if (parsed == null) { Log("Nothing selected."); return null; }
        try { return JsonDump.ToJson(parsed); }
        catch (NotImplementedException) { Log("JsonDump is not implemented yet (Quarantine.Export)."); }
        catch (Exception e) { LogError($"JSON of {current?.Name}: {e.Message}"); }
        return null;
    }

    void DumpJson()
    {
        var j = Json();
        var outDir = j == null ? null : OutDir();
        if (outDir == null) return;
        string path = Path.Combine(outDir, "json", Path.GetFileName(current!.Name).Replace(' ', '_') + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, j);
        Log($"Wrote {path}");
    }

    void OpenOutDir()
    {
        var o = OutDir();
        if (o == null) return;
        Directory.CreateDirectory(o);
        Process.Start(new ProcessStartInfo(o) { UseShellExecute = true });
    }
}
