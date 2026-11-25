using UnityEngine;

namespace Quarantine
{
    /// <summary>Doom-style multi-view sprite: picks the frame from the angle between this transform's forward (+Z) and the
    /// direction to the camera (VehicleSprites.Pick). The quad turns to the camera around the vertical axis in
    /// Quarantine/Vehicle; the pivot is the sprite's bottom centre. Textures go in through a MaterialPropertyBlock, so nothing
    /// derived from game data is ever serialized. Reusable for pedestrians (step 09).</summary>
    [RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
    public sealed class DirectionalBillboard : MonoBehaviour
    {
        static readonly int ArrId = Shader.PropertyToID("_MainArr"), LayerId = Shader.PropertyToID("_Layer"),
            FlipId = Shader.PropertyToID("_Flip"), SizeId = Shader.PropertyToID("_Size");
        static Mesh quad;

        public SpriteBank Bank { get; private set; }
        public int Colour { get; private set; }
        public int Frame { get; private set; } = -1;
        public bool Flipped { get; private set; }
        [Tooltip("Size multiplier on top of the bank's pixel scale.")] public float scale = 1;
        /// <summary>Added to the view frame (pedestrian walk phase: 8 views per phase).</summary>
        [System.NonSerialized] public int frameOffset;
        /// <summary>When 0 or more, this frame is shown from every angle (front-only poses such as waving).</summary>
        [System.NonSerialized] public int fixedFrame = -1;

        MeshRenderer mr;
        MaterialPropertyBlock block;
        int shownLayer = -1; bool shownFlip;

        /// <summary>Bottom-centred unit quad (x −0.5..0.5, y 0..1); the shader scales it by _Size. Generous bounds for culling.</summary>
        public static Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "BillboardQuad", hideFlags = HideFlags.DontSave };
                quad.SetVertices(new[] { new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(0.5f, 1, 0), new Vector3(-0.5f, 1, 0) });
                quad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                quad.bounds = new Bounds(new Vector3(0, 10, 0), new Vector3(60, 40, 60)); // the shader can grow it up to blimp size
                return quad;
            }
        }

        public void Init(SpriteBank bank, int colour, Material material)
        {
            mr = GetComponent<MeshRenderer>();
            GetComponent<MeshFilter>().sharedMesh = Quad;
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            Bank = bank; Colour = Mathf.Clamp(colour, 0, bank.Colours - 1);
            block ??= new MaterialPropertyBlock();
            block.SetTexture(ArrId, bank.Texture);
            block.SetVector(SizeId, bank.Size * scale);
            shownLayer = -1;
        }

        /// <summary>Picks and shows the frame for a camera at <paramref name="cameraPos"/>.</summary>
        public void Face(Vector3 cameraPos)
        {
            if (Bank == null) return;
            var to = cameraPos - transform.position;
            var f = transform.forward;
            // Unity yaw is clockwise seen from above (0 = +Z, 90 = +X), so this is the clockwise angle from the nose to the camera.
            float rel = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            int frame; bool flip = false;
            if (fixedFrame >= 0) frame = fixedFrame;
            else if (Bank.EightWay) frame = PedSprites.View(rel) + frameOffset;
            else VehicleSprites.Pick(rel, Bank.SideFrames, out frame, out flip);
            Frame = frame; Flipped = flip;
            int layer = Colour * Bank.Frames + frame;
            if (layer == shownLayer && flip == shownFlip) return;
            shownLayer = layer; shownFlip = flip;
            block.SetFloat(LayerId, layer);
            block.SetFloat(FlipId, flip ? 1 : 0);
            mr.SetPropertyBlock(block);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) Face(cam.transform.position);
        }
    }
}
