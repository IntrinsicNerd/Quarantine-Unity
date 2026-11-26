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
            Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            yield return null;
            var s = new GameSettings
            {
                prefix = "QuarantineBench.", vSync = false, frameCap = 0, width = 0, height = 0, fullScreenMode = FullScreenMode.FullScreenWindow,
                renderScale = Environment.GetCommandLineArgs().Contains("-benchNative") ? 1f : Mathf.Clamp(3840f / Screen.width, 1f, 2f), // native = CPU-vs-GPU check
                traffic = true, trafficDensity = 0.5f, trafficRadius = 0, trafficMaxCars = 500,
                pedestrians = true, pedDensity = 0.3f, pedRadius = 0, pedMax = 1000, musicSource = MusicSource.Off,
            };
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
            var traffic = rig.GetComponent<TrafficSystem>();
            int w = Mathf.RoundToInt(Screen.width * rig.Settings.renderScale), h = Mathf.RoundToInt(Screen.height * rig.Settings.renderScale);
            string report = $"Quarantine player benchmark {DateTime.Now:yyyy-MM-dd HH:mm}: {QuarantineBoot.Instance?.Stem}, {SystemInfo.graphicsDeviceName}, " +
                $"{SystemInfo.processorType}\n" +
                $"screen {Screen.width}x{Screen.height} x render scale {rig.Settings.renderScale:0.00} = {w}x{h} internal, VSync off, {seconds:0} s spin after {warmup:0} s warm-up\n" +
                $"cars {traffic?.LiveCars}/{traffic?.TargetCars}, peds {traffic?.peds?.LivePeds}/{traffic?.peds?.TargetPeds}\n" +
                $"frames {frames.Count}: avg {avg:0.00} ms ({1000 / avg:0} fps), 99th pct {p99:0.00} ms ({1000 / p99:0} fps), worst {worst:0.00} ms\n";
            File.AppendAllText(outPath, report);
            Debug.Log(report);
            Application.Quit();
            enabled = false;
        }
    }
}
