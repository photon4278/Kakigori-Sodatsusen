using UnityEngine;

namespace Kagemichi.Shadows
{
    /// <summary>
    /// The single source of truth for "is this surface point in shadow?".
    ///
    /// Gameplay never reads the rendering shadow map. Everything (movement, exposure, sense mode,
    /// debug views) goes through this interface, so the implementation can be optimised or replaced
    /// (e.g. with a cached shadow volume or a GPU readback) without touching any other system.
    /// </summary>
    public interface IShadowQuery
    {
        /// <summary>Unit vector pointing from the world toward the sun. Same vector that orients the light.</summary>
        Vector3 DirectionToSun { get; }

        /// <summary>True if a point on a surface with the given outward normal receives no direct sunlight.</summary>
        bool IsShadowed(Vector3 surfacePosition, Vector3 surfaceNormal);
    }
}
