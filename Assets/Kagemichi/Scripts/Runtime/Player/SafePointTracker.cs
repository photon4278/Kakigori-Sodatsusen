using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Shadows;

namespace Kagemichi.Player
{
    /// <summary>
    /// Breadcrumb trail of places the player has legitimately stood in shadow.
    /// Recovery after exposure always returns to one of these, so exposure can never be used to
    /// "teleport" across light: the player only ever comes back to somewhere it already reached by
    /// a continuous shadow path.
    /// </summary>
    public sealed class SafePointTracker
    {
        readonly List<SurfacePoint> points = new List<SurfacePoint>();
        readonly int capacity;

        public SafePointTracker(int capacity) { this.capacity = capacity < 2 ? 2 : capacity; }

        public int Count => points.Count;
        public SurfacePoint Newest => points[points.Count - 1];

        public void Reset(SurfacePoint start)
        {
            points.Clear();
            points.Add(start);
        }

        /// <summary>Adds a breadcrumb if far enough from the previous one.</summary>
        public void Record(SurfacePoint p, float minSpacing)
        {
            if (points.Count > 0 && (points[points.Count - 1].position - p.position).sqrMagnitude < minSpacing * minSpacing)
                return;
            if (points.Count >= capacity) points.RemoveAt(0);
            points.Add(p);
        }

        /// <summary>Most recent breadcrumb that is in shadow right now (shadows may have moved since).</summary>
        public bool TryFindShadowed(IShadowQuery query, out SurfacePoint result)
        {
            for (int i = points.Count - 1; i >= 0; i--)
            {
                if (query.IsShadowed(points[i].position, points[i].normal))
                {
                    result = points[i];
                    return true;
                }
            }
            result = default;
            return false;
        }
    }
}
