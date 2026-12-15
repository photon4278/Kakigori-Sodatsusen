using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// What the bot team knows about where it has already looked (never where the bowls are). Coverage is
    /// counted in 4 m cells of walkable surface per zone, so "this zone is searched" means the spoons really
    /// walked through it - floor, walls and ceilings alike.
    /// </summary>
    public sealed class SundaeBotBlackboard
    {
        const float Cell = 4f;
        readonly Dictionary<Vector3Int, float> lastVisit = new Dictionary<Vector3Int, float>();
        readonly Dictionary<int, List<int>> zoneNodes = new Dictionary<int, List<int>>();
        readonly Dictionary<int, HashSet<Vector3Int>> zoneCells = new Dictionary<int, HashSet<Vector3Int>>();
        readonly List<int> zoneIds = new List<int>();

        public float LastDiscoveryTime { get; set; }
        public float LastNudgeTime { get; set; } = -999f;
        /// <summary>How long a visit counts as "recently searched" (seconds).</summary>
        public float Memory { get; set; } = 80f;

        public IReadOnlyList<int> ZoneIds => zoneIds;

        public void Build(SurfaceNavGraph graph)
        {
            lastVisit.Clear(); zoneNodes.Clear(); zoneCells.Clear(); zoneIds.Clear();
            for (int i = 0; i < graph.Count; i++)
            {
                int z = graph.Zones[i];
                if (!zoneNodes.TryGetValue(z, out List<int> list))
                {
                    zoneNodes.Add(z, list = new List<int>());
                    zoneCells.Add(z, new HashSet<Vector3Int>());
                    zoneIds.Add(z);
                }
                list.Add(i);
                zoneCells[z].Add(CellOf(graph.Positions[i]));
            }
        }

        static Vector3Int CellOf(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        public void MarkVisited(Vector3 p, float time) => lastVisit[CellOf(p)] = time;

        public bool RecentlyVisited(Vector3 p, float time) =>
            lastVisit.TryGetValue(CellOf(p), out float t) && time - t < Memory;

        public IReadOnlyList<int> NodesOf(int zone) => zoneNodes.TryGetValue(zone, out List<int> l) ? l : (IReadOnlyList<int>)System.Array.Empty<int>();

        public float Coverage(int zone, float time)
        {
            if (!zoneCells.TryGetValue(zone, out HashSet<Vector3Int> cells) || cells.Count == 0) return 1f;
            int seen = 0;
            foreach (Vector3Int c in cells)
                if (lastVisit.TryGetValue(c, out float t) && time - t < Memory) seen++;
            return seen / (float)cells.Count;
        }

        /// <summary>Zone with the lowest coverage (ties broken by the random source).</summary>
        public int LeastCovered(float time, System.Random rng, int exclude = int.MinValue)
        {
            int best = exclude;
            float bestCov = float.MaxValue;
            foreach (int z in zoneIds)
            {
                if (z == exclude || NodesOf(z).Count < 8) continue;
                float c = Coverage(z, time) + (float)rng.NextDouble() * 0.05f;
                if (c < bestCov) { bestCov = c; best = z; }
            }
            return best == int.MinValue && zoneIds.Count > 0 ? zoneIds[0] : best;
        }
    }
}
