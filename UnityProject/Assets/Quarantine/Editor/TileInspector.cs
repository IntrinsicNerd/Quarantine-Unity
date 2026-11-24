using System.Collections.Generic;
using Quarantine.Formats;
using UnityEditor;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>Quarantine ▸ Tile Inspector: click a surface in the Scene view to see where it came from. Works on combined chunks
    /// and debug tiles alike (both carry ChunkInfo). Picking is a CPU ray test against the render meshes, so it needs no colliders
    /// and also finds non-solid walls and billboards (rebuilt with the Scene camera's right vector, as the shader does).</summary>
    public sealed class TileInspector : EditorWindow
    {
        bool pick = true, showChunks, showColliders;
        ChunkInfo hitChunk;
        ChunkInfo.FaceRef hitFace;
        bool hitBillboard, hasHit;
        Vector3 hitPoint;
        Texture2D preview;
        Vector2 scroll;
        Material lineMat;
        readonly Dictionary<Mesh, (Vector3[] V, int[] T, List<Vector4> Uv1)> cache = new Dictionary<Mesh, (Vector3[], int[], List<Vector4>)>();

        [MenuItem("Quarantine/Tile Inspector", priority = 10)]
        static void Open() => GetWindow<TileInspector>("Tile Inspector");

        void OnEnable() { SceneView.duringSceneGui += OnScene; }
        void OnDisable() { SceneView.duringSceneGui -= OnScene; if (preview != null) DestroyImmediate(preview); if (lineMat != null) DestroyImmediate(lineMat); }

        void OnGUI()
        {
            pick = EditorGUILayout.ToggleLeft("Pick surfaces with left click in the Scene view", pick);
            EditorGUI.BeginChangeCheck();
            showChunks = EditorGUILayout.ToggleLeft("Show chunk boundaries", showChunks);
            showColliders = EditorGUILayout.ToggleLeft("Show colliders (wireframe; boxes within 300 m)", showColliders);
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            EditorGUILayout.Space();
            if (!hasHit || hitChunk == null) { EditorGUILayout.HelpBox("Click a surface in the Scene view.", MessageType.Info); return; }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            var f = hitFace;
            var root = hitChunk.GetComponentInParent<DistrictRoot>();
            EditorGUILayout.LabelField(hitChunk.name, EditorStyles.boldLabel);
            Row("Point (m)", hitPoint.ToString("F2"));
            Row("Tile", $"({f.cellX}, {f.cellY})");
            if (root != null && root.mapWords != null && f.cellX < root.width && f.cellY < root.height)
            {
                var cell = new MapCell((ushort)root.Word(f.cellX, f.cellY));
                Row("District", $"{root.stem} (index {root.districtIndex})");
                Row("MAP word", $"0x{cell.Raw:X4}");
                Row("BlockId", $"{cell.BlockId}  (slot {f.slot})");
                Row("Variant / Marker", $"{cell.Variant} / {cell.Marker}{(cell.Latch ? "  latch" : "")}");
                Row("Slot n0..n3", $"{root.SlotCount(f.slot, 0)} floors, {root.SlotCount(f.slot, 1)} walls, {root.SlotCount(f.slot, 2)} materials, {root.SlotCount(f.slot, 3)} placements");
            }
            Row("Face", $"{(FaceKind)f.kind} #{f.record}");
            string bankFile = root != null && f.bank >= 0 && f.bank < Textures.Districts[root.districtIndex].Banks.Length ? Textures.Districts[root.districtIndex].Banks[f.bank] : "";
            Row("Material", (FaceKind)f.kind == FaceKind.Floor ? $"floor atlas tile {f.image}" : $"bank {f.bank}:{f.image}  {bankFile}");
            Row("Texture layer", $"{f.layer} ({(hitBillboard ? "billboard" : "surface")} array)");
            var flags = new List<string>();
            if ((f.flags & ChunkInfo.FlagTransparent) != 0) flags.Add("transparent");
            if ((f.flags & ChunkInfo.FlagDoubleSided) != 0) flags.Add("double-sided");
            if ((f.flags & ChunkInfo.FlagBackFace) != 0) flags.Add("back face");
            if ((f.flags & ChunkInfo.FlagUnresolved) != 0) flags.Add("UNRESOLVED");
            if ((f.flags & ChunkInfo.FlagAnimated) != 0) flags.Add("animated (base frame shown)");
            if ((f.flags & ChunkInfo.FlagCeiling) != 0) flags.Add("ceiling");
            Row("Flags", flags.Count == 0 ? "-" : string.Join(", ", flags));
            if (f.contactClass >= 0) Row("OBJ contact class", f.contactClass.ToString());
            if (preview != null)
            {
                var r = GUILayoutUtility.GetRect(256, 256, GUILayout.ExpandWidth(false));
                EditorGUI.DrawTextureTransparent(r, preview, ScaleMode.ScaleToFit);
            }
            if (GUILayout.Button("Select object")) Selection.activeObject = hitChunk.gameObject;
            EditorGUILayout.EndScrollView();
        }

        static void Row(string k, string v) => EditorGUILayout.LabelField(k, v);

        void OnScene(SceneView sv)
        {
            var e = Event.current;
            if (pick && e.type == EventType.Layout) HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if (pick && e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                if (Pick(HandleUtility.GUIPointToWorldRay(e.mousePosition), sv.camera)) { e.Use(); Repaint(); }
            }
            if (e.type != EventType.Repaint) return;

            if (showChunks)
            {
                Handles.color = new Color(1, 1, 0, 0.6f);
                foreach (var c in FindObjectsByType<ChunkInfo>(FindObjectsSortMode.None))
                    if (c.surfaces != null && c.surfaces.TryGetComponent(out Renderer r)) Handles.DrawWireCube(r.bounds.center, r.bounds.size);
            }
            if (showColliders) DrawColliders(sv.camera);
            if (hasHit && hitChunk != null) DrawHit(sv.camera);
        }

        bool Pick(Ray ray, Camera cam)
        {
            float best = float.MaxValue;
            bool found = false;
            Vector3 right = cam.transform.right; right.y = 0; right = right.sqrMagnitude > 1e-8f ? right.normalized : Vector3.right;
            foreach (var c in FindObjectsByType<ChunkInfo>(FindObjectsSortMode.None))
                for (int which = 0; which < 2; which++)
                {
                    var mf = which == 0 ? c.surfaces : c.billboards;
                    if (mf == null || mf.sharedMesh == null || !mf.TryGetComponent(out Renderer r) || !r.bounds.IntersectRay(ray, out float near) || near > best) continue;
                    var (v, t, uv1) = Data(mf.sharedMesh);
                    var m = mf.transform.localToWorldMatrix;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = P(m, v, uv1, t[i], which, right), b = P(m, v, uv1, t[i + 1], which, right), d = P(m, v, uv1, t[i + 2], which, right);
                        if (Intersect(ray, a, b, d, which == 1, out float dist) && dist < best)
                        {
                            var faces = which == 0 ? c.surfaceFaces : c.billboardFaces;
                            int fi = ChunkInfo.Find(faces, i / 3);
                            if (fi < 0) continue;
                            best = dist; found = true;
                            hitChunk = c; hitFace = faces[fi]; hitBillboard = which == 1; hitPoint = ray.GetPoint(dist);
                        }
                    }
                }
            if (!found) return false;
            hasHit = true;
            UpdatePreview();
            return true;
        }

        static Vector3 P(Matrix4x4 m, Vector3[] v, List<Vector4> uv1, int i, int which, Vector3 right) =>
            m.MultiplyPoint3x4(v[i]) + (which == 1 ? right * uv1[i].w : Vector3.zero);

        (Vector3[] V, int[] T, List<Vector4> Uv1) Data(Mesh mesh)
        {
            if (cache.TryGetValue(mesh, out var d)) return d;
            var uv1 = new List<Vector4>();
            mesh.GetUVs(1, uv1);
            return cache[mesh] = (mesh.vertices, mesh.triangles, uv1);
        }

        /// <summary>Möller–Trumbore. Unity front faces are clockwise, so cross(b−a, c−a) points at the viewer.</summary>
        static bool Intersect(Ray ray, Vector3 a, Vector3 b, Vector3 c, bool twoSided, out float t)
        {
            t = 0;
            Vector3 e1 = b - a, e2 = c - a;
            if (!twoSided && Vector3.Dot(Vector3.Cross(e1, e2), ray.direction) >= 0) return false;
            var p = Vector3.Cross(ray.direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-10f) return false;
            float inv = 1 / det;
            var s = ray.origin - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0 || u > 1) return false;
            var q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(ray.direction, q) * inv;
            if (w < 0 || u + w > 1) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0;
        }

        void UpdatePreview()
        {
            if (preview != null) DestroyImmediate(preview);
            preview = null;
            var mf = hitBillboard ? hitChunk.billboards : hitChunk.surfaces;
            if (mf == null || !mf.TryGetComponent(out Renderer r) || r.sharedMaterial == null) return;
            if (!(r.sharedMaterial.GetTexture("_MainArr") is Texture2DArray arr) || !arr.isReadable || hitFace.layer >= arr.depth) return;
            preview = new Texture2D(arr.width, arr.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            preview.SetPixels32(arr.GetPixels32(hitFace.layer, 0));
            preview.Apply();
        }

        void DrawHit(Camera cam)
        {
            var mf = hitBillboard ? hitChunk.billboards : hitChunk.surfaces;
            if (mf == null || mf.sharedMesh == null) return;
            var faces = hitBillboard ? hitChunk.billboardFaces : hitChunk.surfaceFaces;
            int fi = System.Array.FindIndex(faces, x => x.firstTriangle == hitFace.firstTriangle);
            if (fi < 0) return;
            var (v, t, uv1) = Data(mf.sharedMesh);
            int end = fi + 1 < faces.Length ? faces[fi + 1].firstTriangle : t.Length / 3;
            Vector3 right = cam.transform.right; right.y = 0; right = right.sqrMagnitude > 1e-8f ? right.normalized : Vector3.right;
            var m = mf.transform.localToWorldMatrix;
            Handles.color = new Color(0, 1, 1, 0.35f);
            for (int tri = hitFace.firstTriangle; tri < end; tri++)
            {
                var pts = new[] { P(m, v, uv1, t[tri * 3], hitBillboard ? 1 : 0, right), P(m, v, uv1, t[tri * 3 + 1], hitBillboard ? 1 : 0, right), P(m, v, uv1, t[tri * 3 + 2], hitBillboard ? 1 : 0, right) };
                Handles.DrawAAConvexPolygon(pts);
                Handles.color = Color.cyan;
                Handles.DrawPolyLine(pts[0], pts[1], pts[2], pts[0]);
                Handles.color = new Color(0, 1, 1, 0.35f);
            }
        }

        void DrawColliders(Camera cam)
        {
            if (lineMat == null)
            {
                lineMat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                lineMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            }
            lineMat.SetColor("_Color", new Color(0.2f, 1f, 0.3f, 0.8f));
            lineMat.SetPass(0);
            GL.wireframe = true;
            foreach (var mc in FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
                if (mc.sharedMesh != null) Graphics.DrawMeshNow(mc.sharedMesh, mc.transform.localToWorldMatrix);
            GL.wireframe = false;
            Handles.color = new Color(1f, 0.5f, 0.1f, 0.9f);
            var camPos = cam.transform.position;
            foreach (var bc in FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
            {
                var c = bc.transform.TransformPoint(bc.center);
                if ((c - camPos).sqrMagnitude < 300 * 300) Handles.DrawWireCube(c, bc.size);
            }
        }
    }
}
