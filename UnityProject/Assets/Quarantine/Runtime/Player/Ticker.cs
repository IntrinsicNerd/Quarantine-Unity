using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// The HUD ticker (DECOMP_LOG "follow-up 1": <c>0x2FBDC(n)</c> queues message n if none is showing, <c>0x2FC04</c> scrolls it;
    /// manual: "PASSENGER PICKUP" scrolls across the bottom of the screen). The texts come from the player's SKIPIT.EXE at run time:
    /// the pointer table at DS:7164 (file 0x7D600 + 0x7164), drawn in FONT.SPR. "..." in a text is replaced by a number.
    /// Our design: where it scrolls (the bottom of the windscreen), its colour and speed. Which event shows which text is matched by
    /// meaning (FORMATS open question 32: the decomp's clock-out call passes 3, while text 4 is the time-up one).
    /// </summary>
    public sealed class Ticker : MonoBehaviour
    {
        public static Ticker Instance { get; private set; }
        public PlayerRig rig;

        public const int EnteringZone = 1, Roughing = 2, MissionCommencing = 3, TimeUp = 4, MissionCompleted = 5, PackageEjected = 6,
            PassengerPickup = 8, PackageEjectedExit = 9, EnemiesLeft = 10, BossStrength = 11, KillingNotNice = 12, ToiletsLeft = 13;
        /// <summary>Dash pixels per second the text moves left (our design).</summary>
        public const float Speed = 60f;

        public static string[] Messages { get; private set; }
        public string Current { get; private set; }
        public bool Showing => Current != null;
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

        /// <summary>Shows message <paramref name="n"/> unless one is already scrolling (as the original). "..." takes <paramref name="number"/>.</summary>
        public static bool Show(int n, int? number = null)
        {
            var t = Instance;
            if (t == null || Messages == null || n < 0 || n >= Messages.Length || t.Showing) return false;
            string s = Messages[n];
            if (number.HasValue) s = s.Replace("...", number.Value.ToString());
            if (s.Length == 0) return false;
            t.Current = s; t.Shown++;
            t.x = 320;
            t.Render(s);
            return true;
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
            if (text == null || x < -text.width) Current = null;
        }

        void OnGUI()
        {
            if (!Showing || text == null || Event.current.type != EventType.Repaint || rig == null || rig.MenuOpen || rig.mode != PlayerRig.Mode.Cab) return;
            // The windscreen's bottom edge: dash row 134 in the 4:3 box (the clean HUD and chase view use the same band).
            float h = Mathf.Min(Screen.height, Screen.width * 3f / 4f), w = h * 4f / 3f, s = w / 320f;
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
