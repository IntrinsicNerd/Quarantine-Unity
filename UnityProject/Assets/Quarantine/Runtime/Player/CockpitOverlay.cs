using Quarantine.Formats;
using UnityEngine;
using UnityEngine.Rendering;

namespace Quarantine
{
    /// <summary>
    /// The original dashboard (CAB.IMG, a 320×200 IMAGEX shown at 4:3) drawn over the player camera. The texture is built at
    /// runtime from the game files, never stored. The windscreen is palette index <see cref="WindowIndex"/>, made transparent.
    /// A full-screen quad that the camera itself draws (Queue Overlay, ZTest Always), so screenshots and Camera.Render() include it.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CockpitOverlay : MonoBehaviour
    {
        public const string DashFile = "CAB.IMG";
        /// <summary>The windscreen of CAB.IMG: index 0, rgb(168,100,204) flat purple, 30107 of 64000 px, and the centre pixel
        /// (CockpitRenderBatch histogram; checked by eye against the reference screenshot).</summary>
        public const int WindowIndex = 0;
        /// <summary>DOS 320×200 on a 4:3 monitor.</summary>
        public const float DisplayAspect = 4f / 3f;

        public Shader shader;
        public bool stretch;
        public Color fill = Color.black;

        public Texture2D Texture { get; private set; }
        Material material;
        GameObject quad;

        public bool Loaded => Texture != null;

        /// <summary>Builds the dash texture from the game data. Returns false (with a warning) if the file is missing.</summary>
        public bool Load(GameData g)
        {
            if (!g.Has(DashFile)) { Debug.LogWarning($"Quarantine: {DashFile} not found in {g.Root}; cockpit overlay disabled."); return false; }
            Texture = BuildTexture(g.GetImg(DashFile), WindowIndex);
            EnsureQuad();
            material.mainTexture = Texture;
            return true;
        }

        public static Texture2D BuildTexture(ImgFile img, int windowIndex)
        {
            int w = img.Width, h = img.Height;
            var rgb = img.Palette.ToRgba32(index0Transparent: false);
            var px = new Color32[w * h];
            for (int y = 0; y < img.ImageHeight; y++)
                for (int x = 0; x < img.ImageWidth; x++)
                {
                    int sx = x + img.Left, sy = y + img.Top;
                    if (sx >= w || sy >= h) continue;
                    int i = img.Indices[y * img.ImageWidth + x], s = i * 4;
                    px[(h - 1 - sy) * w + sx] = new Color32(rgb[s], rgb[s + 1], rgb[s + 2], (byte)(i == windowIndex ? 0 : 255));
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "CAB.IMG (runtime)", hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        void EnsureQuad()
        {
            if (quad != null) return;
            material = new Material(shader != null ? shader : Shader.Find("Quarantine/CockpitOverlay")) { hideFlags = HideFlags.DontSave };
            var mesh = new Mesh { name = "Cockpit quad", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(new[] { new Vector3(-1, -1, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0), new Vector3(1, -1, 0) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2);
            quad = new GameObject("Cockpit Overlay") { hideFlags = HideFlags.DontSave };
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = Vector3.forward * 1f; // only for culling: the shader ignores the transform
            quad.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = quad.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Half-width of the dash in NDC for a screen of this aspect.</summary>
        public float BoxHalfWidth(float screenAspect) => stretch ? 1f : Mathf.Min(1f, DisplayAspect / screenAspect);

        public void SetVisible(bool on) { if (quad != null) quad.SetActive(on && Loaded); }

        void LateUpdate() => UpdateBox(GetComponent<Camera>().aspect);

        public void UpdateBox(float aspect)
        {
            if (material == null) return;
            material.SetVector("_Box", new Vector4(BoxHalfWidth(aspect), 1, 0, 0));
            material.SetColor("_Fill", fill);
        }

        void OnDestroy()
        {
            if (quad != null) { Destroy(quad.GetComponent<MeshFilter>().sharedMesh); Destroy(quad); }
            if (material != null) Destroy(material);
            if (Texture != null) Destroy(Texture);
        }
    }
}
