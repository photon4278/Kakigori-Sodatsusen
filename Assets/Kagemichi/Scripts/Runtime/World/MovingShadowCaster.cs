using UnityEngine;

namespace Kagemichi.World
{
    /// <summary>
    /// Moves or rotates a shadow-casting object (sliding signboards, rotating panels, windmill blades).
    /// The collider moves with the mesh, so the gameplay shadow follows the rendered one automatically.
    /// Add a kinematic Rigidbody (the scene builder does) so PhysX treats it as a moving body.
    /// </summary>
    [DefaultExecutionOrder(-50)] // move before the player samples shadows this frame
    public class MovingShadowCaster : MonoBehaviour
    {
        public enum Mode { Oscillate, Rotate }

        [SerializeField] Mode mode = Mode.Oscillate;

        [Header("Oscillate")]
        [Tooltip("World offset of the far end of the motion, relative to the start position.")]
        [SerializeField] Vector3 offset = new Vector3(-4f, 0f, 0f);
        [SerializeField, Min(0.1f)] float period = 20f;
        [SerializeField, Range(0f, 1f)] float phase;

        [Header("Rotate")]
        [SerializeField] Vector3 localAxis = Vector3.forward;
        [SerializeField] float degreesPerSecond = 20f;

        [Header("Common")]
        [Tooltip("Runtime speed multiplier (interactables such as a windmill brake can change it).")]
        [SerializeField, Min(0f)] float speedMultiplier = 1f;

        Vector3 startPosition;
        bool started;
        float clock;

        public float SpeedMultiplier { get => speedMultiplier; set => speedMultiplier = Mathf.Max(0f, value); }

        void Awake() => EnsureStarted();

        /// <summary>Captures the start pose once (Awake does not run for edit-mode tests and tools).</summary>
        void EnsureStarted()
        {
            if (started) return;
            startPosition = transform.position;
            started = true;
        }

        void Update() => Advance(Time.deltaTime);

        /// <summary>Sets up a back-and-forth motion from code (level scripts, tests).</summary>
        public void ConfigureOscillation(Vector3 worldOffset, float periodSeconds, float startPhase = 0f)
        {
            mode = Mode.Oscillate;
            offset = worldOffset;
            period = Mathf.Max(0.1f, periodSeconds);
            phase = startPhase;
        }

        /// <summary>Sets up a continuous rotation from code (level scripts, tests).</summary>
        public void ConfigureRotation(Vector3 axis, float speedDegreesPerSecond)
        {
            mode = Mode.Rotate;
            localAxis = axis;
            degreesPerSecond = speedDegreesPerSecond;
        }

        /// <summary>Advances the motion by dt seconds (public for tests / tools).</summary>
        public void Advance(float dt)
        {
            EnsureStarted();
            clock += dt * speedMultiplier;
            if (mode == Mode.Oscillate)
            {
                // 0 -> 1 -> 0 with smooth turnarounds.
                float k = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * (clock / period + phase));
                transform.position = startPosition + offset * k;
            }
            else
            {
                transform.Rotate(localAxis, degreesPerSecond * speedMultiplier * dt, Space.Self);
            }
        }
    }
}
