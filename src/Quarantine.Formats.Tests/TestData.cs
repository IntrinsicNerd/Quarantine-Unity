/// <summary>Real-game-data test support. Tests marked [GameDataFact]/[GameDataTheory] skip cleanly when QUARANTINE_DOS_DIR is unset.</summary>
public static class TestData
{
    public static string? Dir
    {
        get
        {
            var d = Environment.GetEnvironmentVariable("QUARANTINE_DOS_DIR");
            return !string.IsNullOrEmpty(d) && Directory.Exists(d) ? d : null;
        }
    }

    public const string SkipReason = "QUARANTINE_DOS_DIR not set or missing; real-data test skipped (see docs/SETUP.md).";

    /// <summary>All files in the data dir with this extension (case-insensitive), as xUnit theory rows.</summary>
    public static IEnumerable<object[]> Files(string ext) =>
        Dir == null ? new[] { new object[] { "" } } :
        Directory.EnumerateFiles(Dir)
            .Where(p => Path.GetExtension(p).Equals("." + ext, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(p => new object[] { Path.GetFileName(p) });

    public static string PathOf(string name) => Path.Combine(Dir!, name);
}

public sealed class GameDataFactAttribute : FactAttribute
{
    public GameDataFactAttribute() { if (TestData.Dir == null) Skip = TestData.SkipReason; }
}

public sealed class GameDataTheoryAttribute : TheoryAttribute
{
    public GameDataTheoryAttribute() { if (TestData.Dir == null) Skip = TestData.SkipReason; }
}
