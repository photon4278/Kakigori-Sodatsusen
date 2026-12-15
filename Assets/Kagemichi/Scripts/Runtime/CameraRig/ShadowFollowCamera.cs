using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kagemichi.CameraRig
{
    /// <summary>
    /// Third person orbit camera for a character that walks on walls and ceilings.
    ///
    /// The camera keeps its own "up" vector that follows the player's surface normal with smoothing
    /// (never instantly), and a yaw reference "forward" that is parallel-transported whenever up changes.
    /// Result: climbing a wall tilts the view gradually, walking onto a ceiling rolls it over gradually
    /// instead of flipping, and the control frame (forward / right) stays continuous so WASD keeps
    /// meaning what it meant a moment ago.
    ///
    /// Obstruction: a sphere cast from the pivot pulls the camera in front of buildings (fast in, slow out).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class ShadowFollowCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] ShadowPlayerController player;
        [Tooltip("Smoothed figure; if set, the camera follows it instead of the raw logical pose.")]
        [SerializeField] PlayerVisual visual;
        [SerializeField] PlayerInputReader input;

        [Header("Framing")]
        [Tooltip("Default distance; far enough to read how nearby shadows connect.")]
        [SerializeField, Min(0.5f)] float distance = 7.5f;
        [SerializeField, Min(0.5f)] float minDistance = 2.5f;
        [SerializeField, Min(0.5f)] float maxDistance = 15f;
        [SerializeField, Min(0f)] float zoomStep = 1.2f;
        [Tooltip("Pivot height above the surface, along the player's normal.")]
        [SerializeField] float pivotHeight = 1.1f;

        [Header("Orbit")]
        [SerializeField] float initialYaw = 180f;
        [SerializeField] float defaultPitch = 24f;
        [SerializeField] float minPitch = -30f;
        [SerializeField] float maxPitch = 78f;
        [SerializeField, Min(0f)] float lookSensitivity = 1f;

        [Header("Surface following")]
        [Tooltip("How quickly the camera's up vector follows the surface normal. Lower = gentler rolls.")]
        [SerializeField, Min(0.1f)] float upFollowSharpness = 3f;

        [Header("Collision")]
        [SerializeField] LayerMask collisionMask = ~(1 << 2);
        [SerializeField, Min(0.01f)] float collisionRadius = 0.25f;
        [SerializeField, Min(0f)] float collisionPadding = 0.1f;
        [SerializeField, Min(0f)] float releaseSharpness = 4f;

        [Header("Thin occluders")]
        [Tooltip("Hide (but keep the shadows of) posts, piers and trunks that block the view, instead of zooming in.")]
        [SerializeField] bool hideThinOccluders = true;
        [Tooltip("Objects whose horizontal footprint is below this in both X and Z count as thin.")]
        [SerializeField, Min(0.05f)] float thinOccluderSize = 1.1f;
        [SerializeField, Min(0.01f)] float occluderProbeRadius = 0.2f;

        readonly RaycastHit[] castHits = new RaycastHit[32];
        readonly Dictionary<Renderer, ShadowCastingMode> hidden = new Dictionary<Renderer, ShadowCastingMode>();
        readonly HashSet<Renderer> nowBlocking = new HashSet<Renderer>();
        readonly List<Renderer> restoreBuffer = new List<Renderer>();

        Vector3 up = Vector3.up;
        Vector3 forward = Vector3.forward;
        float pitch;
        float currentDistance;
        bool snapped;

        /// <summary>Control frame used to map WASD (see ShadowPlayerController.ComputeDesiredMove).</summary>
        public Vector3 ControlUp => up;
        public Vector3 ControlForward => forward;
        public Vector3 ControlRight => Vector3.Cross(up, forward).normalized;

        [Tooltip("Optional: follow this transform (position, up = transform.up) instead of the shadow player. " +
                 "Lets other characters that walk on surfaces reuse this camera. Leave empty for the original behaviour.")]
        [SerializeField] Transform targetOverride;

        /// <summary>Sets / clears the follow target override (null restores the original player target).</summary>
        public Transform TargetOverride { get => targetOverride; set => targetOverride = value; }

        Vector3 TargetPosition => targetOverride != null ? targetOverride.position
            : visual != null ? visual.Position : (player != null ? player.transform.position : Vector3.zero);
        Vector3 TargetUp => targetOverride != null ? targetOverride.up
            : visual != null ? visual.Up : (player != null ? player.transform.up : Vector3.up);

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
            if (visual == null) visual = FindAnyObjectByType<PlayerVisual>();
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        void Start()
        {
            SnapToTarget();
            GamePause.SetPaused(false); // locks the cursor for mouse look
        }

        void LateUpdate()
        {
            if (GamePause.IsPaused) return;
            Vector2 look = input != null ? input.Look : Vector2.zero;
            float zoom = input != null ? input.Zoom : 0f;
            ManualUpdate(Time.unscaledDeltaTime, look, zoom);
        }

        /// <summary>Resets orientation behind the target.</summary>
        public void SnapToTarget()
        {
            up = TargetUp;
            forward = Vector3.ProjectOnPlane(Quaternion.Euler(0f, initialYaw, 0f) * Vector3.forward, up);
            if (forward.sqrMagnitude < 1e-6f) SurfaceMath.BuildTangents(up, out forward, out _);
            forward.Normalize();
            pitch = defaultPitch;
            currentDistance = distance;
            snapped = true;
            Place(0f, true);
        }

        /// <summary>One camera update; public so editor tools can step it without play mode.</summary>
        public void ManualUpdate(float dt, Vector2 look, float zoom)
        {
            if (!snapped) SnapToTarget();

            // Follow the surface normal smoothly and transport the yaw reference with it.
            Vector3 newUp = Vector3.Slerp(up, TargetUp, 1f - Mathf.Exp(-upFollowSharpness * dt)).normalized;
            forward = Quaternion.FromToRotation(up, newUp) * forward;
            up = newUp;
            forward = Vector3.ProjectOnPlane(forward, up);
            if (forward.sqrMagnitude < 1e-6f) SurfaceMath.BuildTangents(up, out forward, out _);
            forward.Normalize();

            // Mouse orbit.
            forward = Quaternion.AngleAxis(look.x * lookSensitivity, up) * forward;
            pitch = Mathf.Clamp(pitch - look.y * lookSensitivity, minPitch, maxPitch);
            distance = Mathf.Clamp(distance - zoom * zoomStep, minDistance, maxDistance);

            Place(dt, false);
        }

        void Place(float dt, bool instant)
        {
            Quaternion rotation = Quaternion.LookRotation(forward, up) * Quaternion.Euler(pitch, 0f, 0f);
            // Pivot is offset along the PLAYER's normal so it is never inside the wall/ceiling being walked on.
            Vector3 pivot = TargetPosition + TargetUp * pivotHeight;
            Vector3 back = rotation * Vector3.back;

            // Pull in front of the nearest SOLID obstruction. Thin column-like objects (posts, piers, trunks)
            // are ignored here - zooming in for every post is jarring - and hidden below instead.
            float wanted = distance;
            int hits = Physics.SphereCastNonAlloc(pivot, collisionRadius, back, castHits, distance, collisionMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (hideThinOccluders && IsThinOccluder(castHits[i].collider, thinOccluderSize)) continue;
                if (castHits[i].distance <= 0f) continue; // started inside: ignore
                wanted = Mathf.Min(wanted, Mathf.Max(0.3f, castHits[i].distance - collisionPadding));
            }

            if (instant || wanted < currentDistance) currentDistance = wanted; // pull in immediately
            else currentDistance = Mathf.Lerp(currentDistance, wanted, 1f - Mathf.Exp(-releaseSharpness * dt));

            transform.SetPositionAndRotation(pivot + back * currentDistance, rotation);
            if (hideThinOccluders) UpdateHiddenOccluders(pivot);
        }

        /// <summary>
        /// Thin objects between the camera and the player stop being drawn but keep casting shadows
        /// (ShadowCastingMode.ShadowsOnly): the gameplay-relevant shadow stays visible while the view clears.
        /// Restored as soon as they no longer block the view.
        /// </summary>
        void UpdateHiddenOccluders(Vector3 pivot)
        {
            Vector3 from = transform.position;
            Vector3 toPivot = pivot - from;
            float dist = toPivot.magnitude;
            nowBlocking.Clear();
            if (dist > 0.01f)
            {
                int hits = Physics.SphereCastNonAlloc(from, occluderProbeRadius, toPivot / dist, castHits, dist, collisionMask,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    Collider c = castHits[i].collider;
                    if (!IsThinOccluder(c, thinOccluderSize) || !c.TryGetComponent(out Renderer r)) continue;
                    nowBlocking.Add(r);
                    if (!hidden.ContainsKey(r))
                    {
                        hidden.Add(r, r.shadowCastingMode);
                        r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                    }
                }
            }

            restoreBuffer.Clear();
            foreach (var kv in hidden) if (kv.Key == null || !nowBlocking.Contains(kv.Key)) restoreBuffer.Add(kv.Key);
            foreach (Renderer r in restoreBuffer)
            {
                if (r != null) r.shadowCastingMode = hidden[r];
                hidden.Remove(r);
            }
        }

        /// <summary>Renderers currently hidden by the camera (tests / debug).</summary>
        public int HiddenOccluderCount => hidden.Count;

        /// <summary>Column-like: both horizontal footprint dimensions below 'size' (posts, piers, trunks).</summary>
        public static bool IsThinOccluder(Collider c, float size)
        {
            if (c == null) return false;
            Vector3 s = c.bounds.size;
            return s.x < size && s.z < size;
        }

        void OnDisable()
        {
            foreach (var kv in hidden) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
            hidden.Clear();
        }
    }
}
