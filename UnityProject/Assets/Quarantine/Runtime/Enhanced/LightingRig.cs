using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Quarantine
{
    /// <summary>
    /// Step 10b lighting, materials and atmosphere lane, driven by <see cref="GameSettings.Applied"/>. Enhanced: a sun/moon directional
    /// light per time of day (cascaded shadows, distance set in Settings/URP.asset), ambient and sky colour, the derived material maps
    /// (<see cref="MaterialsFx"/>), street lights at lamp placements (Settings/Resources/LampFixtures.json) budgeted to the nearest
    /// <see cref="maxStreetLights"/>, cab and AI-car headlights, height fog and rain. Original: everything here is off and the shader
    /// globals are zeroed; the rig object is never created unless Enhanced is applied at least once.
    /// </summary>
    public sealed class LightingRig : MonoBehaviour
    {
        [Tooltip("Street lights alive around the camera (Forward+ handles hundreds; this caps the CPU and cluster cost).")]
        public int maxStreetLights = 96;
        [Tooltip("Nearest street lights that cast shadows (point-light shadows cost 6 shadow-map slices each), 0-4.")]
        [Range(0, 4)] public int shadowedStreetLights;
        [Tooltip("AI cars nearest the camera that get headlights (no shadows).")]
        public int maxCarHeadlights = 16;
        public float streetLightRange = 24f, streetLightIntensity = 5f; // URP points fall off as 1/d²; 16 was far too bright in play (user review)
        public Color streetLightColor = new Color(1f, 0.78f, 0.5f);

        public static LightingRig Instance { get; private set; }

        public struct Preset
        {
            public Vector3 sunEuler; public Color sun; public float sunIntensity;
            public Color ambient, sky, fog;
            public float emissive, lamps, headlights;
        }

        /// <summary>Colours are gamma-space (the project is in Gamma colour space). Night is the default and the one the emissive maps are for.</summary>
        public static Preset PresetFor(TimeOfDay t)
        {
            switch (t)
            {
                case TimeOfDay.Day:
                    return new Preset { sunEuler = new Vector3(42, 140, 0), sun = new Color(1f, 0.96f, 0.88f), sunIntensity = 0.75f,
                        ambient = new Color(0.44f, 0.45f, 0.5f), sky = new Color(0.5f, 0.6f, 0.74f), fog = new Color(0.58f, 0.64f, 0.74f),
                        emissive = 0.2f, lamps = 0f, headlights = 0.3f };
                case TimeOfDay.Dusk:
                    return new Preset { sunEuler = new Vector3(9, 250, 0), sun = new Color(1f, 0.58f, 0.32f), sunIntensity = 0.85f,
                        ambient = new Color(0.3f, 0.24f, 0.33f), sky = new Color(0.45f, 0.25f, 0.3f), fog = new Color(0.46f, 0.28f, 0.3f),
                        emissive = 0.7f, lamps = 0.6f, headlights = 0.8f };
                default:
                    return new Preset { sunEuler = new Vector3(38, 200, 0), sun = new Color(0.55f, 0.62f, 0.85f), sunIntensity = 0.35f,
                        ambient = new Color(0.3f, 0.28f, 0.4f), sky = new Color(0.094f, 0.055f, 0.133f), fog = new Color(0.1f, 0.07f, 0.14f),
                        emissive = 1.2f, lamps = 1f, headlights = 1f };
            }
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() { GameSettings.Applied -= OnApplied; GameSettings.Applied += OnApplied; }

        static void OnApplied(GameSettings s, Camera cam)
        {
            if (!s.IsEnhanced && Instance == null) { Globals(null, default); return; }
            Ensure().Apply(s, cam);
        }

        public static LightingRig Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Enhanced Lighting") { hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave };
            Instance = go.AddComponent<LightingRig>();
            return Instance;
        }

        GameSettings settings;
        Camera cam;
        Light sun;
        Color? originalBackground;
        Camera backgroundCam;
        DistrictRoot lampsFor;
        readonly List<Vector3> lampPositions = new List<Vector3>();
        readonly List<Light> lampPool = new List<Light>();
        readonly List<Light> carPool = new List<Light>();
        Light cabLight;
        ParticleSystem rain;
        float nextLampSort;
        float[] lampDist = Array.Empty<float>();
        int[] lampOrder = Array.Empty<int>();
        readonly List<MeshRenderer> shadowRenderers = new List<MeshRenderer>();
        bool castersOn;

        public int ActiveStreetLights { get; private set; }
        public int LampPlacements => lampPositions.Count;
        bool On => settings != null && settings.IsEnhanced;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            RestoreBackground();
            SetCasters(false);
            Globals(null, default);
        }

        public void Apply(GameSettings s, Camera camera)
        {
            settings = s;
            if (camera != null) cam = camera;
            var e = s.enhanced;
            var p = PresetFor(e.timeOfDay);
            if (!On)
            {
                if (sun != null) sun.enabled = false;
                SetPool(lampPool, 0); SetPool(carPool, 0);
                if (cabLight != null) cabLight.enabled = false;
                if (rain != null) rain.gameObject.SetActive(false);
                SetCasters(false);
                RestoreBackground();
                Globals(null, default);
                return;
            }

            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(transform, false);
                sun.type = LightType.Directional;
            }
            sun.enabled = true;
            sun.transform.rotation = Quaternion.Euler(p.sunEuler);
            sun.color = p.sun;
            sun.intensity = p.sunIntensity;
            sun.shadows = e.shadows ? LightShadows.Soft : LightShadows.None;
            sun.shadowStrength = e.timeOfDay == TimeOfDay.Night ? 0.6f : 0.85f;
            RenderSettings.sun = sun;
            SetCasters(e.shadows);

            if (cam != null)
            {
                if (backgroundCam != cam) { RestoreBackground(); backgroundCam = cam; originalBackground = cam.backgroundColor; }
                cam.backgroundColor = e.fog ? p.fog : p.sky;
            }
            if (e.emissive || e.normalStrength > 0) MaterialsFx.Ensure();
            Globals(s, p);
            CollectLamps();
            SetupRain(e.rain);
            Tick(cam);
        }

        /// <summary>Shader globals read by EnhancedLighting.hlsl; zeroed in Original (the Original variants never read them anyway).</summary>
        static void Globals(GameSettings s, Preset p)
        {
            var e = s?.enhanced;
            Shader.SetGlobalVector("_QAmbient", e != null ? (Vector4)p.ambient : Vector4.zero);
            Shader.SetGlobalVector("_QMaterial", e == null ? Vector4.zero : new Vector4(
                e.emissive ? p.emissive : 0, Mathf.Max(0, e.normalStrength), e.roughness ? 0.15f : 0, e.roughness ? 0.5f : 0));
            Shader.SetGlobalVector("_QWet", new Vector4(e != null && e.rain ? 1 : 0, 0, 0, 0));
            Shader.SetGlobalVector("_QEnhFogColor", e != null ? (Vector4)p.fog : Vector4.zero);
            Shader.SetGlobalVector("_QEnhFogParams", e != null && e.fog ? new Vector4(Mathf.Max(0, e.fogDensity), 0.03f, StreetY(), 1) : Vector4.zero);
        }

        /// <summary>Base height of the height fog: the lowest district surface (the street level in all districts but the tunnels).</summary>
        static float StreetY()
        {
            float y = float.MaxValue;
            foreach (var c in UnityEngine.Object.FindObjectsByType<ChunkInfo>())
                if (c.surfaces != null) y = Mathf.Min(y, c.surfaces.GetComponent<MeshRenderer>().bounds.min.y);
            return y == float.MaxValue ? 0 : y;
        }

        void RestoreBackground()
        {
            if (backgroundCam != null && originalBackground.HasValue) backgroundCam.backgroundColor = originalBackground.Value;
            backgroundCam = null; originalBackground = null;
        }

        /// <summary>District surfaces and billboards cast and receive only with Enhanced shadows (the importer leaves both off).</summary>
        void SetCasters(bool on)
        {
            if (on == castersOn && (!on || shadowRenderers.Count > 0 && shadowRenderers[0] != null)) return;
            shadowRenderers.Clear();
            foreach (var root in UnityEngine.Object.FindObjectsByType<DistrictRoot>())
                shadowRenderers.AddRange(root.GetComponentsInChildren<MeshRenderer>(true));
            foreach (var r in shadowRenderers)
            {
                r.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = on;
            }
            castersOn = on;
        }

        // ---------- Street lights ----------
        [Serializable] sealed class Lamp { public string district = ""; public int bank, image; }
        [Serializable] sealed class LampConfig { public Lamp[] lamps = Array.Empty<Lamp>(); }

        /// <summary>Lamp placements of the loaded district: billboard faces whose bank:image is listed for it. The light sits 12% of the
        /// sprite height below its top (the lamp head).</summary>
        void CollectLamps()
        {
            var root = UnityEngine.Object.FindAnyObjectByType<DistrictRoot>();
            if (root == lampsFor) return;
            lampsFor = root;
            lampPositions.Clear();
            if (root == null) return;
            var ta = Resources.Load<TextAsset>("LampFixtures");
            var ids = new HashSet<(int, int)>();
            if (ta != null)
                foreach (var l in JsonUtility.FromJson<LampConfig>(ta.text).lamps)
                    if (l.district == root.stem) ids.Add((l.bank, l.image));
            if (ids.Count == 0) return;
            foreach (var c in root.GetComponentsInChildren<ChunkInfo>(true))
            {
                if (c.billboards == null || c.billboardFaces.Length == 0) continue;
                var mesh = c.billboards.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                var idx = mesh.GetIndices(0);
                var v = mesh.vertices;
                var t = c.billboards.transform;
                foreach (var f in c.billboardFaces)
                {
                    if (!ids.Contains((f.bank, f.image))) continue;
                    // AddBillboard: triangle (top, bottom-right, bottom-left), so index 0 is the top centre and 1 the bottom centre.
                    Vector3 top = t.TransformPoint(v[idx[f.firstTriangle * 3]]), bottom = t.TransformPoint(v[idx[f.firstTriangle * 3 + 1]]);
                    lampPositions.Add(top + (bottom - top) * 0.12f);
                }
            }
            lampDist = new float[lampPositions.Count];
            lampOrder = new int[lampPositions.Count];
            nextLampSort = 0;
        }

        static void SetPool(List<Light> pool, int active)
        {
            for (int i = 0; i < pool.Count; i++) if (pool[i] != null) pool[i].enabled = i < active;
        }

        Light NewLight(string name, LightType type)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.type = type;
            l.shadows = LightShadows.None;
            return l;
        }

        void LateUpdate()
        {
            if (On && Time.timeScale > 0) Tick(cam != null ? cam : Camera.main); // paused: lights stay put
        }

        /// <summary>Per-frame placement: nearest street lights (re-sorted 4×/s), headlights, rain. Public for batch renders.</summary>
        public void Tick(Camera camera, bool forceSort = false)
        {
            if (!On || camera == null) return;
            var e = settings.enhanced;
            var p = PresetFor(e.timeOfDay);
            Vector3 eye = camera.transform.position;

            // Street lights
            int want = e.streetLights && p.lamps > 0 ? Mathf.Min(maxStreetLights, lampPositions.Count) : 0;
            if (want > 0 && (forceSort || Time.unscaledTime >= nextLampSort || !Application.isPlaying))
            {
                nextLampSort = Time.unscaledTime + 0.25f;
                for (int i = 0; i < lampPositions.Count; i++) { lampDist[i] = (lampPositions[i] - eye).sqrMagnitude; lampOrder[i] = i; }
                Array.Sort(lampDist, lampOrder);
                while (lampPool.Count < want) lampPool.Add(NewLight("Street light " + lampPool.Count, LightType.Point));
                for (int i = 0; i < want; i++)
                {
                    var l = lampPool[i];
                    l.transform.position = lampPositions[lampOrder[i]];
                    l.color = streetLightColor;
                    l.intensity = streetLightIntensity * p.lamps;
                    l.range = streetLightRange;
                    l.shadows = i < shadowedStreetLights && e.shadows ? LightShadows.Hard : LightShadows.None;
                }
            }
            SetPool(lampPool, want);
            ActiveStreetLights = want;

            // Headlights: the cab (shadowed with Enhanced shadows) and the nearest AI cars (never shadowed).
            var rig = UnityEngine.Object.FindAnyObjectByType<PlayerRig>();
            bool heads = e.headlights && p.headlights > 0;
            if (heads && rig != null && rig.cab != null)
            {
                if (cabLight == null) cabLight = Headlight(NewLight("Cab headlight", LightType.Spot), 70f);
                cabLight.enabled = true;
                cabLight.transform.SetPositionAndRotation(rig.cab.transform.TransformPoint(new Vector3(0, -0.6f, 1.5f)),
                    rig.cab.transform.rotation * Quaternion.Euler(7, 0, 0));
                cabLight.intensity = 30f * p.headlights;
                cabLight.shadows = e.shadows ? LightShadows.Soft : LightShadows.None;
            }
            else if (cabLight != null) cabLight.enabled = false;

            int cars = 0;
            var traffic = heads ? UnityEngine.Object.FindAnyObjectByType<TrafficSystem>() : null;
            if (traffic != null && maxCarHeadlights > 0)
            {
                var near = new List<(float, TrafficSystem.Car)>();
                foreach (var c in traffic.cars)
                    if (c.active && c.go.activeInHierarchy) near.Add(((c.go.transform.position - eye).sqrMagnitude, c));
                near.Sort((a, b) => a.Item1.CompareTo(b.Item1));
                cars = Mathf.Min(maxCarHeadlights, near.Count);
                while (carPool.Count < cars) carPool.Add(Headlight(NewLight("Car headlight " + carPool.Count, LightType.Spot), 30f));
                for (int i = 0; i < cars; i++)
                {
                    var t = near[i].Item2.go.transform;
                    carPool[i].transform.SetPositionAndRotation(t.position + Vector3.up * 0.9f + t.forward * 2.2f, t.rotation * Quaternion.Euler(10, 0, 0));
                    carPool[i].intensity = 14f * p.headlights;
                }
            }
            SetPool(carPool, cars);

            if (rain != null && rain.gameObject.activeSelf) rain.transform.position = eye + Vector3.up * 18f;
        }

        static Light Headlight(Light l, float range)
        {
            l.spotAngle = 55f;
            l.innerSpotAngle = 30f;
            l.range = range;
            l.color = new Color(1f, 0.95f, 0.82f);
            return l;
        }

        // ---------- Rain ----------
        void SetupRain(bool on)
        {
            if (!on) { if (rain != null) rain.gameObject.SetActive(false); return; }
            if (rain == null)
            {
                var go = new GameObject("Rain");
                go.transform.SetParent(transform, false);
                rain = go.AddComponent<ParticleSystem>();
                rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = rain.main;
                main.loop = true; main.playOnAwake = true;
                main.startLifetime = 1.2f; main.startSpeed = 0f; main.startSize = 0.018f;
                main.startColor = new Color(0.62f, 0.68f, 0.8f, 0.28f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 6000;
                main.gravityModifier = 0;
                var em = rain.emission; em.rateOverTime = 4500;
                var shape = rain.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(70, 1, 70);
                var vel = rain.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-1.5f); vel.y = new ParticleSystem.MinMaxCurve(-28f); vel.z = new ParticleSystem.MinMaxCurve(0.5f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.025f; r.lengthScale = 1f;
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                // shortcut: the URP particle shader is found by name, so a player build needs it in Always Included Shaders (or a
                // referencing material); upgrade to a serialized material reference if rain ships in builds.
                var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                var m = new Material(sh) { hideFlags = HideFlags.DontSave, name = "Rain" };
                if (m.HasProperty("_Surface")) { m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0); }
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetColor("_BaseColor", Color.white);
                r.sharedMaterial = m;
            }
            rain.gameObject.SetActive(true);
            if (cam != null) rain.transform.position = cam.transform.position + Vector3.up * 18f;
            if (!rain.isPlaying) rain.Play();
        }

        /// <summary>Batch renders run outside play mode: advance the rain so a still frame has drops in it.</summary>
        public void PrewarmRain(float seconds)
        {
            if (rain != null && rain.gameObject.activeSelf) rain.Simulate(seconds, true, true);
        }
    }
}
