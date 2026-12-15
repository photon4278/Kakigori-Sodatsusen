using System;
using Kagemichi.Core;
using Kagemichi.Shadows;
using Kagemichi.World;
using UnityEngine;

namespace Kagemichi.Movement
{
    /// <summary>Kind of surface move a step produced.</summary>
    public enum StepKind
    {
        None,
        /// <summary>Stayed on the same (possibly curved / sloped) surface.</summary>
        Surface,
        /// <summary>Concave corner: walked into a wall / ceiling and transferred onto it (floor to wall, wall to ceiling).</summary>
        InnerCorner,
        /// <summary>Convex corner: walked over an edge and wrapped onto the face beyond it (roof edge, wall top).</summary>
        OuterCorner,
    }

    /// <summary>Why a step was refused.</summary>
    public enum StepBlockReason
    {
        None,
        /// <summary>Some sample on the path is in direct sunlight (rule 1 / rule 2).</summary>
        Lit,
        /// <summary>No surface to stand on ahead: the move would leave the surface into empty air (rule 4).</summary>
        NoSurface,
    }

    /// <summary>Full description of one attempted step (used by the controller, the mapper and the debug view).</summary>
    public struct StepResult
    {
        public bool success;
        public StepKind kind;
        public StepBlockReason blockReason;
        public SurfacePoint from;
        public SurfacePoint to;
        /// <summary>Corner point the path passes through for corner moves.</summary>
        public Vector3 via;
        public bool hasVia;
        /// <summary>First lit sample found when blockReason == Lit.</summary>
        public Vector3 litPoint;
    }

    /// <summary>Tunable parameters for surface walking.</summary>
    [Serializable]
    public class SurfaceWalkerSettings
    {
        [Tooltip("Layers the player can crawl on.")]
        public LayerMask surfaceMask = ~(1 << 2);

        [Tooltip("Longest single step (metres). Longer moves are split into sub-steps.")]
        [Min(0.02f)] public float maxStepLength = 0.12f;

        [Tooltip("Height above the surface at which a forward ray looks for walls / ceilings ahead.")]
        [Min(0.01f)] public float cornerProbeHeight = 0.1f;

        [Tooltip("Minimum angle (degrees) between two surfaces for the change to count as a corner.")]
        [Range(5f, 89f)] public float minCornerAngle = 30f;

        [Tooltip("How far above the predicted point the surface-follow ray starts.")]
        [Min(0.01f)] public float snapUpDistance = 0.25f;

        [Tooltip("How far below the predicted point the surface-follow ray searches.")]
        [Min(0.01f)] public float snapDownDistance = 0.4f;

        [Tooltip("Depths (metres) below an edge at which the wrap-around ray looks for the side face. Small first.")]
        public float[] wrapDepths = { 0.03f, 0.1f };

        [Tooltip("Distance kept from a concave corner line when sampling shadow, so a face never tests against its neighbour.")]
        [Min(0f)] public float cornerInset = 0.03f;

        [Tooltip("Extra length added to forward rays.")]
        [Min(0f)] public float skinWidth = 0.02f;

        [Tooltip("A plain surface-follow step may not turn the normal by more than this (degrees).")]
        [Range(10f, 179f)] public float maxSurfaceTurnPerStep = 80f;

        [Tooltip("A surface point only counts if there is free space in front of it: a sphere this far out along " +
                 "the normal must not overlap any collider. Rejects faces buried inside other objects (e.g. the " +
                 "bottom of a box resting on the ground), which would otherwise be 'always dark' tunnels.")]
        [Min(0.001f)] public float openSpaceProbeOffset = 0.03f;
        [Min(0.001f)] public float openSpaceProbeRadius = 0.02f;

        [Tooltip("Support check along surface steps: ray starts this far above each path sample ...")]
        [Min(0.001f)] public float supportProbeLift = 0.05f;
        [Tooltip("... and must hit a surface within this depth below it (no walking over cracks of empty air).")]
        [Min(0.001f)] public float supportProbeDepth = 0.1f;
    }

    /// <summary>
    /// Moves a point across arbitrary collider surfaces, ignoring gravity, and validates that every
    /// centimetre of the path is in shadow.
    ///
    /// One step = find the next surface point (wall ahead? surface below? edge to wrap around?) and then
    /// sample the path between the two points at most <see cref="ShadowSettings.sampleSpacing"/> apart.
    /// Because the player only ever advances through validated steps, everywhere the player can reach is
    /// connected to where it started by a continuous shadowed path. That is how rule 2 ("shadows must be
    /// connected - no jumping over light") is enforced: there is no other way to move.
    ///
    /// The same walker drives the Tab "shadow sense" flood fill, so what the sense mode shows as connected
    /// is exactly what the controller allows.
    /// </summary>
    public sealed class SurfaceWalker
    {
        readonly SurfaceWalkerSettings settings;
        readonly ShadowSettings shadowSettings;
        readonly IShadowQuery query;

        public SurfaceWalker(SurfaceWalkerSettings settings, IShadowQuery query, ShadowSettings shadowSettings)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.query = query ?? throw new ArgumentNullException(nameof(query));
            this.shadowSettings = shadowSettings ?? throw new ArgumentNullException(nameof(shadowSettings));
        }

        public SurfaceWalkerSettings Settings => settings;
        public ShadowSettings ShadowSettings => shadowSettings;
        public IShadowQuery Query => query;

        /// <summary>Shadow test for a surface point.</summary>
        public bool IsShadowed(in SurfacePoint p) => query.IsShadowed(p.position, p.normal);

        /// <summary>
        /// Finds the closest surface below <paramref name="position"/> along -<paramref name="up"/>. Used for spawning.
        /// </summary>
        public bool TryProjectToSurface(Vector3 position, Vector3 up, float maxDistance, out SurfacePoint point)
        {
            if (Physics.Raycast(position + up * 0.05f, -up, out RaycastHit hit, maxDistance + 0.05f,
                    settings.surfaceMask, QueryTriggerInteraction.Ignore))
            {
                point = new SurfacePoint(hit.point, hit.normal, hit.collider);
                return true;
            }
            point = default;
            return false;
        }

        /// <summary>
        /// Attempts to move <paramref name="distance"/> metres from <paramref name="from"/> along
        /// <paramref name="direction"/> (projected onto the current surface).
        /// </summary>
        /// <param name="validateShadow">If true the whole path must be in shadow (always true for gameplay).</param>
        public bool TryStep(in SurfacePoint from, Vector3 direction, float distance, bool validateShadow, out StepResult result)
        {
            result = default;
            result.from = from;

            Vector3 dir = Vector3.ProjectOnPlane(direction, from.normal);
            if (dir.sqrMagnitude < 1e-8f || distance <= 0f)
            {
                result.blockReason = StepBlockReason.NoSurface;
                return false;
            }
            dir.Normalize();

            if (!FindCandidate(from, dir, distance, ref result) || !IsOpenSurface(result.to)
                || NonWalkableSurface.IsNonWalkable(result.to.collider))
            {
                result.blockReason = StepBlockReason.NoSurface;
                return false;
            }

            if (validateShadow && !ValidateShadow(ref result, dir))
            {
                result.blockReason = StepBlockReason.Lit;
                return false;
            }

            result.success = true;
            return true;
        }

        /// <summary>True if the surface point faces open space (not buried inside another collider).</summary>
        public bool IsOpenSurface(in SurfacePoint p)
        {
            Vector3 c = p.position + p.normal * settings.openSpaceProbeOffset;
            return !Physics.CheckSphere(c, settings.openSpaceProbeRadius, settings.surfaceMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// True if every point strictly between a and b (at shadow sample spacing) has a surface just beneath it.
        /// </summary>
        bool IsPathSupported(Vector3 a, Vector3 b, Vector3 normal)
        {
            float length = Vector3.Distance(a, b);
            int count = Mathf.CeilToInt(length / shadowSettings.sampleSpacing);
            float lift = settings.supportProbeLift;
            for (int i = 1; i < count; i++)
            {
                Vector3 s = Vector3.Lerp(a, b, (float)i / count);
                if (!Physics.Raycast(s + normal * lift, -normal, lift + settings.supportProbeDepth, settings.surfaceMask,
                        QueryTriggerInteraction.Ignore))
                    return false;
            }
            return true;
        }

        /// <summary>Geometric part of a step: where would we end up? (No shadow test.)</summary>
        bool FindCandidate(in SurfacePoint from, Vector3 dir, float distance, ref StepResult r)
        {
            Vector3 p = from.position;
            Vector3 n = from.normal;
            int mask = settings.surfaceMask;

            // 1) Something in the way just above the surface -> concave corner (floor->wall, wall->ceiling ...).
            Vector3 probeOrigin = p + n * settings.cornerProbeHeight;
            if (Physics.Raycast(probeOrigin, dir, out RaycastHit wallHit, distance + settings.skinWidth, mask,
                    QueryTriggerInteraction.Ignore))
            {
                if (Vector3.Angle(wallHit.normal, n) >= settings.minCornerAngle)
                {
                    r.kind = StepKind.InnerCorner;
                    r.via = wallHit.point - n * settings.cornerProbeHeight; // corner line on the current surface
                    r.hasVia = true;
                    r.to = new SurfacePoint(wallHit.point, wallHit.normal, wallHit.collider);
                    return true;
                }
            }

            // 2) Follow the surface: look for it under the predicted point (handles slopes and curved surfaces).
            Vector3 target = p + dir * distance;
            if (Physics.Raycast(target + n * settings.snapUpDistance, -n, out RaycastHit surfaceHit,
                    settings.snapUpDistance + settings.snapDownDistance, mask, QueryTriggerInteraction.Ignore))
            {
                // The path to that point must be on solid surface the whole way. Without this, a step could
                // hop between two separate coplanar faces across a crack of empty air (rule 4), and the
                // air would even read as "shadow" because its assumed normal faces away from the sun.
                if (Vector3.Angle(surfaceHit.normal, n) <= settings.maxSurfaceTurnPerStep
                    && IsPathSupported(p, surfaceHit.point, n))
                {
                    r.kind = StepKind.Surface;
                    r.to = new SurfacePoint(surfaceHit.point, surfaceHit.normal, surfaceHit.collider);
                    return true;
                }
            }

            // 3) Nothing below -> we walked past an edge. Look back from just under the edge for the side face.
            if (settings.wrapDepths != null)
            {
                foreach (float depth in settings.wrapDepths)
                {
                    Vector3 origin = target - n * depth;
                    if (Physics.Raycast(origin, -dir, out RaycastHit edgeHit, distance + settings.skinWidth, mask,
                            QueryTriggerInteraction.Ignore)
                        && Vector3.Angle(edgeHit.normal, n) >= settings.minCornerAngle)
                    {
                        r.kind = StepKind.OuterCorner;
                        r.via = edgeHit.point + n * depth; // the edge itself
                        r.hasVia = true;
                        r.to = new SurfacePoint(edgeHit.point, edgeHit.normal, edgeHit.collider);
                        return true;
                    }
                }
            }

            // 4) Empty air in every direction: rule 4, no surface no movement.
            return false;
        }

        /// <summary>Samples the full path of a step. Every sample must be shadowed.</summary>
        bool ValidateShadow(ref StepResult r, Vector3 dir)
        {
            float spacing = shadowSettings.sampleSpacing;
            Vector3 p = r.from.position;
            Vector3 n = r.from.normal;

            switch (r.kind)
            {
                case StepKind.Surface:
                {
                    Vector3 avgNormal = (n + r.to.normal).normalized;
                    return SampleSegment(p, r.to.position, avgNormal, spacing, ref r)
                           && SamplePoint(r.to.position, r.to.normal, ref r);
                }
                case StepKind.InnerCorner:
                {
                    // Current face up to just before the corner line, then the new face from just after it.
                    float inset = settings.cornerInset;
                    Vector3 toCorner = Vector3.ProjectOnPlane(r.via - p, n);
                    Vector3 a = toCorner.magnitude > inset ? r.via - toCorner.normalized * inset : p;
                    Vector3 b = r.via + n * inset;
                    return SampleSegment(p, a, n, spacing, ref r)
                           && SamplePoint(b, r.to.normal, ref r)
                           && SampleSegment(b, r.to.position, r.to.normal, spacing, ref r);
                }
                case StepKind.OuterCorner:
                {
                    return SampleSegment(p, r.via, n, spacing, ref r)
                           && SamplePoint(r.via, r.to.normal, ref r)
                           && SampleSegment(r.via, r.to.position, r.to.normal, spacing, ref r);
                }
                default:
                    return false;
            }
        }

        /// <summary>Samples (a, b] at most <paramref name="spacing"/> apart. The start point is assumed already valid.</summary>
        bool SampleSegment(Vector3 a, Vector3 b, Vector3 normal, float spacing, ref StepResult r)
        {
            float length = Vector3.Distance(a, b);
            if (length < 1e-5f) return true;
            int count = Mathf.Max(1, Mathf.CeilToInt(length / spacing));
            for (int i = 1; i <= count; i++)
            {
                Vector3 s = Vector3.Lerp(a, b, (float)i / count);
                if (!query.IsShadowed(s, normal))
                {
                    r.litPoint = s;
                    return false;
                }
            }
            return true;
        }

        bool SamplePoint(Vector3 position, Vector3 normal, ref StepResult r)
        {
            if (query.IsShadowed(position, normal)) return true;
            r.litPoint = position;
            return false;
        }
    }
}
