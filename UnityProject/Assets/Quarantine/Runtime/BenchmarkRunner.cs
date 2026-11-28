using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Player benchmark: <c>Quarantine.exe -benchmark [seconds] [-benchOut file]</c>. Max traffic and peds (whole district),
    /// VSync off, internal resolution 3840 px wide (render scale on smaller screens), camera spinning 360° at the spawn.
    /// Writes frame-time stats and quits. Added by <see cref="QuarantineBoot"/> once the Player spawns; settings are not saved.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after PlayerRig.LateUpdate places the camera
    public sealed class BenchmarkRunner : MonoBehaviour
    {
        public PlayerRig rig;
        public float seconds = 30f, warmup = 5f;
        public string outPath;
        /// <summary>Settings ▸ Run benchmark (<see cref="StartFromMenu"/>): keep the player's current settings (Visual Mode,
        /// Enhanced toggles, render scale, resolution), don't quit, and leave <see cref="Summary"/> for the menu.</summary>
        public bool fromMenu;
        /// <summary>One-line result once finished (null while running).</summary>
        public string Summary { get; private set; }
        public bool Running => enabled && Summary == null;
        public event Action<BenchmarkRunner> Finished;

        /// <summary>Starts (or restarts) a benchmark with the current settings; the report goes to the usual output file.</summary>
        public static BenchmarkRunner StartFromMenu(PlayerRig rig, float seconds = 20f, float warmup = 3f)
        {
            var old = rig.GetComponent<BenchmarkRunner>();
            if (old != null) Destroy(old);
            Requested(out _, out string path);
            var b = rig.gameObject.AddComponent<BenchmarkRunner>();
            b.rig = rig; b.seconds = seconds; b.warmup = warmup; b.outPath = path; b.fromMenu = true;
            return b;
        }

        readonly List<float> frames = new List<float>();
        float t, yaw = float.NaN;
        bool ready;

        public static bool Requested(out float seconds, out string outPath)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-benchmark");
            seconds = i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], out var s) ? s : 30f;
            int o = Array.IndexOf(args, "-benchOut");
            outPath = o >= 0 && o + 1 < args.Length ? args[o + 1] : Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "benchmark.txt");
            return i >= 0;
        }

        IEnumerator Start()
        {
            if (fromMenu) { yield return null; yield return null; ready = true; yield break; } // skip the menu-close frames
            Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            yield return null;
            var s = new GameSettings
            {
                prefix = "QuarantineBench.", vSync = false, frameCap = 0, width = 0, height = 0, fullScreenMode = FullScreenMode.FullScreenWindow,
                renderScale = Environment.GetCommandLineArgs().Contains("-benchNative") ? 1f : Mathf.Clamp(3840f / Screen.width, 1f, 2f), // native = CPU-vs-GPU check
                traffic = true, trafficDensity = 0.5f, trafficRadius = 0, trafficMaxCars = 500,
                pedestrians = true, pedDensity = 0.3f, pedRadius = 0, pedMax = 1000, musicSource = MusicSource.Off,
                carAi = AiProfile.Calm, pedAi = AiProfile.Calm, // density-based spawning (Original caps at the DOS 10 cars / 10 peds)
            };
            GameSettings.CommandLineOverrides(s);
            rig.UseSettings(s);
            rig.ApplySettings();
            yield return null; // the resolution / render-scale switch frame is slow (seconds on an iGPU); don't time it
            yield return null;
            ready = true;
        }

        void LateUpdate()
        {
            if (!ready) return;
            t += Time.unscaledDeltaTime;
            if (float.IsNaN(yaw)) yaw = rig.cam.transform.eulerAngles.y;
            yaw += 360f / seconds * Time.unscaledDeltaTime;
            rig.cam.transform.rotation = Quaternion.Euler(0, yaw, 0); // the rig re-places the camera every frame
            if (Time.unscaledDeltaTime > 0.1f) Debug.Log($"Quarantine benchmark: {Time.unscaledDeltaTime * 1000:0} ms frame at t {t:0.0} s, yaw {yaw:0}, frame {Time.frameCount}");
            if (t < warmup) return;
            frames.Add(Time.unscaledDeltaTime * 1000f);
            if (t < warmup + seconds) return;

            var sorted = frames.OrderBy(x => x).ToList();
            float avg = frames.Average(), p99 = sorted[(int)(sorted.Count * 0.99f)], worst = sorted[sorted.Count - 1];
            float low1 = sorted.Skip((int)(sorted.Count * 0.99f)).Average(); // "1% low": mean of the slowest 1% of frames
            var st = rig.Settings;
            var traffic = rig.GetComponent<TrafficSystem>();
            int w = Mathf.RoundToInt(Screen.width * rig.Settings.renderScale), h = Mathf.RoundToInt(Screen.height * rig.Settings.renderScale);
            string report = $"Quarantine player benchmark {DateTime.Now:yyyy-MM-dd HH:mm}: {QuarantineBoot.Instance?.Stem ?? FindAnyObjectByType<DistrictRoot>()?.stem}, {SystemInfo.graphicsDeviceName}, " +
                $"{SystemInfo.processorType}\n" +
                $"screen {Screen.width}x{Screen.height} x render scale {rig.Settings.renderScale:0.00} = {w}x{h} internal, VSync {(rig.Settings.vSync ? "on" : "off")}, {seconds:0} s spin after {warmup:0} s warm-up\n" +
                $"cars {traffic?.LiveCars}/{traffic?.TargetCars}, peds {traffic?.peds?.LivePeds}/{traffic?.peds?.TargetPeds}\n" +
                $"AA: MSAA {st.msaa}, post {st.postAA}, smooth sprites {st.smoothSprites}\n" +
                $"visual mode {st.lighting}, display {st.display}{(fromMenu ? ", menu run with the current settings" : "")}, enhanced {JsonUtility.ToJson(st.enhanced)}\n" +
                $"frames {frames.Count}: avg {avg:0.00} ms ({1000 / avg:0} fps), 99th pct {p99:0.00} ms ({1000 / p99:0} fps), 1% low {low1:0.00} ms, worst {worst:0.00} ms\n";
            Summary = $"{1000 / avg:0} fps avg · {avg:0.00} ms avg · {low1:0.00} ms 1% low · {worst:0.00} ms worst  ({frames.Count} frames, {w}x{h}, {st.lighting}, {st.display})";
            try { File.AppendAllText(outPath, report); }
            catch (Exception e) { Debug.LogWarning("Quarantine benchmark: could not write " + outPath + ": " + e.Message); }
            Debug.Log(report);
            enabled = false;
            Finished?.Invoke(this);
            if (!fromMenu) Application.Quit();
        }
    }
}
