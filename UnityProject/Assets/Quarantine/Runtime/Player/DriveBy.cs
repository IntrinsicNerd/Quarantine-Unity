using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// The drive-by screen (manual: with a side arm, looking out of the side of the cab (F1 / F3) gives "the drive by shooting
    /// screen"; reference card: Space fires the Uzi in a side view). The frame is LDOOR35.IMG (the left door window; mirrored for
    /// the right, our design), the arm UZISPR.SPR frames 0-2 with the muzzle flashes 3-5, all read from the player's data at run
    /// time. Our improvement: a crosshair the mouse (or the right stick) moves inside the window, and the Uzi fires along it.
    /// The side arm is the free sub machine gun of the 33 / 50 cal hood guns (their shop texts; WeaponSystem.HasSideArm). Unknown,
    /// so our design: what the Uzi spends (the hood guns' rounds). See docs/MANUAL_FACTS.md and FORMATS open questions 31 and 33.
    /// </summary>
    public sealed class DriveBy : MonoBehaviour
    {
        public PlayerRig rig;
        public const string DoorFile = "LDOOR35.IMG", UziFile = "UZISPR.SPR";
        /// <summary>Viewport units per mouse count, and per second at full right-stick tilt.</summary>
        public float mouseSensitivity = 0.0012f, stickSpeed = 0.8f;

        /// <summary>The aim point in camera viewport coordinates (0..1, y up), kept inside the window.</summary>
        public Vector2 Aim { get; set; } = new Vector2(0.5f, 0.5f);
        public bool Loaded => door != null;
        /// <summary>Showing: cockpit view, cab mode, looking out of a side window.</summary>
        public bool Active => Loaded && rig != null && rig.mode == PlayerRig.Mode.Cab && rig.SideLook != 0 && !rig.LookingBack
            && rig.Settings != null && rig.Settings.view == CameraView.Cockpit && !rig.MenuOpen && SideArm;
        /// <summary>The cab has the side arm (WeaponSystem.HasSideArm); without it a side view is just a look out of the window.</summary>
        bool SideArm { get { if (weaponsRef == null && rig != null) weaponsRef = rig.GetComponent<WeaponSystem>(); return weaponsRef == null || weaponsRef.HasSideArm; } }
        WeaponSystem weaponsRef;
        public Ray AimRay => rig.cam.ViewportPointToRay(new Vector3(Aim.x, Aim.y, 0));
        /// <summary>The window in LDOOR35 pixels (top-down), found as the see-through region round the image centre.</summary>
        public RectInt Window { get; private set; }

        Texture2D door, doorRight;
        Texture2D[] uzi;
        Vector2Int[] uziSize;
        WeaponSystem weapons;
        int lastSide;

        void Start()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
            try { Load(QuarantinePaths.Open()); }
            catch (Exception e) { Debug.LogWarning("Quarantine drive-by: " + e.Message); }
        }

        public void Load(GameData g)
        {
            if (g == null || !g.Has(DoorFile) || !g.Has(UziFile)) return;
            var img = g.GetImg(DoorFile);
            int cx = 160 - img.Left, cy = 100 - img.Top;
            int windowIndex = img.Indices[cy * img.ImageWidth + cx];
            Window = Region(img, windowIndex, cx, cy);
            door = CockpitOverlay.BuildTexture(img, windowIndex); door.name = DoorFile + " (runtime)";
            doorRight = Mirror(door);
            var rgb = img.Palette.ToRgba32(index0Transparent: false);
            var frames = g.GetSprite(UziFile).Frames;
            uzi = new Texture2D[frames.Count]; uziSize = new Vector2Int[frames.Count];
            for (int f = 0; f < frames.Count; f++)
            {
                int w = frames[f].Width, h = frames[f].Height;
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = frames[f].Pixels[y * w + x];
                        px[(h - 1 - y) * w + x] = i == 0 ? new Color32(0, 0, 0, 0) : new Color32(rgb[i * 4], rgb[i * 4 + 1], rgb[i * 4 + 2], 255);
                    }
                var t = new Texture2D(Math.Max(1, w), Math.Max(1, h), TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                if (w > 0 && h > 0) { t.SetPixels32(px); t.Apply(false, false); }
                uzi[f] = t; uziSize[f] = new Vector2Int(w, h);
            }
        }

        /// <summary>Bounding box of the 4-connected region of <paramref name="index"/> pixels round (x, y), in image pixels + offset.</summary>
        static RectInt Region(ImgFile img, int index, int x0, int y0)
        {
            int w = img.ImageWidth, h = img.ImageHeight, minX = x0, maxX = x0, minY = y0, maxY = y0;
            var seen = new bool[w * h];
            var q = new Queue<int>(); q.Enqueue(y0 * w + x0); seen[y0 * w + x0] = true;
            while (q.Count > 0)
            {
                int k = q.Dequeue(), x = k % w, y = k / w;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                void Try(int nx, int ny) { if (nx < 0 || ny < 0 || nx >= w || ny >= h) return; int n = ny * w + nx; if (seen[n] || img.Indices[n] != index) return; seen[n] = true; q.Enqueue(n); }
                Try(x + 1, y); Try(x - 1, y); Try(x, y + 1); Try(x, y - 1);
            }
            return new RectInt(minX + img.Left, minY + img.Top, maxX - minX + 1, maxY - minY + 1);
        }

        static Texture2D Mirror(Texture2D src)
        {
            int w = src.width, h = src.height;
            var a = src.GetPixels32(); var b = new Color32[a.Length];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b[y * w + x] = a[y * w + (w - 1 - x)];
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = src.name + " mirrored", hideFlags = HideFlags.DontSave };
            t.SetPixels32(b); t.Apply(false, false);
            return t;
        }

        void OnDestroy()
        {
            if (door != null) Destroy(door);
            if (doorRight != null) Destroy(doorRight);
            if (uzi != null) foreach (var t in uzi) if (t != null) Destroy(t);
        }

        /// <summary>The 4:3 box the frame is drawn in (pillarboxed like the dash), in GUI pixels (y down).</summary>
        static Rect Box()
        {
            float h = Mathf.Min(Screen.height, Screen.width * 3f / 4f), w = h * 4f / 3f;
            return new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
        }

        /// <summary>The window (mirrored on the right) as a camera viewport rect (y up).</summary>
        public Rect WindowViewport()
        {
            var b = Box(); float s = b.width / 320f;
            var r = Window;
            float x = rig != null && rig.SideLook > 0 ? 320 - r.xMax : r.xMin;
            float left = b.x + x * s, top = b.y + r.yMin * s;
            return new Rect(left / Screen.width, 1f - (top + r.height * s) / Screen.height, r.width * s / Screen.width, r.height * s / Screen.height);
        }

        void Update()
        {
            if (!Active) { lastSide = 0; return; }
            if (rig.SideLook != lastSide) { lastSide = rig.SideLook; Aim = WindowViewport().center; } // each new look starts centred
            var d = Vector2.zero;
            if (Mouse.current != null) d += Mouse.current.delta.ReadValue() * mouseSensitivity;
            if (Gamepad.current != null) d += Gamepad.current.rightStick.ReadValue() * (stickSpeed * Time.unscaledDeltaTime);
            var v = WindowViewport();
            Aim = new Vector2(Mathf.Clamp(Aim.x + d.x, v.xMin, v.xMax), Mathf.Clamp(Aim.y + d.y, v.yMin, v.yMax));
        }

        void OnGUI()
        {
            if (!Active || Event.current.type != EventType.Repaint) return;
            var b = Box(); float s = b.width / 320f;
            if (Screen.width > b.width) // pillarbox bars, like the dash
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, b.x, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(b.xMax, 0, Screen.width - b.xMax, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            GUI.DrawTexture(b, rig.SideLook > 0 ? doorRight : door);
            float ax = Aim.x * Screen.width, ay = (1 - Aim.y) * Screen.height;
            // The arm: from the bottom of the window toward the aim point (frame 0; 1-2 alternate while firing), our placement.
            if (weapons == null) weapons = rig.GetComponent<WeaponSystem>();
            bool firing = weapons != null && weapons.UziFlashing;
            int f = firing ? 1 + weapons.ShotsFired % 2 : 0;
            if (uzi != null && f < uzi.Length)
            {
                var size = uziSize[f] * 2; // the arm is drawn at twice the frame's scale (our design: it is a close-up)
                float w = size.x * s, h = size.y * s;
                float x = Mathf.Clamp(ax - w * 0.45f, b.x, b.xMax - w), y = Mathf.Min(b.yMax - h, Mathf.Max(ay + 12 * s, b.y + b.height * 0.45f));
                GUI.DrawTexture(new Rect(x, y, w, h), uzi[f]);
                if (firing && uzi.Length > 5)
                {
                    int ff = 3 + weapons.ShotsFired % 3;
                    var fs = uziSize[ff] * 2;
                    GUI.DrawTexture(new Rect(x + w * 0.42f, y - fs.y * s * 0.55f, fs.x * s, fs.y * s), uzi[ff]);
                }
            }
            // Crosshair (our design): a small amber cross with a dark outline.
            float c = Mathf.Max(6f, 4 * s), t = Mathf.Max(2f, s * 0.6f);
            GUI.color = new Color(0, 0, 0, 0.7f);
            GUI.DrawTexture(new Rect(ax - c - 1, ay - t / 2 - 1, 2 * c + 2, t + 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(ax - t / 2 - 1, ay - c - 1, t + 2, 2 * c + 2), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.71f, 0.18f, 1f);
            GUI.DrawTexture(new Rect(ax - c, ay - t / 2, 2 * c, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(ax - t / 2, ay - c, t, 2 * c), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
