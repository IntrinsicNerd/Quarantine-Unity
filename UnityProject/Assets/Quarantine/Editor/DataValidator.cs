using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>Same check as `Quarantine.Cli validate`: parse every file, count pass/raw/skip/fail per extension.</summary>
    public sealed class DataValidator
    {
        public readonly SortedDictionary<string, int[]> Rows = new SortedDictionary<string, int[]>(StringComparer.Ordinal); // pass, raw, skipped, fail
        public readonly List<string> Failures = new List<string>();

        /// <summary>Throws (with GameData's message) if the folder is unset or not a Quarantine install.</summary>
        public static DataValidator Run(string root)
        {
            var g = new GameData(root);
            var v = new DataValidator();
            foreach (var f in g.FileNames)
            {
                string ext = Path.GetExtension(f).ToUpperInvariant();
                if (!v.Rows.TryGetValue(ext, out var c)) v.Rows[ext] = c = new int[4];
                if (!GameData.IsDataFormat(f)) { c[2]++; continue; }
                try { c[g.Parse(f) is RawData ? 1 : 0]++; }
                catch (Exception e) { c[3]++; v.Failures.Add($"{f}: {e.GetType().Name}: {e.Message}"); }
            }
            return v;
        }

        public int[] Totals => Enumerable.Range(0, 4).Select(i => Rows.Values.Sum(c => c[i])).ToArray();

        public string Table()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{"ext",-6}{"files",7}{"pass",7}{"raw",7}{"skipped",9}{"fail",7}");
            foreach (var kv in Rows) Line(sb, kv.Key, kv.Value);
            Line(sb, "TOTAL", Totals);
            foreach (var f in Failures) sb.AppendLine("FAIL " + f);
            return sb.ToString();
        }

        static void Line(StringBuilder sb, string ext, int[] c) => sb.AppendLine($"{ext,-6}{c.Sum(),7}{c[0],7}{c[1],7}{c[2],9}{c[3],7}");

        /// <summary>Batch: -executeMethod Quarantine.Editor.DataValidator.RunBatch [-dataPath dir]. Exit 0 = no failures.</summary>
        public static void RunBatch()
        {
            try
            {
                var v = Run(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);
                Debug.Log("Quarantine validate:\n" + v.Table());
                UnityEditor.EditorApplication.Exit(v.Failures.Count == 0 ? 0 : 3);
            }
            catch (Exception e) { Debug.LogError("Quarantine validate: " + e.Message); UnityEditor.EditorApplication.Exit(1); }
        }
    }

    static class BatchArgs
    {
        public static string Get(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }
    }
}
