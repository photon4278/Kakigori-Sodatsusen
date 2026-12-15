using UnityEngine;

namespace Kagemichi.Core
{
    /// <summary>
    /// Pushes this frame's transform changes (moving shadow casters, awnings, the sun's world) into the
    /// physics scene before the player and the shadow sense run their raycasts. Without it, queries would
    /// see colliders where they were at the last physics step, and the gameplay shadow would lag the
    /// rendered one by up to a fixed timestep.
    /// Order: movers (-50) -> this (-30) -> player (0).
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public class PhysicsSync : MonoBehaviour
    {
        void Update() => Physics.SyncTransforms();
    }
}
