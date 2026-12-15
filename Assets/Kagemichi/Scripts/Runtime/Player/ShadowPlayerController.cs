using System;
using Kagemichi.CameraRig;
using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Movement;
using Kagemichi.Shadows;
using UnityEngine;

namespace Kagemichi.Player
{
    /// <summary>Where the last recovery sent the player.</summary>
    public enum RespawnSource { None, Breadcrumb, Haven, Spawn }

    public enum ShadowPresence
    {
        /// <summary>Standing in shadow: normal movement.</summary>
        InShadow,
        /// <summary>Sunlight is touching the player: no movement, form collapses, then recovery.</summary>
        Exposed,
    }

    /// <summary>
    /// The shadow being. Lives ON surfaces (no gravity, no jumping, no rigidbody) and moves only through
    /// steps validated by <see cref="SurfaceWalker"/>, i.e. only through continuously shadowed paths.
    ///
    /// Per frame:
    ///  1. Re-test the current point (the sun or an object may have moved, rule 5 / requirement 5-6).
    ///  2. In shadow: convert input to a tangent direction and advance in sub-steps; each sub-step either
    ///     stays on the surface, turns a concave corner, wraps a convex edge, or is refused (stop at the
    ///     boundary, with a small slide along it).
    ///  3. Exposed: movement is disabled, exposure accumulates; at the limit the player returns to the most
    ///     recent breadcrumb that is in shadow now.
    ///
    /// The transform of this object is the logical pose (feet on surface, up = surface normal). The
    /// visible figure smooths it separately (PlayerVisual), so corner snaps never pop on screen.
    /// </summary>
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    public class ShadowPlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] ShadowSystem shadowSystem;
        [SerializeField] ShadowFollowCamera cameraRig;
        [SerializeField] PlayerInputReader input;

        [Header("Movement")]
        [SerializeField, Min(0f)] float walkSpeed = 3.2f;
        [SerializeField, Min(0f)] float sprintSpeed = 6f;
        [Tooltip("Safety cap on sub-steps per frame.")]
        [SerializeField, Range(1, 64)] int maxSubstepsPerFrame = 32;
        [Tooltip("When blocked, try deflected directions (degrees) to slide along the shadow boundary.")]
        [SerializeField] float[] slideAngles = { 35f, 65f };
        [Tooltip("Largest frame delta used for movement (avoids huge steps after a hitch).")]
        [SerializeField, Min(0.005f)] float maxDeltaTime = 0.1f;

        [Header("Exposure and recovery")]
        [Tooltip("Seconds of continuous sunlight before the form collapses and returns to a safe shadow.")]
        [SerializeField, Min(0.05f)] float exposureLimit = 1.0f;
        [Tooltip("Exposure seconds removed per second while back in shadow.")]
        [SerializeField, Min(0f)] float exposureRecoveryRate = 2.5f;
        [Tooltip("Distance between safe-point breadcrumbs (metres).")]
        [SerializeField, Min(0.05f)] float safePointSpacing = 0.5f;
        [SerializeField, Range(4, 512)] int safePointCapacity = 96;

        [Header("Spawn")]
        [Tooltip("How far below its transform the player searches for a surface at start.")]
        [SerializeField, Min(0.1f)] float spawnProbeDistance = 4f;

        [Header("Moving surfaces")]
        [Tooltip("When the surface under the player moves, the player is carried with it and re-glued to " +
                 "the surface within this distance.")]
        [SerializeField, Min(0.01f)] float anchorResnapDistance = 0.25f;

        // Anchor = the transform of the collider the player stands on, with the pose in its local space.
        Transform anchor;
        Matrix4x4 anchorMatrix;
        Vector3 anchorLocalPosition, anchorLocalNormal, anchorLocalFacing;

        IShadowQuery query;
        SurfaceWalker walker;
        SafePointTracker safePoints;
        SurfacePoint current;
        SurfacePoint spawnPoint;
        Vector3 facing = Vector3.forward;
        float exposure;
        bool initialized;

        /// <summary>Raised when a corner transition happens (floor-wall, wall-ceiling, edge wrap).</summary>
        public event Action<StepResult> SurfaceTransition;
        /// <summary>Raised after the player returned to a safe shadow.</summary>
        public event Action Respawned;

        public SurfacePoint Current => current;
        public Vector3 Position => current.position;
        public Vector3 SurfaceNormal => current.normal;
        public Vector3 Facing => facing;
        public ShadowPresence Presence { get; private set; }
        public bool IsShadowed { get; private set; } = true;
        public bool IsMoving { get; private set; }
        public float Exposure01 => Mathf.Clamp01(exposure / exposureLimit);
        public bool IsInitialized => initialized;
        public StepResult LastStep { get; private set; }
        public StepResult LastBlockedStep { get; private set; }
        public StepResult LastTransition { get; private set; }
        public int RespawnCount { get; private set; }
        public RespawnSource LastRespawnSource { get; private set; }
        /// <summary>Transform of the surface the player is attached to (null if unknown).</summary>
        public Transform Anchor => anchor;
        public float WalkSpeed => walkSpeed;
        public ShadowFollowCamera CameraRig => cameraRig;
        public PlayerInputReader InputReader => input;

        void Awake()
        {
            if (shadowSystem == null) shadowSystem = FindAnyObjectByType<ShadowSystem>();
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            if (cameraRig == null) cameraRig = FindAnyObjectByType<ShadowFollowCamera>();
        }

        void Start()
        {
            if (shadowSystem != null && !initialized)
            {
                if (!shadowSystem.IsBuilt) shadowSystem.Build();
                Initialize(shadowSystem.Query, shadowSystem.Walker);
                SnapToSurface();
            }
        }

        /// <summary>Injects the shadow test and walker (scene startup, tests and editor tools).</summary>
        public void Initialize(IShadowQuery shadowQuery, SurfaceWalker surfaceWalker)
        {
            query = shadowQuery;
            walker = surfaceWalker;
            safePoints = new SafePointTracker(safePointCapacity);
            initialized = query != null && walker != null;
        }

        /// <summary>Overrides the camera used for input mapping (editor simulation).</summary>
        public void SetCameraRig(ShadowFollowCamera rig) => cameraRig = rig;

        /// <summary>Places the player on the surface below its transform and makes that the spawn point.</summary>
        public bool SnapToSurface()
        {
            if (!initialized) return false;
            Vector3 up = transform.up;
            if (!walker.TryProjectToSurface(transform.position + up * 0.5f, up, spawnProbeDistance, out SurfacePoint p))
            {
                Debug.LogWarning($"[Kagemichi] No surface below player spawn at {transform.position}.", this);
                return false;
            }
            Teleport(p, transform.forward);
            spawnPoint = p;
            return true;
        }

        /// <summary>Hard-sets the pose (spawn / recovery / tests). Resets exposure and the breadcrumb trail.</summary>
        public void Teleport(SurfacePoint p, Vector3 desiredFacing)
        {
            current = p;
            facing = Vector3.ProjectOnPlane(desiredFacing, p.normal);
            if (facing.sqrMagnitude < 1e-6f) SurfaceMath.BuildTangents(p.normal, out facing, out _);
            facing.Normalize();
            exposure = 0f;
            Presence = ShadowPresence.InShadow;
            safePoints?.Reset(p);
            ApplyTransform();
        }

        void Update()
        {
            if (!initialized || GamePause.IsPaused) return;
            Vector2 axes = input != null ? input.Move : Vector2.zero;
            bool sprint = input != null && input.Sprint;
            Tick(Time.deltaTime, ComputeDesiredMove(axes), sprint);
        }

        /// <summary>
        /// Maps stick / WASD input to a world direction on the current surface.
        /// The input is first expressed in the camera's frame (camera up, camera forward), then rotated from
        /// the camera's up to the surface normal. Because the camera's up lags smoothly behind the surface,
        /// "forward" keeps meaning the same thing across a floor-to-wall transition: holding W toward a wall
        /// becomes climbing it, holding W up a wall onto a ceiling becomes crossing the ceiling.
        /// </summary>
        public Vector3 ComputeDesiredMove(Vector2 axes)
        {
            if (axes.sqrMagnitude < 1e-6f) return Vector3.zero;

            Vector3 up, forward, right;
            if (cameraRig != null)
            {
                up = cameraRig.ControlUp;
                forward = cameraRig.ControlForward;
                right = cameraRig.ControlRight;
            }
            else
            {
                up = current.normal;
                forward = facing;
                right = Vector3.Cross(up, forward);
            }

            Vector3 v = forward * axes.y + right * axes.x;
            float magnitude = Mathf.Clamp01(v.magnitude);
            Vector3 aligned = Quaternion.FromToRotation(up, current.normal) * v;
            Vector3 tangent = Vector3.ProjectOnPlane(aligned, current.normal);
            if (tangent.sqrMagnitude < 1e-8f) return Vector3.zero;
            return tangent.normalized * magnitude;
        }

        /// <summary>
        /// One simulation tick. <paramref name="desiredMove"/> is a world-space direction (length 0..1).
        /// Public so tests and editor tools can drive the player deterministically.
        /// </summary>
        public void Tick(float deltaTime, Vector3 desiredMove, bool sprint)
        {
            if (!initialized) return;
            float dt = Mathf.Min(deltaTime, maxDeltaTime);

            // 0. If the surface we stand on moved, ride along with it.
            FollowAnchor();

            // 1. The world may have changed under us (sun moved, an object moved away).
            IsShadowed = query.IsShadowed(current.position, current.normal);

            if (!IsShadowed)
            {
                // 3. Exposed: absolutely no voluntary movement while in sunlight.
                Presence = ShadowPresence.Exposed;
                IsMoving = false;
                exposure += dt;
                if (exposure >= exposureLimit) RecoverToSafeShadow();
            }
            else
            {
                // 2. Normal shadow movement.
                Presence = ShadowPresence.InShadow;
                exposure = Mathf.Max(0f, exposure - exposureRecoveryRate * dt);
                float speed = sprint ? sprintSpeed : walkSpeed;
                Move(Vector3.ClampMagnitude(desiredMove, 1f) * (speed * dt));
                safePoints.Record(current, safePointSpacing);
                ActivateNearbyHavens();
            }

            ApplyTransform();
        }

        void Move(Vector3 displacement)
        {
            float remaining = displacement.magnitude;
            IsMoving = false;
            if (remaining < 1e-6f) return;

            Vector3 dir = displacement / remaining;
            float maxStep = walker.Settings.maxStepLength;
            int substeps = 0;

            while (remaining > 1e-6f && substeps++ < maxSubstepsPerFrame)
            {
                float d = Mathf.Min(remaining, maxStep);
                if (!TryStepWithSlide(ref dir, d)) break;
                remaining -= d;
                IsMoving = true;
            }
        }

        /// <summary>Tries the intended direction; if refused, tries deflected directions (sliding along the boundary).</summary>
        bool TryStepWithSlide(ref Vector3 intendedDir, float distance)
        {
            if (walker.TryStep(current, intendedDir, distance, true, out StepResult step))
            {
                Commit(step, ref intendedDir, intendedDir);
                return true;
            }
            LastBlockedStep = step;

            if (slideAngles == null) return false;
            foreach (float angle in slideAngles)
            {
                float scaled = distance * Mathf.Cos(angle * Mathf.Deg2Rad);
                if (scaled < 0.005f) continue;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 alt = Quaternion.AngleAxis(sign * angle, current.normal) * intendedDir;
                    if (walker.TryStep(current, alt, scaled, true, out StepResult slideStep))
                    {
                        Commit(slideStep, ref intendedDir, alt);
                        return true;
                    }
                }
            }
            return false;
        }

        void Commit(StepResult step, ref Vector3 intendedDir, Vector3 movedDir)
        {
            Vector3 oldNormal = current.normal;
            current = step.to;
            LastStep = step;

            // Carry intent and facing over the surface change so motion continues smoothly around corners.
            intendedDir = SurfaceMath.TransportDirection(intendedDir, oldNormal, current.normal);
            Vector3 moved = SurfaceMath.TransportDirection(movedDir, oldNormal, current.normal);
            facing = moved;

            if (step.kind == StepKind.InnerCorner || step.kind == StepKind.OuterCorner)
            {
                LastTransition = step;
                SurfaceTransition?.Invoke(step);
            }
        }

        /// <summary>
        /// Exposure limit reached. Recovery order:
        ///  1. most recent breadcrumb on the walked trail that is in shadow now,
        ///  2. most recently activated (= already reached) haven that is in shadow now,
        ///  3. the spawn point.
        /// Every option is a place the player already reached through shadow, so exposure is never a shortcut.
        /// </summary>
        void RecoverToSafeShadow()
        {
            SurfacePoint target;
            if (safePoints.TryFindShadowed(query, out target))
            {
                LastRespawnSource = RespawnSource.Breadcrumb;
            }
            else if (TryFindHaven(out target))
            {
                LastRespawnSource = RespawnSource.Haven;
            }
            else
            {
                // Nothing is shaded right now. The spawn point is the last resort; if it is lit too, the
                // player keeps re-forming there until the shadows come back.
                target = spawnPoint;
                LastRespawnSource = RespawnSource.Spawn;
            }
            safePoints.Reset(target);
            Vector3 oldNormal = current.normal;
            current = target;
            facing = SurfaceMath.TransportDirection(facing, oldNormal, current.normal);
            exposure = 0f;
            Presence = ShadowPresence.InShadow;
            IsShadowed = query.IsShadowed(current.position, current.normal);
            RespawnCount++;
            Respawned?.Invoke();
        }

        bool TryFindHaven(out SurfacePoint point)
        {
            point = default;
            ShadowHaven best = null;
            var havens = ShadowHaven.All;
            for (int i = 0; i < havens.Count; i++)
            {
                ShadowHaven h = havens[i];
                if (h == null || !h.Activated) continue;
                if (best != null && h.ActivationOrder < best.ActivationOrder) continue;
                SurfacePoint p = h.Point;
                if (!query.IsShadowed(p.position, p.normal)) continue;
                best = h;
            }
            if (best == null) return false;

            point = best.Point;
            // Pick up the collider under the haven so the anchor (moving surfaces) is known.
            if (walker.TryProjectToSurface(point.position + point.normal * 0.1f, point.normal, 0.3f, out SurfacePoint projected))
                point = projected;
            return true;
        }

        void ActivateNearbyHavens()
        {
            var havens = ShadowHaven.All;
            for (int i = 0; i < havens.Count; i++)
            {
                ShadowHaven h = havens[i];
                if (h == null || h.Activated) continue;
                float r = h.ActivationRadius;
                if ((h.transform.position - current.position).sqrMagnitude <= r * r) h.Activate();
            }
        }

        /// <summary>
        /// Carries the player with the surface it stands on (moving platforms, rotating panels, a closing
        /// awning). Uses the pose stored in the surface's local space, then re-glues to the surface.
        /// Static surfaces cost one matrix compare per frame.
        /// </summary>
        void FollowAnchor()
        {
            if (anchor == null) return;
            Matrix4x4 m = anchor.localToWorldMatrix;
            if (m == anchorMatrix) return;

            Vector3 p = anchor.TransformPoint(anchorLocalPosition);
            Vector3 n = anchor.TransformDirection(anchorLocalNormal).normalized;
            Vector3 f = anchor.TransformDirection(anchorLocalFacing);
            Collider col = current.collider;
            if (Physics.Raycast(p + n * anchorResnapDistance, -n, out RaycastHit hit, anchorResnapDistance * 2f,
                    walker.Settings.surfaceMask, QueryTriggerInteraction.Ignore))
            {
                p = hit.point;
                n = hit.normal;
                col = hit.collider;
            }
            current = new SurfacePoint(p, n, col);
            facing = Vector3.ProjectOnPlane(f, n);
            if (facing.sqrMagnitude < 1e-8f) SurfaceMath.BuildTangents(n, out facing, out _);
            facing.Normalize();
            ApplyTransform();
        }

        /// <summary>Stores the current pose in the local space of the surface's transform.</summary>
        void RefreshAnchor()
        {
            anchor = current.collider != null ? current.collider.transform : null;
            if (anchor == null) return;
            anchorMatrix = anchor.localToWorldMatrix;
            anchorLocalPosition = anchor.InverseTransformPoint(current.position);
            anchorLocalNormal = anchor.InverseTransformDirection(current.normal);
            anchorLocalFacing = anchor.InverseTransformDirection(facing);
        }

        void ApplyTransform()
        {
            Vector3 f = Vector3.ProjectOnPlane(facing, current.normal);
            if (f.sqrMagnitude < 1e-8f) SurfaceMath.BuildTangents(current.normal, out f, out _);
            transform.SetPositionAndRotation(current.position, Quaternion.LookRotation(f.normalized, current.normal));
            RefreshAnchor();
        }

        void OnDrawGizmosSelected()
        {
            if (!initialized) return;
            Gizmos.color = IsShadowed ? Color.cyan : Color.red;
            Gizmos.DrawRay(current.position, current.normal * 1.2f);
            Gizmos.color = Color.white;
            Gizmos.DrawRay(current.position + current.normal * 0.05f, facing * 0.8f);
        }
    }
}
