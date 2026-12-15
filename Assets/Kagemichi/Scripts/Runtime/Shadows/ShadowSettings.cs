using System;
using UnityEngine;

namespace Kagemichi.Shadows
{
    /// <summary>Tunable parameters of the gameplay shadow test. Edited on the ShadowSystem component.</summary>
    [Serializable]
    public class ShadowSettings
    {
        [Tooltip("Layers whose colliders block sunlight. The player has no collider, so it never shadows itself.")]
        public LayerMask casterMask = ~(1 << 2); // everything except "Ignore Raycast"

        [Tooltip("Lit gaps narrower than this (metres) are treated as connected. Absorbs floating point and " +
                 "shadow-map error only; it must stay far smaller than any gap a player can see.")]
        [Min(0f)] public float gapTolerance = 0.03f;

        [Tooltip("Maximum spacing (metres) between shadow samples along any movement path. A lit gap wider than " +
                 "sampleSpacing + gapTolerance is guaranteed to block movement.")]
        [Min(0.005f)] public float sampleSpacing = 0.04f;

        [Tooltip("How far toward the sun occluders are searched (metres).")]
        [Min(1f)] public float maxCastDistance = 250f;

        [Tooltip("Distance the test origin is lifted off the surface to avoid hitting the surface itself.")]
        [Min(0.0005f)] public float surfaceOffset = 0.01f;

        [Tooltip("If dot(normal, directionToSun) is at or below this, the surface faces away from the sun and is " +
                 "in its own (attached) shadow - e.g. a wall on the far side of a building, or any ceiling.")]
        [Range(-0.2f, 0.2f)] public float selfShadowDotThreshold = 0f;

        /// <summary>Lit gap width (metres) above which blocking is guaranteed regardless of sample placement.</summary>
        public float GuaranteedBlockingGap => sampleSpacing + gapTolerance;
    }
}
