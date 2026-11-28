using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>Step 23 route guidance: A* over the lane graph, inside one strongly connected island.</summary>
    public sealed partial class TrafficSystem
    {
        public int EdgeFrom(int e) => edgeFrom[e];
        public int EdgeTo(int e) => edgeTo[e];

        /// <summary>The lane edge nearest p (sampled every 2 m or less) in a big island, and the arc distance on it. With a non-zero
        /// <paramref name="fwd"/> only edges running within 75° of it count (lanes are one-way), unless none is within 12 m.</summary>
        int NearestEdge(Vector3 p, Vector3 fwd, out float s)
        {
            int best = -1, bestAny = -1; float bd = float.MaxValue, bdAny = float.MaxValue, bs = 0, bsAny = 0;
            fwd.y = 0;
            bool dir = fwd.sqrMagnitude > 1e-4f;
            if (dir) fwd.Normalize();
            for (int e = 0; e < edgeFrom.Length; e++)
            {
                if (!edgeEligible[e] || edgeTurn[e] == TurnKind.UTurn) continue;
                // Every <= 2 m (quarter-edge samples put long-edge ends metres off), but only on edges whose 5-sample nearest
                // point, less the most a point between samples can be closer (a quarter-chord span: len / 8, + 1 m for curves),
                // could still beat the best so far.
                float coarse = float.MaxValue;
                for (int k = 0; k <= 4; k++)
                {
                    var q = Eval(e, edgeLen[e] * k / 4, out _);
                    float dx = q.x - p.x, dz = q.z - p.z, dy = q.y - p.y;
                    coarse = Mathf.Min(coarse, dx * dx + dz * dz + dy * dy * 4);
                }
                float reach = Mathf.Max(0, Mathf.Sqrt(coarse) - edgeLen[e] / 8 - 1f);
                // A heading-matched edge counts up to 12 m away (the fallback below), so keep refining until one is found.
                if (reach * reach > (dir ? Mathf.Max(Mathf.Min(bd, 144f), bdAny) : bdAny)) continue;
                int n = Mathf.Max(4, Mathf.CeilToInt(edgeLen[e] / 2f));
                for (int k = 0; k <= n; k++)
                {
                    float sk = edgeLen[e] * k / n;
                    var q = Eval(e, sk, out var tan);
                    float dx = q.x - p.x, dz = q.z - p.z, dy = q.y - p.y, d = dx * dx + dz * dz + dy * dy * 4; // other decks count as far
                    if (d < bdAny) { bdAny = d; bestAny = e; bsAny = sk; }
                    if (dir && Vector3.Dot(tan, fwd) > 0.26f && d < bd) { bd = d; best = e; bs = sk; }
                }
            }
            if (best < 0 || bd > 144f) { s = bsAny; return bestAny; }
            s = bs; return best;
        }

        /// <summary>Step 23: the road surface under a lane point p: the first upward district floor face (mesh collider; placement
        /// boxes skipped) going down from 2.5 m above p to 3.5 m below; failing that, the floor closest to p within 4 m above to
        /// 10 m below; else p's own height. Lane heights blend linearly between nodes whose GroundZ can sit on another level, so
        /// they can be metres off (WCITY docks). Steps past each hit, since a ray reports only one hit per collider (a chunk's
        /// ceiling hides its floor).</summary>
        public float SurfaceY(Vector3 p)
        {
            int mask = rig != null && rig.cab != null ? rig.cab.mask : Physics.DefaultRaycastLayers;
            var o = p + Vector3.up * 4f; float left = 14f, closest = float.NaN;
            for (int k = 0; k < 12 && left > 0; k++)
            {
                if (!Physics.Raycast(o, Vector3.down, out var hit, left, mask, QueryTriggerInteraction.Ignore)) break;
                float y = hit.point.y;
                if (hit.normal.y > 0.7f && hit.collider is MeshCollider && !hit.collider.transform.IsChildOf(transform))
                {
                    if (y <= p.y + 2.5f && y >= p.y - 3.5f) return y;
                    if (float.IsNaN(closest) || Mathf.Abs(y - p.y) <= Mathf.Abs(closest - p.y)) closest = y; // walking down: a tie goes to the lower floor
                }
                o.y -= hit.distance + 0.01f; left -= hit.distance + 0.01f;
            }
            return float.IsNaN(closest) ? p.y : closest;
        }

        /// <summary>The road surface under p that is closest in height to <paramref name="near"/> (the previous ribbon point), so the
        /// ribbon follows one level instead of jumping to a deck where a lane height sits between two levels (WCITY x = 2928: a
        /// −5.25 deck edge over a −9.25 street). Only floors within 3 m of <paramref name="near"/> count; else <see cref="SurfaceY(Vector3)"/>.</summary>
        public float SurfaceY(Vector3 p, float near)
        {
            int mask = rig != null && rig.cab != null ? rig.cab.mask : Physics.DefaultRaycastLayers;
            var o = new Vector3(p.x, Mathf.Max(p.y, near) + 4f, p.z); float left = 14f + Mathf.Abs(p.y - near), best = float.NaN;
            for (int k = 0; k < 12 && left > 0; k++)
            {
                if (!Physics.Raycast(o, Vector3.down, out var hit, left, mask, QueryTriggerInteraction.Ignore)) break;
                float y = hit.point.y;
                if (hit.normal.y > 0.7f && hit.collider is MeshCollider && !hit.collider.transform.IsChildOf(transform)
                    && Mathf.Abs(y - near) <= 3f && (float.IsNaN(best) || Mathf.Abs(y - near) < Mathf.Abs(best - near))) best = y;
                o.y -= hit.distance + 0.01f; left -= hit.distance + 0.01f;
            }
            return float.IsNaN(best) ? SurfaceY(p) : best;
        }

        sbyte[] blocked; // per edge: 0 unknown, 1 clear, 2 blocked
        readonly RaycastHit[] routeHits = new RaycastHit[8];

        /// <summary>Whether the guidance ribbon along edge e would run into a collider (a wall the classifier missed, a pole): its
        /// three strands (centre, ±0.8 m) every ~2 m on <see cref="SurfaceY"/>, 0.3 m up. Cars ignore this (they don't collide with
        /// the city); routes avoid such edges unless there is no other way. Checked on first use, then cached.</summary>
        public bool Blocked(int e)
        {
            if (blocked == null || blocked.Length != edgeFrom.Length) blocked = new sbyte[edgeFrom.Length];
            if (blocked[e] != 0) return blocked[e] == 2;
            int mask = rig != null && rig.cab != null ? rig.cab.mask : Physics.DefaultRaycastLayers;
            bool hit = false;
            int steps = Mathf.Max(1, Mathf.CeilToInt(edgeLen[e] / 2f));
            Vector3 At(int k, int side)
            {
                var q = Eval(e, edgeLen[e] * k / steps, out var tan) + Vector3.Cross(Vector3.up, tan) * (0.8f * side);
                return new Vector3(q.x, SurfaceY(q) + 0.3f, q.z);
            }
            for (int side = -1; side <= 1 && !hit; side++)
            {
                var a = At(0, side);
                for (int k = 1; k <= steps && !hit; k++)
                {
                    var b = At(k, side);
                    var d = b - a;
                    // Start 5 cm back: nodes sit exactly on cell boundaries, where walls are, and a ray starting on a face misses it.
                    int n = Physics.RaycastNonAlloc(a - d.normalized * 0.05f, d.normalized, routeHits, d.magnitude + 0.1f, mask, QueryTriggerInteraction.Ignore);
                    for (int h = 0; h < n && !hit; h++) hit = Mathf.Abs(routeHits[h].normal.y) < 0.7f && !routeHits[h].collider.transform.IsChildOf(transform);
                    a = b;
                }
            }
            blocked[e] = (sbyte)(hit ? 2 : 1);
            return hit;
        }

        float[] aStarG; int[] aStarVia; bool[] aStarClosed;
        readonly SortedSet<(float f, int v)> aStarOpen = new SortedSet<(float f, int v)>();

        /// <summary>A* over the lane graph from node <paramref name="start"/> to node <paramref name="goal"/> in one island; appends
        /// the edges to <paramref name="edges"/>. Heuristic = straight line (admissible). Cost: guidance = lane length, U-turns
        /// +20 m, ribbon-blocked edges +5000 m; cars (step 22 Smart) = <see cref="CarCost"/>. False when there is no path.</summary>
        bool AStar(int start, int goal, bool forCars, List<int> edges)
        {
            int n = nodePos.Length;
            if (island[start] != island[goal]) return false;
            if (aStarG == null || aStarG.Length != n) { aStarG = new float[n]; aStarVia = new int[n]; aStarClosed = new bool[n]; }
            var g = aStarG; var via = aStarVia; var closed = aStarClosed;
            for (int i = 0; i < n; i++) { g[i] = float.MaxValue; via[i] = -1; closed[i] = false; }
            var open = aStarOpen; open.Clear();
            g[start] = 0; open.Add((Vector3.Distance(nodePos[start], nodePos[goal]), start));
            while (open.Count > 0)
            {
                var (_, v) = open.Min; open.Remove(open.Min);
                if (v == goal) break;
                if (closed[v]) continue;
                closed[v] = true;
                for (int k = outStart[v]; k < outStart[v + 1]; k++)
                {
                    int e = outList[k], w = edgeTo[e];
                    if (closed[w] || island[w] != island[start]) continue;
                    float c = g[v] + (forCars ? CarCost(e) : edgeLen[e] + (edgeTurn[e] == TurnKind.UTurn ? 20f : 0f) + (Blocked(e) ? 5000f : 0f));
                    if (c >= g[w]) continue;
                    if (g[w] < float.MaxValue) open.Remove((g[w] + Vector3.Distance(nodePos[w], nodePos[goal]), w));
                    g[w] = c; via[w] = e;
                    open.Add((c + Vector3.Distance(nodePos[w], nodePos[goal]), w));
                }
            }
            if (start != goal && via[goal] < 0) return false;
            int mark = edges.Count;
            for (int v = goal; v != start; v = edgeFrom[via[v]]) edges.Add(via[v]);
            edges.Reverse(mark, edges.Count - mark);
            return true;
        }

        /// <summary>A route from <paramref name="from"/> (heading <paramref name="fwd"/>) to <paramref name="to"/> along the lane graph:
        /// <paramref name="points"/> every ~2 m on the lanes (lane heights), <paramref name="edges"/> the edges in order. False when
        /// either end has no lane or no path exists (different islands).</summary>
        public bool Route(Vector3 from, Vector3 fwd, Vector3 to, List<Vector3> points, List<int> edges)
        {
            points.Clear(); edges.Clear();
            if (!Ready || eligible.Length == 0) return false;
            int a = NearestEdge(from, fwd, out float sa), b = NearestEdge(to, Vector3.zero, out float sb);
            if (a < 0 || b < 0) return false;
            if (a == b && sb >= sa) edges.Add(a);
            else
            {
                edges.Add(a);
                if (!AStar(edgeTo[a], edgeFrom[b], false, edges)) { edges.Clear(); return false; }
                edges.Add(b);
            }
            for (int i = 0; i < edges.Count; i++)
            {
                int e = edges[i];
                float s0 = i == 0 ? sa : 0, s1 = i == edges.Count - 1 ? (edges.Count == 1 ? Mathf.Max(sa, sb) : sb) : edgeLen[e];
                int steps = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 2f));
                for (int k = i == 0 ? 0 : 1; k <= steps; k++) points.Add(Eval(e, Mathf.Lerp(s0, s1, (float)k / steps), out _));
            }
            return points.Count >= 2;
        }
    }
}
