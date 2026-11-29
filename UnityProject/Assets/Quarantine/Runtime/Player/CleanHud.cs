using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Quarantine
{
    /// <summary>
    /// Step 23 minimal Clean HUD (UI Toolkit, our design): what the dash shows, in four small corners, so the city stays clear.
    /// Top left: integrity bar + % and the low-integrity warning. Top right: a round radar (cars red, peds yellow, destination
    /// white), compass heading and clock under it. Bottom left: speed and money. Bottom right: fare state and weapon/ammo.
    /// The top centre stays free for the step 19 rear-view inset (viewport x 0.38-0.62). Scale, opacity and each element are
    /// settings (Settings ▸ HUD). Shown in cab mode whenever the dash is not (Clean HUD, or the chase view).
    /// </summary>
    public sealed class CleanHud
    {
        public readonly VisualElement Root;
        readonly PlayerRig rig;
        readonly VisualElement topLeft, topRight, bottomLeft, bottomRight, bar, barFill, radar, integrityBox, heatBox, heatFill, fareBox, weaponBox, speedBox, moneyBox, headingRow;
        readonly Label integrity, warning, heatValue, heading, clock, speed, money, fareHead, fareInfo, fareTimer, weapon, batteryValue;
        readonly VisualElement batteryBox, batteryFill;
        readonly Image passenger;
        Texture2D passengerTex; int passengerFor = -1;
        Battery battery;
        readonly List<Radar.Dot> dots = new List<Radar.Dot>();
        FareSystem fares; WeaponSystem weapons; MapScreen map; TrafficSystem traffic;
        const float Margin = 16, BottomMargin = 30; // the key-hint line runs along the bottom edge

        static readonly Color Panel = new Color(0.03f, 0.04f, 0.06f, 0.55f), Ink = new Color(0.92f, 0.96f, 1f), Dim = new Color(0.65f, 0.72f, 0.8f),
            Cyan = new Color(0.35f, 0.92f, 1f), Green = new Color(0.35f, 0.95f, 0.45f), Yellow = new Color(1f, 0.85f, 0.25f), Red = new Color(1f, 0.3f, 0.25f),
            Blue = new Color(0.25f, 0.55f, 1f); // step 29 colour-blind radar

        public CleanHud(PlayerRig rig)
        {
            this.rig = rig;
            Root = new VisualElement { name = "clean-hud", pickingMode = PickingMode.Ignore };
            Root.style.position = Position.Absolute; Root.style.left = Root.style.top = Root.style.right = Root.style.bottom = 0;

            topLeft = Corner("hud-top-left", left: true, top: true);
            integrityBox = Box(topLeft);
            var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center;
            row.Add(Text("INTEGRITY", 11, Dim, 0));
            integrity = Text("100%", 18, Ink, 8);
            row.Add(integrity); integrityBox.Add(row);
            bar = new VisualElement(); bar.style.width = 170; bar.style.height = 8; bar.style.marginTop = 4; bar.style.backgroundColor = new Color(1, 1, 1, 0.15f);
            Round(bar, 4);
            barFill = new VisualElement(); barFill.style.height = new Length(100, LengthUnit.Percent); Round(barFill, 4);
            bar.Add(barFill); integrityBox.Add(bar);
            warning = Text("LOW INTEGRITY", 15, Ink, 0);
            warning.style.unityFontStyleAndWeight = FontStyle.Bold; warning.style.marginTop = 6;
            warning.style.backgroundColor = new Color(0.75f, 0.08f, 0.05f, 0.85f);
            warning.style.paddingLeft = warning.style.paddingRight = 8; warning.style.paddingTop = warning.style.paddingBottom = 3; Round(warning, 4);
            warning.style.alignSelf = Align.FlexStart;
            topLeft.Add(warning);
            // 2026-11-28: the off-road battery (the dash's red counter), red while draining off the road.
            batteryBox = Box(topLeft); batteryBox.style.marginTop = 6; batteryBox.style.alignSelf = Align.FlexStart;
            var batRow = new VisualElement(); batRow.style.flexDirection = FlexDirection.Row; batRow.style.alignItems = Align.Center;
            batRow.Add(Text("BATTERY", 11, Dim, 0));
            batteryValue = Text("30", 15, Ink, 8);
            batRow.Add(batteryValue); batteryBox.Add(batRow);
            var batBar = new VisualElement(); batBar.style.width = 170; batBar.style.height = 6; batBar.style.marginTop = 4; batBar.style.backgroundColor = new Color(1, 1, 1, 0.15f);
            Round(batBar, 3);
            batteryFill = new VisualElement(); batteryFill.style.height = new Length(100, LengthUnit.Percent); Round(batteryFill, 3);
            batBar.Add(batteryFill); batteryBox.Add(batBar);
            // Step 22: the heat meter (Reactive aggression only).
            heatBox = Box(topLeft); heatBox.style.marginTop = 6; heatBox.style.alignSelf = Align.FlexStart;
            var heatRow = new VisualElement(); heatRow.style.flexDirection = FlexDirection.Row; heatRow.style.alignItems = Align.Center;
            heatRow.Add(Text("HEAT", 11, Dim, 0));
            heatValue = Text("0", 15, Ink, 8);
            heatRow.Add(heatValue); heatBox.Add(heatRow);
            var heatBar = new VisualElement(); heatBar.style.width = 170; heatBar.style.height = 6; heatBar.style.marginTop = 4; heatBar.style.backgroundColor = new Color(1, 1, 1, 0.15f);
            Round(heatBar, 3);
            heatFill = new VisualElement(); heatFill.style.height = new Length(100, LengthUnit.Percent); Round(heatFill, 3);
            heatBar.Add(heatFill); heatBox.Add(heatBar);

            topRight = Corner("hud-top-right", left: false, top: true);
            topRight.style.alignItems = Align.FlexEnd;
            radar = new VisualElement { name = "hud-radar" }; radar.style.width = radar.style.height = 150;
            radar.generateVisualContent += DrawRadar;
            topRight.Add(radar);
            headingRow = new VisualElement(); headingRow.style.flexDirection = FlexDirection.Row; headingRow.style.marginTop = 6;
            heading = Text("E 090°", 16, Ink, 0); clock = Text("00:00", 16, Ink, 0);
            var hb = Box(headingRow); hb.Add(heading);
            var cb = Box(headingRow); cb.style.marginLeft = 6; cb.Add(clock);
            topRight.Add(headingRow);

            bottomLeft = Corner("hud-bottom-left", left: true, top: false);
            moneyBox = Box(bottomLeft); moneyBox.style.marginBottom = 6; moneyBox.style.alignSelf = Align.FlexStart;
            money = Text("$0", 18, Cyan, 0); moneyBox.Add(money);
            speedBox = Box(bottomLeft); speedBox.style.flexDirection = FlexDirection.Row; speedBox.style.alignItems = Align.FlexEnd; speedBox.style.alignSelf = Align.FlexStart;
            speed = Text("0", 36, Ink, 0); speed.style.unityFontStyleAndWeight = FontStyle.Bold; speed.style.minWidth = 64; speed.style.unityTextAlign = TextAnchor.LowerRight;
            speedBox.Add(speed); var unit = Text("km/h", 13, Dim, 6); unit.style.marginBottom = 6; speedBox.Add(unit);

            bottomRight = Corner("hud-bottom-right", left: false, top: false);
            bottomRight.style.alignItems = Align.FlexEnd;
            fareBox = Box(bottomRight); fareBox.style.marginBottom = 6; fareBox.style.alignItems = Align.FlexEnd;
            // 2026-11-28: the passenger on board, like the dash's vidcom (head and shoulders, nearest-neighbour).
            passenger = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            passenger.style.width = passenger.style.height = 72; passenger.style.marginBottom = 4;
            fareBox.Add(passenger);
            fareHead = Text("FOR HIRE", 13, Dim, 0); fareHead.style.unityFontStyleAndWeight = FontStyle.Bold;
            fareInfo = Text("", 18, Ink, 0); fareTimer = Text("", 16, Ink, 0);
            fareBox.Add(fareHead); fareBox.Add(fareInfo); fareBox.Add(fareTimer);
            weaponBox = Box(bottomRight);
            weapon = Text("", 16, Yellow, 0); weaponBox.Add(weapon);
        }

        VisualElement Corner(string name, bool left, bool top)
        {
            var c = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            c.style.position = Position.Absolute;
            if (left) c.style.left = Margin; else c.style.right = Margin;
            if (top) c.style.top = Margin; else c.style.bottom = BottomMargin;
            c.style.transformOrigin = new TransformOrigin(Length.Percent(left ? 0 : 100), Length.Percent(top ? 0 : 100));
            Root.Add(c);
            return c;
        }

        static VisualElement Box(VisualElement parent)
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.style.backgroundColor = Panel;
            b.style.paddingLeft = b.style.paddingRight = 10; b.style.paddingTop = b.style.paddingBottom = 6;
            Round(b, 6);
            parent.Add(b);
            return b;
        }

        static void Round(VisualElement e, float r) => e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;

        static Label Text(string s, int size, Color c, float marginLeft)
        {
            var l = new Label(s) { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size; l.style.color = c; l.style.marginLeft = marginLeft;
            l.style.paddingLeft = l.style.paddingRight = l.style.paddingTop = l.style.paddingBottom = 0;
            l.style.marginTop = l.style.marginBottom = l.style.marginRight = 0;
            return l;
        }

        static void Show(VisualElement e, bool on) { var d = on ? DisplayStyle.Flex : DisplayStyle.None; if (e.style.display != d) e.style.display = d; }
        static void Set(Label l, string s) { if (l.text != s) l.text = s; }

        static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        /// <summary>Whether the Clean HUD shows: cab mode, nothing full-screen open, and no dash (Clean HUD, chase view or no CAB.IMG).</summary>
        public bool Visible
        {
            get
            {
                var s = rig.Settings;
                if (s == null || rig.mode != PlayerRig.Mode.Cab || rig.MenuOpen) return false;
                if (map == null) map = rig.GetComponent<MapScreen>();
                if (fares == null) fares = rig.GetComponent<FareSystem>();
                if ((map != null && map.IsOpen) || (fares != null && fares.ScreenOpen)) return false;
                return s.hud == HudMode.Clean || s.view == CameraView.Chase || !rig.cockpit.Loaded;
            }
        }

        /// <summary>Reads the live values into the overlay. PlayerUI calls it every frame; render tests call it before a capture.</summary>
        public void Update(float time)
        {
            bool vis = Visible;
            Show(Root, vis);
            if (!vis) return;
            var s = rig.Settings; var show = s.hudShow;
            float scale = Mathf.Clamp(s.hudScale, 0.5f, 2f);
            foreach (var c in new[] { topLeft, topRight, bottomLeft, bottomRight }) c.style.scale = new Scale(new Vector2(scale, scale));
            Root.style.opacity = Mathf.Clamp(s.hudOpacity, 0.2f, 1f);
            if (fares == null) fares = rig.GetComponent<FareSystem>();
            if (weapons == null) weapons = rig.GetComponent<WeaponSystem>();
            var cab = rig.cab;

            float hpf = rig.damage != null ? rig.damage.Integrity : 100f;
            int hp = Mathf.CeilToInt(Mathf.Clamp(hpf, 0, 100)); // as the dash: a scratch never reads 0 %
            var col = hp >= 50 ? Green : hp >= 25 ? Yellow : Red;
            Show(integrityBox, show.integrity);
            Set(integrity, hp + "%"); integrity.style.color = col;
            barFill.style.width = new Length(hp, LengthUnit.Percent); barFill.style.backgroundColor = col;
            // Low-integrity warning: below 25 % as the dash; blinks at 2 Hz with Dash flashes on, steady with it off.
            bool low = hp < 25 && show.warning;
            Show(warning, low);
            if (low) warning.style.opacity = !s.flashes || Mathf.Repeat(time * 2f, 1f) < 0.5f ? 1f : 0.25f;
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            bool heatOn = traffic != null && AggressionHeat.Reactive(s);
            Show(heatBox, heatOn);
            if (heatOn)
            {
                float h = traffic.Heat.Value / AggressionHeat.Max;
                Set(heatValue, Mathf.RoundToInt(traffic.Heat.Value).ToString());
                var hc = h < 0.3f ? Dim : h < 0.7f ? Yellow : Red;
                heatValue.style.color = hc;
                heatFill.style.width = new Length(h * 100, LengthUnit.Percent); heatFill.style.backgroundColor = hc;
            }
            if (battery == null) battery = rig.GetComponent<Battery>();
            bool batOn = show.battery && battery != null && s.battery;
            Show(batteryBox, batOn);
            if (batOn)
            {
                float b = battery.Power / Mathf.Max(1f, battery.Capacity);
                Set(batteryValue, Mathf.CeilToInt(battery.Power).ToString());
                var bc = battery.OffRoad ? Red : b < 0.34f ? Yellow : Cyan;
                batteryValue.style.color = bc;
                batteryFill.style.width = new Length(b * 100, LengthUnit.Percent); batteryFill.style.backgroundColor = bc;
            }
            Show(topLeft, show.integrity || low || heatOn || batOn);

            Show(radar, show.radar);
            if (show.radar) { Radar.Collect(rig, dots); radar.MarkDirtyRepaint(); }
            float yaw = Mathf.Repeat(cab.yaw, 360f);
            Set(heading, $"{Points[Mathf.RoundToInt(yaw / 45f) & 7]} {Mathf.RoundToInt(yaw) % 360:000}°");
            int minutes = Mathf.Min(99 * 60 + 59, (int)(Mathf.Max(0, time) / 60f)); // play time HH:MM, as the dash
            Set(clock, $"{minutes / 60:00}:{minutes % 60:00}");
            Show(heading.parent, show.compass); Show(clock.parent, show.clock);
            Show(headingRow, show.compass || show.clock);
            Show(topRight, show.radar || show.compass || show.clock);

            Set(speed, Mathf.Min(999, Mathf.RoundToInt(Mathf.Abs(cab.speed) * 3.6f)).ToString());
            Set(money, "$" + DashReadouts.Money);
            Show(speedBox, show.speed); Show(moneyBox, show.money);
            Show(bottomLeft, show.speed || show.money);

            bool riding = fares != null && fares.Riding;
            bool fareOn = show.fare && (riding || s.fares);
            Show(fareBox, fareOn);
            if (fareOn)
            {
                Set(fareHead, riding ? "PASSENGER · DROP OFF" : "FOR HIRE");
                fareHead.style.color = riding ? Cyan : Dim;
                Vector3 at = default; int wayLabel = 0;
                var way = rig.GetComponent<Wayfinder>();
                bool pickup = !riding && way != null && way.Resolve(out at, out wayLabel); // the wayfinder: a waiting fare, a picked bay or the exit
                Show(fareInfo, riding || pickup);
                if (riding) Set(fareInfo, $"{fares.DistanceKm:0.00} km   ${fares.Price}");
                else if (pickup) Set(fareInfo, $"{Wayfinder.Labels[wayLabel].Trim()} {fares.DistanceKmTo(at):0.00} km");
                bool face = riding && show.passenger && fares.PortraitReady;
                Show(passenger, face);
                if (face && passengerFor != fares.Boardings) { passengerFor = fares.Boardings; passenger.image = PassengerTexture(); }
                bool timed = riding && (s.fareTimer || CampaignState.Active); // the campaign's fare meter always shows the time left
                Show(fareTimer, timed);
                if (timed)
                {
                    int left = Mathf.CeilToInt(fares.SecondsLeft);
                    Set(fareTimer, left >= 0 ? $"{left / 60:00}:{left % 60:00} left" : "late");
                    fareTimer.style.color = left >= 15 ? Ink : left >= 0 ? Yellow : Red;
                }
            }
            bool armed = show.weapon && weapons != null && (s.weapons || weapons.Campaign);
            Show(weaponBox, armed);
            if (armed) Set(weapon, weapons.HudLabel(s));
            Show(bottomRight, fareOn || armed);
        }

        /// <summary>The passenger's head and shoulders: the portrait's top square in the map palette, transparent background.</summary>
        Texture2D PassengerTexture()
        {
            var (w, h, px) = fares.Portrait;
            int size = Mathf.Min(w, h);
            if (passengerTex == null || passengerTex.width != size)
            {
                if (passengerTex != null) UnityEngine.Object.Destroy(passengerTex);
                passengerTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave, name = "Clean HUD passenger" };
            }
            var c = new Color32[size * size];
            int ox = (w - size) / 2;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = px[y * w + x + ox];
                    c[(size - 1 - y) * size + x] = i == 0 ? new Color32(0, 0, 0, 0) : fares.PortraitColour(i);
                }
            passengerTex.SetPixels32(c); passengerTex.Apply(false, false);
            return passengerTex;
        }

        void DrawRadar(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var r = radar.contentRect;
            var c = r.center; float rad = Mathf.Min(r.width, r.height) / 2 - 2;
            p.fillColor = Panel;
            p.BeginPath(); p.Arc(c, rad, Angle.Degrees(0), Angle.Degrees(360)); p.Fill();
            p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.6f); p.lineWidth = 2;
            p.BeginPath(); p.Arc(c, rad, Angle.Degrees(0), Angle.Degrees(360)); p.Stroke();
            p.strokeColor = new Color(1, 1, 1, 0.12f); p.lineWidth = 1;
            p.BeginPath(); p.Arc(c, rad / 2, Angle.Degrees(0), Angle.Degrees(360)); p.Stroke();
            p.BeginPath(); p.MoveTo(c + new Vector2(-rad, 0)); p.LineTo(c + new Vector2(rad, 0)); p.MoveTo(c + new Vector2(0, -rad)); p.LineTo(c + new Vector2(0, rad)); p.Stroke();
            foreach (var d in dots)
            {
                var q = c + new Vector2(d.n.x, -d.n.y) * (rad - 4); // forward = up
                p.fillColor = d.target ? Color.white : d.ped ? Yellow : rig.Settings.colourBlindRadar ? Blue : Red;
                p.BeginPath(); p.Arc(q, d.target ? 5 : d.ped ? 2 : 3, Angle.Degrees(0), Angle.Degrees(360)); p.Fill();
            }
            // The cab: a small arrow at the centre, pointing up.
            p.fillColor = Cyan;
            p.BeginPath(); p.MoveTo(c + new Vector2(0, -7)); p.LineTo(c + new Vector2(5, 5)); p.LineTo(c + new Vector2(0, 2)); p.LineTo(c + new Vector2(-5, 5)); p.ClosePath(); p.Fill();
        }
    }
}
