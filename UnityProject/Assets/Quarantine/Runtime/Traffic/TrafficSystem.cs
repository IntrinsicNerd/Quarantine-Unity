using System;
using System.Collections.Generic;
using System.Linq;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;
using Random = System.Random;

namespace Quarantine
{
    /// <summary>
    /// Ambient traffic on the COLLDAT lane graph (Formats LaneGraph, docs/TRAFFIC.md). Our own AI, "Calm" (BACKLOG Q4):
    /// cars follow lanes on a fixed tick, slow into turns, keep a gap to whatever is ahead (path look-ahead plus a straight
    /// corridor sensor that also sees the player's cab), reserve junction cells edge-by-edge so crossing paths never share a
    /// junction, pick random turns, and respawn elsewhere after being stuck. Cars are kinematic (no physics bodies driving
    /// them) but carry box colliders the hovercab's sweeps hit. Everything is pooled; Tick allocates nothing.
    /// Islands: only strongly connected components with at least <see cref="TrafficTuning.minIslandNodes"/> nodes get cars,
    /// uniformly per lane edge (so each island gets cars in proportion to its size), and turns never leave the island.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed partial class TrafficSystem : MonoBehaviour
    {
        public TrafficTuning tuning;
        public PlayerRig rig;
        [Tooltip("Draw lanes (arrows) and nodes (crosses). Ctrl+F4 with the debug HUD open.")] public bool showLanes;
        [Tooltip("Pedestrians; added and initialised by Init when missing. Ticked from Tick, before the cars.")] public PedestrianSystem peds;

        // ---------- Stats (debug HUD, tests) ----------
        public int LiveCars { get; private set; }
        public int TargetCars { get; private set; }
        public int StuckRespawns { get; private set; }
        public int KnockClamps { get; private set; }
        public float AverageSpeed { get; private set; }
        /// <summary>Stuck respawns by cause: none/turn, junction wait, car ahead, player, pedestrian.</summary>
        public readonly int[] StuckBy = new int[5];
        /// <summary>Debug: stuck respawns per (cell index of the car's next edge or its own, cause), for the soak's report.</summary>
        public int LastStuckCell { get; private set; } = -1;
        public int MapWidth => map != null ? map.Width : 1;
        public readonly Dictionary<(int cell, int cause), int> StuckAt = new Dictionary<(int, int), int>();
        public bool Ready => graph != null;
        public string Status { get; private set; } = "not initialised";
        public int NodeCount => nodePos?.Length ?? 0;
        public int EligibleEdgeCount => eligible?.Length ?? 0;

        public sealed class Car
        {
            public GameObject go;
            public DirectionalBillboard billboard;
            public int type;
            public bool active;
            public int edge, next, next2;
            public float s, speed, cruise, stuck;
            public bool rerouted;
            public int block;        // what limited the speed last tick: 0 none/turn, 1 junction wait, 2 car ahead, 3 player, 4 ped
            public bool holdNext;      // reserved the junction edge `next`
            public int holdCur = -1;   // junction edge this car is on (or just left) and still holds
            public float holdRelease;  // s on the current edge at which holdCur is released (when it is the previous edge)
            public int holdPrev = -1;
            public Vector3 pos, fwd, prevPos, prevFwd;
            /// <summary>Sideways knock off the lane (m) and its velocity (m/s); recovers to 0 (step 13, our design).</summary>
            public Vector3 knock, knockVel;
            public float bumpCooldown;
            /// <summary>Step 15 (Original aggression, our design): chases, rams and cuts in on the cab, drops mines.</summary>
            public bool hostile;
            /// <summary>Hostile sideways offset from the lane (m, + = right of fwd) and its rate; 0 for calm cars.</summary>
            public float side, sideVel;
            public float backoff, mineTimer;
            /// <summary>Step 22: this car's acceleration and hard-brake rate (m/s²); ENEMY.ENC per kind in the Original profile.</summary>
            public float accel, decel;
            /// <summary>Original profile: the crossroads cell this car last decided about, and whether it is braking to a stop there.</summary>
            public int stopCell = -1;
            public bool stopping;
            /// <summary>Roadmap B1, Original profile: ENEMY.ENC kind (-1 = none, Calm), its weapons and attack mode, the time
            /// to the next shot, and a running burst (volley forward / bomb trail backward).</summary>
            public int kind = -1;
            public OriginalAi.FrontGun front;
            public OriginalAi.RearWeapon rear;
            public OriginalAi.Attack attack;
            public float fireCool, burstTimer;
            public int burstLeft, burstDir, burstStep;
            /// <summary>Roadmap B2: a map-marker car (34 parked, 35 stopped) that never drives, and its MAP cell (-1 = none).</summary>
            public bool parked;
            /// <summary>A marker flyer (38/48): hovers at its altitude; spinner state 0 idle, 1 tracking, 2 lined up.</summary>
            public bool flyer;
            public int flyState;
            public float flyCool;
            public int markerCell = -1;
            /// <summary>Step 18: hit points left (TrafficWeapons.cs). fireCool/burstTimer/burstLeft above are shared by step 18's
            /// hostile fire and the B1 decoded weapons.</summary>
            public float hp;
            /// <summary>Step 27: a special job's target: persistent (only weapons remove it, as the original's +0x70 = 2), parked.</summary>
            public bool jobTarget;
            /// <summary>Attack mode 6's goal kind (0x46AE0): 0 a random cell in the box, 1 the destination, 2 the cab.</summary>
            public int jobGoal;
            /// <summary>The HOVER BOY job's rival (type 11, 0x13614): flies to goals instead of driving.</summary>
            public bool hoverboy; public Vector3 goal; public float goalTimer, bob;
            /// <summary>Step 22: the hostile roll (hostile while it is under the share in effect, so rising heat only adds
            /// hostiles), seconds left aggro'd from a decoded attack, clock of the last heat this car gave, the Gentle
            /// tailgate timer, and the Smart route (lane edges from the current one) with the index of the current edge.</summary>
            public double hostileRoll = 1;
            public float aggro, lastHeat = -10, tailgate;
            public readonly List<int> route = new List<int>();
            public int routeAt;
        }

        /// <summary>Step 22 reactive aggression (Settings ▸ Gameplay ▸ Aggression source).</summary>
        public readonly AggressionHeat Heat = new AggressionHeat();
        /// <summary>Cars stopped behind another car (queued) and stopped at a junction, this tick (tests, F3).</summary>
        public int Queued { get; private set; }
        public int JunctionWaits { get; private set; }
        float clock;
        Car chaseLeader;

        /// <summary>The car AI profile in effect (step 22), from GameSettings.carAi each tick.</summary>
        public CarAiProfile Profile { get; private set; } = CarAiProfile.Calm;

        /// <summary>A hostile car dropped a mine at this floor position (step 15). HazardSystem subscribes; only raised while
        /// GameSettings.EffectiveHazards is not Off.</summary>
        public static event Action<Vector3> MineDropped;
        public int MinesDropped { get; private set; }
        /// <summary>B1: shots started by Original cars (front, rear), and ticks a ram-and-mine or rival car went flat out.</summary>
        public int FrontShots { get; private set; }
        public int RearShots { get; private set; }
        public int FlatOutTicks { get; private set; }
        /// <summary>B2: marker actors spawned (parked cars, stopped cars, marker peds) and marker scans made.</summary>
        public int MarkerCarsSpawned { get; private set; }
        public int MarkerPedsSpawned { get; private set; }
        public int MarkerScans { get; private set; }
        /// <summary>Bombs and shells dropped by marker flyers.</summary>
        public int FlyerDrops { get; private set; }
        /// <summary>B2 marker-car spawns refused: car slots full, no lane edge in the cell, no sprite bank.</summary>
        public readonly int[] MarkerCarFails = new int[3];
        public int HostileHits { get; private set; }

        // Step 13 impacts, OUR DESIGN: equal masses, half the closing speed goes into each body; the along-lane part changes the
        // car's lane speed, the rest knocks it sideways, which friction stops and the car then steers back to its lane.
        const float KnockTransfer = 0.5f, KnockFriction = 4f, KnockRecover = 1.5f, BumpCooldown = 0.5f;
        public Material VehicleMaterial => material;

        public readonly List<Car> cars = new List<Car>();

        // ---------- Graph (unity metres) ----------
        TrafficMap map;
        LaneGraph graph;
        Vector3[] nodePos, nodeDir;
        int[] outStart, outList;      // CSR copy of graph.OutEdges (IReadOnlyList enumerators allocate)
        int[] edgeFrom, edgeTo, edgeCell;
        TurnKind[] edgeTurn;
        float[] edgeLen;
        float[] edgeZ; // step 20: 9 floor-height samples per edge (Unity y), null while building
        bool[] edgeJunction;
        int[][] conflicts;
        int[] occupancy;
        // Junction fairness (2026-11-29): the longest wait for each junction edge, last tick's and this tick's (see TryReserve).
        float[] waitPrev, waitCur;
        const float WaitPriority = 2f;
        int[] island, islandSize; int[] eligible;  // eligible: edges (non-junction cells, in a big island) used for spawning
        bool[] edgeEligible;
        int[] edgeHead, carNextOnEdge;
        int eligibleCells;
        Vector3 districtMin, districtMax;

        SpriteBank[] banks;
        float[] typeCdf;
        SpriteBank blimpBank;
        /// <summary>The district's flying boss (the 5th ped bank slot, DS:689C/68C4/68F4): HOVRSET in PCITY/WCITY, SLUMLORD in JCITY.</summary>
        SpriteBank bossBank;
        Material material;
        readonly List<Blimp> blimps = new List<Blimp>();
        sealed class Blimp { public DirectionalBillboard bb; public Vector3 pos; public float yaw, speed, hp = BlimpHitPoints, dead; }

        GameObject lanesGo;
        Random rng = new Random(1234);
        Random hostileRng = new Random(1236); // separate, so Calm runs consume exactly the step 08 sequence
        CarAiProfile lastProfile; float lastShare = -1; bool lastReactive;
        // Original profile (step 11 decode): ENEMY.ENC kinds, TRIGDAT per cell, eligible edges per cell, spawn cadence.
        EnemyTables enemy;
        int districtIndex, kindCursor = -1, spawnTurn, spawnDir;
        int[] cellTrig;
        int[][] cellEdges;
        int[] cellMarker;
        int markerCursor;
        int[] bankOfType;
        string[] bankFile;
        float originalTimer;
        float accumulator, statTimer, countTimer;
        int countInRadius;
        readonly Plane[] frustum = new Plane[6];
        Camera viewCam;
        float carLength;

        GameSettings Settings => rig != null ? rig.Settings : null;

        // ---------- Lifecycle ----------
        void Start()
        {
            if (rig == null) rig = FindAnyObjectByType<PlayerRig>();
            try { Init(QuarantinePaths.Open()); }
            catch (Exception e) { Status = "off: " + e.Message; Debug.LogWarning("Quarantine traffic: " + e.Message); }
        }

        void OnDestroy()
        {
            if (rig != null && rig.cab != null) rig.cab.Impact -= OnCabImpact;
            if (banks != null) foreach (var b in banks) if (b != null && b != blimpBank) Destroy(b.Texture);
            if (blimpBank != null) Destroy(blimpBank.Texture);
            if (bossBank != null) Destroy(bossBank.Texture);
            if (material != null) Destroy(material);
        }

        /// <summary>Builds the lane graph and vehicle banks for the scene's district and fills it with cars. Safe to call again.</summary>
        public void Init(GameData g, int seed = 1234)
        {
            rng = new Random(seed);
            hostileRng = new Random(seed + 2); lastShare = -1;
            var root = FindAnyObjectByType<DistrictRoot>() ?? throw new InvalidOperationException("no DistrictRoot in the scene");
            var d = Textures.Districts[root.districtIndex];
            var page = TrafficMap.CollPage(CollDat.Load(g.PathOf("COLLDAT.DAT")), d.Index);
            var overrides = tuning.Classification(d.Stem)?.ToOverrides();
            var mapFile = g.GetMap(d);
            map = TrafficMap.Classify(mapFile, page, overrides);
            var mesh = DistrictMesh.Load(g, d);
            graph = LaneGraph.Build(map, tuning.leftHand, (x, y) => GroundZ(mesh, x, y));
            BuildTables(mesh);
            LoadOriginalTables(g, d, mapFile);
            if (peds == null) peds = GetComponent<PedestrianSystem>();
            if (peds == null) peds = gameObject.AddComponent<PedestrianSystem>();
            peds.tuning = tuning; peds.rig = rig; peds.traffic = this;
            peds.Init(g, d, map, mesh, seed + 1);
            if (eligible.Length == 0) { Status = $"{d.Stem}: no lanes (no COLLDAT page or no road)"; return; }
            BuildBanks(g, g.GetPalette(d));
            bankOfType = new int[OriginalAi.TypeBanks.Length];
            for (int ty = 0; ty < bankOfType.Length; ty++) bankOfType[ty] = Array.FindIndex(bankFile, f => string.Equals(f, OriginalAi.TypeBanks[ty], StringComparison.OrdinalIgnoreCase));
            districtMin = Vector3.Min(QuarantineWorld.Position(new NVec3(0, 0, 0)), QuarantineWorld.Position(new NVec3(map.Width * 512, map.Height * 512, 0)));
            districtMax = Vector3.Max(QuarantineWorld.Position(new NVec3(0, 0, 0)), QuarantineWorld.Position(new NVec3(map.Width * 512, map.Height * 512, 0)));
            Populate();
            if (rig != null && rig.cab != null) { rig.cab.Impact -= OnCabImpact; rig.cab.Impact += OnCabImpact; }
            if (showLanes) SetLanesVisible(true);
            Status = $"{d.Stem}: {nodePos.Length} nodes, {edgeFrom.Length} edges, {eligible.Length} spawn edges in {eligibleCells} cells";
        }

        /// <summary>SupportZ returns 0 ("no floor") for many lane nodes because they sit exactly on a cell boundary; probe a few
        /// points around it and fall back to the street level FloorZ(0).</summary>
        static float GroundZ(DistrictMesh mesh, float x, float y)
        {
            const float d = 24;
            float z = mesh.SupportZ(x, y);
            if (z == 0) z = mesh.SupportZ(x + d, y); if (z == 0) z = mesh.SupportZ(x - d, y);
            if (z == 0) z = mesh.SupportZ(x, y + d); if (z == 0) z = mesh.SupportZ(x, y - d);
            return z != 0 ? z : DistrictLayout.FloorZ(0);
        }

        void BuildTables(DistrictMesh mesh)
        {
            int n = graph.Nodes.Count, m = graph.Edges.Count;
            nodePos = new Vector3[n]; nodeDir = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var nd = graph.Nodes[i];
                nodePos[i] = QuarantineWorld.Position(new NVec3(nd.X, nd.Y, nd.Z));
                nodeDir[i] = QuarantineWorld.Direction(new NVec3(TrafficMap.Dx[nd.Heading], TrafficMap.Dy[nd.Heading], 0));
            }
            outStart = new int[n + 1];
            var tmp = new List<int>();
            for (int i = 0; i < n; i++) { outStart[i] = tmp.Count; var o = graph.OutEdges(i); for (int k = 0; k < o.Count; k++) tmp.Add(o[k]); }
            outStart[n] = tmp.Count; outList = tmp.ToArray();
            edgeFrom = new int[m]; edgeTo = new int[m]; edgeCell = new int[m]; edgeTurn = new TurnKind[m]; edgeLen = new float[m];
            edgeJunction = new bool[m]; occupancy = new int[m]; waitPrev = new float[m]; waitCur = new float[m]; edgeHead = new int[m];
            for (int e = 0; e < m; e++)
            {
                var ed = graph.Edges[e];
                edgeFrom[e] = ed.From; edgeTo[e] = ed.To; edgeCell[e] = ed.CellX + ed.CellY * map.Width; edgeTurn[e] = ed.Turn;
                edgeLen[e] = QuarantineWorld.Metres(ed.Length);
                int mask = map.Masks[edgeCell[e]];
                edgeJunction[e] = (mask & 1) + (mask >> 1 & 1) + (mask >> 2 & 1) + (mask >> 3 & 1) >= 3;
                edgeHead[e] = -1;
            }
            // Step 20: floor height along each edge (9 samples), so cars follow stepped ramps inside a cell instead of a straight line.
            edgeZ = null;
            var zs = new float[m * 9];
            for (int e = 0; e < m; e++)
                for (int k = 0; k <= 8; k++)
                {
                    var p = Eval(e, edgeLen[e] * k / 8, out _);
                    var en = DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
                    zs[e * 9 + k] = -GroundZ(mesh, en.X, en.Y) / QuarantineWorld.EngineUnitsPerMetre; // Unity y = -engine Z / 16
                }
            edgeZ = zs;
            // Conflicts: junction edges of the same cell whose curves pass within 3 m (followers from the same node excluded).
            conflicts = new int[m][];
            var byCell = new Dictionary<int, List<int>>();
            for (int e = 0; e < m; e++) if (edgeJunction[e]) { if (!byCell.TryGetValue(edgeCell[e], out var l)) byCell[edgeCell[e]] = l = new List<int>(); l.Add(e); }
            var pa = new Vector3[9]; var pb = new Vector3[9];
            for (int e = 0; e < m; e++) conflicts[e] = Array.Empty<int>();
            foreach (var l in byCell.Values)
                foreach (int a in l)
                {
                    var c = new List<int>();
                    for (int k = 0; k <= 8; k++) pa[k] = Eval(a, edgeLen[a] * k / 8, out _);
                    foreach (int b in l)
                    {
                        if (a == b || edgeFrom[a] == edgeFrom[b]) continue;
                        for (int k = 0; k <= 8; k++) pb[k] = Eval(b, edgeLen[b] * k / 8, out _);
                        bool hit = false;
                        for (int i = 0; i <= 8 && !hit; i++) for (int j = 0; j <= 8 && !hit; j++) hit = (pa[i] - pb[j]).sqrMagnitude < 9f;
                        if (hit) c.Add(b);
                    }
                    conflicts[a] = c.ToArray();
                }
            // Islands (Tarjan, iterative).
            island = StronglyConnected(n, out int[] size);
            islandSize = size;
            var el = new List<int>();
            edgeEligible = new bool[m];
            var cells = new HashSet<int>();
            for (int e = 0; e < m; e++)
            {
                int isl = island[edgeFrom[e]];
                if (isl != island[edgeTo[e]] || size[isl] < tuning.minIslandNodes) continue;
                edgeEligible[e] = true;
                cells.Add(edgeCell[e]);
                if (!edgeJunction[e] && edgeTurn[e] != TurnKind.UTurn) el.Add(e);
            }
            eligible = el.ToArray();
            eligibleCells = cells.Count;
        }

        int[] StronglyConnected(int n, out int[] size)
        {
            var comp = new int[n]; var low = new int[n]; var idx = new int[n]; var onStack = new bool[n];
            for (int i = 0; i < n; i++) idx[i] = -1;
            var stack = new Stack<int>(); var call = new Stack<(int v, int k)>();
            int counter = 0, comps = 0; var sizes = new List<int>();
            for (int s = 0; s < n; s++)
            {
                if (idx[s] >= 0) continue;
                call.Push((s, outStart[s])); idx[s] = low[s] = counter++; stack.Push(s); onStack[s] = true;
                while (call.Count > 0)
                {
                    var (v, k) = call.Pop();
                    if (k < outStart[v + 1])
                    {
                        call.Push((v, k + 1));
                        int w = edgeTo[outList[k]];
                        if (idx[w] < 0) { idx[w] = low[w] = counter++; stack.Push(w); onStack[w] = true; call.Push((w, outStart[w])); }
                        else if (onStack[w]) low[v] = Math.Min(low[v], idx[w]);
                        continue;
                    }
                    if (low[v] == idx[v])
                    {
                        int cnt = 0, w;
                        do { w = stack.Pop(); onStack[w] = false; comp[w] = comps; cnt++; } while (w != v);
                        sizes.Add(cnt); comps++;
                    }
                    if (call.Count > 0) { var p = call.Peek().v; low[p] = Math.Min(low[p], low[v]); }
                }
            }
            size = sizes.ToArray();
            return comp;
        }

        void BuildBanks(GameData g, Palette pal)
        {
            float mpp = QuarantineWorld.Metres(tuning.unitsPerPixel);
            var ground = new List<SpriteBank>(); var files = new List<string>();
            foreach (var def in VehicleSprites.Types)
            {
                if (def.Air) { blimpBank = VehicleSprites.Build(g, def, pal, mpp * tuning.blimpScale); continue; }
                ground.Add(VehicleSprites.Build(g, def, pal, mpp));
                files.Add(def.Files[0]);
            }
            banks = ground.ToArray();
            bankFile = files.ToArray();
            if (bossBank != null) { Destroy(bossBank.Texture); bossBank = null; }
            string boss = districtIndex == 3 ? "SLUMLORD" : districtIndex == 2 || districtIndex == 4 ? "HOVRSET" : null;
            if (boss != null && g.Has(boss + ".SPR"))
                bossBank = VehicleSprites.Build(boss, new List<SprFrame>(g.GetSprite(boss + ".SPR").Frames), new[] { 0 }, pal, mpp * tuning.pedScale);
            int others = banks.Length - 1;
            typeCdf = new float[banks.Length];
            float acc = 0;
            for (int i = 0; i < banks.Length; i++) { acc += banks[i].IsCab ? tuning.cabShare : (1 - tuning.cabShare) / others; typeCdf[i] = acc; }
            // The blimp joins the bank list after the ambient weights (typeCdf) so marker flyers (B2) can use it; ambient cars never pick it.
            if (blimpBank != null) { banks = banks.Concat(new[] { blimpBank }).ToArray(); bankFile = bankFile.Concat(new[] { "BLIMSPR1" }).ToArray(); }
            material = new Material(tuning.vehicleShader != null ? tuning.vehicleShader : Shader.Find("Quarantine/Vehicle")) { name = "Vehicles", hideFlags = HideFlags.DontSave };
            carLength = tuning.colliderSize.z;
        }

        /// <summary>Step 19 chase camera: the player's cab drawn like a traffic cab (CAB1SPR, yellow), or the cab's 3D replacement
        /// prefab if one is set in the tuning. Its pivot sits <c>hover</c> above the floor, <paramref name="rideHeight"/> below the cab origin.
        /// Null until the banks are built (no game data).</summary>
        public GameObject MakePlayerCab(Transform parent, float rideHeight)
        {
            int i = banks != null ? Array.FindIndex(banks, b => b.IsCab) : -1;
            if (i < 0) return null;
            var go = new GameObject("Player cab sprite", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * (tuning.hover - rideHeight);
            go.AddComponent<DirectionalBillboard>().Init(banks[i], 0, material);
            var prefab = tuning.Prefab(banks[i].Name);
            if (prefab != null) { Instantiate(prefab, go.transform, false); go.GetComponent<MeshRenderer>().enabled = false; }
            return go;
        }

        // ---------- Edge geometry ----------
        /// <summary>Position on edge e at arc distance s (cubic Bézier; straight, quarter circle or half circle), and its tangent.</summary>
        public Vector3 Eval(int e, float s, out Vector3 tangent)
        {
            int a = edgeFrom[e], b = edgeTo[e];
            Vector3 p0 = nodePos[a], p3 = nodePos[b], d0 = nodeDir[a], d1 = nodeDir[b];
            float chord = Vector3.Distance(new Vector3(p0.x, 0, p0.z), new Vector3(p3.x, 0, p3.z));
            float h = edgeTurn[e] == TurnKind.Straight ? chord / 3 : edgeTurn[e] == TurnKind.UTurn ? chord / 2 * 4f / 3f : chord / Mathf.Sqrt(2) * 0.5523f;
            Vector3 p1 = p0 + d0 * h, p2 = p3 - d1 * h;
            float t = Mathf.Clamp01(s / Mathf.Max(0.01f, edgeLen[e])), u = 1 - t;
            var pos = u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
            tangent = 3 * u * u * (p1 - p0) + 6 * u * t * (p2 - p1) + 3 * t * t * (p3 - p2);
            tangent.y = 0;
            tangent = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : d0;
            if (edgeZ == null) pos.y = Mathf.Lerp(p0.y, p3.y, t);
            else { float f = t * 8; int k = Mathf.Min(7, (int)f); pos.y = Mathf.Lerp(edgeZ[e * 9 + k], edgeZ[e * 9 + k + 1], f - k); }
            return pos;
        }

        /// <summary>The raw COLLDAT class of the cell under a point (0 outside the map or without a page). 16 = water: only the
        /// Park and the Wharf have it, as the lake, the river and the harbour channel (map check 2026-11-28).</summary>
        public int CellClass(Vector3 unityPos) => CellClass(unityPos, out _);

        /// <summary>The COLLDAT class and the MAP block id (out) of the cell under a point; 0 and 0 outside the map.</summary>
        public int CellClass(Vector3 unityPos, out int block)
        {
            block = 0;
            if (map == null) return 0;
            var e = DistrictLayout.UnityToEngine(new NVec3(unityPos.x, unityPos.y, unityPos.z) * QuarantineWorld.EngineUnitsPerMetre);
            int cx = Mathf.FloorToInt(e.X / DistrictLayout.CellSize), cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            if (cx < 0 || cy < 0 || cx >= map.Width || cy >= map.Height) return 0;
            block = map.Blocks[cx + cy * map.Width];
            return map.Pieces[cx + cy * map.Width];
        }
        public const int WaterClass = 16;

        public bool IsRoadCell(Vector3 unityPos, out int cx, out int cy)
        {
            var e = DistrictLayout.UnityToEngine(new NVec3(unityPos.x, unityPos.y, unityPos.z) * QuarantineWorld.EngineUnitsPerMetre);
            cx = Mathf.FloorToInt(e.X / DistrictLayout.CellSize); cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            return map.IsRoad(cx, cy);
        }

        // ---------- Road-following shots (follow-up 3: the remote bomber, multi-target and roller mine use the cars' lane routines) ----------
        /// <summary>The outgoing lane edge of the node nearest p that best matches fwd, or -1.</summary>
        /// <summary>The lane edge a shot at p heading fwd is on: the nearest edge (as a straight chord, height counted) running within
        /// ~45° of fwd. Not the nearest node's out-edges: on CITY's long straight edges that node can be on a cross street, and the
        /// shot would head for a node a block or more to the side (2026-11-29). -1 when none.</summary>
        public int LaneEdgeAlong(Vector3 p, Vector3 fwd)
        {
            if (!Ready) return -1;
            var f = new Vector3(fwd.x, 0, fwd.z);
            if (f.sqrMagnitude < 1e-6f) return -1;
            f.Normalize();
            int best = -1; float bd = float.MaxValue;
            for (int e = 0; e < edgeTo.Length; e++)
            {
                Vector3 a = nodePos[edgeFrom[e]], d = nodePos[edgeTo[e]] - a; d.y = 0;
                float len = d.magnitude;
                if (len < 0.1f) continue;
                d /= len;
                if (Vector3.Dot(d, f) < 0.7f) continue;
                float t = Mathf.Clamp(Vector3.Dot(p - a, d), 0, len);
                var q = a + d * t; q.y = Mathf.Lerp(a.y, nodePos[edgeTo[e]].y, t / len);
                float dist = (p - q).sqrMagnitude;
                if (dist < bd) { bd = dist; best = e; }
            }
            return best;
        }
        public Vector3 LaneEnd(int e) => nodePos[edgeTo[e]];

        // ---------- Fare destinations (step 17) ----------
        /// <summary>The lane node nearest to p (horizontal) in an island big enough for cars, or -1.</summary>
        public int NearestNode(Vector3 p)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < nodePos.Length; i++)
            {
                if (islandSize[island[i]] < tuning.minIslandNodes) continue;
                float dx = nodePos[i].x - p.x, dz = nodePos[i].z - p.z, d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>A fare destination: the middle of a random non-junction lane edge in the same strongly connected island as the
        /// lane node nearest <paramref name="from"/> (so a car can drive there and back), whose cell is minCells..maxCells
        /// (straight line, in cells) from from's cell. False if the island has none. Fixes BACKLOG B2: always a drivable lane.</summary>
        public bool PickDestination(Vector3 from, float minCells, float maxCells, Random r, out Vector3 dest, out float cells)
        {
            dest = default; cells = 0;
            int start = Ready ? NearestNode(from) : -1;
            if (start < 0) return false;
            IsRoadCell(from, out int sx, out int sy);
            int isl = island[start];
            var pick = new List<int>();
            var dist = new List<float>();
            foreach (int e in eligible)
            {
                if (island[edgeFrom[e]] != isl) continue;
                int cx = edgeCell[e] % map.Width, cy = edgeCell[e] / map.Width;
                float d = Mathf.Sqrt((cx - sx) * (cx - sx) + (cy - sy) * (cy - sy));
                if (d >= minCells && d <= maxCells) { pick.Add(e); dist.Add(d); }
            }
            if (pick.Count == 0) return false;
            int k = r.Next(pick.Count);
            dest = Eval(pick[k], edgeLen[pick[k]] / 2, out _);
            cells = dist[k];
            return true;
        }

        /// <summary>Whether the lane graph has a path from the node nearest a to the node nearest b (breadth-first; test check).</summary>
        public bool Reachable(Vector3 a, Vector3 b)
        {
            int s = NearestNode(a), t = NearestNode(b);
            if (s < 0 || t < 0) return false;
            var seen = new bool[nodePos.Length];
            var q = new Queue<int>();
            q.Enqueue(s); seen[s] = true;
            while (q.Count > 0)
            {
                int v = q.Dequeue();
                if (v == t) return true;
                for (int k = outStart[v]; k < outStart[v + 1]; k++)
                {
                    int w = edgeTo[outList[k]];
                    if (!seen[w]) { seen[w] = true; q.Enqueue(w); }
                }
            }
            return false;
        }

        // ---------- Job targets wander the job box (attack mode 6, 0x46E48; DECOMP_LOG follow-up 3) ----------
        RectInt jobBox; bool hasJobBox;
        /// <summary>The job's box in cells (MISSIL v0–v3); targets then only take lanes that end inside it, grown by 2 cells so a
        /// one-cell destination still has a loop to drive. shortcut: the original walks toward goals inside the box (0x46AE0:
        /// a random cell, the destination, the cab, a point near the cab) and fires when its goal is the cab; here they wander.</summary>
        public void SetJobBox(int x0, int x1, int y0, int y1) { jobBox = new RectInt(x0 - 2, y0 - 2, x1 - x0 + 5, y1 - y0 + 5); hasJobBox = true; }
        public void ClearJobBox() => hasJobBox = false;

        int NextInJobBox(int edge)
        {
            int to = edgeTo[edge], a = outStart[to], b = outStart[to + 1], n = 0, pick = -1;
            for (int k = a; k < b; k++)
            {
                IsRoadCell(nodePos[edgeTo[outList[k]]], out int cx, out int cy);
                if (!jobBox.Contains(new Vector2Int(cx, cy))) continue;
                if (rng.Next(++n) == 0) pick = outList[k]; // uniform among the lanes that stay in the box
            }
            return pick >= 0 ? pick : ChooseNext(edge);
        }

        int ChooseNext(int edge)
        {
            int to = edgeTo[edge], isl = island[to];
            int a = outStart[to], b = outStart[to + 1];
            float total = 0;
            for (int k = a; k < b; k++) total += Weight(outList[k], isl);
            if (total <= 0) return -1;
            float r = (float)rng.NextDouble() * total;
            for (int k = a; k < b; k++) { r -= Weight(outList[k], isl); if (r <= 0 && Weight(outList[k], isl) > 0) return outList[k]; }
            for (int k = b - 1; k >= a; k--) if (Weight(outList[k], isl) > 0) return outList[k];
            return -1;
        }

        /// <summary>The edge car c takes after e: its Smart route when the profile plans routes (a new plan when the route
        /// runs out), else <see cref="ChooseNext(int)"/>, so Calm consumes the same random sequence as before.</summary>
        int NextFor(Car c, int e)
        {
            if (c.jobTarget && hasJobBox) return NextInJobBox(e);
            if (!Profile.routePlanning) return ChooseNext(e);
            for (int i = c.routeAt; i + 1 < c.route.Count; i++)
                if (c.route[i] == e) { c.routeAt = i; return c.route[i + 1]; }
            return PlanRoute(c, e) ? c.route[1] : ChooseNext(e);
        }

        /// <summary>Smart: an A* route from the end of e to a random lane edge of the same island (step 23's search with car
        /// costs: queued cars and dead ends cost extra, <see cref="avoidEdge"/> a lot). c.route = e, the path, the goal edge.</summary>
        bool PlanRoute(Car c, int e)
        {
            c.route.Clear(); c.routeAt = 0;
            int start = edgeTo[e];
            for (int k = 0; k < 8; k++)
            {
                int goalEdge = eligible[rng.Next(eligible.Length)], goal = edgeFrom[goalEdge];
                if (goal == start || island[goal] != island[start]) continue;
                c.route.Add(e);
                if (AStar(start, goal, true, c.route)) { c.route.Add(goalEdge); return c.route.Count >= 2; }
                c.route.Clear();
            }
            return false;
        }

        /// <summary>Smart, stuck in a queue: a new route that avoids the edge it was waiting for. The new next edge, or -1.</summary>
        int Replan(Car c)
        {
            avoidEdge = c.next;
            bool ok = PlanRoute(c, c.edge);
            avoidEdge = -1;
            return ok ? c.route[1] : -1;
        }

        int avoidEdge = -1;
        bool[] deadEnd; // per node: every way out is a U-turn

        /// <summary>A car's cost for edge e: its length, U-turns +20 m, +15 m per stopped car on it, +200 m into a dead end.</summary>
        float CarCost(int e)
        {
            if (deadEnd == null || deadEnd.Length != nodePos.Length)
            {
                deadEnd = new bool[nodePos.Length];
                for (int v = 0; v < nodePos.Length; v++)
                {
                    bool any = false;
                    for (int k = outStart[v]; k < outStart[v + 1]; k++) any |= edgeTurn[outList[k]] != TurnKind.UTurn;
                    deadEnd[v] = !any;
                }
            }
            float cost = edgeLen[e] + (edgeTurn[e] == TurnKind.UTurn ? 20f : 0f) + (deadEnd[edgeTo[e]] ? 200f : 0f) + (e == avoidEdge ? 1000f : 0f);
            // edgeHead may be stale for edges no car touched this tick: check each car's edge, and bound the walk.
            for (int j = edgeHead[e], n = 0; j >= 0 && n < cars.Count; j = carNextOnEdge[j], n++)
                if (cars[j].active && cars[j].edge == e && cars[j].speed < 2f) cost += 15f;
            return cost;
        }

        float Weight(int e, int isl) => island[edgeTo[e]] != isl ? 0
            : edgeTurn[e] == TurnKind.Straight ? Profile.straightWeight : edgeTurn[e] == TurnKind.UTurn ? Profile.uTurnWeight : Profile.turnWeight;

        // ---------- Spawning ----------
        void Populate()
        {
            Profile = CarAiProfile.For(Settings != null ? Settings.carAi : AiProfile.Calm);
            if (Profile.originalWindow) return; // the original starts empty and fills its 10 slots within a few seconds
            ComputeTarget();
            for (int i = 0; i < TargetCars * 20 && LiveCars < TargetCars; i++) TrySpawn(false);
        }

        int Cap => Mathf.Clamp(Settings?.trafficMaxCars ?? 150, 0, 500);

        void ComputeTarget()
        {
            var s = Settings;
            float density = s?.trafficDensity ?? 0.125f, radius = s?.trafficRadius ?? 0;
            if (radius <= 0) countInRadius = eligibleCells;
            else
            {
                var c = CameraPos(); int k = 0; float r2 = radius * radius;
                for (int i = 0; i < eligible.Length; i++) if ((nodePos[edgeFrom[eligible[i]]] - c).sqrMagnitude < r2) k++;
                countInRadius = Mathf.RoundToInt(k * (float)eligibleCells / Mathf.Max(1, eligible.Length));
            }
            TargetCars = Mathf.Min(Cap, Mathf.RoundToInt(density * countInRadius));
        }

        Vector3 CameraPos() => viewCam != null ? viewCam.transform.position : rig != null && rig.cam != null ? rig.cam.transform.position : Vector3.zero;

        bool InView(Vector3 p)
        {
            if (viewCam == null) return false;
            for (int i = 0; i < 6; i++) if (frustum[i].GetDistanceToPoint(p) < -4f) return false;
            return (p - viewCam.transform.position).sqrMagnitude < 1500f * 1500f;
        }

        bool TrySpawn(bool outOfView)
        {
            int e = eligible[rng.Next(eligible.Length)];
            float s = (float)rng.NextDouble() * edgeLen[e];
            var p = Eval(e, s, out var fwd);
            var cam = CameraPos();
            float radius = Settings?.trafficRadius ?? 0, clear2 = tuning.spawnClearance * tuning.spawnClearance;
            if (radius > 0 && (p - cam).sqrMagnitude > radius * radius) return false;
            if ((p - cam).sqrMagnitude < clear2) return false;
            if (rig != null && rig.cab != null && (p - rig.cab.position).sqrMagnitude < clear2) return false;
            if (outOfView && InView(p)) return false;
            for (int i = 0; i < cars.Count; i++) if (cars[i].active && (cars[i].pos - p).sqrMagnitude < clear2) return false;
            var car = FreeCar();
            if (car == null) return false;
            Activate(car, e, s, p, fwd, -1, 0);
            return true;
        }

        /// <summary>Cruise, acceleration and hard braking: ENEMY.ENC for an Original kind (speed value v = 12·v units/s;
        /// per-frame rates at <see cref="TrafficTuning.originalFrameRate"/>), else the step 08 roll.</summary>
        void SetSpeeds(Car car, int kind, int variant)
        {
            if (kind < 0 || enemy == null)
            {
                bool slow = rng.NextDouble() < tuning.slowShare;
                var range = slow ? tuning.slowCruise : tuning.cruise;
                car.cruise = Mathf.Lerp(range.x, range.y, (float)rng.NextDouble());
                car.accel = tuning.accel; car.decel = tuning.emergencyBrake;
                return;
            }
            var k = enemy.Stats(districtIndex, kind, variant);
            car.hp = k.Hp > 0 ? k.Hp : CarHitPoints; // ENEMY.ENC hit points (10–56), the scale step 18's decoded weapon damage uses
            float perSecond = OriginalAi.UnitsPerSecondPerSpeed, fps = tuning.originalFrameRate;
            car.cruise = QuarantineWorld.Metres((k.Cruise + rng.Next(8)) * perSecond);
            car.accel = QuarantineWorld.Metres(Mathf.Max(1, k.Accel) * perSecond * fps);
            car.decel = Mathf.Max(tuning.emergencyBrake, QuarantineWorld.Metres(k.Decel * perSecond * fps));
        }

        /// <summary>Puts a pooled car on edge e at s. The speeds are rolled where the step 08 code rolled the cruise, so Calm
        /// consumes the same random sequence as before.</summary>
        void Activate(Car car, int e, float s, Vector3 p, Vector3 fwd, int kind, int variant)
        {
            car.edge = e; car.s = s; car.route.Clear(); car.routeAt = 0; car.aggro = 0; car.tailgate = 0;
            car.next = NextFor(car, e); car.next2 = car.next >= 0 ? NextFor(car, car.next) : -1;
            car.holdNext = car.rerouted = false; car.holdCur = car.holdPrev = -1; car.stuck = 0;
            car.knock = car.knockVel = Vector3.zero; car.bumpCooldown = 0;
            car.side = car.sideVel = 0; car.hp = CarHitPoints;
            car.stopCell = -1; car.stopping = false;
            car.parked = false; car.markerCell = -1; car.flyer = false;
            RollHostile(car);
            SetSpeeds(car, kind, variant);
            RollWeapons(car, kind, variant);
            car.speed = Mathf.Min(car.cruise, MaxSpeed(e));
            car.pos = car.prevPos = p; car.fwd = car.prevFwd = fwd;
            car.active = true;
            car.billboard.Init(banks[car.type], rng.Next(banks[car.type].Colours), material); car.billboard.fixedFrame = -1; // a pooled hoverboy's
            car.go.SetActive(true);
            Place(car, 1);
            LiveCars++;
        }

        // ---------- Original profile: spawn window (step 11 decode, docs/TRAFFIC.md "Original AI") ----------
        void LoadOriginalTables(GameData g, DistrictInfo d, MapFile mapFile)
        {
            districtIndex = d.Index;
            enemy = null;
            try { if (d.Index < EnemyTables.Districts && g.Has("ENEMY.ENC")) enemy = EnemyTables.Load(g.PathOf("ENEMY.ENC")); }
            catch (Exception e) { Debug.LogWarning("Quarantine traffic: ENEMY.ENC not read, Original uses Calm speeds: " + e.Message); }
            int[] trig = null;
            try { if (g.Has("TRIGDAT.DAT")) { var t = TrigDat.Load(g.PathOf("TRIGDAT.DAT")); if (d.Index < t.DistrictCount) trig = t.Page(d.Index); } }
            catch (Exception e) { Debug.LogWarning("Quarantine traffic: TRIGDAT.DAT not read, Original spawns on every road cell: " + e.Message); }
            cellTrig = new int[mapFile.Words.Length];
            for (int i = 0; i < cellTrig.Length; i++) { int b = mapFile.Words[i] & 0x7F; cellTrig[i] = trig != null && b < trig.Length ? trig[b] : 3; }
            var lists = new List<int>[cellTrig.Length];
            foreach (int e in eligible) (lists[edgeCell[e]] ??= new List<int>()).Add(e);
            cellEdges = new int[cellTrig.Length][];
            for (int i = 0; i < lists.Length; i++) cellEdges[i] = lists[i]?.ToArray() ?? Array.Empty<int>();
            cellMarker = new int[mapFile.Words.Length];
            for (int i = 0; i < cellMarker.Length; i++) cellMarker[i] = mapFile.Words[i] >> 10;
            markerCursor = 0;
        }

        public Vector3 CabOrCamera() => rig != null && rig.cab != null ? rig.cab.position : CameraPos();
        /// <summary>TRIGDAT spawn class of a MAP cell (0 none, 1 cars, 2 peds, 3 both; 3 when TRIGDAT is missing).</summary>
        public int SpawnClass(int cx, int cy) => cellTrig == null || cx < 0 || cy < 0 || cx >= map.Width || cy >= map.Height ? 0 : cellTrig[cx + cy * map.Width];
        public int DistrictIndex => districtIndex;

        /// <summary>TrafficMap side (0 = N) nearest the cab's heading.</summary>
        public int CabSide()
        {
            if (rig == null || rig.cab == null) return 0;
            var p = rig.cab.position;
            var a = DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
            var f = p + rig.cab.Forward;
            var b = DistrictLayout.UnityToEngine(new NVec3(f.x, f.y, f.z) * QuarantineWorld.EngineUnitsPerMetre);
            float dx = b.X - a.X, dy = b.Y - a.Y;
            int best = 0; float bestDot = float.MinValue;
            for (int s = 0; s < 4; s++) { float dot = dx * TrafficMap.Dx[s] + dy * TrafficMap.Dy[s]; if (dot > bestDot) { bestDot = dot; best = s; } }
            return best;
        }

        /// <summary>The original's 11×11-cell window: retire cars 6+ cells from the cab; every 5 original frames, if a slot of
        /// 10 is free, try one spawn 5 road cells out (every other try along the cab's heading, the rest cycling N/E/S/W).</summary>
        void OriginalWindowTick(float dt)
        {
            var cab = CabOrCamera();
            IsRoadCell(cab, out int cx, out int cy);
            TargetCars = Mathf.Min(Cap, OriginalAi.VehicleSlots);
            originalTimer += dt;
            float interval = OriginalAi.ScannerPhases / Mathf.Max(1f, tuning.originalFrameRate);
            while (originalTimer >= interval)
            {
                originalTimer -= interval;
                if (LiveCars - LiveMarkerCars < TargetCars) TrySpawnOriginal(cab, cx, cy);
                bool all = Settings == null || Settings.markerActors;
                if (all || CampaignState.Active) // step 25: Campaign fares come from markers even with marker actors off
                    for (int k = 0; k < OriginalAi.MarkerScansPerCycle; k++) ScanMarker(cx, cy, faresOnly: !all);
            }
        }

        /// <summary>After moving, as the original does (0x197A4): retire cars 6+ cells from the cab.</summary>
        void RetireFarCars()
        {
            IsRoadCell(CabOrCamera(), out int cx, out int cy);
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (!c.active) continue;
                IsRoadCell(c.pos, out int x, out int y);
                if (OriginalAi.Retire(x - cx, y - cy)) Release(c);
            }
        }

        bool TrySpawnOriginal(Vector3 cab, int cx, int cy)
        {
            int cabSide = CabSide();
            int side = (spawnTurn++ & 1) == 0 ? cabSide : spawnDir++ & 3;
            if (!OriginalAi.WalkRoad(map, cx, cy, side, OriginalAi.VehicleSpawnCells, rng, out int ex, out int ey)) return false;
            int cell = ex + ey * map.Width;
            if (!OriginalAi.CarsMaySpawn(cellTrig[cell]) || cellEdges[cell].Length == 0) return false;
            // Heading toward the cab; along the cab's own heading half go the same way as the cab (0x171F8).
            bool toward = side != cabSide || rng.Next(2) == 0;
            var list = cellEdges[cell];
            int start = rng.Next(list.Length), e = -1; float s = 0; Vector3 p = default, fwd = default;
            for (int k = 0; k < list.Length && e < 0; k++)
            {
                int cand = list[(start + k) % list.Length];
                float cs = edgeLen[cand] / 2;
                var cp = Eval(cand, cs, out var cf);
                if (Vector3.Dot(cf, cab - cp) > 0 == toward) { e = cand; s = cs; p = cp; fwd = cf; }
            }
            if (e < 0) return false;
            float clear = QuarantineWorld.Metres(384); // 0x26B58: no actor within ±384 units
            for (int i = 0; i < cars.Count; i++) if (cars[i].active && (cars[i].pos - p).sqrMagnitude < clear * clear) return false;
            int type = -1, kind = -1, variant = 0;
            if (enemy != null)
                for (int k = 0; k < EnemyTables.Kinds && type < 0; k++)
                {
                    kind = enemy.NextKind(districtIndex, ref kindCursor, onRoad: true);
                    if (kind < 0) break;
                    int vt = enemy.VehicleType(districtIndex, kind);
                    if (vt >= 0 && vt < bankOfType.Length && bankOfType[vt] >= 0) type = bankOfType[vt];
                }
            var car = FreeCar();
            if (car == null) return false;
            // shortcut: a pooled car keeps the 3D prefab (if any) of the type it was created with; fine while no prefabs are set.
            if (type >= 0) { car.type = type; variant = rng.Next(EnemyTables.Variants); } else kind = -1;
            Activate(car, e, s, p, fwd, kind, variant);
            return true;
        }

        // ---------- Map-marker actors (roadmap B2; docs/TRAFFIC.md "Marker actors in Unity") ----------
        /// <summary>One scan of select_actor_scan_cell (0x25590) + allocate_map_marker_actor (0x253E8): the cell 5 ahead of
        /// the cab (columns from DS:60B4), spawned when its marker is one we port and no live actor holds the cell.</summary>
        /// <summary>Step 25: under the other car AI profiles the Campaign still scans the original's window, for fares only, so
        /// waiting fares appear at markers 60–63 whatever profile the player picked.</summary>
        void CampaignFareScanTick(float dt)
        {
            var cab = CabOrCamera();
            IsRoadCell(cab, out int cx, out int cy);
            fareScanTimer += dt;
            float interval = OriginalAi.ScannerPhases / Mathf.Max(1f, tuning.originalFrameRate);
            while (fareScanTimer >= interval)
            {
                fareScanTimer -= interval;
                for (int k = 0; k < OriginalAi.MarkerScansPerCycle; k++) ScanMarker(cx, cy, faresOnly: true);
            }
        }
        float fareScanTimer;

        void ScanMarker(int cx, int cy, bool faresOnly = false)
        {
            if (cellMarker == null) return;
            MarkerScans++;
            int side = CabSide();
            int col = OriginalAi.MarkerScanColumns[markerCursor];
            markerCursor = (markerCursor + 1) % OriginalAi.MarkerScanColumns.Length;
            var (dx, dy) = OriginalAi.MarkerScanOffset(TrafficMap.Dx[side], TrafficMap.Dy[side], col);
            int x = cx + dx, y = cy + dy;
            if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return;
            int cell = x + y * map.Width;
            var what = OriginalAi.MarkerKind(cellMarker[cell]);
            if (faresOnly && what != OriginalAi.MarkerActor.Fare) return;
            if (what == OriginalAi.MarkerActor.Fare)
            {
                // Step 25: a waiting fare (type 10) in Campaign, while the fare gate DS:38DC is non-zero; Free Roam's fares are the
                // ambient hailers of step 17.
                if (CampaignState.Active && CampaignState.Current.fareGate != 0 && peds != null && !peds.MarkerInUse(cell) && peds.SpawnFareHailer(x, y, cell)) MarkerPedsSpawned++;
                return;
            }
            if (what == OriginalAi.MarkerActor.None || what == OriginalAi.MarkerActor.Mine || what == OriginalAi.MarkerActor.Other) return;
            for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].markerCell == cell) return;
            if (peds != null && peds.MarkerInUse(cell)) return;
            if (HazardSystem.Instance != null && HazardSystem.Instance.MarkerInUse(cell)) return;
            if (what == OriginalAi.MarkerActor.PopupTurret || what == OriginalAi.MarkerActor.Bomber ||
                what == OriginalAi.MarkerActor.GrenadeTrap || what == OriginalAi.MarkerActor.MissilePost)
            {
                var h = HazardSystem.Instance;
                bool ok = h != null && (what == OriginalAi.MarkerActor.PopupTurret ? h.SpawnPopupTurret(x, y, cell)
                        : what == OriginalAi.MarkerActor.Bomber ? h.SpawnBomber(x, y, cell, map.Pieces[cell], OriginalAi.BomberDropsBombs(cellMarker[cell]))
                        : what == OriginalAi.MarkerActor.GrenadeTrap ? h.SpawnTrap(x, y, cell, map.Pieces[cell])
                        : h.SpawnPost(x, y, cell));
                if (ok) MarkerPedsSpawned++;
                return;
            }
            if (what == OriginalAi.MarkerActor.Wreck)
            {
                if (HazardSystem.Instance != null && HazardSystem.Instance.SpawnWreck(x, y, cell, OriginalAi.WreckBurns(cellMarker[cell]))) MarkerPedsSpawned++;
                return;
            }
            if (what == OriginalAi.MarkerActor.WreckedCar)
            {
                // Marker 33: kind 0 in the wrecked sub-state. shortcut: drawn as an ordinary stationary, unarmed kind-0 car (the
                // vehicle wreck frames are not mapped) on the lane edge of its cell, not at the original's random spot.
                var wc = SpawnMarkerCar(cell, true, 0);
                if (wc != null) { wc.front = 0; wc.rear = 0; MarkerCarsSpawned++; }
                return;
            }
            if (what == OriginalAi.MarkerActor.Flyer)
            {
                if (SpawnMarkerFlyer(cell, cellMarker[cell])) MarkerCarsSpawned++;
                return;
            }
            if (what == OriginalAi.MarkerActor.Dropper)
            {
                if (peds != null && peds.AddDropper(x, y, cellMarker[cell] == 37)) MarkerPedsSpawned++;
                return;
            }
            if (what != OriginalAi.MarkerActor.ParkedCar && what != OriginalAi.MarkerActor.StoppedCar)
            {
                if (peds != null && peds.SpawnMarkerPed(x, y, what)) MarkerPedsSpawned++;
                return;
            }
            if (SpawnMarkerCar(cell, what == OriginalAi.MarkerActor.ParkedCar) != null) MarkerCarsSpawned++;
        }

        /// <summary>Marker 34 (0x177AC): kind DS:42C6[district], variant 3, parked at the cell centre along the road. Marker 35
        /// (0x17920): kind DS:42D0[district][rand&amp;1], variant rand%4, random heading. Both stand still and use their weapons.
        /// shortcut: only cells with a lane edge get one (we place it on the centre line beside the lane; plazas and parking
        /// lots are skipped), and the parked heading follows the lane, not DS:42B2's raw value (an open question).</summary>
        Car SpawnMarkerCar(int cell, bool parked, int kindOverride = -1)
        {
            if (enemy == null || districtIndex >= EnemyTables.Districts) return null;
            // shortcut: the original takes any free slot of its 20-entry list (DS:30F8); here marker cars share the 10
            // pedestrian slots (ambient cars keep their own 10), so a full road still gets its parked cars.
            if (LiveMarkerCars + (peds != null ? peds.LivePeds : 0) >= OriginalAi.PedSlots) { MarkerCarFails[0]++; return null; }
            var edges = cellEdges[cell];
            if (edges.Length == 0) { MarkerCarFails[1]++; return null; }
            int kind = kindOverride >= 0 ? kindOverride : parked ? OriginalAi.ParkedKind[districtIndex] : OriginalAi.StoppedKinds[districtIndex][rng.Next(2)];
            int variant = kindOverride >= 0 ? 0 : parked ? OriginalAi.ParkedVariant : rng.Next(EnemyTables.Variants);
            int vt = enemy.VehicleType(districtIndex, kind);
            if (vt < 0 || vt >= bankOfType.Length || bankOfType[vt] < 0) { MarkerCarFails[2]++; return null; }
            int e = edges[rng.Next(edges.Length)];
            var p = Eval(e, edgeLen[e] / 2, out var fwd);
            var right = new Vector3(fwd.z, 0, -fwd.x) * (tuning.leftHand ? -1 : 1);
            p -= right * QuarantineWorld.Metres(OriginalAi.LaneOffset); // back to the centre line (cell corner + 256)
            if (!parked) { float a = rng.Next(360) * Mathf.Deg2Rad; fwd = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)); }
            var car = FreeCar();
            if (car == null) return null;
            car.type = bankOfType[vt];
            car.edge = e; car.s = edgeLen[e] / 2; car.next = car.next2 = -1;
            car.holdNext = car.rerouted = false; car.holdCur = car.holdPrev = -1; car.stuck = 0;
            car.knock = car.knockVel = Vector3.zero; car.bumpCooldown = 0; car.side = car.sideVel = 0;
            car.stopCell = -1; car.stopping = false; car.hostile = false; car.backoff = 0;
            SetSpeeds(car, kind, variant);
            RollWeapons(car, kind, variant);
            car.speed = 0; car.parked = true; car.markerCell = cell; car.flyer = false;
            car.pos = car.prevPos = p; car.fwd = car.prevFwd = fwd;
            car.active = true;
            car.billboard.Init(banks[car.type], rng.Next(banks[car.type].Colours), material); car.billboard.fixedFrame = -1; // a pooled hoverboy's
            car.go.SetActive(true);
            Place(car, 1);
            LiveCars++;
            return car;
        }

        public int LiveMarkerCars { get { int n = 0; for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].parked) n++; return n; } }

        // ---------- Special job targets (step 27) ----------
        /// <summary>Live job targets (each destroyed one is released, which clears the flag).</summary>
        /// <summary>The live job targets' hit points summed (the BOSS STRENGTH percentage).</summary>
        public float JobTargetHp { get { float h = 0; for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].jobTarget) h += cars[i].hp; return h; } }
        public int JobTargetsAlive { get { int n = 0; for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].jobTarget) n++; return n; } }

        /// <summary>A job target from a MISSIL actor line: ENEMY.ENC kind and variant at <paramref name="pos"/>, facing
        /// <paramref name="yawDeg"/>, with the line's hit points. shortcut: targets stand still; the original's attack mode 6 (wander
        /// inside the job box) isn't ported. Null if the kind has no sprite bank here or the pool is full.</summary>
        public Car SpawnJobTarget(Vector3 pos, float yawDeg, int kind, int variant, float hp, bool drives = true, int frontGun = -1, int rearWeapon = -1)
        {
            if (enemy == null || districtIndex >= EnemyTables.Districts || eligible.Length == 0) return null;
            kind = Mathf.Clamp(kind, 0, 6);
            variant = Mathf.Clamp(variant, 0, EnemyTables.Variants - 1);
            int vt = enemy.VehicleType(districtIndex, kind);
            // shortcut: a target whose vehicle type has no mapped sprite bank (VehicleSprites.Types) is drawn with the first ground
            // bank; it keeps its kind's speeds/weapons and the actor line's hit points.
            int bank = vt >= 0 && vt < bankOfType.Length && bankOfType[vt] >= 0 ? bankOfType[vt] : 0;
            var car = FreeCar(overCap: true);
            if (car == null) return null;
            IsRoadCell(pos, out int cx, out int cy);
            int cell = cx >= 0 && cy >= 0 && cx < map.Width && cy < map.Height ? cx + cy * map.Width : -1;
            int e = cell >= 0 && cellEdges[cell].Length > 0 ? cellEdges[cell][0] : eligible[0]; // any valid edge: a parked car doesn't move
            car.type = bank;
            car.edge = e; car.s = 0; car.next = car.next2 = -1;
            car.holdNext = car.rerouted = false; car.holdCur = car.holdPrev = -1; car.stuck = 0;
            car.knock = car.knockVel = Vector3.zero; car.bumpCooldown = 0; car.side = car.sideVel = 0;
            car.stopCell = -1; car.stopping = false; car.hostile = false; car.backoff = 0;
            SetSpeeds(car, kind, variant);
            RollWeapons(car, kind, variant);
            // The MISSIL actor line's own weapons (start_special_job copies them to +0x7C / +0x7E, the same codes as ENEMY.ENC's).
            if (frontGun >= 0) car.front = (OriginalAi.FrontGun)frontGun;
            if (rearWeapon >= 0) car.rear = (OriginalAi.RearWeapon)rearWeapon;
            car.jobGoal = 0; car.hoverboy = false;
            car.hp = hp > 0 ? hp : car.hp;
            // Targets drive (attack mode 6: they wander inside the job box, see SetJobBox); a flyer-free lane edge is needed for that.
            car.speed = 0; car.parked = !drives || cell < 0 || cellEdges[cell].Length == 0; car.markerCell = -1; car.flyer = false; car.jobTarget = true;
            var fwd = Quaternion.Euler(0, yawDeg, 0) * Vector3.forward;
            car.pos = car.prevPos = pos; car.fwd = car.prevFwd = fwd;
            car.active = true;
            car.billboard.Init(banks[car.type], rng.Next(banks[car.type].Colours), material); car.billboard.fixedFrame = -1; // a pooled hoverboy's
            car.go.SetActive(true);
            Place(car, 1);
            LiveCars++;
            return car;
        }

        // ---------- The hoverboy rival (follow-up 3 ▸ 3: 0x13614, 0x13D6C, 0x46DAC) ----------
        public const float HoverboySpeedValue = 32, HoverboyHeight = 3f, HoverboyBob = 1.2f, HoverboyMissileSeconds = 4f;

        /// <summary>Kind 8's rival: a job target that flies (0x13614). It draws the district's boss bank (HOVRSET in PCITY, SLUMLORD in
        /// JCITY: the 5th ped slot, Likely; a front view whose hover discs light up over 3 frames), else the record's vehicle.</summary>
        public Car SpawnHoverboy(Vector3 pos, int kind, int variant, float hp)
        {
            var c = SpawnJobTarget(pos, 0, kind, variant, hp, drives: false);
            if (c == null) return null;
            c.hoverboy = true; c.goal = pos; c.goalTimer = 0; c.bob = 0; c.flyCool = HoverboyMissileSeconds;
            c.front = 0; c.rear = 0;
            c.pos += Vector3.up * HoverboyHeight; c.prevPos = c.pos;
            if (bossBank != null) { c.billboard.Init(bossBank, 0, material); c.billboard.fixedFrame = 0; }
            return c;
        }

        /// <summary>The rival's flight (Verified structure, our numbers where noted): at a goal, or every 30 frames (+0x54 = 0x1E), it
        /// picks again: ½ the cab (state 5), ¼ a point in the job box (the dodge 0x13F9C, Likely), ¼ stay and bob (state 1); it flies
        /// at speed 32 (0x46AE0's +0x6E = 0x20), turning toward the goal (our 144°/s) and bobbing (state 1: ±4–5 units a frame; our
        /// ±1.2 m sine); in JCITY it fires a homing missile every F7F0 (4 s, 0x22258(0, 1)). Bumper bombs kill it on contact
        /// (WeaponSystem); weapons wear its hit points down.</summary>
        void HoverboyTick(Car c, float dt)
        {
            var cab = rig != null ? rig.cab : null;
            c.goalTimer -= dt; c.flyCool -= dt; c.bob += dt;
            var flat = c.goal - c.pos; flat.y = 0;
            if (flat.magnitude < 2f || c.goalTimer <= 0)
            {
                int r = hostileRng.Next(4);
                if (r < 2 && cab != null) c.goal = cab.position;
                else if (r == 2 && hasJobBox)
                {
                    float x = (jobBox.xMin + (float)hostileRng.NextDouble() * jobBox.width) * DistrictLayout.CellSize;
                    float y = (jobBox.yMin + (float)hostileRng.NextDouble() * jobBox.height) * DistrictLayout.CellSize;
                    c.goal = QuarantineWorld.Position(new NVec3(x, y, 0));
                }
                else c.goal = c.pos;
                c.goalTimer = 30f / tuning.originalFrameRate;
                flat = c.goal - c.pos; flat.y = 0;
            }
            if (flat.magnitude > 2f)
            {
                c.fwd = Vector3.RotateTowards(new Vector3(c.fwd.x, 0, c.fwd.z).normalized, flat.normalized, 144f * Mathf.Deg2Rad * dt, 0);
                var move = c.fwd * QuarantineWorld.Metres(HoverboySpeedValue * OriginalAi.UnitsPerSecondPerSpeed) * dt;
                if (WallAhead(c.pos, move, out var wall))
                {
                    // OUR DESIGN (the original's flight collision isn't decoded): slide along the wall, and pick a new goal.
                    var slide = Vector3.ProjectOnPlane(move, wall); slide.y = 0;
                    if (!WallAhead(c.pos, slide, out _)) c.pos += slide;
                    c.goalTimer = 0; HoverboyWallHits++;
                }
                else c.pos += move;
            }
            if (c.billboard.Bank == bossBank && bossBank != null) c.billboard.fixedFrame = (int)(c.bob * HoverboyDiscFps) % bossBank.Frames;
            float floor = float.NaN; // the highest flat surface below, ignoring cars (its own collider among them)
            foreach (var hit in Physics.RaycastAll(new Vector3(c.pos.x, c.pos.y + 40f, c.pos.z), Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody == null && hit.normal.y > 0.7f && (float.IsNaN(floor) || hit.point.y > floor) && hit.point.y < c.pos.y + 2f) floor = hit.point.y;
            if (!float.IsNaN(floor)) c.pos.y = floor + HoverboyHeight + HoverboyBob * Mathf.Sin(c.bob * 5f) - tuning.hover;
            if (districtIndex == 3 && cab != null && c.flyCool <= 0 && WeaponsOn)
            {
                var to = cab.position - c.pos;
                HazardSystem.FireEnemy(HazardSystem.ShotKind.Homing, c.pos, to.normalized, OriginalAi.HomingSpeed, EnemyDamage(EnemyTables.MissileDamage));
                c.flyCool = HoverboyMissileSeconds;
                FrontShots++;
            }
        }

        /// <summary>Frames the rival met a wall in flight (tests).</summary>
        public int HoverboyWallHits;
        const float HoverboyRadius = 1.5f, HoverboyDiscFps = 8f; // our design: body clearance, and the discs' animation rate

        /// <summary>A wall (a steep static surface, not a car or the cab) within <paramref name="move"/> + the rival's radius, at its
        /// height and 1 m below (its feet). <paramref name="normal"/> is the nearest wall's, flattened.</summary>
        static bool WallAhead(Vector3 from, Vector3 move, out Vector3 normal)
        {
            normal = default;
            float len = move.magnitude;
            if (len < 1e-5f) return false;
            var dir = move / len; float best = float.MaxValue;
            for (int k = 0; k < 2; k++)
                foreach (var hit in Physics.RaycastAll(from + Vector3.down * k, dir, len + HoverboyRadius, ~0, QueryTriggerInteraction.Ignore))
                    if (hit.collider.attachedRigidbody == null && Mathf.Abs(hit.normal.y) < 0.7f && hit.distance < best)
                    { best = hit.distance; normal = new Vector3(hit.normal.x, 0, hit.normal.z).normalized; }
            return best < float.MaxValue;
        }

        /// <summary>The job is over: its remaining targets go.</summary>
        public void ReleaseJobTargets() { ClearJobBox(); for (int i = 0; i < cars.Count; i++) if (cars[i].jobTarget) Release(cars[i], true); }

        /// <summary>Markers 38/48: an ENEMY.ENC flyer hovering over the cell centre (38: DS:B4EC kind, 220 units up; 48: kind 5,
        /// 120 up). shortcut: only cells with a lane edge (for the floor height); marker 48's road patrol (selector 1) and the
        /// spinner's spin, crash and climb-away modes (1–5) are not ported, nor the blimps' bob (DS:B516).</summary>
        public bool SpawnMarkerFlyer(int cell, int marker)
        {
            int kind = marker == 38 ? OriginalAi.FlyerKind[districtIndex] : OriginalAi.Marker48Kind;
            if (districtIndex >= EnemyTables.Districts || enemy == null || enemy.VehicleType(districtIndex, kind) == EnemyTables.NoType) return false;
            var car = SpawnMarkerCar(cell, true, kind);
            if (car == null) return false;
            car.front = 0; car.rear = 0; // flyers use their own drops, not the ground weapons
            car.flyer = true; car.flyState = 0; car.flyCool = 0;
            car.pos += Vector3.up * QuarantineWorld.Metres(marker == 38 ? OriginalAi.Marker38Height : OriginalAi.Marker48Height);
            car.prevPos = car.pos;
            Place(car, 1);
            return true;
        }

        /// <summary>0x48E8C: PCITY/JCITY flyers run the spinner routine (0x48EF4), the rest the blimp routine (0x49968), which
        /// only attacks in WCITY. OUR DESIGN: the turn rate toward the cab (90°/s).</summary>
        void FlyerTick(Car c, float dt)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null) return;
            c.flyCool -= dt;
            var rel = c.pos - cab.position; var f = cab.Forward;
            float step = QuarantineWorld.Metres(OriginalAi.RelationStep);
            float depth = Mathf.Abs((rel.x * f.x + rel.z * f.z) / step), lat = Mathf.Abs((rel.x * f.z - rel.z * f.x) / step);
            var to = cab.position - c.pos; to.y = 0;
            bool spinner = districtIndex == 2 || districtIndex == 3;
            bool armed = Settings != null && Settings.enemyWeapons && HazardSystem.Instance != null;
            float floorY = c.pos.y - QuarantineWorld.Metres(c.markerCell >= 0 && cellMarker[c.markerCell] == 38 ? OriginalAi.Marker38Height : OriginalAi.Marker48Height);
            if (spinner)
            {
                if (c.flyState == 0) { if (depth < OriginalAi.SpinnerRange && lat < OriginalAi.SpinnerRange) c.flyState = 1; return; }
                if (depth > OriginalAi.SpinnerLeave && lat > OriginalAi.SpinnerLeave) { c.flyState = 0; return; }
                TurnToward(c, to, dt);
                if (Vector3.Angle(c.fwd, to) >= OriginalAi.SpinnerAimDegrees || c.flyCool > 0 || !armed) return;
                // 0x4969C: speed scaled by the distance so the bomb lands at the cab (the scale DS:3300 is a float we did not read).
                float fall = (c.pos.y - floorY) / QuarantineWorld.Metres(OriginalAi.SpinnerBombFallSpeed * OriginalAi.UnitsPerSecondPerSpeed);
                float speed = to.magnitude / Mathf.Max(0.1f, fall) / QuarantineWorld.Metres(OriginalAi.UnitsPerSecondPerSpeed);
                HazardSystem.DropFromFlyer(HazardSystem.ShotKind.SpinnerBomb, c.pos, c.fwd, speed, floorY, OriginalAi.SpinnerBombDamagePoints);
                c.flyCool = OriginalAi.TimerFrames(OriginalAi.SpinnerFireUnits, tuning.originalFrameRate) / tuning.originalFrameRate;
                FlyerDrops++;
                return;
            }
            if (districtIndex != 4 || depth >= OriginalAi.BlimpRange || lat >= OriginalAi.BlimpRange) return;
            TurnToward(c, to, dt);
            if (c.flyCool > 0 || !armed) return;
            var aim = Quaternion.Euler(0, rng.Next(32) - 15, 0) * to.normalized;
            HazardSystem.DropFromFlyer(HazardSystem.ShotKind.Shell, c.pos - Vector3.up * QuarantineWorld.Metres(OriginalAi.BlimpShellDrop), aim,
                OriginalAi.BlimpShellMinSpeed + rng.Next(OriginalAi.BlimpShellSpeedSpread), floorY, OriginalAi.BlimpShellDamagePoints);
            c.flyCool = OriginalAi.TimerFrames(OriginalAi.BlimpFireUnits, tuning.originalFrameRate) / tuning.originalFrameRate;
            FlyerDrops++;
        }

        void TurnToward(Car c, Vector3 to, float dt)
        {
            if (to.sqrMagnitude < 0.01f) return;
            c.fwd = Vector3.RotateTowards(c.fwd, to.normalized, 90f * Mathf.Deg2Rad * dt, 0);
        }

        void ParkedTick(Car c, float dt)
        {
            if (c.hoverboy) { c.prevPos = c.pos; c.prevFwd = c.fwd; HoverboyTick(c, dt); return; }
            if (c.flyer) { c.prevPos = c.pos; c.prevFwd = c.fwd; FlyerTick(c, dt); return; }
            float cruise = 0;
            if (Profile.originalAttack) OriginalAttack(c, dt, ref cruise);
            c.prevPos = c.pos; c.prevFwd = c.fwd;
            c.speed = 0;
        }

        Car FreeCar(bool overCap = false)
        {
            for (int i = 0; i < cars.Count; i++) if (!cars[i].active) return cars[i];
            if (cars.Count >= Cap && !overCap) return null; // job targets (step 27) always get a car; ambient trimming makes room
            var go = new GameObject("Car " + cars.Count, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            float r = (float)rng.NextDouble(); int type = 0;
            while (type < typeCdf.Length - 1 && r > typeCdf[type]) type++;
            var car = new Car { go = go, type = type, billboard = go.AddComponent<DirectionalBillboard>() };
            var col = go.AddComponent<BoxCollider>();
            col.size = tuning.colliderSize;
            col.center = new Vector3(0, tuning.colliderSize.y / 2, 0); // the car root already sits `hover` above the floor
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false; body.interpolation = RigidbodyInterpolation.None;
            var prefab = tuning.Prefab(banks[type].Name);
            if (prefab != null) { Instantiate(prefab, go.transform, false); go.GetComponent<MeshRenderer>().enabled = false; }
            cars.Add(car);
            carNextOnEdge = new int[cars.Count];
            return car;
        }

        /// <summary>Returns a car to the pool. Job targets go only when <paramref name="force"/> (destroyed, or the job ended).</summary>
        void Release(Car c, bool force = false)
        {
            if (!c.active || (c.jobTarget && !force)) return;
            c.jobTarget = false;
            if (c.holdNext) occupancy[c.next]--;
            if (c.holdCur >= 0) occupancy[c.holdCur]--;
            if (c.holdPrev >= 0) occupancy[c.holdPrev]--;
            c.holdNext = false; c.holdCur = c.holdPrev = -1;
            c.active = false;
            c.go.SetActive(false);
            LiveCars--;
        }

        // ---------- Tick ----------
        void Update()
        {
            if (!Ready) return;
            accumulator += Mathf.Min(Time.deltaTime, 0.25f);
            float dt = 1f / tuning.tickRate;
            while (accumulator >= dt) { accumulator -= dt; Tick(dt, rig != null ? rig.cam : Camera.main); }
            float alpha = accumulator / dt;
            for (int i = 0; i < cars.Count; i++) if (cars[i].active) Place(cars[i], alpha);
            if (peds != null) peds.Place(alpha);
            UpdateBlimpTransforms();
            Physics.SyncTransforms(); // the cab's queries this frame see the cars where they are drawn
            if (showLanes != (lanesGo != null && lanesGo.activeSelf)) SetLanesVisible(showLanes);
        }

        /// <summary>One fixed AI step (play mode runs it from Update; batch tests call it directly).</summary>
        public void Tick(float dt, Camera cam)
        {
            clock += dt;
            Heat.Tick(Settings, dt);
            if (peds != null) peds.Tick(dt, cam); // first, so the ped grid the cars sense is current
            if (!Ready || eligible.Length == 0) return;
            viewCam = cam;
            (waitPrev, waitCur) = (waitCur, waitPrev); System.Array.Clear(waitCur, 0, waitCur.Length);
            if (cam != null) GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            var s = Settings;
            if (s != null && !s.traffic)
            {
                for (int i = 0; i < cars.Count; i++) Release(cars[i]);
                SetBlimpsActive(false);
                TargetCars = 0; AverageSpeed = 0;
                return;
            }
            SetBlimpsActive(true);
            // Car AI profile or hostile share changed (or first tick): re-roll every car's hostile flag live.
            Profile = CarAiProfile.For(s != null ? s.carAi : AiProfile.Calm); float share = s?.hostileShare ?? 0;
            bool reactive = AggressionHeat.Reactive(s);
            if (Profile != lastProfile || share != lastShare || reactive != lastReactive)
            {
                lastProfile = Profile; lastShare = share; lastReactive = reactive;
                if (!Profile.originalWindow) { for (int i = 0; i < cars.Count; i++) if (cars[i].parked) Release(cars[i]); HazardSystem.Instance?.ReleaseMarkerHazards(); }
                for (int i = 0; i < cars.Count; i++) if (cars[i].active) RollHostile(cars[i]);
            }
            // Reactive: a car is hostile while its roll is under the heat-scaled share (rising heat adds hostiles, falling removes them).
            if (reactive && Profile.hostile)
            {
                double now = EffectiveShare;
                for (int i = 0; i < cars.Count; i++)
                {
                    var c = cars[i];
                    bool h = c.active && c.hostileRoll < now;
                    if (h == c.hostile) continue;
                    c.hostile = h; c.backoff = 0;
                    if (h) c.mineTimer = Roll(tuning.mineInterval.x, tuning.mineInterval.y) * HeatScale(1.5f, 0.5f);
                }
            }
            // Smart: only the nearest hostile car with the cab ahead of it lines up to ram; the others box the cab in.
            chaseLeader = null;
            if (Profile.coordinatedHostiles && rig != null && rig.cab != null)
            {
                float best = float.MaxValue, r = tuning.chaseRadius * HeatScale(0.5f, 1.5f);
                for (int i = 0; i < cars.Count; i++)
                {
                    var c = cars[i];
                    if (!c.active || !c.hostile || c.parked) continue;
                    var rel = rig.cab.position - c.pos;
                    float d = rel.x * rel.x + rel.z * rel.z;
                    if (rel.x * c.fwd.x + rel.z * c.fwd.z > 0 && d < r * r && d < best) { best = d; chaseLeader = c; }
                }
            }
            if (Profile.originalWindow) OriginalWindowTick(dt);
            else
            {
                if (CampaignState.Active) CampaignFareScanTick(dt);
                countTimer -= dt;
                if (countTimer <= 0) { countTimer = 1; ComputeTarget(); }

                // Despawn: outside the radius, or over target (only cars out of view).
                float radius = s?.trafficRadius ?? 0;
                var camPos = CameraPos();
                bool trimmed = false;
                for (int i = 0; i < cars.Count; i++)
                {
                    var c = cars[i];
                    if (!c.active) continue;
                    if (radius > 0 && (c.pos - camPos).sqrMagnitude > radius * radius * 1.3f) Release(c);
                    else if (!trimmed && LiveCars > TargetCars && !InView(c.pos)) { Release(c); trimmed = true; }
                }
                for (int k = 0; k < tuning.spawnsPerTick && LiveCars < TargetCars; k++) TrySpawn(true);
            }

            // Per-edge lists for the path look-ahead.
            for (int i = 0; i < cars.Count; i++) { var c = cars[i]; if (c.active) { edgeHead[c.edge] = -1; if (c.next >= 0) edgeHead[c.next] = -1; if (c.next2 >= 0) edgeHead[c.next2] = -1; } }
            for (int i = 0; i < cars.Count; i++) { var c = cars[i]; if (!c.active || c.parked) continue; carNextOnEdge[i] = edgeHead[c.edge]; edgeHead[c.edge] = i; }

            float speedSum = 0;
            Queued = JunctionWaits = 0;
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (!c.active) continue;
                if (c.parked) { ParkedTick(c, dt); continue; }
                Drive(i, c, dt);
                speedSum += c.speed;
                if (c.active && c.speed < tuning.stuckSpeed) { if (c.block == 2) Queued++; else if (c.block == 1) JunctionWaits++; }
            }
            if (Profile.originalWindow) RetireFarCars();
            AverageSpeed = LiveCars > 0 ? speedSum / LiveCars : 0;
            TickBlimps(dt);
        }

        float MaxSpeed(int e) => edgeTurn[e] == TurnKind.Straight ? 1000 : edgeTurn[e] == TurnKind.UTurn ? tuning.uTurnSpeed : tuning.turnSpeed;

        bool ExitClear(int e)
        {
            if (e < 0) return true;
            float need = carLength + tuning.minGap + 1;
            for (int j = edgeHead[e]; j >= 0; j = carNextOnEdge[j]) if (cars[j].active && cars[j].edge == e && cars[j].s < need) return false;
            return true;
        }

        /// <summary>Debug (soak -probeCell): the cars waiting for or holding the junction edges of one cell.</summary>
        public string DebugJunction(int cx, int cy)
        {
            int cell = cx + cy * map.Width;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (!c.active) continue;
                bool here = edgeCell[c.edge] == cell || (c.next >= 0 && edgeCell[c.next] == cell) || (c.holdPrev >= 0 && edgeCell[c.holdPrev] == cell);
                if (!here) continue;
                string Conf(int e) { if (e < 0) return "-"; var l = new List<string>(); foreach (var x in conflicts[e]) if (occupancy[x] > 0) l.Add(x + "(" + edgeCell[x] % map.Width + "," + edgeCell[x] / map.Width + ")"); return string.Join(" ", l); }
                sb.AppendLine($"      car {i}: edge {c.edge}{(edgeJunction[c.edge] ? "J" : "")} s {c.s:0.0}/{edgeLen[c.edge]:0.0} v {c.speed:0.0} stuck {c.stuck:0.0} block {c.block} next {c.next}{(c.next >= 0 && edgeJunction[c.next] ? "J" : "")} next2 {c.next2} " +
                              $"holdNext {c.holdNext} holdCur {c.holdCur} holdPrev {c.holdPrev} exitClear {ExitClear(c.next2)} occupied conflicts of next: [{Conf(c.next)}]");
            }
            return sb.ToString();
        }

        /// <summary>Takes junction edge e when no conflicting edge is occupied. Fairness (our design, 2026-11-29): nor may it take e while a car
        /// has waited longer (over 2 s) for a conflicting edge; without that, steady cross traffic starved a car at CITY's double
        /// crossings until the 8 s stuck respawn. The longest waiter never yields, so waiters can't deadlock each other.</summary>
        bool TryReserve(int e, float waited)
        {
            var c = conflicts[e];
            for (int k = 0; k < c.Length; k++) if (occupancy[c[k]] > 0 || (waitPrev[c[k]] > WaitPriority && waitPrev[c[k]] > waited)) return false;
            occupancy[e]++;
            return true;
        }

        void Drive(int index, Car c, float dt)
        {
            var t = tuning;
            float remain = edgeLen[c.edge] - c.s;
            float cruise = c.cruise, sideWant = 0, sideRate = t.hostileSideSpeed.x;
            bool chasing = c.hostile && Hostile(c, dt, ref cruise, ref sideWant, ref sideRate);
            // Reactive: the decoded attacks too only for cars the heat made hostile.
            if (c.jobTarget) JobTargetAttack(c, dt);
            else if (c.kind >= 0 && Profile.originalAttack && (c.hostile || !AggressionHeat.Reactive(Settings)) && OriginalAttack(c, dt, ref cruise) && !c.hostile) chasing = true;
            float target = Mathf.Min(cruise, MaxSpeed(c.edge));
            if (c.next >= 0)
            {
                target = Mathf.Min(target, Mathf.Sqrt(Sq(Mathf.Min(cruise, MaxSpeed(c.next))) + 2 * t.brake * remain));
                if (c.next2 >= 0) target = Mathf.Min(target, Mathf.Sqrt(Sq(MaxSpeed(c.next2)) + 2 * t.brake * (remain + edgeLen[c.next])));
            }
            else target = Mathf.Min(target, StopSpeed(remain - 1));
            c.block = 0;

            // Path look-ahead: cars further along this edge, then on the next one.
            float gap = float.MaxValue;
            for (int j = edgeHead[c.edge]; j >= 0; j = carNextOnEdge[j]) { var o = cars[j]; if (o != c && o.s > c.s) gap = Mathf.Min(gap, o.s - c.s); }
            // Smart: queued a while (behind a car or at a junction) and not yet committed to the next edge: re-plan around it.
            if (Profile.routePlanning && c.stuck > Profile.replanSeconds && !c.rerouted && c.next >= 0 && !c.holdNext)
            {
                c.rerouted = true;
                int alt = Replan(c);
                if (alt >= 0 && alt != c.next) { c.next = alt; c.next2 = NextFor(c, alt); }
            }
            // Junction: only the first car of its lane may reserve (a queued car holding a reservation can deadlock a crossing).
            if (c.next >= 0 && edgeJunction[c.next] && !c.holdNext)
            {
                // "Don't block the box": the exit edge must have room for this car, or it would stop inside the junction.
                if (remain < t.reserveDistance && gap == float.MaxValue && ExitClear(c.next2) && !(Profile.yieldToCab && !chasing && CabClaims(c.next))) c.holdNext = TryReserve(c.next, c.stuck);
                if (!c.holdNext)
                {
                    waitCur[c.next] = Mathf.Max(waitCur[c.next], c.stuck);
                    // Waiting a while: try another way out of the junction (once per wait; stuck still respawns at stuckSeconds).
                    if (c.stuck > t.stuckSeconds * 0.5f && !c.rerouted)
                    {
                        c.rerouted = true;
                        int alt = ChooseNext(c.edge);
                        if (alt >= 0 && alt != c.next) { c.next = alt; c.next2 = ChooseNext(alt); }
                    }
                    float stop = StopSpeed(remain - 0.5f - carLength / 2);
                    if (stop < target) { target = stop; c.block = 1; }
                }
            }
            // Original profile: half the cars brake to a stop on reaching a crossroads, then go on (0x16770).
            if (Profile.crossroadsStopChance > 0 && c.next >= 0 && edgeJunction[c.next] && remain < t.reserveDistance &&
                c.stopCell != edgeCell[c.next] && map.Tags[edgeCell[c.next]] == RoadTag.Intersection)
            { c.stopCell = edgeCell[c.next]; c.stopping = rng.NextDouble() < Profile.crossroadsStopChance; }
            if (c.stopping)
            {
                if (c.speed < 0.3f) c.stopping = false;
                else { float stop = StopSpeed(remain - 0.5f - carLength / 2); if (stop < target) { target = stop; c.block = 1; } }
            }
            if (c.next >= 0 && remain < t.sensorRange)
                for (int j = edgeHead[c.next]; j >= 0; j = carNextOnEdge[j]) { var o = cars[j]; if (cars[j].edge == c.next) gap = Mathf.Min(gap, remain + o.s); }
            // Corridor sensor: everything (other cars, crossing traffic, the player's cab) roughly in front.
            for (int j = 0; j < cars.Count; j++)
            {
                var o = cars[j];
                if (!o.active || o == c) continue;
                // Same-direction traffic only, or anything about to touch: crossing paths are kept apart by the junction
                // reservations, and a car waiting at a side road must not stop a turning car mid-junction (both would deadlock).
                float g = Corridor(c, o.pos, t.sensorHalfWidth);
                if (g < float.MaxValue && (Vector3.Dot(o.fwd, c.fwd) > 0.3f || g < carLength + 2)) gap = Mathf.Min(gap, g);
            }
            if (gap < float.MaxValue)
            {
                float free = gap - carLength - t.minGap * Profile.gapScale;
                float follow = Mathf.Min(StopSpeed(free), Mathf.Max(0, free) / (t.headway * Profile.headwayScale));
                if (follow < target) { target = follow; c.block = 2; }
            }
            if (rig != null && rig.cab != null && !chasing) // a chasing hostile car means to hit the cab
            {
                float free = Corridor(c, rig.cab.position, t.playerHalfWidth) - (rig.cab.tuning.bodySize.z + carLength) / 2 - t.minGap * Profile.gapScale;
                float follow = Mathf.Min(StopSpeed(free), Mathf.Max(0, free) / (t.headway * Profile.headwayScale));
                if (follow < target) { target = follow; c.block = 3; }
            }

            if (peds != null)
            {
                float free = peds.GapAhead(c.pos, c.fwd, t.sensorRange, t.pedSensorHalfWidth) - carLength / 2 - t.pedGap;
                float follow = StopSpeed(free);
                if (follow < target) { target = follow; c.block = 4; }
            }
            // Gentle: tailgated by the cab, pull toward the kerb and slow to let it by.
            if (Profile.pullAside && PullAside(c, dt)) { sideWant = (t.leftHand ? -1 : 1) * PullAsideOffset; target = Mathf.Min(target, c.cruise * 0.5f); }

            if (target > c.speed) c.speed = Mathf.Min(target, c.speed + c.accel * dt);
            else c.speed = Mathf.Max(target, c.speed - c.decel * dt);

            c.s += c.speed * dt;
            while (c.s >= edgeLen[c.edge])
            {
                if (c.next < 0 || (edgeJunction[c.next] && !c.holdNext)) { c.s = edgeLen[c.edge]; c.speed = 0; break; }
                c.s -= edgeLen[c.edge];
                if (c.holdPrev >= 0) occupancy[c.holdPrev]--;
                c.holdPrev = c.holdCur;                // keep the junction until the body has left it
                c.holdCur = c.holdNext ? c.next : -1;
                c.holdNext = false;
                c.edge = c.next; c.next = c.next2;
                c.next2 = c.next >= 0 ? NextFor(c, c.next) : -1;
            }
            if (c.holdPrev >= 0 && c.s > carLength * 0.6f + 1) { occupancy[c.holdPrev]--; c.holdPrev = -1; }

            c.prevPos = c.pos; c.prevFwd = c.fwd;
            c.pos = Eval(c.edge, c.s, out c.fwd);
            if (c.knock != Vector3.zero || c.knockVel != Vector3.zero) Knock(c, dt);
            if (c.hostile || c.side != 0 || sideWant != 0) Swerve(c, sideWant, sideRate, dt);
            // Step 18's stand-in hostile guns only for cars without decoded ENEMY.ENC weapons (B1 fires those, OriginalAttack).
            if (c.hostile && !(Profile.originalAttack && c.kind >= 0)) HostileFire(c, dt);
            c.bumpCooldown -= dt;
            if (c.bumpCooldown <= 0) RearEndCheck(c);

            c.stuck = c.speed < t.stuckSpeed ? c.stuck + dt : 0;
            if (c.stuck == 0) c.rerouted = false;
            if (c.stuck > t.stuckSeconds)
            {
                var key = (edgeCell[c.next >= 0 ? c.next : c.edge], c.block); StuckAt[key] = StuckAt.TryGetValue(key, out int k) ? k + 1 : 1; LastStuckCell = key.Item1;
                StuckBy[c.block]++; Release(c); StuckRespawns++;
            }
        }

        // ---------- Impacts with the cab (step 13, our design) ----------
        readonly RaycastHit[] knockHits = new RaycastHit[16];
        bool rearEnding;

        /// <summary>The one impact path for cab ↔ car, both ways: the cab's sweep hitting a car and a car running into the cab
        /// (<see cref="RearEndCheck"/>) both arrive here through <see cref="HovercabController.Impact"/>.</summary>
        void OnCabImpact(Collider other, Vector3 normal, Vector3 relativeVelocity)
        {
            if (other == null) return;
            Car c = null;
            for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].go == other.gameObject) { c = cars[i]; break; }
            if (c == null || c.bumpCooldown > 0) return;
            float closing = -Vector3.Dot(relativeVelocity, normal);
            if (closing <= 0) return;
            c.bumpCooldown = BumpCooldown;
            var push = new Vector3(relativeVelocity.x, 0, relativeVelocity.z).normalized * (closing * KnockTransfer);
            float along = Vector3.Dot(push, c.fwd);
            c.speed = Mathf.Max(0, c.speed + along);
            c.knockVel += push - c.fwd * along;
            // A cab that drove into the car already bounced off it (HovercabController.Move); one that was hit gets shoved.
            if (rearEnding) rig.cab.shove -= push;
            // Step 22 heat: the cab rammed this car above the step 13 damage deadzone (a car running into the cab is not an attack).
            else if (closing > (rig != null && rig.damage != null ? rig.damage.deadzone : 5f)) CarAttacked(c, AggressionHeat.CarAttack);
            if (rearEnding && c.hostile) { HostileHits++; c.backoff = Mathf.Lerp(tuning.ramBackoff.x, tuning.ramBackoff.y, (float)hostileRng.NextDouble()) * HeatScale(1.5f, 0.5f); }
        }

        /// <summary>The original's cab damage from a car (vehicle_hits_cab 0x14A6C; DECOMP_LOG "follow-up 1–5"): false when
        /// <paramref name="other"/> is not a live car. Only a side hit hurts: (mass / 10) × (the car's speed value / 4) points of 400;
        /// the cab hitting a car's back, head-on hits and a car rear-ending the cab cost nothing.</summary>
        /// <summary>The live car behind a collider, with its position; false for anything else.</summary>
        public bool CarAt(Collider other, out Vector3 pos)
        {
            pos = default;
            if (other == null) return false;
            for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].go == other.gameObject) { pos = cars[i].pos; return true; }
            return false;
        }

        public bool CabCarDamage(Collider other, Vector3 cabForward, out int points)
        {
            points = 0;
            if (other == null) return false;
            Car c = null;
            for (int i = 0; i < cars.Count; i++) if (cars[i].active && cars[i].go == other.gameObject) { c = cars[i]; break; }
            if (c == null) return false;
            // shortcut: the relation test (0x15070) isn't decoded; a side hit is taken as headings more than 45° apart (and not head-on).
            if (Mathf.Abs(Vector3.Dot(new Vector3(cabForward.x, 0, cabForward.z).normalized, c.fwd)) >= 0.7071f) return true;
            int vt = c.kind >= 0 && enemy != null ? enemy.VehicleType(districtIndex, c.kind) : -1;
            int mass = vt >= 0 && vt < 25 ? enemy.Mass(vt) : 15; // shortcut: cars without an ENEMY.ENC kind use 15, a common mass
            int speedValue = (int)(c.speed / 0.75f);             // 12 units/s per speed value, 16 units per metre
            points = mass / 10 * (speedValue / 4);
            return true;
        }

        /// <summary>Knocked off the lane: slide, stop, then steer back. Never into a wall (ray from the lane point, which is
        /// on the road, keeping half a car width clear) and never below the lane's floor (the knock is horizontal).</summary>
        void Knock(Car c, float dt)
        {
            c.knockVel *= Mathf.Exp(-KnockFriction * dt);
            if (c.knockVel.sqrMagnitude < 0.25f) { c.knockVel = Vector3.zero; c.knock = Vector3.MoveTowards(c.knock, Vector3.zero, KnockRecover * dt); }
            var want = c.knock + c.knockVel * dt;
            float len = want.magnitude, half = tuning.colliderSize.x / 2;
            if (len > 1e-4f)
            {
                float best = WallFree(c.pos, want / len, len + half);
                if (best < len + half) { want *= Mathf.Max(0, best - half) / len; c.knockVel = Vector3.zero; KnockClamps++; }
            }
            c.knock = want;
            c.pos += want;
        }

        /// <summary>Distance from the car body at lane point <paramref name="pos"/> to the first wall along dir (cars have bodies,
        /// walls don't), or <paramref name="len"/> when clear.</summary>
        float WallFree(Vector3 pos, Vector3 dir, float len)
        {
            var from = pos + Vector3.up * (tuning.hover + tuning.colliderSize.y / 2);
            int n = Physics.RaycastNonAlloc(from, dir, knockHits, len, ~(1 << HovercabController.QueryOnlyLayer), QueryTriggerInteraction.Ignore);
            float best = len;
            for (int i = 0; i < n; i++) if (knockHits[i].collider.attachedRigidbody == null) best = Mathf.Min(best, knockHits[i].distance);
            return best;
        }

        // ---------- Step 22 Smart / Gentle helpers and reactive heat (OUR DESIGN) ----------
        const float PullAsideOffset = 2.5f, HostileKerbOffset = 1f, TailgateDistance = 10f, TailgateSeconds = 2f, CabPathSeconds = 2.5f, HeatCooldown = 1f;

        /// <summary>The hostile share in effect: the slider (Fixed) or the slider × heat (Reactive).</summary>
        public float EffectiveShare
        {
            get
            {
                var s = Settings;
                if (s == null) return 0;
                return AggressionHeat.Reactive(s) ? s.hostileShare * Heat.Level(s, s.carAi) : s.hostileShare;
            }
        }

        /// <summary>1 in Fixed; in Reactive, from <paramref name="cold"/> at no heat to <paramref name="hot"/> at full heat.</summary>
        float HeatScale(float cold, float hot) => AggressionHeat.Reactive(Settings) ? Mathf.Lerp(cold, hot, Heat.Level(Settings, Profile.id)) : 1f;

        /// <summary>Aggro'd toward the cab (hostile, or a decoded attack in the last 3 s): hitting it is self-defence.</summary>
        static bool Aggro(Car c) => c.hostile || c.aggro > 0;

        /// <summary>The cab drives through junction edge e's cell within the next 2.5 s at its speed and heading (Smart, Gentle).</summary>
        bool CabClaims(int e)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null || Mathf.Abs(cab.speed) < 2f) return false;
            if (Mathf.Abs(cab.position.y - cab.tuning.rideHeight - nodePos[edgeFrom[e]].y) > 4f) return false;
            for (float k = 0; k <= CabPathSeconds; k += 0.5f)
                if (IsRoadCell(cab.position + cab.Forward * (cab.speed * k), out int x, out int y) && x + y * map.Width == edgeCell[e]) return true;
            return false;
        }

        /// <summary>Gentle: true once the cab has followed within 10 m behind, same way, for 2 s.</summary>
        bool PullAside(Car c, float dt)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null) { c.tailgate = 0; return false; }
            var rel = cab.position - c.pos;
            float along = rel.x * c.fwd.x + rel.z * c.fwd.z, lat = Mathf.Abs(rel.x * c.fwd.z - rel.z * c.fwd.x);
            bool behind = Mathf.Abs(rel.y - cab.tuning.rideHeight) < 3f && along < 0 && along > -(TailgateDistance + carLength) && lat < 4f
                          && Vector3.Dot(cab.Forward, c.fwd) > 0.5f;
            c.tailgate = behind ? c.tailgate + dt : 0;
            return c.tailgate > TailgateSeconds;
        }

        /// <summary>A ram or weapon hit on car c by the cab: heat (once per car per second), unless c was aggro'd.</summary>
        void CarAttacked(Car c, float amount)
        {
            if (clock - c.lastHeat < HeatCooldown) return;
            c.lastHeat = clock;
            Heat.Add(Settings, amount, Aggro(c));
        }

        // ---------- Hostile drivers (step 15, BACKLOG Q4 "Original" aggression; behaviour is OUR DESIGN) ----------
        void RollHostile(Car c)
        {
            var s = Settings;
            // The same single draw as step 15 (so Fixed Original is unchanged); Reactive compares it to the heat share every tick.
            c.hostileRoll = s != null && CarAiProfile.For(s.carAi).hostile ? hostileRng.NextDouble() : 1;
            c.hostile = c.hostileRoll < EffectiveShare;
            c.backoff = 0;
            if (c.hostile) c.mineTimer = Mathf.Lerp(tuning.mineInterval.x, tuning.mineInterval.y, (float)hostileRng.NextDouble()) * HeatScale(1.5f, 0.5f);
            c.fireCool = 0; c.burstLeft = 0;
        }

        /// <summary>Cab within the chase radius: ahead -> chase at chaseSpeed and line up on it (rear-end; lunge sideways when
        /// alongside = side ram); behind -> drop a mine now and then, and cut into its path, slowing, when it is close and
        /// following. Returns true while chasing (the cab-follow brake is then skipped). Lanes only: the car keeps its lane edge
        /// and just moves sideways (<see cref="Swerve"/>), and it still brakes for other cars, junctions and peds.</summary>
        bool Hostile(Car c, float dt, ref float cruise, ref float sideWant, ref float sideRate)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null) return false;
            var t = tuning;
            if (c.backoff > 0) c.backoff -= dt;
            var rel = cab.position - c.pos;
            if (Mathf.Abs(rel.y - cab.tuning.rideHeight) > 3f || rel.x * rel.x + rel.z * rel.z > Sq(t.chaseRadius * HeatScale(0.5f, 1.5f))) return false;
            float along = rel.x * c.fwd.x + rel.z * c.fwd.z, lat = rel.x * c.fwd.z - rel.z * c.fwd.x, lim = t.hostileMaxOffset;
            if (along < 0)
            {
                c.mineTimer -= dt;
                if (c.mineTimer <= 0) { c.mineTimer = Mathf.Lerp(t.mineInterval.x, t.mineInterval.y, (float)hostileRng.NextDouble()) * HeatScale(1.5f, 0.5f); DropMine(c); }
                if (along > -t.cutInDistance && cab.speed > 8 && Vector3.Dot(cab.Forward, c.fwd) > 0.5f)
                { sideWant = Mathf.Clamp(c.side + lat, -lim, lim); cruise = Mathf.Min(cruise, cab.speed * 0.6f); }
                return false; // the cab-follow sensor only looks ahead anyway
            }
            if (c.backoff > 0) return false;
            if (Profile.coordinatedHostiles && chaseLeader != null && chaseLeader != c)
            {
                // Smart box-in: not the leader, so come up beside the cab (one body width off its line) and hold its speed.
                float hold = (tuning.colliderSize.x + cab.tuning.bodySize.x) / 2 + 0.5f;
                sideWant = Mathf.Clamp(c.side + lat - (lat >= 0 ? hold : -hold), -lim, lim);
                sideWant = tuning.leftHand ? Mathf.Max(0, sideWant) : Mathf.Min(0, sideWant); // only toward the road's centre, never onto the kerb
                cruise = along > carLength * 3 ? Mathf.Max(cruise, t.chaseSpeed) : Mathf.Max(0, cab.speed + Mathf.Min(2f, along));
                return true;
            }
            cruise = Mathf.Max(cruise, t.chaseSpeed);
            sideWant = Mathf.Clamp(c.side + lat, -lim, lim);
            if (along < (carLength + cab.tuning.bodySize.z) / 2 + 1) sideRate = t.hostileSideSpeed.y;
            return true;
        }

        /// <summary>Moves the hostile sideways offset toward <paramref name="want"/>, never so its body leaves a road cell or
        /// meets a wall (ray from the lane point, which is on the road); calm cars only ever ease back to 0.</summary>
        void Swerve(Car c, float want, float rate, float dt)
        {
            if (want != 0)
            {
                // Step 22: look 1.5 s + 2 m ahead along the edge and ease the offset out before a wall or the road's edge
                // arrives, instead of the clamp below snapping the car up to 3.5 m sideways in one tick.
                // Hostile cars keep within 1 m of the lane on the kerb side: further out is the walkway (peds walked into them).
                float kerb = tuning.leftHand ? -1 : 1;
                if (c.hostile && want * kerb > HostileKerbOffset) want = kerb * HostileKerbOffset;
                float sgn = Mathf.Sign(want), half = tuning.colliderSize.x / 2, lim = Mathf.Abs(want), look = c.speed * 1.5f + 2f;
                var ahead = Eval(c.edge, Mathf.Min(edgeLen[c.edge], c.s + look), out var af);
                var ar = new Vector3(af.z, 0, -af.x);
                // Back on the lane through junctions: a turn swings the offset into the corner walls.
                if (edgeJunction[c.edge] || (c.next >= 0 && edgeJunction[c.next] && edgeLen[c.edge] - c.s < look)) lim = 0;
                else if (!IsRoadCell(ahead + ar * (want + sgn * half), out _, out _)) lim = 0;
                else lim = Mathf.Min(lim, Mathf.Max(0, WallFree(ahead, ar * sgn, lim + half) - half));
                if (lim < Mathf.Abs(c.side)) rate = Mathf.Max(rate, tuning.hostileSideSpeed.y);
                want = sgn * lim;
            }
            float next = Mathf.MoveTowards(c.side, want, rate * dt); // only hostile and pulling-aside cars ask for an offset
            var right = new Vector3(c.fwd.z, 0, -c.fwd.x);
            if (next != 0)
            {
                float sign = Mathf.Sign(next), half = tuning.colliderSize.x / 2, len = Mathf.Abs(next);
                if (!IsRoadCell(c.pos + right * (next + sign * half), out _, out _)) len = Mathf.Max(0, Mathf.Abs(c.side) - rate * dt);
                len = Mathf.Min(len, Mathf.Max(0, WallFree(c.pos, right * sign, len + half) - half));
                next = sign * len;
            }
            c.sideVel = (next - c.side) / dt;
            c.side = next;
            c.pos += right * next;
        }

        // ---------- Original enemy weapons (roadmap B1; docs/TRAFFIC.md "Original weapons") ----------
        void RollWeapons(Car c, int kind, int variant)
        {
            c.kind = kind; c.burstLeft = 0; c.fireCool = 0;
            if (kind < 0 || enemy == null) { c.front = 0; c.rear = 0; return; }
            (c.front, c.rear) = enemy.Weapons(districtIndex, kind, variant);
            c.attack = OriginalAi.AttackFor(enemy.VehicleType(districtIndex, kind));
        }

        bool WeaponsOn => Settings != null && Settings.enemyWeapons && HazardSystem.Instance != null;

        /// <summary>The decoded attack modes: where the cab is in this car's relation zone decides whether it goes flat out
        /// (ram and mine, rival cab) and which weapon it fires, at most once per 6.7 s. Returns true when flat out behind the
        /// cab (it means to ram, so the cab-follow brake is skipped). shortcut: the U-turns of the ram and rival modes are
        /// not done (lane cars only turn at junctions); add them if the lane graph gets mid-edge U-turns.</summary>
        bool OriginalAttack(Car c, float dt, ref float cruise)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null) return false;
            c.fireCool -= dt;
            if (c.burstLeft > 0) TickBurst(c, dt);
            var rel = c.pos - cab.position;
            if (Mathf.Abs(rel.y + cab.tuning.rideHeight) > 3f) return false;
            var f = cab.Forward;
            float step = QuarantineWorld.Metres(OriginalAi.RelationStep);
            float depth = (rel.x * f.x + rel.z * f.z) / step, lat = (rel.x * f.z - rel.z * f.x) / step;
            float cabYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, carYaw = Mathf.Atan2(c.fwd.x, c.fwd.z) * Mathf.Rad2Deg;
            int heading = Mathf.RoundToInt(Mathf.DeltaAngle(cabYaw, carYaw) / 90f) & 3;
            var shot = OriginalAi.Decide(c.attack, depth, lat, heading, out bool flat);
            c.aggro = flat || shot != OriginalAi.Shot.None ? 3f : c.aggro - dt; // attacking: hitting it back is self-defence (step 22)
            // shortcut: "flat out" is our chaseSpeed; the original's cruise cap per car is not decoded.
            if (flat && !c.hostile) { cruise = Mathf.Max(cruise, tuning.chaseSpeed); FlatOutTicks++; }
            if (shot != OriginalAi.Shot.None && c.fireCool <= 0 && c.burstLeft == 0 && WeaponsOn) Fire(c, shot == OriginalAi.Shot.Front);
            return flat && depth < 0;
        }

        /// <summary>Attack mode 6 (0x46E48, follow-up 3, Verified): inside the box the goal is re-picked at random among 0–2 with a
        /// 1 in 32 chance per frame; with the cab as its goal and facing it, the target fires its front weapon (0x227D8). shortcut: the
        /// target drives the lanes instead of steering at the goal, so "facing" is within 15° of the cab.</summary>
        void JobTargetAttack(Car c, float dt)
        {
            c.fireCool -= dt;
            if (c.burstLeft > 0) TickBurst(c, dt);
            if (hostileRng.NextDouble() < dt * tuning.originalFrameRate / 32f) c.jobGoal = hostileRng.Next(3);
            var cab = rig != null ? rig.cab : null;
            if (c.jobGoal != 2 || cab == null || c.fireCool > 0 || c.burstLeft > 0 || !WeaponsOn) return;
            var to = cab.position - c.pos; to.y = 0;
            if (to.sqrMagnitude > 0.01f && Vector3.Angle(new Vector3(c.fwd.x, 0, c.fwd.z), to) < 15f) Fire(c, true);
        }

        float Roll(float a, float b) => Mathf.Lerp(a, b, (float)hostileRng.NextDouble());
        /// <summary>This district's ENEMY.ENC damage word (EnemyTables.*Damage), 0 without the file.</summary>
        public int EnemyDamage(int word) => enemy != null && districtIndex < EnemyTables.Districts ? enemy.Damage(districtIndex, word) : 0;

        void Fire(Car c, bool front)
        {
            float cool = OriginalAi.FireCooldownSeconds;
            if (front)
            {
                var from = Muzzle(c, 1);
                switch (c.front)
                {
                    case OriginalAi.FrontGun.Volley: StartBurst(c, 1); cool = Mathf.Max(cool, 120f / 12f); break; // then F880 (10 s)
                    case OriginalAi.FrontGun.Rocket: HazardSystem.FireEnemy(HazardSystem.ShotKind.Rocket, from, c.fwd, OriginalAi.RocketSpeed, EnemyDamage(EnemyTables.ExplosionDamage)); break;
                    case OriginalAi.FrontGun.Missile: HazardSystem.FireEnemy(HazardSystem.ShotKind.Missile, from, c.fwd, OriginalAi.MissileSpeed, EnemyDamage(EnemyTables.MissileDamage)); break;
                    case OriginalAi.FrontGun.Homing: HazardSystem.FireEnemy(HazardSystem.ShotKind.Homing, from, c.fwd, OriginalAi.HomingSpeed, EnemyDamage(EnemyTables.MissileDamage)); break;
                    default: return; // unarmed: no cooldown
                }
                FrontShots++;
            }
            else
            {
                var from = Muzzle(c, -1);
                switch (c.rear)
                {
                    case OriginalAi.RearWeapon.BombTrail: StartBurst(c, -1); cool = Mathf.Max(cool, (12 + hostileRng.Next(24)) / 12f); break; // F7A8[rand % 24]
                    case OriginalAi.RearWeapon.Spin:
                        // Only on straights. shortcut: the 15-frame spin itself is not drawn; just the backward shot of frame 8.
                        if (c.parked || edgeTurn[c.edge] != TurnKind.Straight) return;
                        var back = Quaternion.Euler(0, Roll(-4, 4), 0) * -c.fwd;
                        HazardSystem.FireEnemy(HazardSystem.ShotKind.Bullet, from, back, OriginalAi.SpinShotSpeed + hostileRng.Next(OriginalAi.SpinShotSpread), EnemyDamage(EnemyTables.SpinShotDamage));
                        cool = Mathf.Max(cool, Roll(10, 15)); break;
                    case OriginalAi.RearWeapon.Rocket: HazardSystem.FireEnemy(HazardSystem.ShotKind.Rocket, from, -c.fwd, OriginalAi.RocketSpeed, EnemyDamage(EnemyTables.ExplosionDamage)); break;
                    case OriginalAi.RearWeapon.Missile: HazardSystem.FireEnemy(HazardSystem.ShotKind.Missile, from, -c.fwd, OriginalAi.MissileSpeed, EnemyDamage(EnemyTables.MissileDamage)); cool = OriginalAi.RearMissileCooldownSeconds; break;
                    case OriginalAi.RearWeapon.Mine: HazardSystem.DropEnemyMine(c.pos - c.fwd * (carLength / 2 + 1), EnemyDamage(EnemyTables.DroppedMineDamage)); break;
                    default: return;
                }
                RearShots++;
            }
            c.fireCool = cool;
        }

        // The volley (attack mode 4, 0x22894) and bomb trail (mode 5, 0x229CC) step a table one entry per frame (DECOMP_LOG follow-up 3,
        // Verified): 99 = no shot, 999 = the end, anything else = a bullet. Volley DS:5B60: frames 2 and 6, straight ahead (offset 0), from
        // muzzles alternating ±20° at 20 units (DS:5B74 / 5B78). Bomb trail DS:5C34: frames 0, 5 and 10, backwards from 40 units behind.
        static readonly short[] VolleyPattern = { 99, 99, 0, 99, 99, 99, 0, 99, 999 }, TrailPattern = { 0, 99, 99, 99, 99, 2, 99, 99, 99, 99, 0, 999 };
        void StartBurst(Car c, int dir) { c.burstDir = dir; c.burstStep = 0; c.burstLeft = (dir > 0 ? VolleyPattern : TrailPattern).Length; c.burstTimer = 0; }

        void TickBurst(Car c, float dt)
        {
            c.burstTimer -= dt;
            if (c.burstTimer > 0) return;
            c.burstTimer = 1f / tuning.originalFrameRate; // one table entry per raw frame
            var pattern = c.burstDir > 0 ? VolleyPattern : TrailPattern;
            short entry = pattern[Mathf.Min(c.burstStep, pattern.Length - 1)];
            c.burstStep++; c.burstLeft--;
            if (entry == 999) { c.burstLeft = 0; return; }
            if (entry == 99 || !WeaponsOn) return;
            var fwd = new Vector3(c.fwd.x, 0, c.fwd.z).normalized;
            Vector3 from, dir;
            if (c.burstDir > 0)
            {
                float side = (c.burstStep & 1) == 0 ? 20f : -20f; // the left and right guns take turns
                from = Muzzle(c, 1) - fwd * 0.5f + Quaternion.Euler(0, side, 0) * fwd * QuarantineWorld.Metres(20);
                dir = Quaternion.Euler(0, entry, 0) * fwd;
            }
            else { from = c.pos - fwd * QuarantineWorld.Metres(40) + Vector3.up * (Muzzle(c, -1).y - c.pos.y); dir = -fwd; }
            HazardSystem.FireEnemy(HazardSystem.ShotKind.Bullet, from, dir, OriginalAi.BulletSpeed, EnemyDamage(EnemyTables.BulletDamage));
            BurstBullets++;
        }
        /// <summary>Bullets fired by volleys and bomb trails (tests).</summary>
        public int BurstBullets { get; private set; }

        void DropMine(Car c)
        {
            var s = Settings;
            if (s == null || s.EffectiveHazards == Hazards.Off) return;
            MinesDropped++;
            MineDropped?.Invoke(c.pos - c.fwd * (carLength / 2 + 1));
        }

        /// <summary>This car's front touching the cab (an AI car running into it; step 15's hostile drivers).</summary>
        void RearEndCheck(Car c)
        {
            var cab = rig != null ? rig.cab : null;
            if (cab == null || cab.tuning == null) return;
            var rel = cab.position - c.pos;
            if (Mathf.Abs(rel.y - cab.tuning.rideHeight) > 2f) return;
            float along = rel.x * c.fwd.x + rel.z * c.fwd.z, latS = rel.x * c.fwd.z - rel.z * c.fwd.x, lateral = Mathf.Abs(latS);
            var b = cab.tuning.bodySize;
            float ca = Mathf.Abs(Vector3.Dot(cab.Forward, c.fwd)), sa = Mathf.Sqrt(Mathf.Max(0, 1 - ca * ca)); // cab box projected on the car's axes
            float alongReach = (carLength + ca * b.z + sa * b.x) / 2, latReach = (tuning.colliderSize.x + sa * b.z + ca * b.x) / 2;
            var normal = c.fwd; var carVel = c.fwd * c.speed;
            var right = new Vector3(c.fwd.z, 0, -c.fwd.x);
            if (c.sideVel != 0) carVel += right * c.sideVel;
            if (along <= 0 || along > alongReach || lateral > latReach)
            {
                // Step 15 side ram: a hostile car beside the cab moving sideways into it.
                if (!c.hostile || Mathf.Abs(along) > alongReach || lateral > latReach || c.sideVel * latS <= 0) return;
                normal = right * Mathf.Sign(latS);
            }
            rearEnding = true;
            cab.ReportImpact(c.go.GetComponent<Collider>(), normal, cab.Forward * cab.speed + cab.shove - carVel);
            rearEnding = false;
        }

        float Corridor(Car c, Vector3 p, float halfWidth)
        {
            var rel = p - c.pos;
            if (Mathf.Abs(rel.y) > 4) return float.MaxValue;
            float along = rel.x * c.fwd.x + rel.z * c.fwd.z;
            if (along <= 0 || along > tuning.sensorRange) return float.MaxValue;
            float lateral = Mathf.Abs(rel.x * c.fwd.z - rel.z * c.fwd.x);
            return lateral > halfWidth ? float.MaxValue : along;
        }

        /// <summary>Any active car within <paramref name="radius"/> of segment ab (pedestrians check before a crosswalk).</summary>
        public bool AnyCarNear(Vector3 a, Vector3 b, float radius)
        {
            var ab = b - a; float len2 = Mathf.Max(1e-4f, ab.sqrMagnitude), r2 = radius * radius;
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (!c.active) continue;
                float t = Mathf.Clamp01(Vector3.Dot(c.pos - a, ab) / len2);
                if ((a + ab * t - c.pos).sqrMagnitude < r2) return true;
            }
            return false;
        }

        /// <summary>Step 22 peds' look before crossing: false when a car (with <paramref name="cars"/>) or the cab (with
        /// <paramref name="cab"/>) is within <paramref name="radius"/> of segment ab, or heading for it and closer in time than
        /// <paramref name="seconds"/> at its speed.</summary>
        public bool GapClear(Vector3 a, Vector3 b, float seconds, float radius, bool cars, bool cab)
        {
            if (cars)
                for (int i = 0; i < this.cars.Count; i++)
                {
                    var c = this.cars[i];
                    if (c.active && !Gap(a, b, c.pos, c.fwd, c.speed, seconds, radius)) return false;
                }
            var rc = rig != null ? rig.cab : null;
            return !cab || rc == null || rc.tuning == null || Gap(a, b, rc.position - Vector3.up * rc.tuning.rideHeight, rc.Forward, Mathf.Abs(rc.speed), seconds, radius);
        }

        static bool Gap(Vector3 a, Vector3 b, Vector3 p, Vector3 fwd, float speed, float seconds, float radius)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            var to = a + ab * t - p;
            if (Mathf.Abs(to.y) > 4f) return true;
            to.y = 0;
            float d = to.magnitude;
            if (d < radius) return false;
            if (Vector3.Dot(to, new Vector3(fwd.x, 0, fwd.z)) < 0.3f * d) return true; // not heading for it
            return (d - radius) / Mathf.Max(speed, 0.5f) >= seconds;
        }

        // Lane walking for scripted drivers (batch tests).
        public int RandomLaneEdge(Random r) => eligible[r.Next(eligible.Length)];
        public int NextLaneEdge(int e) => ChooseNext(e);
        public float LaneEdgeLength(int e) => edgeLen[e];

        float StopSpeed(float distance) => distance <= 0 ? 0 : Mathf.Sqrt(2 * tuning.brake * distance);
        static float Sq(float x) => x * x;

        void Place(Car c, float alpha)
        {
            var p = Vector3.Lerp(c.prevPos, c.pos, alpha);
            var f = Vector3.Slerp(c.prevFwd, c.fwd, alpha);
            p.y += tuning.hover; // lane Y is the floor
            c.go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(f.sqrMagnitude > 1e-6f ? f : Vector3.forward, Vector3.up));
        }

        /// <summary>Points every billboard at <paramref name="cameraPos"/> now (batch renders; play mode does it in LateUpdate).</summary>
        public void FaceAll(Vector3 cameraPos)
        {
            for (int i = 0; i < cars.Count; i++) if (cars[i].active) cars[i].billboard.Face(cameraPos);
            for (int i = 0; i < blimps.Count; i++) blimps[i].bb.Face(cameraPos);
            if (peds != null) peds.FaceAll(cameraPos);
        }

        /// <summary>Snaps transforms to the latest tick (batch).</summary>
        public void SyncTransforms()
        {
            for (int i = 0; i < cars.Count; i++) if (cars[i].active) Place(cars[i], 1);
            if (peds != null) peds.Place(1);
            UpdateBlimpTransforms();
            Physics.SyncTransforms();
        }

        // ---------- Blimps (BACKLOG Q7, our design: slow drift at altitude, turning back at the district edge) ----------
        void SetBlimpsActive(bool on)
        {
            if (blimpBank == null) return;
            if (on && blimps.Count == 0)
                for (int i = 0; i < tuning.blimps; i++)
                {
                    var go = new GameObject("Blimp " + i, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(transform, false);
                    var b = new Blimp { bb = go.AddComponent<DirectionalBillboard>(), yaw = (float)rng.NextDouble() * 360,
                        speed = Mathf.Lerp(tuning.blimpSpeed.x, tuning.blimpSpeed.y, (float)rng.NextDouble()) };
                    var n = nodePos[edgeFrom[eligible[rng.Next(eligible.Length)]]];
                    b.pos = new Vector3(n.x, n.y + Mathf.Lerp(tuning.blimpAltitude.x, tuning.blimpAltitude.y, (float)rng.NextDouble()), n.z);
                    b.bb.Init(blimpBank, rng.Next(blimpBank.Colours), material);
                    blimps.Add(b);
                }
            for (int i = 0; i < blimps.Count; i++) { bool want = on && blimps[i].dead <= 0; if (blimps[i].bb.gameObject.activeSelf != want) blimps[i].bb.gameObject.SetActive(want); }
        }

        void TickBlimps(float dt)
        {
            for (int i = 0; i < blimps.Count; i++)
            {
                var b = blimps[i];
                if (b.dead > 0) { ReviveBlimp(b, dt); continue; }
                b.yaw += ((float)rng.NextDouble() - 0.5f) * 4f * dt; // slow wander
                var f = Quaternion.Euler(0, b.yaw, 0) * Vector3.forward;
                var next = b.pos + f * (b.speed * dt);
                if (next.x < districtMin.x || next.x > districtMax.x || next.z < districtMin.z || next.z > districtMax.z) b.yaw += 180 * dt; // turn back
                else b.pos = next;
            }
        }

        void UpdateBlimpTransforms()
        {
            for (int i = 0; i < blimps.Count; i++)
                blimps[i].bb.transform.SetPositionAndRotation(blimps[i].pos, Quaternion.Euler(0, blimps[i].yaw, 0));
        }

        // ---------- Lane gizmos ----------
        public void SetLanesVisible(bool on)
        {
            showLanes = on;
            if (on && lanesGo == null && Ready) lanesGo = BuildLaneMesh(transform);
            if (lanesGo != null) lanesGo.SetActive(on);
        }

        GameObject BuildLaneMesh(Transform parent)
        {
            var v = new List<Vector3>(); var col = new List<Color32>(); var idx = new List<int>();
            var lift = Vector3.up * 0.3f;
            void Line(Vector3 a, Vector3 b, Color32 c) { idx.Add(v.Count); v.Add(a + lift); col.Add(c); idx.Add(v.Count); v.Add(b + lift); col.Add(c); }
            for (int e = 0; e < edgeFrom.Length; e++)
            {
                var c = !edgeEligible[e] ? new Color32(120, 120, 120, 255) : edgeTurn[e] == TurnKind.Straight ? new Color32(80, 255, 80, 255)
                    : edgeTurn[e] == TurnKind.Right ? new Color32(80, 200, 255, 255) : edgeTurn[e] == TurnKind.Left ? new Color32(255, 160, 40, 255) : new Color32(255, 60, 200, 255);
                const int segs = 6;
                var prev = Eval(e, 0, out _);
                for (int k = 1; k <= segs; k++) { var p = Eval(e, edgeLen[e] * k / segs, out _); Line(prev, p, c); prev = p; }
                var tip = Eval(e, edgeLen[e] * 0.75f, out var tan);
                var side = Vector3.Cross(Vector3.up, tan);
                Line(tip, tip - tan * 1.5f + side * 0.8f, c); Line(tip, tip - tan * 1.5f - side * 0.8f, c);
            }
            var white = new Color32(255, 255, 255, 255);
            foreach (var p in nodePos) { Line(p - Vector3.right * 0.5f, p + Vector3.right * 0.5f, white); Line(p - Vector3.forward * 0.5f, p + Vector3.forward * 0.5f, white); }
            var mesh = new Mesh { name = "Lanes", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetIndices(idx, MeshTopology.Lines, 0);
            var go = new GameObject("Lane Graph", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // vertices are world positions
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = new Material(tuning.lineShader != null ? tuning.lineShader : Shader.Find("Quarantine/DebugLines")) { hideFlags = HideFlags.DontSave };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}
