using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;
using Random = System.Random;

namespace Quarantine
{
    /// <summary>
    /// Ambient pedestrians on the Formats SidewalkGraph (docs/TRAFFIC.md "Pedestrians"). Our own behaviour; the original's
    /// ped AI is not recovered. Peds wander node to node at walk speed (walk frames advance with distance walked), sometimes
    /// stand for a few seconds, take crosswalks only when no car is near, and scatter from the cab when it comes close and
    /// fast (they run along the graph, so never into walls). A few stand at the kerb waving (the hail frames). The Original
    /// profile instead spawns the decoded mix (standing figures, walkers that jaywalk, armed thugs; PedCombat.cs has the thugs,
    /// gunners, grenadiers and rooftop droppers). The cab can hit them (step 14, PedHits.cs). Ticked by TrafficSystem before the cars, which brake
    /// for peds via <see cref="GapAhead"/>. Pooled; Tick allocates nothing.
    /// </summary>
    public sealed partial class PedestrianSystem : MonoBehaviour
    {
        public TrafficTuning tuning;
        public PlayerRig rig;
        public TrafficSystem traffic;

        public int LivePeds { get; private set; }
        public int TargetPeds { get; private set; }
        public int FleeEvents { get; private set; }
        public int Fleeing { get; private set; }
        public int Hailing { get; private set; }
        public int Waiting { get; private set; }
        public string Status { get; private set; } = "not initialised";
        public bool Ready => nodePos != null && spawnable != null && spawnable.Length > 0;
        public WalkProbe Probe { get; private set; }
        public SidewalkGraph Graph { get; private set; }

        public enum State { Walk, Idle, Hail, Wait, Stumble, Jaywalk }

        public sealed class Ped
        {
            public GameObject go;
            public DirectionalBillboard bb;
            public bool active, fleeing;
            public int walker, edge, from, to, pending;
            public float s, speed, timer, waited, anim, fleeUntil;
            public State state;
            /// <summary>Roadmap B2: the MAP cell of the marker this ped came from (-1 = ambient).</summary>
            public int markerCell = -1;
            /// <summary>Step 25: a Campaign waiting fare from markers 60–63 (it hails until boarded).</summary>
            public bool fareMarker;
            /// <summary>Step 27: spawned by a special job (its kills count toward the job).</summary>
            public bool jobTarget;
            /// <summary>Pedestrian combat (Original): who fights, the time to the next attack, the running sequence (0 none,
            /// 1 shoot, 2 throw, 3 hold after a throw), its clock and frame, and the height still to fall (dropped thugs).</summary>
            public OriginalAi.PedCombat combat;
            public float combatTimer, seqTime, drop, dropVel;
            public int seq, seqFrame;
            /// <summary>Step 22 Smart: the wreck this ped last gathered at, and whether it already waved at a slowing cab.</summary>
            public int gathered;
            public bool kerbHailed;
            public Vector3 pos, prevPos, fwd;
        }

        public readonly List<Ped> peds = new List<Ped>();

        Vector3[] nodePos;
        int[] adjStart, adjList, edgeA, edgeB;
        bool[] edgeCross, nodeKerb;
        float[] edgeLen;
        int[] spawnable;              // nodes in components of at least minWalkIsland
        int[] near; int nearCount;    // spawnable nodes inside the radius (refreshed every second)
        SpriteBank[] banks;
        Material material;
        Random rng = new Random(99);
        float countTimer, clock;
        Camera viewCam;
        readonly Plane[] frustum = new Plane[6];
        Vector3 lastCab; bool haveCab;
        // Step 22: the cab slow and near enough to hail (Smart), and the latest wreck or corpse (Smart peds gather at it).
        bool cabSlow; Vector3 wreckPos; float wreckUntil = -1; int wreckId;
        public int GatherEvents { get; private set; }
        public int KerbHails { get; private set; }
        const float GatherNear = 12f, GatherFar = 60f, WreckSeconds = 40f, KerbHailRange = 40f, KerbHailSpeed = 8f, KerbHailChance = 0.25f;

        // Spatial grid (unity XZ, 16 m cells) of active peds, rebuilt every tick for the cars' sensors.
        const float GridCell = 16f;
        Vector3 gridMin; int gridW, gridH;
        int[] gridHead, pedNext, touched; int touchedCount;

        GameSettings Settings => rig != null ? rig.Settings : null;

        /// <summary>The pedestrian AI profile in effect (step 22), from GameSettings.pedAi each tick.</summary>
        public PedAiProfile Profile { get; private set; } = PedAiProfile.Calm;
        // Original profile: spawnable nodes per MAP cell, the district's PED series, spawn cadence.
        TrafficMap cellMap;
        int[][] cellNodes;
        int district, seriesBank;
        float originalTimer;

        void OnDestroy()
        {
            if (banks != null) foreach (var b in banks) if (b != null) Destroy(b.Texture);
            if (material != null) Destroy(material);
            DestroyGore();
        }

        public void Init(GameData g, DistrictInfo d, TrafficMap map, DistrictMesh mesh, int seed = 99)
        {
            rng = new Random(seed);
            foreach (var p in peds) Release(p);
            ClearCorpses(); haveCab = false;
            Probe = new WalkProbe((x, y) => mesh.BuildCell(x, y), map.Width, map.Height);
            Graph = SidewalkGraph.Build(map, Probe);
            var gr = Graph;
            int n = gr.Nodes.Count, m = gr.Edges.Count;
            nodePos = new Vector3[n]; nodeKerb = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var nd = gr.Nodes[i];
                nodePos[i] = QuarantineWorld.Position(new NVec3(nd.X, nd.Y, nd.Z));
                nodeKerb[i] = map.IsRoad(nd.CellX, nd.CellY);
            }
            edgeA = new int[m]; edgeB = new int[m]; edgeCross = new bool[m]; edgeLen = new float[m];
            for (int e = 0; e < m; e++)
            {
                var ed = gr.Edges[e];
                edgeA[e] = ed.A; edgeB[e] = ed.B; edgeCross[e] = ed.Crosswalk; edgeLen[e] = Mathf.Max(0.01f, Vector3.Distance(nodePos[ed.A], nodePos[ed.B]));
            }
            adjStart = new int[n + 1];
            var tmp = new List<int>();
            for (int i = 0; i < n; i++) { adjStart[i] = tmp.Count; foreach (int e in gr.EdgesOf(i)) tmp.Add(e); }
            adjStart[n] = tmp.Count; adjList = tmp.ToArray();
            var comp = gr.Components(out var sizes);
            var sp = new List<int>();
            for (int i = 0; i < n; i++) if (sizes[comp[i]] >= tuning.minWalkIsland) sp.Add(i);
            spawnable = sp.ToArray();
            near = new int[spawnable.Length];
            cellMap = map; district = d.Index;
            seriesBank = Math.Max(0, Array.IndexOf(PedSprites.Series, OriginalAi.PedSeries(d.Index)));
            var lists = new List<int>[map.Width * map.Height];
            foreach (int i in spawnable) { var nd = gr.Nodes[i]; if (nd.CellX >= 0 && nd.CellY >= 0 && nd.CellX < map.Width && nd.CellY < map.Height) (lists[nd.CellX + nd.CellY * map.Width] ??= new List<int>()).Add(i); }
            cellNodes = new int[lists.Length][];
            for (int i = 0; i < lists.Length; i++) cellNodes[i] = lists[i]?.ToArray() ?? Array.Empty<int>();

            var a = QuarantineWorld.Position(new NVec3(0, 0, 0));
            var b = QuarantineWorld.Position(new NVec3(map.Width * DistrictLayout.CellSize, map.Height * DistrictLayout.CellSize, 0));
            gridMin = Vector3.Min(a, b);
            var size = Vector3.Max(a, b) - gridMin;
            gridW = Mathf.CeilToInt(size.x / GridCell) + 1; gridH = Mathf.CeilToInt(size.z / GridCell) + 1;
            gridHead = new int[gridW * gridH];
            for (int i = 0; i < gridHead.Length; i++) gridHead[i] = -1;
            touched = new int[64]; touchedCount = 0;
            pedNext = new int[64];

            if (spawnable.Length == 0) { Status = $"{d.Stem}: no walkways"; return; }
            if (banks == null)
            {
                float mpp = QuarantineWorld.Metres(tuning.unitsPerPixel) * tuning.pedScale;
                var pal = g.GetPalette(d);
                banks = new SpriteBank[PedSprites.Series.Length];
                for (int i = 0; i < banks.Length; i++) banks[i] = PedSprites.Build(g, PedSprites.Series[i], pal, mpp);
                material = new Material(tuning.vehicleShader != null ? tuning.vehicleShader : Shader.Find("Quarantine/Vehicle")) { name = "Pedestrians", hideFlags = HideFlags.DontSave };
                BuildGore(g, pal, mpp);
            }
            Status = $"{d.Stem}: {n} walk nodes, {m} edges ({Count(edgeCross)} crosswalks), {spawnable.Length} spawnable; dropped {gr.DroppedNodes} nodes / {gr.DroppedEdges} edges";
        }

        static int Count(bool[] a) { int k = 0; foreach (bool b in a) if (b) k++; return k; }

        /// <summary>Ped height in metres (walker A, front walk frame incl. shadow).</summary>
        public float StandingHeight(GameData g) => PedSprites.StandingPixels(g, "H") * QuarantineWorld.Metres(tuning.unitsPerPixel) * tuning.pedScale;

        // ---------- Spawning ----------
        Vector3 CameraPos() => viewCam != null ? viewCam.transform.position : rig != null && rig.cam != null ? rig.cam.transform.position : Vector3.zero;

        bool InView(Vector3 p)
        {
            if (viewCam == null) return false;
            for (int i = 0; i < 6; i++) if (frustum[i].GetDistanceToPoint(p) < -2f) return false;
            return true;
        }

        void ComputeTarget()
        {
            var s = Settings;
            float radius = s?.pedRadius ?? 250, r2 = radius * radius;
            var c = CameraPos();
            nearCount = 0;
            for (int i = 0; i < spawnable.Length; i++)
            {
                var d = nodePos[spawnable[i]] - c; d.y = 0;
                if (radius <= 0 || d.sqrMagnitude < r2) near[nearCount++] = spawnable[i];
            }
            TargetPeds = Mathf.Min(Mathf.Clamp(s?.pedMax ?? 150, 0, 1000), Mathf.RoundToInt((s?.pedDensity ?? 0.05f) * nearCount));
        }

        bool TrySpawn(bool outOfView)
        {
            if (nearCount == 0) return false;
            int node = near[rng.Next(nearCount)];
            var p = nodePos[node];
            float clear = tuning.pedSpawnClearance;
            if ((p - CameraPos()).sqrMagnitude < clear * clear) return false;
            if (outOfView && InView(p)) return false;
            int deg = adjStart[node + 1] - adjStart[node];
            if (deg == 0) return false;
            int e = adjList[adjStart[node] + rng.Next(deg)];
            if (edgeCross[e]) return false; // never start on the roadway
            var ped = FreePed();
            if (ped == null) return false;
            ped.edge = e; ped.from = node; ped.to = Other(e, node); ped.s = 0;
            ped.speed = tuning.walkSpeed + ((float)rng.NextDouble() * 2 - 1) * tuning.walkSpeedSpread;
            ped.state = State.Walk; ped.fleeing = false; ped.anim = (float)rng.NextDouble() * 2; ped.timer = 0; ped.pending = -1; ped.gathered = 0; ped.kerbHailed = false;
            // step 17: hailers only with fares on
            if (nodeKerb[node] && (Settings == null || Settings.fares) && !CampaignState.Active && rng.NextDouble() < tuning.hailShare) { ped.state = State.Hail; ped.timer = Range(tuning.hailSeconds); }
            ped.walker = rng.Next(PedSprites.Walkers);
            var bank = banks[rng.Next(banks.Length)];
            ped.bb.Init(bank, rng.Next(bank.Colours), material);
            UpdatePos(ped);
            ped.prevPos = ped.pos;
            ped.active = true;
            ped.go.SetActive(true);
            Place(ped, 1);
            LivePeds++;
            return true;
        }

        // ---------- Original profile: spawn window (step 11 decode, docs/TRAFFIC.md "Original AI") ----------
        int CellOfPos(Vector3 p, out int cy)
        {
            var e = DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
            cy = Mathf.FloorToInt(e.Y / DistrictLayout.CellSize);
            return Mathf.FloorToInt(e.X / DistrictLayout.CellSize);
        }

        /// <summary>Retire peds 6+ cells from the cab; every 5 original frames, if one of 10 slots is free, spawn one 4–5 road
        /// cells ahead along the cab's heading on a TRIGDAT ped block (0x25828).</summary>
        void OriginalWindowTick(float dt)
        {
            int cx = CellOfPos(traffic != null ? traffic.CabOrCamera() : CameraPos(), out int cy);
            TargetPeds = Mathf.Min(Mathf.Clamp(Settings?.pedMax ?? 150, 0, 1000), OriginalAi.PedSlots);
            originalTimer += dt;
            float interval = OriginalAi.ScannerPhases / Mathf.Max(1f, tuning.originalFrameRate);
            while (originalTimer >= interval)
            {
                originalTimer -= interval;
                if (LivePeds + (traffic != null ? traffic.LiveMarkerCars : 0) < TargetPeds) TrySpawnOriginal(cx, cy);
            }
        }

        /// <summary>Original spawn tries that failed: road walk, TRIGDAT class, no walkway node in the cell, other.</summary>
        public readonly int[] OriginalSpawnFails = new int[4];

        /// <summary>After moving, as the original does: retire peds 6+ cells from the cab.</summary>
        void RetireFarPeds()
        {
            int cx = CellOfPos(traffic != null ? traffic.CabOrCamera() : CameraPos(), out int cy);
            for (int i = 0; i < peds.Count; i++)
            {
                var p = peds[i];
                if (!p.active) continue;
                int x = CellOfPos(p.pos, out int y);
                if (OriginalAi.Retire(x - cx, y - cy)) Release(p);
            }
        }

        /// <summary>Debug: road cells, and those on a TRIGDAT ped block (where Original peds may spawn).</summary>
        public (int road, int ped) PedRoadCells()
        {
            int road = 0, ped = 0;
            for (int y = 0; y < cellMap.Height; y++)
                for (int x = 0; x < cellMap.Width; x++)
                    if (cellMap.IsRoad(x, y)) { road++; if (traffic != null && OriginalAi.PedsMaySpawn(traffic.SpawnClass(x, y))) ped++; }
            return (road, ped);
        }

        /// <summary>Ambient peds the Original spawn window has placed (tests).</summary>
        public int OriginalSpawned { get; private set; }

        bool TrySpawnOriginal(int cx, int cy)
        {
            int side = traffic != null ? traffic.CabSide() : 0;
            int steps = OriginalAi.PedSpawnCellsMin + rng.Next(OriginalAi.PedSpawnCellsMax - OriginalAi.PedSpawnCellsMin + 1);
            if (!OriginalAi.WalkRoad(cellMap, cx, cy, side, steps, rng, out int ex, out int ey)) { OriginalSpawnFails[0]++; return false; }
            if (traffic != null && !OriginalAi.PedsMaySpawn(traffic.SpawnClass(ex, ey))) { OriginalSpawnFails[1]++; return false; }
            var nodes = cellNodes[ex + ey * cellMap.Width];
            if (nodes.Length == 0) { OriginalSpawnFails[2]++; return false; }
            int node = nodes[rng.Next(nodes.Length)];
            int deg = adjStart[node + 1] - adjStart[node];
            if (deg == 0) return false;
            int e = adjList[adjStart[node] + rng.Next(deg)];
            if (edgeCross[e]) { OriginalSpawnFails[3]++; return false; }
            if (Spawn(node, e, OriginalAi.RollPed(rng.Next(3), district), -1) == null) return false;
            OriginalSpawned++;
            return true;
        }

        /// <summary>Roadmap B2: a marker pedestrian (42/45 armed, 43 standing) on a walkway node of MAP cell (x, y). False
        /// when the 10 ped slots are full, the profile is not Original, or the cell has no usable node.</summary>
        public bool SpawnMarkerPed(int x, int y, OriginalAi.MarkerActor what) => SpawnInCell(x, y, what, x + y * cellMap.Width) != null;

        /// <summary>Step 25: a Campaign waiting fare (markers 60–63) on a walkway node of its cell, hailing until the cab picks it up.
        /// Spawns under any ped AI profile (fares are the campaign's core loop). False when the cell has no walkway or the cap is full.</summary>
        /// <summary>Step 27 kill jobs: kills of job-spawned peds since the job began.</summary>
        public int JobKills;

        /// <summary>Step 27: an armed thug for a special job (RING O TREES and the other crowd kinds) on a walkway node of cell (x, y),
        /// under any ped AI profile. Dropped from above like the original's job spawners (0x20DD4 / 0x2106C / 0x212B0 spawn a
        /// type 6 that lands as a type-8 thug facing the cab). shortcut: onto a walkway node; the original drops anywhere in its area.</summary>
        public bool SpawnJobThug(int x, int y)
        {
            var p = SpawnInCell(x, y, OriginalAi.MarkerActor.ArmedThug, -1, anyProfile: true);
            if (p == null) return false;
            p.jobTarget = true;
            p.drop = QuarantineWorld.Metres(OriginalAi.DropHeight); p.dropVel = 0;
            Place(p, 1);
            ThugsDropped++;
            return true;
        }

        public bool SpawnFareHailer(int x, int y, int cell)
        {
            var p = SpawnInCell(x, y, OriginalAi.MarkerActor.Fare, cell, anyProfile: true);
            if (p == null) return false;
            p.state = State.Hail; p.timer = float.MaxValue; p.fareMarker = true;
            return true;
        }

        Ped SpawnInCell(int x, int y, OriginalAi.MarkerActor what, int markerCell, bool anyProfile = false)
        {
            // Fares (anyProfile) skip the ambient cap: at most one per fare-marker cell, and only inside the original's window.
            if ((!Profile.originalWindow && !anyProfile) || (!anyProfile && LivePeds + (traffic != null ? traffic.LiveMarkerCars : 0) >= TargetPeds) || x < 0 || y < 0 || x >= cellMap.Width || y >= cellMap.Height) return null;
            var nodes = cellNodes[x + y * cellMap.Width];
            if (nodes.Length == 0) return null;
            int node = nodes[rng.Next(nodes.Length)];
            int deg = adjStart[node + 1] - adjStart[node];
            if (deg == 0) return null;
            int e = adjList[adjStart[node] + rng.Next(deg)];
            if (edgeCross[e]) return null;
            var ped = Spawn(node, e, what == OriginalAi.MarkerActor.ArmedThug ? OriginalAi.PedKind.Armed : OriginalAi.PedKind.Standing, markerCell);
            if (ped == null) return null;
            if (what == OriginalAi.MarkerActor.Gunner || what == OriginalAi.MarkerActor.Grenadier)
            {
                // shortcut: gunners and grenadiers stand on a walkway node and draw as armed walkers (the original's type-5/9
                // frames are not mapped yet).
                ped.combat = what == OriginalAi.MarkerActor.Gunner ? OriginalAi.PedCombat.Gunner : OriginalAi.PedCombat.Grenadier;
                ped.walker = 0;
                ped.combatTimer = what == OriginalAi.MarkerActor.Gunner ? OriginalAi.GunnerFirstWaitFrames / CombatFps : 0;
            }
            return ped;
        }

        public bool MarkerInUse(int cell)
        {
            for (int i = 0; i < peds.Count; i++) if (peds[i].active && peds[i].markerCell == cell) return true;
            for (int i = 0; i < droppers.Count; i++) if (droppers[i].active && droppers[i].cell == cell) return true;
            return false;
        }

        Ped Spawn(int node, int e, OriginalAi.PedKind kind, int markerCell)
        {
            var ped = FreePed();
            if (ped == null) return null;
            ped.markerCell = markerCell;
            ped.fareMarker = false; ped.jobTarget = false;
            ped.combat = kind == OriginalAi.PedKind.Armed ? OriginalAi.PedCombat.Thug : OriginalAi.PedCombat.None;
            ped.seq = 0; ped.combatTimer = 0; ped.drop = ped.dropVel = 0;
            ped.edge = e; ped.from = node; ped.to = Other(e, node); ped.s = 0;
            ped.fleeing = false; ped.anim = (float)rng.NextDouble() * 2; ped.pending = -1; ped.gathered = 0; ped.kerbHailed = false;
            // Walkers draw from the series' second file (our walker B), armed peds from the first (walker A).
            ped.walker = kind == OriginalAi.PedKind.Walker ? 1 : kind == OriginalAi.PedKind.Armed ? 0 : rng.Next(PedSprites.Walkers);
            ped.speed = QuarantineWorld.Metres((kind == OriginalAi.PedKind.Armed ? OriginalAi.ThugSpeed : OriginalAi.WalkerSpeed) * OriginalAi.UnitsPerSecondPerSpeed);
            if (kind == OriginalAi.PedKind.Standing) { ped.state = State.Idle; ped.timer = float.PositiveInfinity; }
            else { ped.state = State.Walk; ped.timer = 0; }
            var bank = banks[seriesBank];
            ped.bb.Init(bank, rng.Next(bank.Colours), material);
            UpdatePos(ped);
            ped.prevPos = ped.pos;
            ped.active = true;
            ped.go.SetActive(true);
            Place(ped, 1);
            LivePeds++;
            return ped;
        }

        Ped FreePed()
        {
            for (int i = 0; i < peds.Count; i++) if (!peds[i].active) return peds[i];
            if (peds.Count >= 1000) return null;
            var go = new GameObject("Ped " + peds.Count, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            var p = new Ped { go = go, bb = go.AddComponent<DirectionalBillboard>() };
            peds.Add(p);
            if (pedNext.Length < peds.Count) Array.Resize(ref pedNext, peds.Count * 2); // pool growth only
            if (touched.Length < peds.Count) Array.Resize(ref touched, peds.Count * 2);
            return p;
        }

        /// <summary>Step 17: a hailer gets into the cab (it leaves the street).</summary>
        public void Board(Ped p) => Release(p);

        void Release(Ped p)
        {
            if (!p.active) return;
            p.active = false;
            p.go.SetActive(false);
            LivePeds--;
        }

        // ---------- Tick ----------
        public void Tick(float dt, Camera cam)
        {
            if (!Ready) return;
            viewCam = cam;
            if (cam != null) GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            clock += dt;
            var s = Settings;
            ClearGrid();
            if (s != null && !s.pedestrians)
            {
                for (int i = 0; i < peds.Count; i++) Release(peds[i]);
                ClearCorpses();
                TargetPeds = 0; Fleeing = Hailing = Waiting = 0;
                return;
            }
            Profile = PedAiProfile.For(s != null ? s.pedAi : AiProfile.Calm);
            if (Profile.originalWindow) { OriginalWindowTick(dt); TickDroppers(dt); }
            else
            {
                ClearDroppers();
                countTimer -= dt;
                if (countTimer <= 0) { countTimer = 1; ComputeTarget(); }

                float radius = s?.pedRadius ?? 250;
                var camPos = CameraPos();
                bool trimmed = false;
                for (int i = 0; i < peds.Count; i++)
                {
                    var p = peds[i];
                    if (!p.active) continue;
                    var d = p.pos - camPos; d.y = 0;
                    if (radius > 0 && d.sqrMagnitude > radius * radius * 1.3f) Release(p);
                    else if (!trimmed && LivePeds > TargetPeds && !InView(p.pos)) { Release(p); trimmed = true; }
                }
                for (int k = 0; k < 4 && LivePeds < TargetPeds; k++) TrySpawn(true);
            }

            // The cab is a threat when close and fast (velocity from its motion, so a scripted or teleported cab counts too).
            bool threat = false, hits = false; Vector3 cabPos = Vector3.zero, prevCab = Vector3.zero; float v = 0, hitV = 0;
            if (rig != null && rig.cab != null)
            {
                cabPos = rig.cab.position;
                prevCab = haveCab ? lastCab : cabPos;
                v = haveCab ? Vector3.Distance(new Vector3(cabPos.x, 0, cabPos.z), new Vector3(lastCab.x, 0, lastCab.z)) / dt : 0;
                threat = Profile.flee && v > tuning.fleeCabSpeed / Profile.fleeScale && v < MaxHitSpeed; // a teleport is not a threat
                hits = (s == null || s.pedHits) && v < MaxHitSpeed; // faster = a teleport (respawn, district switch), not a drive
                // The cab's own speed when it has one: in play mode it ticks on its own clock, so the motion per ped tick
                // jitters (0, then twice). Scripted (teleported) cabs have none, so their motion counts.
                hitV = Mathf.Abs(rig.cab.speed) > 0.01f ? Mathf.Abs(rig.cab.speed) : v;
                lastCab = cabPos; haveCab = true;
            }
            cabSlow = rig != null && rig.cab != null && hitV < KerbHailSpeed;
            // Gentle flees from twice as far; heat (Reactive) widens it up to twice again.
            float fleeR = tuning.fleeRadius * Profile.fleeScale * (1 + (traffic != null ? traffic.Heat.Level(s, Profile.id) : 0));

            Fleeing = Hailing = Waiting = 0;
            for (int i = 0; i < peds.Count; i++)
            {
                var p = peds[i];
                if (!p.active) continue;
                p.prevPos = p.pos;
                if (threat)
                {
                    var d = p.pos - cabPos;
                    if (Mathf.Abs(d.y) < 6 && d.x * d.x + d.z * d.z < fleeR * fleeR) StartFlee(p, cabPos);
                }
                if (hits && TryHit(p, prevCab, cabPos, hitV)) continue; // killed: released, now a corpse
                if (Combat(p, dt)) { AddToGrid(i); Animate(p); continue; } // shooting, throwing or still falling: stands
                if (p.fleeing && clock > p.fleeUntil) p.fleeing = false;
                if (Profile.originalWindow) TryJaywalk(p, dt);
                Step(p, dt, cabPos);
                if (p.fleeing) Fleeing++;
                if (p.state == State.Hail) Hailing++;
                if (p.state == State.Wait) Waiting++;
                AddToGrid(i);
                Animate(p);
            }
            if (Profile.originalWindow) RetireFarPeds(); // a retired ped may still be in this tick's sensor grid: harmless, it is gone next tick
            TickCorpses();
        }

        void StartFlee(Ped p, Vector3 cab)
        {
            if (p.fareMarker) return; // step 25: a waiting fare keeps hailing (the original's type-10 actor never runs)
            if (!p.fleeing) FleeEvents++;
            p.fleeing = true;
            p.fleeUntil = clock + tuning.fleeLinger;
            if (p.state != State.Walk) { p.state = State.Walk; p.pending = -1; }
            // Running toward the cab along this edge: turn round (still on the same edge, so still on the walkway).
            var dir = nodePos[p.to] - p.pos;
            if (dir.x * (cab.x - p.pos.x) + dir.z * (cab.z - p.pos.z) > 0) { (p.from, p.to) = (p.to, p.from); p.s = edgeLen[p.edge] - p.s; }
        }

        void Step(Ped p, float dt, Vector3 cab)
        {
            switch (p.state)
            {
                case State.Idle:
                case State.Hail:
                    if (p.state == State.Hail && Profile.kerbHail && CabNear(p.pos, KerbHailRange) && cabSlow) return; // Smart: keep waving at a slow cab
                    p.timer -= dt;
                    if (p.timer <= 0) p.state = State.Walk;
                    return;
                case State.Stumble: // shoved: startled for a moment, then runs from the cab instead of walking back into it
                    p.timer -= dt;
                    if (p.timer <= 0) { p.state = State.Walk; StartFlee(p, cab); }
                    return;
                case State.Wait: // standing at the end of p.edge (node p.to) until the crosswalk p.pending is clear
                    p.waited += dt; p.timer -= dt;
                    if (p.timer > 0) return;
                    p.timer = 0.25f;
                    int go = CrossClear(p.pending) ? p.pending : p.waited > 10 ? Choose(p, p.to, cab, avoidCross: true) : -1;
                    if (go < 0) return;
                    Enter(p, go, p.to); p.s = 0; p.state = State.Walk;
                    break;
                case State.Jaywalk:
                    StepJaywalk(p, dt, cab);
                    return;
            }
            // On a crosswalk, hold while a car body stands across the next step (a car that braked for us late, or one waiting at a
            // junction): walking on would go through it. The car isn't braking for a ped beside it, so it leaves and we go on.
            if (!p.fleeing && edgeCross[p.edge] && traffic != null)
            {
                var ahead = nodePos[p.to] - p.pos; ahead.y = 0;
                if (ahead.sqrMagnitude > 0.01f) { ahead.Normalize(); if (traffic.AnyCarNear(p.pos + ahead * 0.3f, p.pos + ahead * 1.3f, CarBodyAhead)) { UpdatePos(p); return; } }
            }
            float speed = p.fleeing ? tuning.fleeSpeed : p.speed;
            p.s += speed * dt;
            p.anim += speed * dt / tuning.strideLength;
            int guard = 0;
            while (p.s >= edgeLen[p.edge] && guard++ < 4)
            {
                p.s -= edgeLen[p.edge];
                int at = p.to;
                if (SmartStop(p, at)) { p.s = edgeLen[p.edge]; break; }
                int next = Choose(p, at, cab);
                if (next < 0) { p.s = 0; break; }
                if (edgeCross[next] && !CrossClear(next))
                {
                    if (p.fleeing) { next = Choose(p, at, cab, avoidCross: true); if (next < 0) { p.s = 0; break; } }
                    else { p.state = State.Wait; p.pending = next; p.timer = 0.25f; p.waited = 0; p.s = edgeLen[p.edge]; break; }
                }
                Enter(p, next, at);
                if (!p.fleeing && !edgeCross[next] && Profile.hailAndIdle && rng.NextDouble() < tuning.idleChance) { p.state = State.Idle; p.timer = Range(tuning.idleSeconds); p.s = 0; break; }
            }
            UpdatePos(p);
            if (p.state == State.Idle && p.gathered == wreckId && clock < wreckUntil) { var f = wreckPos - p.pos; f.y = 0; if (f.sqrMagnitude > 0.01f) p.fwd = f.normalized; }
        }

        // ---------- Jaywalking (Original: a type-7 walker on a straight crosses to the other sidewalk, 0x1F2BC) ----------
        /// <summary>Jaywalks started (tests, debug).</summary>
        public int Jaywalks { get; private set; }
        /// <summary>Jaywalk rolls that found no crossing: 0 no straight-road node across, 1 a car on the line.</summary>
        public readonly int[] JaywalkFails = new int[2];
        const int JaywalkSpeedValue = 4; // 0x1F2BC crosses at speed 4 (walkers walk at 3)

        /// <summary>A plain walker on a sidewalk edge starts across the road with the original's 1/128 chance per frame.</summary>
        void TryJaywalk(Ped p, float dt)
        {
            if (p.state != State.Walk || p.combat != OriginalAi.PedCombat.None || p.fareMarker || p.jobTarget || p.fleeing || p.drop > 0 || edgeCross[p.edge]) return;
            double frames = dt * Mathf.Max(1f, tuning.originalFrameRate);
            if (rng.NextDouble() >= 1 - Math.Pow(1 - OriginalAi.CrossChancePerFrame, frames)) return;
            int target = JaywalkTarget(p);
            if (target < 0) { JaywalkFails[0]++; return; }
            if (traffic != null && traffic.AnyCarNear(p.pos, nodePos[target], CarOnCrosswalk)) { JaywalkFails[1]++; return; } // the port's shared safety rule
            p.state = State.Jaywalk; p.pending = target; Jaywalks++;
        }

        /// <summary>The other sidewalk: the nearest walk node straight across (within 17° of square to the walk) over cells that
        /// are all straight road. shortcut: the original tests its own block's road class and walks to its fixed sidewalk line
        /// (±160 or ±112 from the centre); we pick a graph node over there.</summary>
        int JaywalkTarget(Ped p)
        {
            int cx = CellOfPos(p.pos, out int cy);
            float min = QuarantineWorld.Metres(200), max = QuarantineWorld.Metres(1100), bestD = max * max;
            int best = -1;
            for (int y = cy - 3; y <= cy + 3; y++)
                for (int x = cx - 3; x <= cx + 3; x++)
                {
                    if (x < 0 || y < 0 || x >= cellMap.Width || y >= cellMap.Height) continue;
                    foreach (int n in cellNodes[x + y * cellMap.Width])
                    {
                        var d = nodePos[n] - p.pos;
                        if (Mathf.Abs(d.y) > 1.5f) continue;
                        d.y = 0;
                        float d2 = d.sqrMagnitude;
                        if (d2 < min * min || d2 >= bestD || Mathf.Abs(Vector3.Dot(d, p.fwd)) > 0.3f * Mathf.Sqrt(d2) || adjStart[n + 1] == adjStart[n]) continue;
                        if (!StraightRoadBetween(p.pos, nodePos[n])) continue;
                        best = n; bestD = d2;
                    }
                }
            return best;
        }

        /// <summary>Every point along ab is straight road, with a floor no more than a kerb's step from the last and no wall near.</summary>
        bool StraightRoadBetween(Vector3 a, Vector3 b)
        {
            var e = Engine(a); float z = e.Z;
            const int Samples = 8;
            for (int k = 1; k <= Samples; k++)
            {
                var p = Vector3.Lerp(a, b, k / (float)Samples);
                int x = CellOfPos(p, out int y);
                if (k < Samples && (x < 0 || y < 0 || x >= cellMap.Width || y >= cellMap.Height || cellMap.Tag(x, y) != RoadTag.Road)) return false;
                e = Engine(p);
                float f = Probe.FloorZ(e.X, e.Y, z);
                if (float.IsNaN(f) || Mathf.Abs(f - z) > 24 || Probe.WallDistance(e.X, e.Y, f) < SidewalkGraph.Clearance * 0.9f) return false;
                z = f;
            }
            return true;
        }

        static NVec3 Engine(Vector3 p) => DistrictLayout.UnityToEngine(new NVec3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);

        /// <summary>The floor under p nearest its height (y unchanged when there is none).</summary>
        float FloorY(Vector3 p)
        {
            var e = Engine(p);
            float z = Probe.FloorZ(e.X, e.Y, e.Z);
            return float.IsNaN(z) ? p.y : QuarantineWorld.Position(new NVec3(e.X, e.Y, z)).y;
        }

        /// <summary>Straight across at speed 4; on the far side it carries on along the walkway from node p.pending.</summary>
        void StepJaywalk(Ped p, float dt, Vector3 cab)
        {
            var to = nodePos[p.pending] - p.pos; to.y = 0;
            float left = to.magnitude;
            if (left > 0.01f) p.fwd = to / left;
            // Hold while a car body stands right ahead (the same rule as on a crosswalk); cars brake for us via GapAhead.
            if (traffic != null && left > 0.5f && traffic.AnyCarNear(p.pos + p.fwd * 0.3f, p.pos + p.fwd * 1.3f, CarBodyAhead)) return;
            float step = QuarantineWorld.Metres(JaywalkSpeedValue * OriginalAi.UnitsPerSecondPerSpeed) * dt;
            p.anim += step / tuning.strideLength;
            if (step < left) { p.pos += p.fwd * step; p.pos.y = FloorY(p.pos); return; }
            int at = p.pending;
            p.edge = -1; // no edge to come back along
            int next = Choose(p, at, cab, avoidCross: true);
            if (next < 0) next = adjList[adjStart[at]];
            Enter(p, next, at); p.s = 0; p.state = State.Walk;
            UpdatePos(p);
        }

        /// <summary>Step 22: a wreck or corpse at p (Smart peds walk over and look for <see cref="WreckSeconds"/>).</summary>
        public void NoteWreck(Vector3 p) { wreckPos = p; wreckUntil = clock + WreckSeconds; wreckId++; }

        bool CabNear(Vector3 p, float range)
        {
            if (rig == null || rig.cab == null) return false;
            var d = rig.cab.position - p;
            return Mathf.Abs(d.y) < 6 && d.x * d.x + d.z * d.z < range * range;
        }

        bool WreckActive(Ped p) => Profile.gatherAtWrecks && !p.fleeing && clock < wreckUntil && p.gathered != wreckId;

        /// <summary>Smart, on reaching node <paramref name="at"/>: stand and look when 8–12 m from a fresh wreck, or wave from a
        /// kerb node at a slow cab within 40 m (once per ped; Fares on). True = it stopped there.</summary>
        bool SmartStop(Ped p, int at)
        {
            if (p.fleeing) return false;
            if (WreckActive(p))
            {
                var d = nodePos[at] - wreckPos;
                if (Mathf.Abs(d.y) < 6 && d.x * d.x + d.z * d.z < GatherNear * GatherNear)
                { p.gathered = wreckId; p.state = State.Idle; p.timer = Mathf.Lerp(8, 15, (float)rng.NextDouble()); GatherEvents++; return true; }
            }
            if (Profile.kerbHail && !p.kerbHailed && nodeKerb[at] && cabSlow && (Settings == null || Settings.fares) && !CampaignState.Active && CabNear(nodePos[at], KerbHailRange))
            {
                p.kerbHailed = true;
                if (rng.NextDouble() < KerbHailChance) { p.state = State.Hail; p.timer = Range(tuning.hailSeconds); KerbHails++; return true; }
            }
            return false;
        }

        void Enter(Ped p, int edge, int at)
        {
            p.edge = edge; p.from = at; p.to = Other(edge, at); p.pending = -1;
        }

        /// <summary>Next edge at node <paramref name="at"/>: away from the cab when fleeing, otherwise random (no U-turn unless a
        /// dead end; crosswalks with crossChance).</summary>
        int Choose(Ped p, int at, Vector3 cab, bool avoidCross = false)
        {
            int a = adjStart[at], b = adjStart[at + 1];
            if (b == a) return -1;
            if (p.fleeing)
            {
                int best = -1; float bestScore = float.MinValue;
                var away = nodePos[at] - cab; away.y = 0;
                if (Profile.scatterSideways && rig != null && rig.cab != null)
                {
                    // Smart: away from the cab's line of travel, not along it.
                    var v = rig.cab.Forward; v.y = 0; v.Normalize();
                    away -= v * Vector3.Dot(away, v);
                    if (away.sqrMagnitude < 0.01f) away = new Vector3(v.z, 0, -v.x);
                }
                away.Normalize();
                for (int k = a; k < b; k++)
                {
                    int e = adjList[k];
                    if (edgeCross[e] && (avoidCross || !CrossClear(e))) continue;
                    var d = nodePos[Other(e, at)] - nodePos[at]; d.y = 0;
                    float score = Vector3.Dot(d.normalized, away);
                    if (score > bestScore) { bestScore = score; best = e; }
                }
                return best;
            }
            if (WreckActive(p))
            {
                // Smart: head for a fresh wreck within 60 m (greedy, no U-turn unless a dead end).
                var w = wreckPos - nodePos[at];
                if (Mathf.Abs(w.y) < 6 && w.x * w.x + w.z * w.z < GatherFar * GatherFar)
                {
                    int best = -1; float bestD = float.MaxValue;
                    for (int k = a; k < b; k++)
                    {
                        int e = adjList[k];
                        if ((e == p.edge && b - a > 1) || (avoidCross && edgeCross[e])) continue;
                        float dd = (nodePos[Other(e, at)] - wreckPos).sqrMagnitude;
                        if (dd < bestD) { bestD = dd; best = e; }
                    }
                    if (best >= 0) return best;
                }
            }
            float total = 0;
            for (int k = a; k < b; k++) total += Weight(adjList[k], p.edge, b - a, avoidCross);
            if (total <= 0) return p.edge; // dead end: turn back
            float r = (float)rng.NextDouble() * total;
            for (int k = a; k < b; k++) { float w = Weight(adjList[k], p.edge, b - a, avoidCross); r -= w; if (r <= 0 && w > 0) return adjList[k]; }
            return p.edge;
        }

        float Weight(int e, int came, int degree, bool avoidCross) =>
            e == came ? (degree == 1 ? 1 : 0) : edgeCross[e] ? (avoidCross ? 0 : tuning.crossChance) : 1;

        int Other(int e, int n) => edgeA[e] == n ? edgeB[e] : edgeA[e];

        /// <summary>No car within crossClearance of the crosswalk. Smart instead: every car and the cab further away in time
        /// than the crossing takes (+1.5 s). Gentle also waits while the cab is near or heading for it.</summary>
        bool CrossClear(int e)
        {
            if (traffic == null) return true;
            Vector3 a = nodePos[edgeA[e]], b = nodePos[edgeB[e]];
            // Shared safety rule (step 22): even peds that just cross (Original) never step onto a crosswalk with a car body on it.
            if (!Profile.waitToCross) return !traffic.AnyCarNear(a, b, CarOnCrosswalk);
            if (Profile.gapAcceptance) return traffic.GapClear(a, b, edgeLen[e] / tuning.walkSpeed + 1.5f, CrossRadius, true, true);
            if (traffic.AnyCarNear(a, b, tuning.crossClearance)) return false;
            return !Profile.cabAware || traffic.GapClear(a, b, 6f, tuning.crossClearance, false, true);
        }

        const float CarOnCrosswalk = 3f, CarBodyAhead = 2f;
        const float CrossRadius = 12f; // Smart: a car this close blocks the crosswalk whatever its speed or heading (it may be about to turn onto it)

        void UpdatePos(Ped p)
        {
            Vector3 a = nodePos[p.from], b = nodePos[p.to];
            float t = Mathf.Clamp01(p.s / edgeLen[p.edge]);
            p.pos = Vector3.Lerp(a, b, t);
            var f = b - a; f.y = 0;
            if (f.sqrMagnitude > 1e-6f) p.fwd = f.normalized;
            else if (p.fwd == Vector3.zero) p.fwd = Vector3.forward;
        }

        void Animate(Ped p)
        {
            if (p.state == State.Hail) { p.bb.fixedFrame = PedSprites.Wave(p.walker, (int)(clock * 2.5f)); return; }
            if (p.state == State.Stumble) { p.bb.fixedFrame = PedSprites.Cower; return; }
            p.bb.fixedFrame = -1;
            int phase = p.state == State.Walk || p.state == State.Jaywalk ? (int)p.anim & 1 : 0;
            p.bb.frameOffset = PedSprites.WalkBase(p.walker) + phase * 8;
        }

        float Range(Vector2 r) => Mathf.Lerp(r.x, r.y, (float)rng.NextDouble());

        // ---------- Grid / car sensor ----------
        void ClearGrid()
        {
            for (int i = 0; i < touchedCount; i++) gridHead[touched[i]] = -1;
            touchedCount = 0;
        }

        int CellOf(Vector3 p)
        {
            int x = Mathf.FloorToInt((p.x - gridMin.x) / GridCell), z = Mathf.FloorToInt((p.z - gridMin.z) / GridCell);
            return x < 0 || z < 0 || x >= gridW || z >= gridH ? -1 : x + z * gridW;
        }

        void AddToGrid(int i)
        {
            int c = CellOf(peds[i].pos);
            if (c < 0) return;
            if (gridHead[c] < 0) touched[touchedCount++] = c;
            pedNext[i] = gridHead[c];
            gridHead[c] = i;
        }

        /// <summary>Distance along <paramref name="fwd"/> to the nearest ped in the corridor ahead (within range and the given
        /// lateral half-width, ±3 m vertically), or float.MaxValue.</summary>
        public float GapAhead(Vector3 pos, Vector3 fwd, float range, float halfWidth)
        {
            if (LivePeds == 0 || gridHead == null) return float.MaxValue;
            var end = pos + fwd * range;
            int x0 = Mathf.FloorToInt((Mathf.Min(pos.x, end.x) - halfWidth - gridMin.x) / GridCell), x1 = Mathf.FloorToInt((Mathf.Max(pos.x, end.x) + halfWidth - gridMin.x) / GridCell);
            int z0 = Mathf.FloorToInt((Mathf.Min(pos.z, end.z) - halfWidth - gridMin.z) / GridCell), z1 = Mathf.FloorToInt((Mathf.Max(pos.z, end.z) + halfWidth - gridMin.z) / GridCell);
            x0 = Mathf.Max(0, x0); z0 = Mathf.Max(0, z0); x1 = Mathf.Min(gridW - 1, x1); z1 = Mathf.Min(gridH - 1, z1);
            float best = float.MaxValue;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    for (int i = gridHead[x + z * gridW]; i >= 0; i = pedNext[i])
                    {
                        var rel = peds[i].pos - pos;
                        if (Mathf.Abs(rel.y) > 3) continue;
                        float along = rel.x * fwd.x + rel.z * fwd.z;
                        if (along <= 0 || along > range || Mathf.Abs(rel.x * fwd.z - rel.z * fwd.x) > halfWidth) continue;
                        best = Mathf.Min(best, along);
                    }
            return best;
        }

        // ---------- Transforms ----------
        public void Place(float alpha)
        {
            for (int i = 0; i < peds.Count; i++) if (peds[i].active) Place(peds[i], alpha);
        }

        void Place(Ped p, float alpha)
        {
            p.go.transform.SetPositionAndRotation(Vector3.Lerp(p.prevPos, p.pos, alpha) + Vector3.up * p.drop, Quaternion.LookRotation(p.fwd, Vector3.up));
        }

        public void FaceAll(Vector3 cameraPos)
        {
            for (int i = 0; i < peds.Count; i++) if (peds[i].active) peds[i].bb.Face(cameraPos);
            FaceCorpses(cameraPos);
        }
    }
}
