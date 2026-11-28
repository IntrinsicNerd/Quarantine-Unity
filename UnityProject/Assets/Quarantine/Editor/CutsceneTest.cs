using System;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 28 cutscene batch (edit mode, exits by itself):
    /// -executeMethod Quarantine.Editor.CutsceneTest.RunBatch -dataPath dir [-shots dir] [-out log].
    /// INTRO.FLI and END.FLI decode their first and last frames; the ending and the intro run to done at 30 fps of simulated
    /// time; skipping a section and skipping all both reach done; no data calls done at once. PNGs (the first intro frame,
    /// an ending text frame, CRED1) go to -shots, which must be outside the repo: they are game imagery.
    /// </summary>
    public static class CutsceneTest
    {
        const float Dt = 1f / 30f;

        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            void Check(bool ok, string what) { pass &= ok; log.AppendLine((ok ? "ok   " : "FAIL ") + what); }
            string shots = BatchArgs.Get("-shots");
            try
            {
                var g = TrafficTest.Data();
                string root = g.Root;

                foreach (var name in new[] { "INTRO.FLI", "END.FLI" })
                {
                    var d = FliDecoder.Load(g.PathOf(name));
                    bool first = d.Next();
                    if (name == "INTRO.FLI" && shots != null) Png(d.Pixels, d.Palette, 1, Path.Combine(shots, "cut_intro_first.png"));
                    while (d.FrameIndex < d.FrameCount) d.Next();
                    Check(first && d.FrameIndex == d.FrameCount, $"{name}: frames 1 and {d.FrameCount} decode, {d.FrameSeconds * 1000:0.#} ms/frame by the header");
                }

                // the ending to done, capturing a text frame and the first credit at full brightness
                bool done = false;
                var p = Cutscene.Begin(root, false, () => done = true);
                int ticks = 0; bool textShot = false, credShot = false;
                while (!done && ticks < 30 * 600)
                {
                    p.Tick(Dt); ticks++;
                    if (done) break;
                    if (!textShot && p.Section == "text" && p.ScrollStep >= 200) { textShot = true; Shot(p, shots, "cut_ending_text.png"); }
                    if (!credShot && p.Section == "CRED1.IMG" && p.Bright >= 1) { credShot = true; Shot(p, shots, "cut_cred1.png"); }
                }
                string sections = string.Join(",", p.SectionsRun);
                Check(done, $"ending runs to done in {ticks * Dt:0.0} s simulated: {sections}");
                Check(sections == "END.FLI,ENDSS2.IMG,ENDSS3.IMG,ENDSS4.IMG,text,CRED1.IMG,CRED2.IMG,CRED3.IMG,CRED4.IMG", "ending sections in play_ending's order");
                Check(textShot && credShot, "captured a text scroll frame and CRED1");
                Check(!Cutscene.Playing && UnityEngine.Object.FindObjectsByType<CutscenePlayer>(FindObjectsSortMode.None).Length == 0, "host object removed after done");

                // the intro to done
                done = false;
                p = Cutscene.Begin(root, true, () => done = true);
                ticks = 0;
                while (!done && ticks < 30 * 600) { p.Tick(Dt); ticks++; }
                Check(done, $"intro runs to done in {ticks * Dt:0.0} s simulated: {string.Join(",", p.SectionsRun)}");

                // skip a section at a time: every section is visited and each ends after one more step
                done = false;
                int calls = 0;
                p = Cutscene.Begin(root, false, () => { done = true; calls++; });
                ticks = 0;
                while (!done && ticks < 1000) { p.Tick(Dt); p.SkipSection(); ticks++; }
                Check(done && calls == 1 && p.SectionsRun.Count == 9, $"skip section: done after {ticks} steps, {p.SectionsRun.Count} sections, done called {calls}x");

                // skip all
                done = false; calls = 0;
                p = Cutscene.Begin(root, true, () => { done = true; calls++; });
                p.Tick(Dt); p.SkipAll(); p.Tick(Dt); p.Tick(Dt);
                Check(done && calls == 1, $"skip all: done after 2 steps, called {calls}x");

                // no data: done at once
                done = false;
                string empty = Path.Combine(Path.GetTempPath(), "QuarantineCutsceneNoData");
                Directory.CreateDirectory(empty);
                var none = Cutscene.Begin(empty, false, () => done = true);
                Check(done && none == null, "no SKIPIT.EXE: done is called at once");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "CUTSCENE PASS" : "CUTSCENE FAIL");
            TrafficTest.Finish(log, pass);
        }

        static void Shot(CutscenePlayer p, string dir, string file) { if (dir != null) Png(p.Screen, p.Palette, p.Bright, Path.Combine(dir, file)); }

        static void Png(byte[] px, Palette pal, float bright, string path)
        {
            var tex = new Texture2D(320, 200, TextureFormat.RGBA32, false);
            var c = new Color32[320 * 200];
            for (int y = 0; y < 200; y++)
                for (int x = 0; x < 320; x++)
                {
                    int i = px[y * 320 + x];
                    c[(199 - y) * 320 + x] = new Color32((byte)(pal.R(i) * bright), (byte)(pal.G(i) * bright), (byte)(pal.B(i) * bright), 255);
                }
            tex.SetPixels32(c);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
