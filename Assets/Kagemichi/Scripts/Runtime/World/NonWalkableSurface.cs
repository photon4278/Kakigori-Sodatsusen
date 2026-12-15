using UnityEngine;

namespace Kagemichi.World
{
    /// <summary>
    /// Marks a collider's surface as one the shadow cannot cling to (water, polished gold, smooth marble),
    /// even when it lies in shadow. It still blocks sunlight and still blocks movement rays, so the player
    /// can neither stand on it nor pass through it. Level design tool for routing: e.g. a pool isolates a
    /// tower from the ground, smooth piers stop a viaduct being climbed from anywhere along its length.
    /// </summary>
    [DisallowMultipleComponent]
    public class NonWalkableSurface : MonoBehaviour
    {
        /// <summary>True if the collider (or its object) is marked non-walkable.</summary>
        public static bool IsNonWalkable(Collider c) => c != null && c.TryGetComponent(out NonWalkableSurface _);
    }
}
