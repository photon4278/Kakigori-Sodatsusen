using System;
using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Movement;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Navigation data for the bots, built from the SAME surface walker the characters move with.
    ///
    /// Geometry (built once): a flood fill over every reachable surface - floor, walls, column sides,
    /// arch soffits, ceilings, roofs - in 8 tangent directions per node, recording each successful step
    /// (including its corner point) as a directed edge. It is only a planning aid: bots still move with the
    /// free surface motor, and targets off the graph (a bowl on any shaded wall) are approached directly.
    ///
    /// Sunlight (changes every moment): each node carries a cached "shaded now" bit, refreshed round-robin
    /// a few hundred nodes per frame with the common shade test. Path costs read the cache, so five bots
    /// never re-test the whole map every frame, and changing light only changes edge costs, never topology.
    /// </summary>
    public sealed class SurfaceNavGraph
    {
        public struct Edge
        {
            public int to;
            public float length;
            public Vector3 via;
            public bool hasVia;
            /// <summary>Tangent direction at the source node that produced this step.</summary>
            public Vector3 dir;
        }

        readonly SurfaceWalker walker;
        readonly float cellSize;
        readonly Bounds bounds;
        readonly Func<Vector3, int> zoneOf;

        public readonly List<Vector3> Positions = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<int> Zones = new List<int>();
        public readonly List<List<Edge>> Edges = new List<List<Edge>>();
        readonly List<Collider> colliders = new List<Collider>();
        bool[] shaded = Array.Empty<bool>();
        int refreshCursor;

        readonly Dictionary<(Vector3Int, Vector3Int), int> index = new Dictionary<(Vector3Int, Vector3Int), int>();
        readonly Dictionary<Vector3Int, List<int>> hash = new Dictionary<Vector3Int, List<int>>();
        const float HashCell = 2f;
        readonly Queue<int> frontier = new Queue<int>();
        readonly Vector3[] dirs = new Vector3[8];

        public SurfaceNavGraph(SurfaceWalker geometryWalker, float cellSize, Bounds bounds, Func<Vector3, int> zoneOf)
        {
            walker = geometryWalker;
            this.cellSize = cellSize;
            this.bounds = bounds;
            this.zoneOf = zoneOf ?? (_ => 0);
        }

        public int Count => Positions.Count;
        public bool IsComplete { get; private set; }
        public float CellSize => cellSize;
        public int MaxNodes { get; set; } = 90000;
        /// <summary>Number of shade refresh sweeps over the whole graph since it was built.</summary>
        public int RefreshSweeps { get; private set; }

        public bool IsShaded(int node) => node >= 0 && node < shaded.Length && shaded[node];

        /// <summary>Shaded, and every neighbour is shaded too (inside a shadow, not on its rim).</summary>
        public bool IsDeepShaded(int node)
        {
            if (!IsShaded(node)) return false;
            foreach (Edge e in Edges[node]) if (!shaded[e.to]) return false;
            return true;
        }
        public SurfacePoint Point(int node) => new SurfacePoint(Positions[node], Normals[node], colliders[node]);

        // ------------------------------------------------------------------ build

        public void Begin(IEnumerable<SurfacePoint> seeds)
        {
            Positions.Clear(); Normals.Clear(); Zones.Clear(); Edges.Clear(); colliders.Clear();
            index.Clear(); hash.Clear(); frontier.Clear();
            IsComplete = false;
            foreach (SurfacePoint s in seeds) TryAdd(s, out _);
        }

        /// <summary>Expands up to <paramref name="budget"/> nodes. Returns true when the fill is complete.</summary>
        public bool Step(int budget)
        {
            if (IsComplete) return true;
            int n = 0;
            while (frontier.Count > 0 && n++ < budget)
            {
                Expand(frontier.Dequeue());
                if (Positions.Count >= MaxNodes) { frontier.Clear(); break; }
            }
            if (frontier.Count == 0) Finish();
            return IsComplete;
        }

        public void RunToCompletion() { while (!Step(4096)) { } }

        void Finish()
        {
            IsComplete = true;
            shaded = new bool[Positions.Count];
            for (int i = 0; i < shaded.Length; i++) shaded[i] = true;
        }

        void Expand(int i)
        {
            SurfacePoint node = Point(i);
            SurfaceMath.BuildTangents(node.normal, out Vector3 t1, out Vector3 t2);
            dirs[0] = t1; dirs[1] = -t1; dirs[2] = t2; dirs[3] = -t2;
            dirs[4] = (t1 + t2).normalized; dirs[5] = (t1 - t2).normalized;
            dirs[6] = (-t1 + t2).normalized; dirs[7] = (-t1 - t2).normalized;
            for (int d = 0; d < 8; d++)
            {
                if (!walker.TryStep(node, dirs[d], cellSize, false, out StepResult step)) continue;
                if (!bounds.Contains(step.to.position)) continue;
                if (!TryAdd(step.to, out int j) || j == i) continue;
                float len = step.hasVia
                    ? Vector3.Distance(node.position, step.via) + Vector3.Distance(step.via, step.to.position)
                    : Vector3.Distance(node.position, step.to.position);
                List<Edge> list = Edges[i];
                bool dup = false;
                for (int k = 0; k < list.Count; k++) if (list[k].to == j) { dup = true; break; }
                if (dup) continue;
                list.Add(new Edge { to = j, length = Mathf.Max(0.05f, len), via = step.via, hasVia = step.hasVia, dir = dirs[d] });
            }
        }

        bool TryAdd(SurfacePoint p, out int idx)
        {
            var key = (Quantize(p.position, cellSize), Quantize(p.normal, 0.5f));
            if (index.TryGetValue(key, out idx)) return true;
            if (!bounds.Contains(p.position)) { idx = -1; return false; }
            idx = Positions.Count;
            index.Add(key, idx);
            Positions.Add(p.position);
            Normals.Add(p.normal);
            Zones.Add(zoneOf(p.position));
            colliders.Add(p.collider);
            Edges.Add(new List<Edge>(8));
            Vector3Int hk = Quantize(p.position, HashCell);
            if (!hash.TryGetValue(hk, out List<int> bucket)) hash.Add(hk, bucket = new List<int>(8));
            bucket.Add(idx);
            frontier.Enqueue(idx);
            return true;
        }

        static Vector3Int Quantize(Vector3 v, float cell) =>
            new Vector3Int(Mathf.RoundToInt(v.x / cell), Mathf.RoundToInt(v.y / cell), Mathf.RoundToInt(v.z / cell));

        // ------------------------------------------------------------------ sunlight

        /// <summary>Re-tests up to <paramref name="budget"/> nodes against the live sun (round-robin).</summary>
        public void RefreshShade(Func<Vector3, Vector3, bool> isShaded, int budget)
        {
            int n = shaded.Length;
            if (n == 0) return;
            for (int k = 0; k < budget && k < n; k++)
            {
                shaded[refreshCursor] = isShaded(Positions[refreshCursor], Normals[refreshCursor]);
                refreshCursor++;
                if (refreshCursor >= n) { refreshCursor = 0; RefreshSweeps++; }
            }
        }

        /// <summary>Re-tests every node now (start of the chase, after big time jumps).</summary>
        public void RefreshAllShade(Func<Vector3, Vector3, bool> isShaded)
        {
            for (int i = 0; i < shaded.Length; i++) shaded[i] = isShaded(Positions[i], Normals[i]);
            refreshCursor = 0;
            RefreshSweeps++;
        }

        /// <summary>Marks nodes near a point for an immediate re-test (an awning appeared / vanished).</summary>
        public void RefreshAround(Vector3 center, float radius, Func<Vector3, Vector3, bool> isShaded)
        {
            float r2 = radius * radius;
            for (int i = 0; i < shaded.Length; i++)
                if ((Positions[i] - center).sqrMagnitude <= r2) shaded[i] = isShaded(Positions[i], Normals[i]);
        }

        // ------------------------------------------------------------------ queries

        /// <summary>Closest node within maxDistance, optionally requiring a clear line between them.</summary>
        public int Nearest(Vector3 p, float maxDistance, bool requireLineOfSight = true, Vector3? preferNormal = null)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            int r = Mathf.CeilToInt(maxDistance / HashCell);
            Vector3Int c = Quantize(p, HashCell);
            float max2 = maxDistance * maxDistance;
            for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
            for (int z = -r; z <= r; z++)
            {
                if (!hash.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out List<int> bucket)) continue;
                foreach (int i in bucket)
                {
                    float d2 = (Positions[i] - p).sqrMagnitude;
                    if (d2 > max2) continue;
                    float score = d2;
                    if (preferNormal.HasValue && Vector3.Dot(preferNormal.Value, Normals[i]) < 0.5f) score += 4f;
                    if (score >= bestScore) continue;
                    if (requireLineOfSight && !Clear(p, i)) continue;
                    best = i;
                    bestScore = score;
                }
            }
            return best;
        }

        bool Clear(Vector3 p, int node)
        {
            Vector3 a = Positions[node] + Normals[node] * 0.25f;
            return !Physics.Linecast(a, p, walker.Settings.surfaceMask, QueryTriggerInteraction.Ignore)
                   || (a - p).sqrMagnitude < 0.04f;
        }

        public void NodesNear(Vector3 p, float radius, List<int> result)
        {
            result.Clear();
            int r = Mathf.CeilToInt(radius / HashCell);
            Vector3Int c = Quantize(p, HashCell);
            float r2 = radius * radius;
            for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
            for (int z = -r; z <= r; z++)
                if (hash.TryGetValue(new Vector3Int(c.x + x, c.y + y, c.z + z), out List<int> bucket))
                    foreach (int i in bucket)
                        if ((Positions[i] - p).sqrMagnitude <= r2) result.Add(i);
        }

        // ------------------------------------------------------------------ search

        public struct PathCost
        {
            /// <summary>Cost multiplier for a step that ends or starts on a lit node.</summary>
            public float litMultiplier;
            public float litFlat;
            /// <summary>Optional extra cost per edge (stuck memory), may be null.</summary>
            public Func<int, int, float> extra;
            /// <summary>Optional: nodes to treat as shaded regardless of the cache (night).</summary>
            public bool everythingShaded;
        }

        readonly MinHeap open = new MinHeap();
        float[] g = Array.Empty<float>();
        int[] parent = Array.Empty<int>();
        int[] stamp = Array.Empty<int>();
        int searchId;

        void PrepareSearch()
        {
            int n = Positions.Count;
            if (g.Length != n) { g = new float[n]; parent = new int[n]; stamp = new int[n]; }
            searchId++;
            open.Clear();
        }

        float Cost(int a, in Edge e, in PathCost c)
        {
            float cost = e.length;
            if (!c.everythingShaded && (!shaded[a] || !shaded[e.to])) cost = cost * c.litMultiplier + c.litFlat;
            if (c.extra != null) cost += c.extra(a, e.to);
            return cost;
        }

        /// <summary>A* from start to goal. Returns false if unreachable. Path includes start and goal.</summary>
        public bool FindPath(int start, int goal, in PathCost cost, List<int> path, int maxExpansions = 60000)
        {
            path.Clear();
            if (start < 0 || goal < 0 || !IsComplete) return false;
            PrepareSearch();
            Touch(start, 0f, -1);
            open.Push(start, Heuristic(start, goal));
            int expansions = 0;
            while (open.Count > 0 && expansions++ < maxExpansions)
            {
                int a = open.Pop(out float f);
                if (a == goal) { Reconstruct(goal, path); return true; }
                if (f - Heuristic(a, goal) > g[a] + 1e-3f) continue; // stale
                List<Edge> list = Edges[a];
                for (int k = 0; k < list.Count; k++)
                {
                    Edge e = list[k];
                    float ng = g[a] + Cost(a, e, cost);
                    if (stamp[e.to] == searchId && ng >= g[e.to]) continue;
                    Touch(e.to, ng, a);
                    open.Push(e.to, ng + Heuristic(e.to, goal));
                }
            }
            return false;
        }

        /// <summary>
        /// Dijkstra from start until a node satisfies <paramref name="accept"/>. Used for "nearest shade",
        /// "a shaded spot away from the player", etc.
        /// </summary>
        public bool FindNearest(int start, Func<int, bool> accept, in PathCost cost, List<int> path, int maxExpansions = 6000, float maxCost = float.MaxValue)
        {
            path.Clear();
            if (start < 0 || !IsComplete) return false;
            PrepareSearch();
            Touch(start, 0f, -1);
            open.Push(start, 0f);
            int expansions = 0;
            while (open.Count > 0 && expansions++ < maxExpansions)
            {
                int a = open.Pop(out float f);
                if (f > g[a] + 1e-3f) continue;
                if (f > maxCost) break;
                if (accept(a)) { Reconstruct(a, path); return true; }
                List<Edge> list = Edges[a];
                for (int k = 0; k < list.Count; k++)
                {
                    Edge e = list[k];
                    float ng = g[a] + Cost(a, e, cost);
                    if (stamp[e.to] == searchId && ng >= g[e.to]) continue;
                    Touch(e.to, ng, a);
                    open.Push(e.to, ng);
                }
            }
            return false;
        }

        /// <summary>Geometry-only reachability from a node (verification: no sealed pockets).</summary>
        public bool[] ReachableFrom(int start)
        {
            var seen = new bool[Positions.Count];
            if (start < 0) return seen;
            var q = new Queue<int>();
            q.Enqueue(start);
            seen[start] = true;
            while (q.Count > 0)
            {
                int a = q.Dequeue();
                foreach (Edge e in Edges[a]) if (!seen[e.to]) { seen[e.to] = true; q.Enqueue(e.to); }
            }
            return seen;
        }

        public bool TryGetEdge(int a, int b, out Edge edge)
        {
            foreach (Edge e in Edges[a]) if (e.to == b) { edge = e; return true; }
            edge = default;
            return false;
        }

        void Touch(int i, float cost, int from)
        {
            stamp[i] = searchId;
            g[i] = cost;
            parent[i] = from;
        }

        float Heuristic(int a, int b) => Vector3.Distance(Positions[a], Positions[b]);

        void Reconstruct(int goal, List<int> path)
        {
            for (int i = goal; i >= 0; i = parent[i])
            {
                path.Add(i);
                if (path.Count > 100000) break;
            }
            path.Reverse();
        }

        /// <summary>Cost of the path so far ending at node (valid right after a search).</summary>
        public float LastCost(int node) => stamp[node] == searchId ? g[node] : float.MaxValue;

        sealed class MinHeap
        {
            readonly List<(float key, int value)> items = new List<(float, int)>();
            public int Count => items.Count;
            public void Clear() => items.Clear();

            public void Push(int value, float key)
            {
                items.Add((key, value));
                int i = items.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (items[p].key <= items[i].key) break;
                    (items[p], items[i]) = (items[i], items[p]);
                    i = p;
                }
            }

            public int Pop(out float key)
            {
                var top = items[0];
                int last = items.Count - 1;
                items[0] = items[last];
                items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < items.Count && items[l].key < items[m].key) m = l;
                    if (r < items.Count && items[r].key < items[m].key) m = r;
                    if (m == i) break;
                    (items[m], items[i]) = (items[i], items[m]);
                    i = m;
                }
                key = top.key;
                return top.value;
            }
        }
    }
}
