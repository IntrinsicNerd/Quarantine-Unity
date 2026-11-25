using System;
using System.Collections.Generic;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Traffic AI and look, in metres / seconds. Values only, no game data. Speeds and densities are our design,
    /// tuned from docs/TRAFFIC.md "Recommendations" (the original's traffic AI is not recovered).</summary>
    [CreateAssetMenu(menuName = "Quarantine/Traffic Tuning", fileName = "TrafficTuning")]
    public sealed class TrafficTuning : ScriptableObject
    {
        public const string AssetPath = "Assets/Quarantine/Settings/TrafficTuning.asset";

        [Serializable]
        public struct PrefabSlot
        {
            [Tooltip("Vehicle type name (VehicleSprites.Types), e.g. CAB1SPR.")] public string type;
            [Tooltip("Optional 3D replacement. Its pivot is the ground point under the car centre, +Z forward.")] public GameObject prefab;
        }

        public float tickRate = 35f;
        public bool leftHand;

        [Header("Speed (m/s, m/s²)")]
        public Vector2 cruise = new Vector2(18, 25);
        public Vector2 slowCruise = new Vector2(8, 12);
        [Range(0, 1)] public float slowShare = 0.15f;
        public float turnSpeed = 8f;
        public float uTurnSpeed = 5f;
        public float accel = 4f;
        public float brake = 8f;
        [Tooltip("Hard limit used only when something appears closer than the normal braking distance.")]
        public float emergencyBrake = 25f;

        [Header("Following (Calm, BACKLOG Q4)")]
        [Tooltip("Bumper-to-bumper gap kept when stopped.")] public float minGap = 4f;
        [Tooltip("Extra gap per m/s of own speed (time headway).")] public float headway = 0.8f;
        public float sensorRange = 45f;
        [Tooltip("Lateral half-width of the sensor corridor.")] public float sensorHalfWidth = 2.2f;
        public float playerHalfWidth = 2.5f;
        [Tooltip("Junction cell reservations are requested this far before the cell.")] public float reserveDistance = 40f;

        [Header("Stuck / spawning")]
        public float stuckSpeed = 0.5f;
        public float stuckSeconds = 8f;
        [Tooltip("Never spawn closer than this to the camera or to another car.")] public float spawnClearance = 25f;
        [Tooltip("Strongly connected islands smaller than this many lane nodes get no cars.")] public int minIslandNodes = 40;
        [Tooltip("Spawn attempts per tick while below the target count.")] public int spawnsPerTick = 4;

        [Header("Look")]
        [Tooltip("Engine units per sprite pixel: CAB1SPR's side view (136 px) = the cab's 78-unit length (4.9 m).")]
        public float unitsPerPixel = 78f / 136f;
        [Tooltip("Sprite bottom above the lane's floor.")] public float hover = 0.25f;
        public Vector3 colliderSize = new Vector3(2f, 1.6f, 4.6f);
        [Tooltip("CAB1SPR share of the mix (the rest is uniform over the other ground types).")] [Range(0, 1)] public float cabShare = 0.3f;

        [Header("Blimps (BACKLOG Q7)")]
        public int blimps = 2;
        public Vector2 blimpSpeed = new Vector2(5, 8);
        public Vector2 blimpAltitude = new Vector2(40, 60);
        [Tooltip("BLIMSPR scale over the ground-vehicle scale (5 m at car scale is too small for an airship).")] public float blimpScale = 4f;

        [Header("References (no game data)")]
        public Shader vehicleShader;
        public Shader lineShader;
        public List<PrefabSlot> prefabs = new List<PrefabSlot>();
        [Tooltip("Hand overrides per district, edited with Quarantine > Tile Classifier.")]
        public List<TileClassification> classifications = new List<TileClassification>();

        public TileClassification Classification(string stem) => classifications.Find(c => c != null && c.stem == stem);
        public GameObject Prefab(string type) { foreach (var p in prefabs) if (p.type == type) return p.prefab; return null; }
    }
}
