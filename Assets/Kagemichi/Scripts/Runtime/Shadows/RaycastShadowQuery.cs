using System;
using UnityEngine;

namespace Kagemichi.Shadows
{
    /// <summary>
    /// Physics based shadow test. A surface point is in shadow when
    ///   (a) the surface faces away from the sun (attached shadow: back walls, ceilings), or
    ///   (b) something blocks the straight line from the point toward the sun (cast shadow).
    ///
    /// Because the sun is a directional light and the colliders match the rendered meshes, this is the
    /// same geometric question the shadow map answers, so the visible shadow and the walkable area agree
    /// (up to the renderer's shadow bias / filtering, a few centimetres).
    ///
    /// Gap tolerance: (b) is tested with a thin sphere (radius = gapTolerance / 2) instead of a ray. That
    /// "dilates" every occluder slightly, so micro gaps caused by float error or by two meshes that merely
    /// touch are closed, while any gap the player can actually see stays lit. A plain ray is used as a
    /// fallback because sphere casts ignore colliders that already overlap the start sphere (which happens
    /// right next to a wall).
    /// </summary>
    public sealed class RaycastShadowQuery : IShadowQuery
    {
        readonly ShadowSettings settings;
        readonly Func<Vector3> directionToSunProvider;

        /// <summary>Number of IsShadowed calls since the last ResetCounter (debug / profiling).</summary>
        public int QueryCount { get; private set; }

        public RaycastShadowQuery(ShadowSettings settings, Func<Vector3> directionToSunProvider)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.directionToSunProvider = directionToSunProvider ?? throw new ArgumentNullException(nameof(directionToSunProvider));
        }

        public ShadowSettings Settings => settings;

        public Vector3 DirectionToSun
        {
            get
            {
                Vector3 d = directionToSunProvider();
                return d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.up;
            }
        }

        public void ResetCounter() => QueryCount = 0;

        public bool IsShadowed(Vector3 surfacePosition, Vector3 surfaceNormal)
        {
            QueryCount++;
            Vector3 toSun = DirectionToSun;

            // (a) Attached shadow: the surface itself faces away from the sun.
            if (Vector3.Dot(surfaceNormal, toSun) <= settings.selfShadowDotThreshold)
                return true;

            // (b) Cast shadow, with tolerance dilation.
            float radius = settings.gapTolerance * 0.5f;
            if (radius > 0f)
            {
                Vector3 sphereOrigin = surfacePosition + surfaceNormal * (radius + settings.surfaceOffset);
                if (Physics.SphereCast(sphereOrigin, radius, toSun, out _, settings.maxCastDistance,
                        settings.casterMask, QueryTriggerInteraction.Ignore))
                    return true;
            }

            Vector3 rayOrigin = surfacePosition + surfaceNormal * settings.surfaceOffset;
            return Physics.Raycast(rayOrigin, toSun, settings.maxCastDistance, settings.casterMask,
                QueryTriggerInteraction.Ignore);
        }
    }
}
