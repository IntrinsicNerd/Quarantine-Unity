using System;
using System.IO;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    /// <summary>
    /// Step 16 city map screen (Tab / M, or the pause menu; Esc, Tab or M closes). The original's 320×200 screen, composed from the
    /// game files at runtime by <see cref="MapView"/> (KEMOMAP1-4.ZZZ, MAPICONS.SPR, BAY%d.DAT, SKIPIT.EXE tables) and drawn
    /// 4:3 over the game. Arrows/WASD pan, mouse wheel or +/- zoom (1×, 2×, 4×). Time stops while it is open, so the cab and
    /// traffic hold still. docs/MAP.md.
    /// </summary>
    [DefaultExecutionOrder(100)] // after PlayerRig, so Esc closing the map can undo the pause menu the rig just opened
    public sealed class MapScreen : MonoBehaviour
    {
        public PlayerRig rig;
        public bool IsOpen { get; private set; }
        public Texture2D Frame { get; private set; }
        public string[] Lines { get; private set; } = Array.Empty<string>();

        static CityMap cityMap;           // shared by every district of the session
        static MapDisplay display;
        static SprFile mapIcons;
        MapView view;
        FareSystem fare;
        /// <summary>The composer for the current district (null until <see cref="Load"/> succeeds).</summary>
        public MapView View => view;
        TrafficMap roads;
        int district = -1;
        [NonSerialized] public int zoom = 1; // 1, 2 or 4
        Vector2 centre, pan;
        Color32[] rgba;
        byte[] lastPx;

        /// <summary>draw_city_map_status_panel (follow-up 3 ▸ 5, Verified): opening the map mid-ride shows the passenger's line 3
        /// at the top (the fare text roles: 0 offer, 1 refused, 2 accepted, 3 the map opened mid-ride, 4 on time, 5 late).</summary>
        public string RideText { get; private set; }

        public void Open()
        {
            if (!Load()) return;
            var fares = rig != null ? rig.GetComponent<FareSystem>() : null;
            RideText = CampaignState.Active && fares != null ? fares.RideLine(FareLine.Hurry) : null;
            IsOpen = true; pan = Vector2.zero;
            Time.timeScale = 0f;
            Render();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (rig == null || !rig.MenuOpen) Time.timeScale = 1f;
        }

        void OnDestroy() { if (IsOpen) Time.timeScale = 1f; if (Frame != null) Destroy(Frame); }

        /// <summary>Builds the map for the current district. False (with a warning) without game data.</summary>
        public bool Load(GameData g = null, int districtIndex = -1)
        {
            if (districtIndex < 0) districtIndex = FindAnyObjectByType<DistrictRoot>()?.districtIndex ?? 1;
            if (view != null && district == districtIndex) return true;
            try
            {
                g ??= QuarantinePaths.Open();
                cityMap ??= CityMap.Load(g);
                display ??= MapDisplay.ReadFromExe(File.ReadAllBytes(g.PathOf("SKIPIT.EXE")));
                mapIcons ??= g.GetSprite("MAPICONS.SPR");
                bool onMap = districtIndex < MapDisplay.RoadFit.Length;
                district = districtIndex;
                view = new MapView(cityMap, display, mapIcons, district, onMap ? (BayDat)g.Parse($"BAY{district}.DAT") : null);
                var d = Textures.Districts[district];
                roads = TrafficMap.Classify(g.GetMap(d), TrafficMap.CollPage(CollDat.Load(g.PathOf("COLLDAT.DAT")), district));
                return true;
            }
            catch (Exception e) { Debug.LogWarning("Quarantine: map screen unavailable (" + e.Message + ")."); view = null; return false; }
        }

        /// <summary>Composes the screen for the cab (or the fly camera) where it is now into <see cref="Frame"/>.</summary>
        /// <param name="overlay">Step 17: draws over the composed 320×200 indices before upload (the passenger screen).</param>
        /// <param name="passenger">Step 17: leave the location text out (the dialogue goes in that box).</param>
        public void Render(Action<byte[]> overlay = null, bool passenger = false)
        {
            if (view == null) return;
            bool cabMode = rig.mode == PlayerRig.Mode.Cab;
            var p = cabMode ? rig.cab.position : rig.cam.transform.position;
            float yaw = cabMode ? rig.cab.yaw : rig.cam.transform.eulerAngles.y;
            var e = DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
            bool onMap = district < MapDisplay.RoadFit.Length;
            (double X, double Y)? cab = onMap ? display.ToMapFitted(district, e.X, e.Y) : ((double, double)?)null;
            if (cab.HasValue) centre = new Vector2((float)cab.Value.X, (float)cab.Value.Y);
            else if (centre == Vector2.zero) centre = new Vector2(CityMap.Width / 2f, CityMap.Height / 2f);
            var (left, top) = MapView.Window(centre.x + pan.x, centre.y + pan.y, zoom);
            pan = new Vector2(left + MapView.ScreenW / (2f * zoom) - centre.x, top + MapView.ViewH / (2f * zoom) - centre.y); // stop at the edges

            int cx = Mathf.FloorToInt(e.X / DistrictLayout.CellSize), cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            var road = NearestRoad(cx, cy);
            Lines = new[]
            {
                display.CurrentLocation,
                Textures.Districts[district].Name,
                !onMap ? "OFF THE CITY MAP" : road.HasValue ? $"BLOCK {road.Value.x},{road.Value.y}" : $"OFF ROAD {cx},{cy}",
            };
            // Step 17: the fare's destination and the DIST / FARE / TIME box.
            if (fare == null) fare = GetComponent<FareSystem>();
            (double X, double Y)? target = null; string[] box = null;
            if (fare != null && fare.Riding)
            {
                var t = DistrictLayout.UnityToEngine(new NVec3(fare.Destination.x, fare.Destination.y, fare.Destination.z) * QuarantineWorld.EngineUnitsPerMetre);
                if (onMap) target = display.ToMapFitted(district, t.X, t.Y);
                bool timed = rig.Settings != null && rig.Settings.fareTimer;
                int left2 = Mathf.Max(0, Mathf.CeilToInt(fare.SecondsLeft));
                box = new[] { $"{fare.DistanceKm:0.00}KM", "$" + fare.Price, timed ? $"{left2 / 60:00}:{left2 % 60:00}" : "" };
            }
            var px = view.Compose(left, top, zoom, cab, 180.0 - yaw, passenger ? Array.Empty<string>() : Lines, "$" + DashReadouts.Money, target, box);
            if (onMap && !passenger) DrawRoute(px, left, top, target);
            overlay?.Invoke(px);
            if (Frame != null && lastPx != null && px.AsSpan().SequenceEqual(lastPx)) return;
            lastPx = px;
            if (Frame == null) Frame = new Texture2D(MapView.ScreenW, MapView.ScreenH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Map screen (runtime)", hideFlags = HideFlags.DontSave };
            rgba ??= new Color32[px.Length];
            var pal = view.Palette;
            for (int y = 0; y < MapView.ScreenH; y++)
                for (int x = 0; x < MapView.ScreenW; x++)
                {
                    int i = px[y * MapView.ScreenW + x];
                    rgba[(MapView.ScreenH - 1 - y) * MapView.ScreenW + x] = new Color32(pal.R(i), pal.G(i), pal.B(i), 255);
                }
            Frame.SetPixels32(rgba);
            Frame.Apply(false, false);
        }

        /// <summary>Pixels of the last drawn route (step 23 test hook).</summary>
        public int RoutePixels { get; private set; }
        int routeInk = -1;

        /// <summary>Step 23: the whole guidance route as a 1-px line in the nearest palette colour to cyan (our pick), under the cab
        /// and destination icons (it skips their 7-px surroundings, since <see cref="MapView.Compose"/> has already stamped them).</summary>
        void DrawRoute(byte[] px, int left, int top, (double X, double Y)? target)
        {
            RoutePixels = 0;
            var g = Guidance.Instance;
            if (g == null || !g.HasTarget || !g.Valid) return;
            if (routeInk < 0)
            {
                var pal = view.Palette; int best = int.MaxValue;
                for (int i = 1; i < 256; i++) { int dr = pal.R(i) - 60, dg = pal.G(i) - 240, db = pal.B(i) - 255, d = dr * dr + dg * dg + db * db; if (d < best) { best = d; routeInk = i; } }
            }
            var cabPx = view.CabScreen;
            (int x, int y)? tgt = target.HasValue ? ((int)Math.Floor((target.Value.X - left) * zoom), (int)Math.Floor((target.Value.Y - top) * zoom)) : ((int, int)?)null;
            bool Near((int x, int y)? c, int x, int y) => c.HasValue && Math.Abs(c.Value.x - x) <= 7 && Math.Abs(c.Value.y - y) <= 7;
            (int x, int y) Screen(Vector3 p)
            {
                var e = DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
                var m = display.ToMapFitted(district, e.X, e.Y);
                return ((int)Math.Floor((m.X - left) * zoom), (int)Math.Floor((m.Y - top) * zoom));
            }
            var a = Screen(g.Points[0]);
            for (int i = 1; i < g.Points.Count; i++)
            {
                var b = Screen(g.Points[i]);
                int n = Math.Max(Math.Abs(b.x - a.x), Math.Abs(b.y - a.y));
                for (int k = 0; k <= n; k++)
                {
                    int x = n == 0 ? a.x : a.x + (b.x - a.x) * k / n, y = n == 0 ? a.y : a.y + (b.y - a.y) * k / n;
                    if (x < 0 || y < 0 || x >= MapView.ScreenW || y >= MapView.ViewH || Near(cabPx, x, y) || Near(tgt, x, y)) continue;
                    int o = y * MapView.ScreenW + x;
                    if (px[o] != routeInk) { px[o] = (byte)routeInk; RoutePixels++; }
                }
                a = b;
            }
        }

        /// <summary>The road cell nearest to (cx, cy), searching square rings out to 6 cells; null if none.</summary>
        public (int x, int y)? NearestRoad(int cx, int cy)
        {
            if (roads == null) return null;
            for (int r = 0; r <= 6; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && roads.IsRoad(cx + dx, cy + dy)) return (cx + dx, cy + dy);
            return null;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (rig == null) return;
            var pad = Gamepad.current;
            bool toggle = (kb != null && ((!CampaignState.Active && kb.tabKey.wasPressedThisFrame) || kb.mKey.wasPressedThisFrame)) // Campaign: Tab is nitro (step 26), M the map, as in the original
                       || (pad != null && pad.dpad.down.wasPressedThisFrame); // step 29: d-pad down
            if (!IsOpen)
            {
                if (toggle && !rig.MenuOpen) Open();
                return;
            }
            if (toggle) { Close(); return; }
            if ((kb != null && kb.escapeKey.wasPressedThisFrame) || PadInput.Back || (pad != null && pad.startButton.wasPressedThisFrame))
            {
                if (rig.MenuOpen) { rig.MenuOpen = false; rig.ApplySettings(); } // the rig saw the same Esc: keep the pause menu shut
                Close();
                return;
            }
            if (rig.MenuOpen) { IsOpen = false; return; } // paused some other way: the pause menu owns time now

            float wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
            bool zoomIn = wheel > 0 || (pad != null && pad.rightShoulder.wasPressedThisFrame), zoomOut = wheel < 0 || (pad != null && pad.leftShoulder.wasPressedThisFrame);
            var move = new Vector2(PadInput.Move.x, -PadInput.Move.y); // screen y runs down
            if (kb != null)
            {
                zoomIn |= kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame;
                zoomOut |= kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame;
                // Campaign, no passenger: the arrows pick the wayfinder's bay by direction, as the original's (select_directional_map_waypoint;
                // DECOMP_LOG follow-up 3 ▸ 5). They pan otherwise; WASD always pan.
                var way = rig != null ? rig.GetComponent<Wayfinder>() : null;
                var fs = rig != null ? rig.GetComponent<FareSystem>() : null;
                bool pick = way != null && CampaignState.Active && (fs == null || !fs.Riding);
                if (pick && kb.rightArrowKey.wasPressedThisFrame) way.PickToward(Vector2Int.right);
                if (pick && kb.leftArrowKey.wasPressedThisFrame) way.PickToward(Vector2Int.left);
                if (pick && kb.upArrowKey.wasPressedThisFrame) way.PickToward(Vector2Int.up);
                if (pick && kb.downArrowKey.wasPressedThisFrame) way.PickToward(Vector2Int.down);
                move += new Vector2((!pick && kb.rightArrowKey.isPressed || kb.dKey.isPressed ? 1 : 0) - (!pick && kb.leftArrowKey.isPressed || kb.aKey.isPressed ? 1 : 0),
                                    (!pick && kb.downArrowKey.isPressed || kb.sKey.isPressed ? 1 : 0) - (!pick && kb.upArrowKey.isPressed || kb.wKey.isPressed ? 1 : 0));
            }
            if (zoomIn) zoom = Mathf.Min(4, zoom * 2);
            if (zoomOut) zoom = Mathf.Max(1, zoom / 2);
            move = Vector2.ClampMagnitude(move, 1);
            pan += move * (160f / zoom * Time.unscaledDeltaTime);
            Render();
        }

        void OnGUI()
        {
            if (!IsOpen || Frame == null || Event.current.type != EventType.Repaint) return;
            float w = Mathf.Min(Screen.width, Screen.height * 4f / 3f), h = w * 3f / 4f;
            var c = GUI.color; GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h), Frame, ScaleMode.StretchToFill, false);
            if (!string.IsNullOrEmpty(RideText)) // the original types it at (52, 5) of its status panel; our style
            {
                float s = w / 320f;
                var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(7 * s), wordWrap = true };
                style.normal.textColor = new Color(1f, 0.85f, 0.3f);
                GUI.Label(new Rect((Screen.width - w) / 2 + 52 * s, (Screen.height - h) / 2 + 5 * s, 210 * s, 40 * s), RideText, style);
            }
        }
    }
}
