using System;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// The original's cab-destroyed sequence (DECOMP_LOG "follow-up 1–5", item 1): the "GAME OVER" text at DOS (96, 88) (the
    /// string at DS:2C40, via DS:9E34), a DAMAGE.SPR screen crack every 1/12 s up to 10 (44MAG.VOC, sound 0; cockpit view only;
    /// <c>0x3EE34</c>) and 20 more 1/12 s steps; then FOLDERF5.IMG for 120 retraces, then FOLDERF6.IMG with STAMP.VOC (sound 13) until
    /// any key. <see cref="CampaignDirector"/> then shows its menu (load a save or the title: the original's options menu).
    /// </summary>
    public sealed class GameOverSequence : MonoBehaviour
    {
        public enum Phase { Cracks, Folder5, Folder6, Done }
        public Phase Current { get; private set; } = Phase.Cracks;
        public int Cracks { get; private set; }

        /// <summary>Crack positions (DOS pixels) read by 0x3EE34 from DS:A004 + 4·i (x) and DS:A006 + 4·i (y).</summary>
        static readonly (int X, int Y)[] CrackAt = { (30, 100), (50, 80), (90, 84), (120, 90), (140, 100), (170, 107), (190, 120), (210, 137), (230, 111), (260, 90) };
        const float Step = 1f / 12f;               // DS:F792
        const int MaxCracks = 10, TailSteps = 20;  // 0x3EE34, then DS:89FA4 counts to 20 (0x31392 state 3)
        const float Folder5Seconds = 120f / 70f;   // 120 vertical retraces at 70 Hz
        const int TextX = 96, TextY = 88;

        PlayerRig rig;
        Palette palette;
        SprFrame crack;
        MaskFont font;
        string text;
        byte[] screen;
        Texture2D overlay, folder5, folder6;
        AudioClip crackSound, stampSound;
        AudioSource source;
        float t;
        int steps;

        /// <summary>Starts the sequence; a missing file only drops that part.</summary>
        public void Begin(GameData g, byte[] exe, PlayerRig owner, int district)
        {
            rig = owner;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = 0;
            try
            {
                palette = g.GetPalette(Textures.Districts[district]);
                if (g.Has("DAMAGE.SPR")) crack = g.GetSprite("DAMAGE.SPR").Frames[0]; // shortcut: frame 0 (DS:F990 is set at run time); Likely
                font = new MaskFont(g.GetSprite("FONT.SPR"));
                text = ExeString(exe, 0x2C40);
                folder5 = Picture(g, "FOLDERF5.IMG");
                folder6 = Picture(g, "FOLDERF6.IMG");
                crackSound = QuarantineAudio.Clip(g, "44MAG.VOC");
                stampSound = QuarantineAudio.Clip(g, "STAMP.VOC");
            }
            catch (Exception e) { Debug.LogWarning("Quarantine game over: " + e.Message); }
            screen = new byte[320 * 200];
            if (owner != null && owner.damage != null && owner.damage.Drowned) Current = Phase.Folder5; // drowning sets DS:13956 = 2 directly: no cracks
            Redraw();
        }

        /// <summary>Advances the sequence by unscaled seconds (Update; tests may call it).</summary>
        public void Tick(float dt)
        {
            t += dt;
            switch (Current)
            {
                case Phase.Cracks:
                    while (t >= Step && Current == Phase.Cracks)
                    {
                        t -= Step;
                        if (Cracks < MaxCracks) { Cracks++; Play(crackSound); Redraw(); }
                        else if (++steps >= TailSteps) { Current = Phase.Folder5; t = 0; }
                    }
                    break;
                case Phase.Folder5:
                    if (t >= Folder5Seconds) { Current = Phase.Folder6; t = 0; Play(stampSound); }
                    break;
                case Phase.Folder6:
                    if (AnyKey()) Current = Phase.Done;
                    break;
            }
        }

        void Update() => Tick(Time.unscaledDeltaTime);

        static bool AnyKey()
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            var m = UnityEngine.InputSystem.Mouse.current;
            return (k != null && k.anyKey.wasPressedThisFrame) || (m != null && m.leftButton.wasPressedThisFrame) || PadInput.AnyPressed;
        }

        void Play(AudioClip c)
        {
            if (c == null || source == null) return;
            float vol = rig != null && rig.Settings != null ? rig.Settings.effectsVolume : 0.8f;
            source.PlayOneShot(c, vol);
        }

        void Redraw()
        {
            if (palette == null) return;
            Array.Clear(screen, 0, screen.Length);
            bool cockpit = rig == null || rig.Settings == null || rig.Settings.view == CameraView.Cockpit;
            if (crack != null && cockpit)
                for (int i = 0; i < Cracks; i++) Blit(crack, CrackAt[i].X, CrackAt[i].Y); // shortcut: top-left anchor (Likely)
            if (font != null && text != null) font.Draw(screen, 320, 200, text, TextX, TextY, 255);
            var rgba = palette.ToRgba32(true);
            rgba[255 * 4] = rgba[255 * 4 + 1] = rgba[255 * 4 + 2] = 255; rgba[255 * 4 + 3] = 255; // shortcut: the text's ink colour is not decoded; white
            var px = new byte[320 * 200 * 4];
            for (int y = 0; y < 200; y++)
                for (int x = 0; x < 320; x++)
                {
                    int s = screen[y * 320 + x] * 4, d = ((199 - y) * 320 + x) * 4;
                    px[d] = rgba[s]; px[d + 1] = rgba[s + 1]; px[d + 2] = rgba[s + 2]; px[d + 3] = rgba[s + 3];
                }
            if (overlay == null) overlay = new Texture2D(320, 200, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            overlay.LoadRawTextureData(px);
            overlay.Apply(false);
        }

        void Blit(SprFrame f, int x0, int y0)
        {
            for (int y = 0; y < f.Height; y++)
                for (int x = 0; x < f.Width; x++)
                {
                    byte c = f.Pixels[y * f.Width + x];
                    int sx = x0 + x, sy = y0 + y;
                    if (c != 0 && sx >= 0 && sx < 320 && sy >= 0 && sy < 200) screen[sy * 320 + sx] = c;
                }
        }

        static Texture2D Picture(GameData g, string name)
        {
            if (!g.Has(name)) return null;
            var img = g.GetImg(name);
            return PaletteTextures.FromIndexed(img.Indices, img.ImageWidth, img.ImageHeight, img.Palette, false);
        }

        /// <summary>A zero-terminated string at DS offset <paramref name="ds"/> (file offset 0x7D600 + ds).</summary>
        static string ExeString(byte[] exe, int ds)
        {
            int o = 0x7D600 + ds, e = o;
            while (e < exe.Length && exe[e] != 0) e++;
            return System.Text.Encoding.ASCII.GetString(exe, o, e - o);
        }

        void OnGUI()
        {
            var full = new Rect(0, 0, Screen.width, Screen.height);
            var pic = Current == Phase.Folder5 ? folder5 : Current >= Phase.Folder6 ? folder6 : null;
            if (pic != null) { GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, Color.black, 0, 0); GUI.DrawTexture(full, pic); }
            else if (Current == Phase.Cracks && overlay != null) GUI.DrawTexture(full, overlay);
        }

        void OnDestroy()
        {
            foreach (var o in new UnityEngine.Object[] { overlay, folder5, folder6, crackSound, stampSound }) if (o != null) Destroy(o);
        }
    }
}
