using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// The HUD ticker (DECOMP_LOG "follow-up 2 ▸ 4", Verified): message n is entry n of the pointer table at DS:7164 (0 = none),
    /// read from the player's SKIPIT.EXE at run time (file 0x7D600 + 0x7164) and drawn in FONT.SPR. <c>0x2FBBC(n)</c> replaces
    /// whatever is showing (<see cref="Show"/>); <c>0x2FBDC(n)</c> only starts n when nothing is showing (<see cref="Queue"/>).
    /// <c>0x2FC04</c> scrolls it in once and off; the counts (10 ENEMIES LEFT, 11 BOSS STRENGTH, 13 TOILETS LEFT) stop once fully in
    /// and stay, their "..." updated live by <c>0x2FD88</c> (<see cref="SetNumber"/>).
    /// Our design: where it scrolls (the bottom of the windscreen), its colour and speed (the original steps one 19-cell character
    /// per 1/12 s tick; the cell size on screen is Unknown).
    /// </summary>
    public sealed class Ticker : MonoBehaviour
    {
        public static Ticker Instance { get; private set; }
        public PlayerRig rig;

        public const int EnteringZone = 1, Roughing = 2, MissionCommencing = 3, TimeUp = 4, MissionCompleted = 5, PackageEjected = 6,
            PassengerPickup = 8, PackageEjectedExit = 9, EnemiesLeft = 10, BossStrength = 11, KillingNotNice = 12, ToiletsLeft = 13;
        /// <summary>Dash pixels per second the text moves left: one 4-px cell per 1/12 s tick (DECOMP_LOG follow-up 2 ▸ 4).</summary>
        public const float Speed = 48f;
        /// <summary>The original's strip on the dash: 19 cells of 4 px at (4, 42), under the vidcom (Likely, follow-up 2 ▸ 4).</summary>
        public static readonly RectInt DashStrip = new RectInt(4, 42, 76, 8);
        bool OnDash => rig != null && rig.DashShown;
        /// <summary>Where a count message stops (dash pixels from the left; the original's first cell is at x 4).</summary>
        public const float StayX = 4f;

        public static string[] Messages { get; private set; }
        public string Current { get; private set; }
        public int CurrentIndex { get; private set; }
        public bool Showing => Current != null;
        public static bool Stays(int n) => n == EnemiesLeft || n == BossStrength || n == ToiletsLeft;
        public int Shown { get; private set; }

        static MaskFont font;
        Texture2D text;
        float x;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; if (text != null) Destroy(text); }

        void Start()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
            try { Load(QuarantinePaths.Open()); }
            catch (Exception e) { Debug.LogWarning("Quarantine ticker: " + e.Message); }
        }

        public static void Load(GameData g)
        {
            if (g == null) return;
            if (font == null && g.Has("FONT.SPR")) font = new MaskFont(g.GetSprite("FONT.SPR"));
            if (Messages != null || !g.Has("SKIPIT.EXE")) return;
            var b = System.IO.File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
            const int Data = 0x7D600, Table = Data + 0x7164;
            var list = new List<string>();
            for (int i = 0; i < 32; i++)
            {
                int p = BitConverter.ToInt32(b, Table + 4 * i);
                if (p <= 0 || Data + p >= b.Length || (i > 0 && p == BitConverter.ToInt32(b, Table))) break; // the table repeats its blank entry 0 at the end
                int end = Array.IndexOf(b, (byte)0, Data + p);
                list.Add(end < 0 ? "" : System.Text.Encoding.ASCII.GetString(b, Data + p, Math.Min(40, end - Data - p)).Trim());
            }
            Messages = list.ToArray();
        }

        /// <summary>Shows message <paramref name="n"/> in place of whatever is showing (0x2FBBC). "..." takes <paramref name="number"/>.</summary>
        public static bool Show(int n, int? number = null) => Put(n, number, true);

        /// <summary>Shows message <paramref name="n"/> only if nothing is showing (0x2FBDC).</summary>
        public static bool Queue(int n, int? number = null) => Put(n, number, false);

        static bool Put(int n, int? number, bool replace)
        {
            var t = Instance;
            if (t == null || Messages == null || n < 0 || n >= Messages.Length || (!replace && t.Showing)) return false;
            string s = Text(n, number);
            if (s.Length == 0) return false;
            t.Current = s; t.CurrentIndex = n; t.Shown++;
            t.x = t.OnDash ? DashStrip.xMax : 320; // in from the right edge of the strip (or of the wide band)
            t.Render(s);
            return true;
        }

        static string Text(int n, int? number) => number.HasValue ? Messages[n].Replace("...", number.Value.ToString()) : Messages[n];

        /// <summary>Updates the number of a count message that is showing (0x2FD88).</summary>
        public static void SetNumber(int n, int number)
        {
            var t = Instance;
            if (t == null || !t.Showing || t.CurrentIndex != n) return;
            string s = Text(n, number);
            if (s != t.Current) { t.Current = s; t.Render(s); }
        }

        void Render(string s)
        {
            if (font == null) return;
            int w = font.Width(s) + 1, h = MaskFont.Height + 1;
            var mask = new byte[w * h];
            font.Draw(mask, w, h, s, 1, 1, 2);
            font.Draw(mask, w, h, s, 0, 0, 1);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int xx = 0; xx < w; xx++)
                {
                    byte m = mask[y * w + xx];
                    px[(h - 1 - y) * w + xx] = m == 1 ? new Color32(255, 200, 60, 255) : m == 2 ? new Color32(0, 0, 0, 220) : new Color32(0, 0, 0, 0);
                }
            if (text == null || text.width != w || text.height != h)
            {
                if (text != null) Destroy(text);
                text = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Ticker", hideFlags = HideFlags.DontSave };
            }
            text.SetPixels32(px); text.Apply(false, false);
        }

        void Update()
        {
            if (!Showing) return;
            x -= Speed * Time.deltaTime; // stops while paused, like the game
            if (Stays(CurrentIndex) && x < StayX) x = StayX; // the counts stay once fully in
            if (text == null || x < -text.width) Current = null;
        }

        void OnGUI()
        {
            if (!Showing || text == null || Event.current.type != EventType.Repaint || rig == null || rig.MenuOpen || rig.mode != PlayerRig.Mode.Cab) return;
            float h = Mathf.Min(Screen.height, Screen.width * 3f / 4f), w = h * 4f / 3f, s = w / 320f;
            if (OnDash && rig.cockpit != null)
            {
                // The original's strip (dash pixels mapped through the dash's own box, which may be stretched).
                var vp = rig.cockpit.DashToViewport(DashStrip, rig.cam.aspect);
                float sx = vp.width * Screen.width / DashStrip.width, sy = vp.height * Screen.height / DashStrip.height;
                float qx = Mathf.Floor(x / 4f) * 4f; // whole cells, as the original steps
                GUI.BeginClip(new Rect(vp.x * Screen.width, (1 - vp.yMax) * Screen.height, vp.width * Screen.width, vp.height * Screen.height));
                GUI.DrawTexture(new Rect((qx - DashStrip.x) * sx, 0, text.width * sx, text.height * sy), text);
                GUI.EndClip();
                return;
            }
            // Clean HUD and chase view (our design): along the windscreen's bottom edge, dash row 134 of the 4:3 box.
            float left = (Screen.width - w) / 2, top = (Screen.height - h) / 2 + 134 * s;
            GUI.BeginClip(new Rect(left, top, w, text.height * s));
            GUI.DrawTexture(new Rect(x * s, 0, text.width * s, text.height * s), text);
            GUI.EndClip();
        }
    }

    /// <summary>One-shot sound effects by VOC name from the player's data (the original's sound table DS:BF36 names them; DECOMP_LOG
    /// "follow-up 8-11"). Loaded on first use, cached.</summary>
    public static class Sfx
    {
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource source;
        /// <summary>The effects volume (QuarantineAudio sets it from the settings).</summary>
        public static float Volume = 0.8f;

        public static void Play(string voc, float volume = 1f)
        {
            try
            {
                if (!clips.TryGetValue(voc, out var c))
                {
                    var g = QuarantinePaths.Open();
                    c = g.Has(voc) ? QuarantineAudio.Clip(g, voc) : null;
                    clips[voc] = c;
                }
                if (c == null) return;
                if (source == null)
                {
                    var go = new GameObject("Sfx") { hideFlags = HideFlags.DontSave };
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    source = go.AddComponent<AudioSource>(); source.playOnAwake = false; source.spatialBlend = 0;
                }
                source.PlayOneShot(c, volume * Volume);
            }
            catch (Exception e) { Debug.LogWarning("Quarantine sfx " + voc + ": " + e.Message); }
        }
    }
}
