using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    public enum GuidanceStyle { Off, Arrow, Lines, Both }

    /// <summary>
    /// Step 23 route guidance (off by default: Settings ▸ HUD ▸ Route guidance). <see cref="SetTarget"/> / <see cref="Clear"/> set the
    /// destination (fares today, Campaign missions later). The route is A* on the lane graph (<see cref="TrafficSystem.Route"/>),
    /// re-planned when the cab leaves it. Arrow = a 3D arrow at the top of the view pointing along the route; Lines = a glowing
    /// ribbon on the road for the next <see cref="RibbonLength"/> m, just above the drivable floor (<see cref="SurfaceY"/>).
    /// </summary>
    [DefaultExecutionOrder(200)] // LateUpdate after PlayerRig placed the camera
    public sealed class Guidance : MonoBehaviour
    {
        public static Guidance Instance { get; private set; }
        public PlayerRig rig;

        public const float RibbonLength = 150f, RibbonWidth = 1.6f, RibbonLift = 0.12f;
        /// <summary>Re-plan when the cab is further than this from the route (horizontal) or 4 m off it vertically.</summary>
        public const float OffRoute = 10f;
        /// <summary>The arrow points from the cab's spot on the route to the route point this far ahead.</summary>
        public const float ArrowLookAhead = 12f;
        /// <summary>The arrow's lean: its plane is tilted this far up from the ground toward the camera, so it reads from behind.</summary>
        public static readonly Quaternion Tilt = Quaternion.Euler(-65f, 0, 0);

        public bool HasTarget { get; private set; }
        public Vector3 Target { get; private set; }
        /// <summary>The route on the road surface (floor height), from where it was last planned to the target.</summary>
        public readonly List<Vector3> Points = new List<Vector3>();
        /// <summary>The lane edges the route follows, in order.</summary>
        public readonly List<int> Edges = new List<int>();
        public float Progress { get; private set; }   // metres along Points of the cab's nearest spot
        public float Length => cum.Count > 0 ? cum[cum.Count - 1] : 0;
        public int Plans { get; private set; }
        public bool Valid => Points.Count >= 2;
        public GameObject Arrow => arrow;
        public GameObject Ribbon => ribbon;

        readonly List<float> cum = new List<float>();
        int seg;
        float lastPlan = -999, join;
        GameObject arrow, ribbon;
        Mesh ribbonMesh;
        TrafficSystem traffic;

        public static void SetTarget(Vector3 p) { if (Instance != null) Instance.Set(p); }
        public static void Clear() { if (Instance != null) Instance.Unset(); }

        void Awake() => Instance = this;
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (arrow != null) Destroy(arrow);
            if (ribbon != null) Destroy(ribbon);
        }

        /// <summary>Batch tests (edit mode, no Awake): make this the instance the static API talks to.</summary>
        public void Bind(PlayerRig r) { rig = r; Instance = this; }

        public void Set(Vector3 p) { Target = p; HasTarget = true; Points.Clear(); Edges.Clear(); cum.Clear(); lastPlan = -999; }
        public void Unset() { HasTarget = false; Points.Clear(); Edges.Clear(); cum.Clear(); Show(false, false); }

        GuidanceStyle Style => rig != null && rig.Settings != null ? rig.Settings.guidance : GuidanceStyle.Off;

        void LateUpdate() => Refresh(Time.unscaledTime);

        /// <summary>Tracks the cab on the route (re-planning when it left it), then places the ribbon and the arrow for the
        /// camera's current pose. Batch tests call it after <see cref="PlayerRig.PlaceCamera"/>.</summary>
        public void Refresh(float now)
        {
            var style = Style;
            if (!HasTarget || style == GuidanceStyle.Off || rig == null || rig.mode != PlayerRig.Mode.Cab) { Show(false, false); return; }
            Track(now);
            if (!Valid) { Show(false, false); return; }
            bool lines = style == GuidanceStyle.Lines || style == GuidanceStyle.Both;
            bool arrowOn = (style == GuidanceStyle.Arrow || style == GuidanceStyle.Both) && !rig.LookingBack;
            Show(arrowOn, lines);
            if (lines) BuildRibbon();
            if (arrowOn) PlaceArrow();
        }

        Vector3 CabFloor => rig.cab.position - Vector3.up * rig.cab.tuning.rideHeight;

        /// <summary>Within this of the goal the arrow points straight at it and the route is no longer re-planned: just past the
        /// goal, the one-way lanes would send the cab round the block (user report 2026-11-28). The ribbon keeps the last route.</summary>
        public const float NearGoal = 60f;
        public bool Direct { get; private set; }

        void Track(float now)
        {
            var c = CabFloor;
            var toGoal = Target - c; toGoal.y = 0;
            Direct = toGoal.magnitude < NearGoal && Valid;
            if (Valid)
            {
                var fwd = rig.cab.Forward; fwd.y = 0;
                int best = seg; float bd = float.MaxValue, bs = float.MaxValue, bt = 0;
                for (int i = Mathf.Max(0, seg - 10), end = Mathf.Min(Points.Count - 2, seg + 80); i <= end; i++)
                {
                    Vector3 a = Points[i], b = Points[i + 1], ab = b - a; ab.y = 0;
                    var ac = c - a; ac.y = 0;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ac, ab) / ab.sqrMagnitude) : 0;
                    var q = a + (b - a) * t;
                    float dx = q.x - c.x, dz = q.z - c.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                    // Where the route comes back past the cab on the other lane (round a block), the leg the cab faces along wins:
                    // legs running against it score 8 m further away, and later legs 1 m per 50 m past the last spot.
                    float score = d + (Vector3.Dot(ab, fwd) < -0.5f * ab.magnitude * fwd.magnitude ? 8f : 0f) + Mathf.Max(0, cum[i] - cum[seg]) / 50f;
                    if (Mathf.Abs(q.y - c.y) < 4f && score < bs) { bs = score; bd = d; best = i; bt = t; }
                }
                // A fresh route can start further than OffRoute from the cab (no lane near it): allow that gap (up to 20 m more)
                // until the cab closes it, or it re-plans every 0.5 s.
                join = bd <= OffRoute ? 0 : Mathf.Min(join, bd);
                if (bd <= OffRoute + Mathf.Min(join, 20f)) { seg = best; Progress = cum[seg] + (cum[seg + 1] - cum[seg]) * bt; return; }
            }
            // Off route: re-plan at most twice a second, or every 2 s while the last plan could not start near the cab; never near the goal.
            if (Direct) return;
            if (Valid && now - lastPlan < (join > OffRoute ? 2f : 0.5f)) return;
            Plan(now);
        }

        /// <summary>Plans from the cab to the target now.</summary>
        public void Plan(float now = 0)
        {
            lastPlan = now; seg = 0; Progress = 0; cum.Clear();
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            if (traffic == null || !traffic.Route(CabFloor, rig.cab.Forward, Target, Points, Edges)) { Points.Clear(); return; }
            Plans++;
            for (int i = 0; i < Points.Count; i++)
                cum.Add(i == 0 ? 0 : cum[i - 1] + Vector3.Distance(Points[i - 1], Points[i]));
            var gap = Points[0] - CabFloor; gap.y = 0; join = gap.magnitude;
        }

        /// <summary>The road surface height under p (<see cref="TrafficSystem.SurfaceY"/>).</summary>
        public float SurfaceY(Vector3 p) => traffic != null ? traffic.SurfaceY(p) : p.y;
        public float SurfaceY(Vector3 p, float near) => traffic != null ? traffic.SurfaceY(p, near) : p.y;

        /// <summary>The route point <paramref name="d"/> metres along it (clamped to its ends).</summary>
        public Vector3 PointAt(float d)
        {
            if (!Valid) return Target;
            d = Mathf.Clamp(d, 0, Length);
            int i = cum.BinarySearch(d);
            if (i >= 0) return Points[i];
            i = Mathf.Clamp(~i, 1, Points.Count - 1);
            float span = cum[i] - cum[i - 1];
            return Vector3.Lerp(Points[i - 1], Points[i], span > 1e-5f ? (d - cum[i - 1]) / span : 0);
        }

        /// <summary>Horizontal world direction the arrow shows: along the route, from the cab's spot to <see cref="ArrowLookAhead"/> m on.
        /// When the cab is more than a road half-width (4 m) off the route it turns toward that point, fully at 10 m off.</summary>
        public Vector3 RouteDirection
        {
            get
            {
                var c = CabFloor;
                var a = PointAt(Progress); var b = PointAt(Progress + ArrowLookAhead);
                if (Direct || Length - Progress < 1f) { a = c; b = Target; } // near the goal or at the route's end: straight at it
                var d = b - a; d.y = 0;
                if (d.sqrMagnitude < 1e-6f) return rig.cab.Forward;
                var off = a - c; off.y = 0;
                var toward = b - c; toward.y = 0;
                float w = Mathf.Clamp01((off.magnitude - 4f) / 6f);
                return w > 0 && toward.sqrMagnitude > 1e-6f ? Vector3.Slerp(d.normalized, toward.normalized, w).normalized : d.normalized;
            }
        }

        void Show(bool a, bool l)
        {
            if (a && arrow == null) arrow = MakeArrow();
            if (l && ribbon == null) ribbon = MakeRibbon();
            if (arrow != null && arrow.activeSelf != a) arrow.SetActive(a);
            if (ribbon != null && ribbon.activeSelf != l) ribbon.SetActive(l);
        }

        Material NewMaterial(bool overlay)
        {
            var t = traffic != null ? traffic.tuning : rig.GetComponent<TrafficSystem>()?.tuning;
            var m = new Material(t != null && t.lineShader != null ? t.lineShader : Shader.Find("Quarantine/DebugLines")) { name = overlay ? "Guidance arrow" : "Guidance ribbon", hideFlags = HideFlags.DontSave };
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZTest", (float)(overlay ? UnityEngine.Rendering.CompareFunction.Always : UnityEngine.Rendering.CompareFunction.LessEqual));
            m.SetFloat("_Cull", (float)(overlay ? UnityEngine.Rendering.CullMode.Back : UnityEngine.Rendering.CullMode.Off));
            m.renderQueue = overlay ? 4010 : 3000; // arrow over the dash (Overlay); ribbon with the transparents, under it
            return m;
        }

        GameObject NewObject(string name, Mesh mesh, bool overlay)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = NewMaterial(overlay);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        // ---------- Ribbon ----------
        GameObject MakeRibbon()
        {
            ribbonMesh = new Mesh { name = "Guidance ribbon", hideFlags = HideFlags.DontSave };
            ribbonMesh.MarkDynamic();
            return NewObject("Guidance Ribbon", ribbonMesh, false);
        }

        readonly List<Vector3> rv = new List<Vector3>();
        readonly List<Color32> rc = new List<Color32>();
        readonly List<int> ri = new List<int>();
        /// <summary>The ribbon mesh as last built: left, centre, right per route point (test hook).</summary>
        public IReadOnlyList<Vector3> RibbonVertices => rv;

        /// <summary>The ribbon's centre line (route points from the cab's spot to <see cref="RibbonLength"/> m on), lifted above the floor.</summary>
        public void RibbonCentre(List<Vector3> into)
        {
            into.Clear();
            float end = Mathf.Min(Length, Progress + RibbonLength);
            into.Add(PointAt(Progress));
            for (int i = seg + 1; i < Points.Count && cum[i] < end; i++) if (cum[i] > Progress + 0.2f) into.Add(Points[i]);
            into.Add(PointAt(end));
            // Follow one level from the cab's floor: each point takes the floor nearest the previous one (lane heights can sit between decks).
            float near = CabFloor.y;
            for (int i = 0; i < into.Count; i++) { near = SurfaceY(into[i], near); into[i] = new Vector3(into[i].x, near + RibbonLift, into[i].z); }
        }

        readonly List<Vector3> centre = new List<Vector3>();
        void BuildRibbon()
        {
            RibbonCentre(centre);
            rv.Clear(); rc.Clear(); ri.Clear();
            float run = 0, total = 0;
            for (int i = 1; i < centre.Count; i++) total += Vector3.Distance(centre[i - 1], centre[i]);
            for (int i = 0; i < centre.Count; i++)
            {
                if (i > 0) run += Vector3.Distance(centre[i - 1], centre[i]);
                var tan = centre[Mathf.Min(i + 1, centre.Count - 1)] - centre[Mathf.Max(i - 1, 0)]; tan.y = 0;
                var side = Vector3.Cross(Vector3.up, tan.sqrMagnitude > 1e-6f ? tan.normalized : Vector3.forward) * (RibbonWidth / 2);
                // Fade in over the first 4 m and out over the last 40 m (our design).
                float a = Mathf.Clamp01(run / 4f) * Mathf.Clamp01((total - run) / 40f + (total < RibbonLength - 1 ? 1 : 0));
                byte core = (byte)(230 * a), edge = (byte)(70 * a);
                Vector3 L = centre[i] - side, R = centre[i] + side;
                float c = centre[i].y - RibbonLift; L.y = SurfaceY(L - Vector3.up * RibbonLift, c) + RibbonLift; R.y = SurfaceY(R - Vector3.up * RibbonLift, c) + RibbonLift; // kerbs, ramps
                rv.Add(L); rc.Add(new Color32(40, 230, 255, edge));
                rv.Add(centre[i]);        rc.Add(new Color32(170, 255, 255, core));
                rv.Add(R); rc.Add(new Color32(40, 230, 255, edge));
                if (i == 0) continue;
                int b = rv.Count - 6;
                ri.Add(b); ri.Add(b + 1); ri.Add(b + 3); ri.Add(b + 1); ri.Add(b + 4); ri.Add(b + 3);
                ri.Add(b + 1); ri.Add(b + 2); ri.Add(b + 4); ri.Add(b + 2); ri.Add(b + 5); ri.Add(b + 4);
            }
            ribbonMesh.Clear();
            ribbonMesh.SetVertices(rv); ribbonMesh.SetColors(rc); ribbonMesh.SetTriangles(ri, 0);
            ribbonMesh.RecalculateBounds();
            ribbon.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // vertices are world positions
        }

        // ---------- Arrow ----------
        /// <summary>Where the arrow sits: viewport point (top centre, under the Clean HUD's rear inset; in the Original HUD in the
        /// windscreen under the inset at dash pixel (160, 88)), 3 m out.</summary>
        public Vector2 ArrowViewport()
        {
            // Higher than before (user: it sat in the way mid-screen): near the top of the windscreen, or just under the rear-view
            // inset when that is on.
            bool dash = rig.cockpit != null && rig.cockpit.Loaded && rig.Settings.hud == HudMode.Original && rig.Settings.view == CameraView.Cockpit;
            if (!dash) return new Vector2(0.5f, rig.Settings.rearView ? 0.8f : 0.88f);
            var r = rig.cockpit.DashToViewport(new RectInt(160, rig.Settings.rearView ? 86 : 50, 1, 1), rig.cam.aspect);
            return new Vector2(r.xMin, r.yMin);
        }

        void PlaceArrow()
        {
            var cam = rig.cam;
            var ray = cam.ViewportPointToRay(ArrowViewport());
            float camYaw = cam.transform.eulerAngles.y;
            var dir = RouteDirection;
            float rel = Mathf.DeltaAngle(camYaw, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
            arrow.transform.SetPositionAndRotation(ray.GetPoint(3f), Quaternion.Euler(0, camYaw, 0) * Tilt * Quaternion.Euler(0, rel, 0));
            arrow.transform.localScale = Vector3.one * 0.3f;
        }

        /// <summary>The world direction the placed arrow points (undoes the camera-yaw lean); for tests.</summary>
        public Vector3 ArrowWorldDirection()
        {
            var yaw = Quaternion.Euler(0, rig.cam.transform.eulerAngles.y, 0);
            return yaw * (Quaternion.Inverse(yaw * Tilt) * arrow.transform.rotation * Vector3.forward);
        }

        GameObject MakeArrow()
        {
            // A chevron-headed arrow, 1 unit long (+z), 0.12 thick: lit top, darker sides, dark bottom (vertex colours, our design).
            Vector2[] o = { new(0, 0.5f), new(0.38f, 0.02f), new(0.14f, 0.02f), new(0.14f, -0.5f), new(-0.14f, -0.5f), new(-0.14f, 0.02f), new(-0.38f, 0.02f) };
            const float h = 0.06f;
            var v = new List<Vector3>(); var c = new List<Color32>(); var t = new List<int>();
            var top = new Color32(255, 220, 40, 240); var bottom = new Color32(110, 80, 0, 240); var sideCol = new Color32(200, 140, 0, 240);
            void Cap(float y, Color32 col, bool up)
            {
                int b = v.Count;
                foreach (var p in o) { v.Add(new Vector3(p.x, y, p.y)); c.Add(col); }
                int[] tri = { 0, 1, 6, 2, 3, 4, 2, 4, 5 }; // head, then the shaft as two triangles
                for (int k = 0; k < tri.Length; k += 3)
                {
                    // Unity front faces wind clockwise seen from the front.
                    if (up) { t.Add(b + tri[k]); t.Add(b + tri[k + 1]); t.Add(b + tri[k + 2]); }
                    else { t.Add(b + tri[k]); t.Add(b + tri[k + 2]); t.Add(b + tri[k + 1]); }
                }
            }
            Cap(h, top, true); Cap(-h, bottom, false);
            for (int i = 0; i < o.Length; i++)
            {
                var a = o[i]; var b2 = o[(i + 1) % o.Length];
                int b = v.Count;
                v.Add(new Vector3(a.x, h, a.y)); v.Add(new Vector3(b2.x, h, b2.y)); v.Add(new Vector3(b2.x, -h, b2.y)); v.Add(new Vector3(a.x, -h, a.y));
                for (int k = 0; k < 4; k++) c.Add(sideCol);
                t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2);
            }
            var mesh = new Mesh { name = "Guidance arrow", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return NewObject("Guidance Arrow", mesh, true);
        }
    }
}
