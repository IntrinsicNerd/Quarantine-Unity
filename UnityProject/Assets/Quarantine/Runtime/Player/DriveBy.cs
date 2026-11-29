using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine
{
    /// <summary>
    /// The drive-by screen (manual: with a side arm, looking out of the side of the cab (F1 / F3) gives "the drive by shooting
    /// screen"; reference card: Space fires the Uzi in a side view). The frame is LDOOR35.IMG (the left door window; the original
    /// mirrors it for the right view, 0x2B9A4), the Uzi UZISPR.SPR frames 0-2 with the muzzle flashes 3-5, all read from the player's data at run
    /// time. The gun and flash sit where the original draws them (see GunAt). Our improvement: a crosshair the mouse (or the right
    /// stick) moves inside the window, and the Uzi fires along it (the original has no aim).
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
        /// <summary>Looking out of a side window from the cockpit (F1 / F3), cab mode, no menu.</summary>
        public bool SideView => rig != null && rig.mode == PlayerRig.Mode.Cab && rig.SideLook != 0 && !rig.LookingBack
            && rig.Settings != null && rig.Settings.view == CameraView.Cockpit && !rig.MenuOpen;
        /// <summary>The original's side view: the door frame (LDOOR35, mirrored on the right; 0x31E08 shows it for views 0 and 1
        /// whatever is fitted). With the Original HUD only; the Clean HUD keeps its own side views (H switches, as for the dash).</summary>
        public bool DoorShown => Loaded && SideView && rig.Settings.hud == HudMode.Original;
        /// <summary>The drive-by screen: a side view with the side arm (the 33 / 50 cal; 0x27258 draws the Uzi only then).</summary>
        public bool Active => Loaded && SideView && SideArm;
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
            uziRight = Array.ConvertAll(uzi, Mirror);
        }

        // The original's placement (0x27258, DECOMP_LOG "follow-up 2 ▸ 6", Verified): UZISPR frame k (0–2, stepping each shot) centred
        // at GunAt[k]; when k wraps to 0 the flash frame 3 + j (j stepping) centred at FlashAt[j]. Left view (F1) as is; the right
        // view (F3) uses the mirrored draw at 321 − x (Likely: 0x3D0A0 mirrors). UZISPR2 (the arm, planar) is not drawn yet.
        static readonly Vector2Int[] GunAt = { new(127, 130), new(128, 130), new(125, 131) }, FlashAt = { new(159, 107), new(160, 105), new(159, 107) };
        Texture2D[] uziRight;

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
            if (uziRight != null) foreach (var t in uziRight) if (t != null) Destroy(t);
        }

        /// <summary>The box the frame is drawn in, in GUI pixels (y down): 4:3 pillarboxed like the dash, or the full screen with
        /// "Stretch dashboard to screen width".</summary>
        Rect Box()
        {
            if (rig != null && rig.Settings != null && rig.Settings.hudStretch) return new Rect(0, 0, Screen.width, Screen.height);
            float h = Mathf.Min(Screen.height, Screen.width * 3f / 4f), w = h * 4f / 3f;
            return new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
        }

        /// <summary>The window (mirrored on the right) as a camera viewport rect (y up).</summary>
        public Rect WindowViewport()
        {
            var b = Box(); float s = b.width / 320f, sy = b.height / 200f;
            var r = Window;
            float x = rig != null && rig.SideLook > 0 ? 320 - r.xMax : r.xMin;
            float left = b.x + x * s, top = b.y + r.yMin * sy;
            if (!DoorShown) return new Rect(0.1f, 0.1f, 0.8f, 0.8f); // Clean HUD: no frame, aim over most of the screen
            return new Rect(left / Screen.width, 1f - (top + r.height * sy) / Screen.height, r.width * s / Screen.width, r.height * sy / Screen.height);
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
            if ((!Active && !DoorShown) || Event.current.type != EventType.Repaint) return;
            var b = Box(); float s = b.width / 320f, sy = b.height / 200f;
            if (DoorShown)
            {
                if (Screen.width > b.width) // pillarbox bars, like the dash
                {
                    GUI.color = Color.black;
                    GUI.DrawTexture(new Rect(0, 0, b.x, Screen.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(b.xMax, 0, Screen.width - b.xMax, Screen.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
                GUI.DrawTexture(b, rig.SideLook > 0 ? doorRight : door);
            }
            if (!Active) return; // no side arm: just the window
            float ax = Aim.x * Screen.width, ay = (1 - Aim.y) * Screen.height;
            if (weapons == null) weapons = rig.GetComponent<WeaponSystem>();
            bool firing = weapons != null && weapons.UziFlashing, right = rig.SideLook > 0;
            int k = firing ? weapons.ShotsFired % 3 : 0;
            void Put(int frame, Vector2Int at)
            {
                if (uzi == null || frame >= uzi.Length) return;
                var size = uziSize[frame];
                float cx = right ? 321 - at.x : at.x;
                GUI.DrawTexture(new Rect(b.x + (cx - size.x / 2f) * s, b.y + (at.y - size.y / 2f) * sy, size.x * s, size.y * sy), (right ? uziRight : uzi)[frame]);
            }
            Put(k, GunAt[k]);
            if (firing && k == 0) { int j = weapons.ShotsFired / 3 % 3; Put(3 + j, FlashAt[j]); }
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
