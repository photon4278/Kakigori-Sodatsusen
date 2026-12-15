using UnityEngine;

namespace Kagemichi.Player
{
    /// <summary>
    /// The visible silhouette. Follows the logical player pose with smoothing so corner transitions read
    /// as a fluid roll instead of a snap, and plays the "form collapsing" effect while exposed.
    ///
    /// The figure itself is any child hierarchy under <see cref="figure"/> - swap the placeholder capsule
    /// for a real model without touching code. The figure must have no colliders and must not cast
    /// shadows (a shadow does not cast a shadow).
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class PlayerVisual : MonoBehaviour
    {
        [SerializeField] ShadowPlayerController player;
        [Tooltip("Root of the replaceable model. Scaled / jittered by the exposure effect.")]
        [SerializeField] Transform figure;

        [Header("Smoothing")]
        [SerializeField, Min(0f)] float positionSharpness = 22f;
        [SerializeField, Min(0f)] float rotationSharpness = 12f;

        [Header("Exposure effect")]
        [Tooltip("Figure scale at full exposure (flattened and spread, like a shadow being burnt away).")]
        [SerializeField] Vector3 collapsedScale = new Vector3(1.5f, 0.15f, 1.5f);
        [SerializeField, Min(0f)] float jitterAmplitude = 0.07f;
        [SerializeField, Min(0f)] float jitterFrequency = 38f;
        [Tooltip("Seconds of the re-forming animation after recovering to a safe shadow.")]
        [SerializeField, Min(0.01f)] float reformDuration = 0.45f;

        Vector3 baseFigureScale = Vector3.one;
        float reformTimer;

        /// <summary>Smoothed surface "up" of the figure (used by the camera).</summary>
        public Vector3 Up => transform.up;
        public Vector3 Position => transform.position;
        public ShadowPlayerController Player => player;

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
            if (figure != null) baseFigureScale = figure.localScale;
        }

        void OnEnable()
        {
            if (player != null) player.Respawned += OnRespawned;
        }

        void OnDisable()
        {
            if (player != null) player.Respawned -= OnRespawned;
        }

        void Start() => SnapToPlayer();

        void LateUpdate() => ManualUpdate(Time.deltaTime);

        /// <summary>Instantly matches the logical pose.</summary>
        public void SnapToPlayer()
        {
            if (player == null) return;
            transform.SetPositionAndRotation(player.transform.position, player.transform.rotation);
        }

        /// <summary>Per-frame update; public so editor tools can step it without play mode.</summary>
        public void ManualUpdate(float dt)
        {
            if (player == null) return;

            float pt = 1f - Mathf.Exp(-positionSharpness * dt);
            float rt = 1f - Mathf.Exp(-rotationSharpness * dt);
            transform.position = Vector3.Lerp(transform.position, player.transform.position, pt);
            transform.rotation = Quaternion.Slerp(transform.rotation, player.transform.rotation, rt);

            if (figure == null) return;

            float e = player.Exposure01;
            Vector3 scale = Vector3.Lerp(baseFigureScale, Vector3.Scale(baseFigureScale, collapsedScale), e * e);
            if (reformTimer > 0f)
            {
                reformTimer -= dt;
                float k = 1f - Mathf.Clamp01(reformTimer / reformDuration);
                scale *= Mathf.SmoothStep(0.2f, 1f, k);
            }
            figure.localScale = scale;

            float t = Time.realtimeSinceStartup * jitterFrequency;
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, 0f, Mathf.PerlinNoise(0.7f, t) - 0.5f);
            figure.localPosition = jitter * (2f * jitterAmplitude * e);
        }

        void OnRespawned()
        {
            SnapToPlayer();
            reformTimer = reformDuration;
        }
    }
}
