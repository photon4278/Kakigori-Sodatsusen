using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Movement;
using UnityEngine;

namespace Kagemichi.Shadows
{
    /// <summary>
    /// Incremental flood fill of the connected shadow region around a seed point.
    ///
    /// Nodes are expanded with <see cref="SurfaceWalker.TryStep"/> (same corner logic, same shadow
    /// sampling as the player) in 8 tangent directions, so the region crosses floor/wall/ceiling
    /// boundaries exactly where the player could. A spatial hash keyed by (cell, normal bucket) keeps
    /// floor and wall nodes at a corner apart.
    ///
    /// The work is budgeted (<see cref="Step"/>) so it can be spread over several frames, and capped
    /// (<see cref="MaxNodes"/>) so a huge region never stalls the game. It never searches the whole world:
    /// it only walks outward from the seed.
    /// </summary>
    public sealed class ShadowRegionMapper
    {
        readonly SurfaceWalker walker;
        readonly HashSet<(Vector3Int cell, Vector3Int normalBucket)> visited = new HashSet<(Vector3Int, Vector3Int)>();
        readonly Queue<SurfacePoint> frontier = new Queue<SurfacePoint>();
        readonly List<SurfacePoint> nodes = new List<SurfacePoint>();
        readonly Vector3[] directions = new Vector3[8];

        public ShadowRegionMapper(SurfaceWalker walker) { this.walker = walker; }

        /// <summary>Grid spacing of the flood fill (metres).</summary>
        public float CellSize { get; set; } = 0.45f;

        /// <summary>Hard cap on discovered nodes.</summary>
        public int MaxNodes { get; set; } = 2500;

        public IReadOnlyList<SurfacePoint> Nodes => nodes;
        public bool IsComplete { get; private set; } = true;
        public bool HitNodeLimit { get; private set; }

        /// <summary>Starts a new fill. If the seed is lit, the region is empty.</summary>
        public void Begin(SurfacePoint seed)
        {
            visited.Clear();
            frontier.Clear();
            nodes.Clear();
            HitNodeLimit = false;
            IsComplete = false;

            if (!walker.IsShadowed(seed))
            {
                IsComplete = true;
                return;
            }
            TryAdd(seed);
        }

        /// <summary>Expands at most <paramref name="maxExpansions"/> nodes. Returns true when finished.</summary>
        public bool Step(int maxExpansions)
        {
            int expanded = 0;
            while (frontier.Count > 0 && expanded < maxExpansions)
            {
                Expand(frontier.Dequeue());
                expanded++;
                if (nodes.Count >= MaxNodes)
                {
                    HitNodeLimit = true;
                    frontier.Clear();
                    break;
                }
            }
            IsComplete = frontier.Count == 0;
            return IsComplete;
        }

        /// <summary>Runs the fill to completion (tests / tools; avoid during gameplay).</summary>
        public void RunToCompletion()
        {
            while (!Step(512)) { }
        }

        /// <summary>True if any discovered node is within <paramref name="radius"/> of the point on a similarly oriented surface.</summary>
        public bool ContainsNear(SurfacePoint point, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < nodes.Count; i++)
            {
                if ((nodes[i].position - point.position).sqrMagnitude <= r2 &&
                    Vector3.Dot(nodes[i].normal, point.normal) > 0.7f)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Convenience: are two surface points in the same connected shadow region?
        /// (Requirement 5-3.) Both points must be shadowed AND linked by a continuous shadow path.
        /// </summary>
        public static bool AreConnected(SurfaceWalker walker, SurfacePoint a, SurfacePoint b, float cellSize = 0.3f, int maxNodes = 6000)
        {
            if (!walker.IsShadowed(a) || !walker.IsShadowed(b)) return false;
            var mapper = new ShadowRegionMapper(walker) { CellSize = cellSize, MaxNodes = maxNodes };
            mapper.Begin(a);
            float radius = cellSize * 1.1f;
            while (true)
            {
                bool done = mapper.Step(64);
                if (mapper.ContainsNear(b, radius)) return true;
                if (done) return false;
            }
        }

        void Expand(SurfacePoint node)
        {
            SurfaceMath.BuildTangents(node.normal, out Vector3 t1, out Vector3 t2);
            directions[0] = t1;
            directions[1] = -t1;
            directions[2] = t2;
            directions[3] = -t2;
            directions[4] = (t1 + t2).normalized;
            directions[5] = (t1 - t2).normalized;
            directions[6] = (-t1 + t2).normalized;
            directions[7] = (-t1 - t2).normalized;

            for (int i = 0; i < directions.Length; i++)
            {
                if (walker.TryStep(node, directions[i], CellSize, true, out StepResult step))
                    TryAdd(step.to);
            }
        }

        void TryAdd(SurfacePoint p)
        {
            var key = (Quantize(p.position, CellSize), Quantize(p.normal, 0.5f));
            if (!visited.Add(key)) return;
            nodes.Add(p);
            frontier.Enqueue(p);
        }

        static Vector3Int Quantize(Vector3 v, float cell)
        {
            return new Vector3Int(Mathf.RoundToInt(v.x / cell), Mathf.RoundToInt(v.y / cell), Mathf.RoundToInt(v.z / cell));
        }
    }
}
