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
        [Tooltip("Original AI profile (step 22): the original ran its AI once per rendered frame, so its frame-counted rules " +
                 "(spawn cadence, crossroads cooldown, acceleration) depend on the frame rate. The real rate is Unknown; 20 is a guess.")]
        public float originalFrameRate = 20f;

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

        [Header("Hostile drivers (Original aggression, step 15, our design)")]
        [Tooltip("Hostile cars chase the cab when it is this close.")] public float chaseRadius = 120f;
        [Tooltip("Cruise while chasing the cab (straights; turns and traffic still limit it).")] public float chaseSpeed = 32f;
        [Tooltip("Furthest a hostile car moves sideways off its lane centre (m).")] public float hostileMaxOffset = 3.5f;
        [Tooltip("Sideways speed when lining up / cutting in, and when lunging at a cab alongside (m/s).")] public Vector2 hostileSideSpeed = new Vector2(3, 8);
        [Tooltip("A hostile car this far ahead of the cab cuts into its path and slows down.")] public float cutInDistance = 25f;
        [Tooltip("After a hit the car backs off (normal following) this long.")] public Vector2 ramBackoff = new Vector2(1.5f, 4f);
        [Tooltip("Seconds between mine drops while the cab is behind within the chase radius.")] public Vector2 mineInterval = new Vector2(4, 12);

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

        [Header("Pedestrians (step 09, our design)")]
        public float walkSpeed = 1.4f;
        [Tooltip("Speed spread around walkSpeed (±).")] public float walkSpeedSpread = 0.2f;
        public float fleeSpeed = 4f;
        [Tooltip("Peds flee when the cab is this close...")] public float fleeRadius = 15f;
        [Tooltip("...and moving faster than this (m/s).")] public float fleeCabSpeed = 10f;
        [Tooltip("Keep fleeing this long after the cab is no longer a threat.")] public float fleeLinger = 3f;
        [Tooltip("Metres walked per walk-frame change (2 frames per stride).")] public float strideLength = 0.8f;
        [Range(0, 1)] public float idleChance = 0.1f;
        public Vector2 idleSeconds = new Vector2(2, 6);
        [Tooltip("Share of peds that stand at the kerb waving at cabs for a while.")] [Range(0, 1)] public float hailShare = 0.06f;
        public Vector2 hailSeconds = new Vector2(15, 40);
        [Tooltip("Chance to take a crosswalk when one is offered at a node.")] [Range(0, 1)] public float crossChance = 0.35f;
        [Tooltip("A ped waits at the kerb while any car is this close to the crosswalk.")] public float crossClearance = 30f;
        [Tooltip("Cars brake for peds inside this lateral half-width of their sensor corridor.")] public float pedSensorHalfWidth = 1.6f;
        [Tooltip("Gap a car keeps to a ped in front.")] public float pedGap = 2.5f;
        [Tooltip("Size on top of the vehicle pixel scale. 1 = the same 78/136 units per pixel as cars, which makes a walk " +
                 "frame (57 px incl. shadow) 2.0 m tall; 0.85 gives about 1.75 m.")] public float pedScale = 0.85f;
        [Tooltip("Walkway components smaller than this many nodes get no peds.")] public int minWalkIsland = 40;
        public float pedSpawnClearance = 30f;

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
