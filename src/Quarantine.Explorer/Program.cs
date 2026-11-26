using System.Text.Json;
using Quarantine.Formats;

namespace Quarantine.Explorer;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length >= 2 && args[0] == "--selftest")
            return SelfTest.Run(args[1]);
        if (args.Length >= 1 && (args[0] == "--render" || args[0] == "--render-spawn"))
            return RenderCommand.Run(args);
        if (args.Length >= 3 && args[0] == "--emissive-sheet")
            return DistrictArt.SheetCommand(args);
        if (args.Length >= 1 && args[0] == "--propose-lamps")
            return LampProposal.Command(args);

        var g = DataFolder.Choose(forcePicker: false);
        if (g == null) return 1;
        Application.Run(new MainForm(g));
        return 0;
    }
}

/// <summary>Finds the game folder: %QUARANTINE_DOS_DIR%, else the saved setting, else a folder picker.</summary>
static class DataFolder
{
    static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuarantineExplorer", "settings.json");

    sealed class Settings { public string? DataDir { get; set; } }

    static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new Settings(); }
        catch { return new Settings(); } // missing or corrupt settings just mean "ask again"
    }

    static void Save(string dir)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings { DataDir = dir }));
    }

    /// <summary>Opens the configured data folder without UI, or returns null with the reason.</summary>
    public static GameData? TryAuto(out string error)
    {
        error = "";
        foreach (var dir in new[] { Environment.GetEnvironmentVariable(GameData.EnvVar), Load().DataDir })
        {
            if (string.IsNullOrEmpty(dir)) continue;
            try { return new GameData(dir); }
            catch (Exception e) { error = e.Message; }
        }
        return null;
    }

    /// <summary>Returns null if the user cancels the picker.</summary>
    public static GameData? Choose(bool forcePicker)
    {
        string error = "";
        if (!forcePicker)
        {
            var g = TryAuto(out error);
            if (g != null) return g;
        }
        if (error != "") MessageBox.Show(error, "Quarantine Explorer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        while (true)
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Pick the Quarantine game folder (the one with SKIPIT.EXE)",
                UseDescriptionForTitle = true,
                SelectedPath = Load().DataDir ?? "",
            };
            if (dlg.ShowDialog() != DialogResult.OK) return null;
            try
            {
                var g = new GameData(dlg.SelectedPath);
                Save(dlg.SelectedPath);
                return g;
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Not a Quarantine folder", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
