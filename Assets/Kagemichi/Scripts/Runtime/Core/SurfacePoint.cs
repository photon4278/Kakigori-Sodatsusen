using UnityEngine;

namespace Kagemichi.Core
{
    /// <summary>
    /// A point lying on a world surface, together with that surface's outward normal.
    /// The player, the shadow sampler and the region mapper all reason in terms of these.
    /// </summary>
    public struct SurfacePoint
    {
        public Vector3 position;
        public Vector3 normal;
        /// <summary>Collider the point lies on (null if unknown). Lets the player ride moving surfaces.</summary>
        public Collider collider;

        public SurfacePoint(Vector3 position, Vector3 normal, Collider collider = null)
        {
            this.position = position;
            this.normal = normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector3.up;
            this.collider = collider;
        }

        public override string ToString() => $"pos {position:F2} / n {normal:F2}";
    }

    /// <summary>Small math helpers shared by several systems.</summary>
    public static class SurfaceMath
    {
        /// <summary>
        /// Builds two tangent vectors (t1, t2) for a surface normal. Deterministic: the same normal
        /// always yields the same basis, which keeps grid-based sampling stable between frames.
        /// </summary>
        public static void BuildTangents(Vector3 normal, out Vector3 t1, out Vector3 t2)
        {
            Vector3 reference = Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward;
            t1 = Vector3.Cross(reference, normal).normalized;
            t2 = Vector3.Cross(normal, t1).normalized;
        }

        /// <summary>
        /// Carries a tangent direction from one surface to another ("parallel transport").
        /// Walking forward into a wall therefore turns into walking up the wall, and walking over
        /// an edge turns into walking down the side face.
        /// </summary>
        public static Vector3 TransportDirection(Vector3 direction, Vector3 fromNormal, Vector3 toNormal)
        {
            Vector3 rotated = Quaternion.FromToRotation(fromNormal, toNormal) * direction;
            Vector3 projected = Vector3.ProjectOnPlane(rotated, toNormal);
            if (projected.sqrMagnitude < 1e-8f)
            {
                BuildTangents(toNormal, out projected, out _);
            }
            return projected.normalized;
        }
    }
}
