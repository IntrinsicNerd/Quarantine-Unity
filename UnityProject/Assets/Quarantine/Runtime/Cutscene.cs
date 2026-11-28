using System;
using System.Collections.Generic;
using System.IO;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Quarantine
{
    /// <summary>Step 28 cutscenes, read from the player's data at run time (docs/DECOMP_LOG.md "cutscenes"):
    /// <list type="bullet">
    /// <item>intro (game_main's title loop): the stills DRAKESS4/2/3/6, INTRO.FLI, then the opening text scrolling over its last frame;</item>
    /// <item>ending (play_ending 0x10918): END.FLI, the stills ENDSS2/3, ENDSS4 with the ending text scrolling over it, then CRED1-4.</item>
    /// </list>
    /// Esc / Enter / click skips a section; holding any key for a second skips the rest. Each call then invokes
    /// <paramref name="done"/> once; with no game data it calls it at once. The intro AVIs (Duck TrueMotion) are not played:
    /// Unity can't decode them. CD audio is not played either.</summary>
    public static class Cutscene
    {
        public static void PlayIntro(Action done) => Play(true, done);
        public static void PlayEnding(Action done) => Play(false, done);

        /// <summary>True while a cutscene is on screen.</summary>
        public static bool Playing => CutscenePlayer.Current != null;

        static void Play(bool intro, Action done) => Begin(QuarantinePaths.DataPath, intro, done);

        /// <summary>Starts a cutscene on its own host object and returns it (null, after calling <paramref name="done"/>, when the
        /// data can't be read). In play mode it runs from Update; tests drive <see cref="CutscenePlayer.Tick"/> themselves.</summary>
        public static CutscenePlayer Begin(string dataPath, bool intro, Action done)
        {
            GameData g; byte[] exe;
            try { g = new GameData(dataPath); exe = File.ReadAllBytes(g.PathOf("SKIPIT.EXE")); StoryScript.Text(exe, 0); }
            catch (Exception e) { Debug.LogWarning("Quarantine: cutscene skipped (" + e.Message + ")."); done?.Invoke(); return null; }
            CutscenePlayer.Current?.Finish(); // one at a time
            var go = new GameObject(intro ? "Cutscene (intro)" : "Cutscene (ending)");
            if (Application.isPlaying) Object.DontDestroyOnLoad(go);
            var p = go.AddComponent<CutscenePlayer>();
            p.Init(g, exe, intro, done);
            return p;
        }
    }

    /// <summary>The player behind <see cref="Cutscene"/>: one 320x200 indexed screen, a palette and a fade level, shown 4:3
    /// letterboxed by OnGUI. Timings are the EXE's: its timer runs at 18 ticks per second (0x30888 counts 18 to a second).</summary>
    public sealed class CutscenePlayer : MonoBehaviour
    {
        public const float Tick18 = 1f / 18f;
        /// <summary>show_story_stills: 2 "seconds" of 19 ticks each (the counter must pass 0x12).</summary>
        public const float StillSeconds = 2 * 19 * Tick18;
        /// <summary>scroll_intro_or_ending_text: one pixel every 3 ticks.</summary>
        public const float ScrollStepSeconds = 3 * Tick18;
        /// <summary>play_ending: wait_vga_retraces(300) per credit at 70 Hz.</summary>
        public const float CreditSeconds = 300f / 70f;
        /// <summary>fade_in/out_dac_range step 9 of 63 per retrace (DS:8C56): about 7 retraces.
        /// shortcut: linear over 0.1 s, not the EXE's per-channel steps; good enough for a fade.</summary>
        public const float FadeSeconds = 0.1f;
        /// <summary>Holding any key this long skips the whole cutscene.</summary>
        public const float HoldToSkipAll = 1f;

        public static CutscenePlayer Current { get; private set; }

        public const int W = 320, H = 200;
        /// <summary>The indexed screen and its palette, as the EXE's back buffer and DAC.</summary>
        public readonly byte[] Screen = new byte[W * H];
        public Palette Palette { get; private set; }
        /// <summary>0..1 fade level applied to the palette.</summary>
        public float Bright { get; private set; }
        /// <summary>The section on screen: a file name, "text" or "" when done.</summary>
        public string Section { get; private set; } = "";
        /// <summary>The scroll step while <see cref="Section"/> is "text".</summary>
        public int ScrollStep { get; private set; }
        public List<string> SectionsRun { get; } = new List<string>();
        public bool Intro { get; private set; }
        public bool Finished { get; private set; }
        public Texture2D Texture { get; private set; }

        GameData data;
        byte[] exe;
        Action done;
        IEnumerator<bool> seq;
        float dt, held;
        bool skipSection, skipAll, dirty = true;
        readonly byte[] rgba = new byte[W * H * 4];

        internal void Init(GameData g, byte[] exeBytes, bool intro, Action onDone)
        {
            data = g; exe = exeBytes; Intro = intro; done = onDone; Current = this;
            Palette = Palette.FromRgb8(new byte[768]);
            Texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            seq = (intro ? IntroSequence() : EndingSequence()).GetEnumerator();
            Upload();
        }

        public void SkipSection() => skipSection = true;
        public void SkipAll() => skipAll = true;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) skipSection = true;
            }
            held = (kb != null && kb.anyKey.isPressed) || PadInput.AnyHeld ? held + Time.unscaledDeltaTime : 0f;
            if (held >= HoldToSkipAll) skipAll = true;
            if ((Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) || PadInput.AnyPressed) skipSection = true;
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>Advances the cutscene by <paramref name="seconds"/> (one step of the sequence).</summary>
        public void Tick(float seconds)
        {
            if (Finished) return;
            dt = seconds;
            bool more;
            try { more = !skipAll && seq.MoveNext(); }
            catch (Exception e) { Debug.LogWarning("Quarantine: cutscene stopped (" + e.Message + ")."); more = false; }
            if (!more) { Finish(); return; }
            if (dirty) Upload();
        }

        internal void Finish()
        {
            if (Finished) return;
            Finished = true; Section = "";
            if (Current == this) Current = null;
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
            var d = done; done = null;
            d?.Invoke();
        }

        void OnDestroy()
        {
            if (Texture != null) { if (Application.isPlaying) Destroy(Texture); else DestroyImmediate(Texture); }
            if (Current == this) Current = null;
        }

        void OnGUI()
        {
            if (Texture == null || Finished) return;
            GUI.depth = -1000;
            var old = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, UnityEngine.Screen.width, UnityEngine.Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
            float sw = UnityEngine.Screen.width, sh = UnityEngine.Screen.height, w = Mathf.Min(sw, sh * 4f / 3f), h = w * 3f / 4f; // 320x200 shown at 4:3
            GUI.DrawTexture(new Rect((sw - w) / 2, (sh - h) / 2, w, h), Texture, ScaleMode.StretchToFill);
        }

        /// <summary>Screen x palette x fade -> the texture (rows flipped: Unity textures start at the bottom).</summary>
        void Upload()
        {
            var pal = Palette.Rgb;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int s = Screen[y * W + x] * 3, d = ((H - 1 - y) * W + x) * 4;
                    rgba[d] = (byte)(pal[s] * Bright); rgba[d + 1] = (byte)(pal[s + 1] * Bright); rgba[d + 2] = (byte)(pal[s + 2] * Bright); rgba[d + 3] = 255;
                }
            Texture.LoadRawTextureData(rgba);
            Texture.Apply(false);
            dirty = false;
        }

        // ---------- the sequences ----------

        IEnumerable<bool> IntroSequence()
        {
            foreach (var s in StoryScript.Stills(exe, 0)) foreach (var _ in Still(s, true)) yield return true;
            foreach (var _ in Fli("INTRO.FLI")) yield return true;
            foreach (var _ in Scroll(0)) yield return true;
        }

        IEnumerable<bool> EndingSequence()
        {
            foreach (var _ in Fli("END.FLI")) yield return true;
            var stills = StoryScript.Stills(exe, 1);
            // show_story_stills(1) stops on its last still without waiting or fading: the text scrolls over it
            for (int i = 0; i < stills.Length; i++) foreach (var _ in Still(stills[i], i < stills.Length - 1)) yield return true;
            foreach (var _ in Scroll(1)) yield return true;
            foreach (var c in StoryScript.CreditImages(exe)) foreach (var _ in Still(c, true, CreditSeconds)) yield return true;
        }

        void Begin(string name) { Section = name; SectionsRun.Add(name); skipSection = false; }

        IEnumerable<bool> Fade(float from, float to)
        {
            for (float t = 0; t < FadeSeconds && !skipSection; t += dt) { Bright = Mathf.Lerp(from, to, t / FadeSeconds); dirty = true; yield return true; }
            Bright = to; dirty = true;
        }

        IEnumerable<bool> Wait(float seconds)
        {
            for (float t = 0; t < seconds && !skipSection; t += dt) yield return true;
        }

        /// <summary>A still or credit: fade in, hold, fade out (the last ending still only fades in).</summary>
        IEnumerable<bool> Still(string name, bool hold, float seconds = StillSeconds)
        {
            var img = data.GetImg(name);
            if (img.Indices.Length != Screen.Length) throw new FormatException($"{name}: {img.ImageWidth}x{img.ImageHeight}, expected 320x200");
            Begin(name);
            Bright = 0; Buffer.BlockCopy(img.Indices, 0, Screen, 0, Screen.Length); Palette = img.Palette; dirty = true;
            yield return true;
            foreach (var _ in Fade(0, 1)) yield return true;
            if (!hold) yield break;
            foreach (var _ in Wait(seconds)) yield return true;
            foreach (var _ in Fade(1, 0)) yield return true;
        }

        /// <summary>A FLI at the EXE's pace: speed*18/60 ticks per frame (FUN_0004b5a0), so speed 5 = 1/18 s. The palette
        /// comes from the file's COLOR chunks; no fade.</summary>
        IEnumerable<bool> Fli(string name)
        {
            var d = new FliDecoder(File.ReadAllBytes(data.PathOf(name)), name);
            Begin(name);
            float frame = d.Header.Speed * 18 / 60 * Tick18, t = 0;
            Bright = 1;
            while (!skipSection && d.FrameIndex < d.FrameCount)
            {
                while (t >= 0 && d.FrameIndex < d.FrameCount) { d.Next(); t -= frame; if (frame <= 0) break; }
                Buffer.BlockCopy(d.Pixels, 0, Screen, 0, Screen.Length);
                Palette = d.Palette; dirty = true;
                yield return true;
                t += dt;
            }
            if (skipSection) // land on the last frame: the intro text scrolls over it
            {
                while (d.FrameIndex < d.FrameCount) d.Next();
                Buffer.BlockCopy(d.Pixels, 0, Screen, 0, Screen.Length);
                Palette = d.Palette; dirty = true;
            }
        }

        /// <summary>scroll_intro_or_ending_text: FONT.SPR text over the current picture, one pixel per 3 ticks, until
        /// <see cref="StoryScript.TailSteps"/> steps after its end came into view; then a fade out.</summary>
        IEnumerable<bool> Scroll(int mode)
        {
            Begin("text");
            var font = data.GetSprite("FONT.SPR");
            string text = StoryScript.Text(exe, mode);
            var shades = StoryScript.ShadeTables(Palette);
            var bg = (byte[])Screen.Clone();
            int endStep = -1; float t = 0;
            ScrollStep = 0;
            // the EXE counts the steps drawn with the end in view and stops once there are more than TailSteps
            while (!skipSection && (endStep < 0 || ScrollStep - endStep + 1 <= StoryScript.TailSteps[mode]))
            {
                Buffer.BlockCopy(bg, 0, Screen, 0, Screen.Length);
                if (StoryScript.DrawScroll(Screen, W, text, ScrollStep, font, shades) && endStep < 0) endStep = ScrollStep;
                dirty = true;
                yield return true;
                for (t += dt; t >= ScrollStepSeconds; t -= ScrollStepSeconds) ScrollStep++;
            }
            skipSection = false; // the fade still runs after a skip
            foreach (var _ in Fade(Bright, 0)) yield return true;
        }
    }
}
