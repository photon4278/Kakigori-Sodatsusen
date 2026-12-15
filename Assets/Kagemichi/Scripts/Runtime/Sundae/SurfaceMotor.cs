using System;
using Kagemichi.Core;
using Kagemichi.Movement;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Gravity-free surface locomotion shared by the player and all five bots. A thin wrapper around the
    /// prototype's <see cref="SurfaceWalker"/> (same corner logic: floor→wall inner corners, wrap-around of
    /// convex edges, curved columns, seams between colliders), with two differences required by
    /// 그늘 한 스푼:
    ///  - stepping does not refuse lit paths (sunlight slows and melts instead of blocking), and
    ///  - if the surface under the character disappears (an awning folds away) the character re-attaches
    ///    to the nearest surface instead of freezing in the air.
    /// The surface normal is always the character's up.
    /// </summary>
    public sealed class SurfaceMotor
    {
        readonly SurfaceWalker walker;
        static readonly float[] SlideAngles = { 35f, 65f };
        const int MaxSubsteps = 32;

        SurfacePoint current;
        Vector3 facing = Vector3.forward;

        public SurfaceMotor(SurfaceWalker walker)
        {
            this.walker = walker ?? throw new ArgumentNullException(nameof(walker));
        }

        public SurfaceWalker Walker => walker;
        public SurfacePoint Current => current;
        public Vector3 Position => current.position;
        public Vector3 Normal => current.normal;
        public Vector3 Facing => facing;
        public bool MovedLastTick { get; private set; }
        public bool BlockedLastTick { get; private set; }
        public StepResult LastStep { get; private set; }
        public StepResult LastTransition { get; private set; }
        public int TransitionCount { get; private set; }

        public event Action<StepResult> Transition;

        /// <summary>Hard-sets the pose.</summary>
        public void Place(SurfacePoint p, Vector3 desiredFacing)
        {
            current = p;
            facing = Vector3.ProjectOnPlane(desiredFacing, p.normal);
            if (facing.sqrMagnitude < 1e-6f) SurfaceMath.BuildTangents(p.normal, out facing, out _);
            facing.Normalize();
        }

        /// <summary>
        /// Moves up to <paramref name="distance"/> metres along <paramref name="direction"/> (projected on the
        /// current surface) in small validated sub-steps, sliding along obstacles. Returns the distance moved.
        /// </summary>
        public float Move(Vector3 direction, float distance)
        {
            MovedLastTick = false;
            BlockedLastTick = false;
            if (distance <= 1e-6f) return 0f;
            Vector3 dir = Vector3.ProjectOnPlane(direction, current.normal);
            if (dir.sqrMagnitude < 1e-8f) return 0f;
            dir.Normalize();

            float maxStep = walker.Settings.maxStepLength;
            float moved = 0f;
            int n = 0;
            while (distance - moved > 1e-5f && n++ < MaxSubsteps)
            {
                float d = Mathf.Min(distance - moved, maxStep);
                if (!TryStepWithSlide(ref dir, d))
                {
                    BlockedLastTick = true;
                    break;
                }
                moved += d;
                MovedLastTick = true;
            }
            return moved;
        }

        bool TryStepWithSlide(ref Vector3 intended, float distance)
        {
            if (walker.TryStep(current, intended, distance, false, out StepResult step))
            {
                Commit(step, ref intended, intended);
                return true;
            }
            foreach (float angle in SlideAngles)
            {
                float scaled = distance * Mathf.Cos(angle * Mathf.Deg2Rad);
                if (scaled < 0.005f) continue;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 alt = Quaternion.AngleAxis(sign * angle, current.normal) * intended;
                    if (walker.TryStep(current, alt, scaled, false, out StepResult s))
                    {
                        Commit(s, ref intended, alt);
                        return true;
                    }
                }
            }
            return false;
        }

        void Commit(StepResult step, ref Vector3 intended, Vector3 movedDir)
        {
            Vector3 oldNormal = current.normal;
            current = step.to;
            LastStep = step;
            intended = SurfaceMath.TransportDirection(intended, oldNormal, current.normal);
            facing = SurfaceMath.TransportDirection(movedDir, oldNormal, current.normal);
            if (step.kind == StepKind.InnerCorner || step.kind == StepKind.OuterCorner)
            {
                LastTransition = step;
                TransitionCount++;
                Transition?.Invoke(step);
            }
        }

        /// <summary>Turns the facing toward a tangent direction (visual / aiming), without moving.</summary>
        public void FaceToward(Vector3 direction, float maxDegrees)
        {
            Vector3 d = Vector3.ProjectOnPlane(direction, current.normal);
            if (d.sqrMagnitude < 1e-6f) return;
            facing = Vector3.RotateTowards(facing, d.normalized, maxDegrees * Mathf.Deg2Rad, 0f);
            facing = Vector3.ProjectOnPlane(facing, current.normal).normalized;
        }

        /// <summary>
        /// Keeps the character attached when the surface under it was removed (awning expired). Returns true
        /// if still (or again) on a surface.
        /// </summary>
        public bool EnsureSupported()
        {
            Collider c = current.collider;
            bool ok = !ReferenceEquals(c, null) && c != null && c.enabled && c.gameObject.activeInHierarchy;
            if (ok) return true;

            int mask = walker.Settings.surfaceMask;
            Vector3 n = current.normal;
            if (Physics.Raycast(current.position + n * 0.3f, -n, out RaycastHit hit, 0.7f, mask, QueryTriggerInteraction.Ignore))
            {
                Vector3 old = current.normal;
                current = new SurfacePoint(hit.point, hit.normal, hit.collider);
                facing = SurfaceMath.TransportDirection(facing, old, current.normal);
                return true;
            }
            // The surface is gone: drop straight down onto whatever is below.
            if (Physics.Raycast(current.position + Vector3.up * 0.05f, Vector3.down, out hit, 80f, mask, QueryTriggerInteraction.Ignore))
            {
                Vector3 old = current.normal;
                current = new SurfacePoint(hit.point, hit.normal, hit.collider);
                facing = SurfaceMath.TransportDirection(facing, old, current.normal);
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Sun exposure and melting, identical rule for player (냉기) and bots (머리빙수).
    /// Exposure switches immediately, unless the raw shade test has been flickering in the last moment
    /// (standing exactly on a shadow edge), in which case the new state must hold for a short buffer.
    /// </summary>
    public sealed class MeltState
    {
        public float Max { get; private set; }
        public float Value { get; private set; }
        public bool Exposed { get; private set; }
        public float SecondsInShade { get; private set; }
        public float Value01 => Max > 0f ? Mathf.Clamp01(Value / Max) : 0f;
        public bool Depleted => Value <= 0f;

        bool lastRaw = true;
        float lastFlip = -10f;
        float prevFlip = -20f;
        float pending;
        float clockTime;

        public MeltState(float max)
        {
            Max = max;
            Value = max;
        }

        public void Reset(float max)
        {
            Max = max;
            Value = max;
            Exposed = false;
            SecondsInShade = 0f;
            lastRaw = true;
            pending = 0f;
            lastFlip = clockTime - 10f;
            prevFlip = clockTime - 20f;
        }

        /// <summary>One simulation step.</summary>
        /// <param name="rawShadowed">This frame's shade test at the character's feet.</param>
        /// <param name="regenPerSecond">0 for bots (no natural recovery).</param>
        public void Tick(float dt, bool rawShadowed, float damagePerSecond, float regenPerSecond, float regenDelay, float debounce)
        {
            clockTime += dt;
            if (rawShadowed != lastRaw)
            {
                lastRaw = rawShadowed;
                prevFlip = lastFlip;
                lastFlip = clockTime;
            }

            bool wantExposed = !rawShadowed;
            if (wantExposed != Exposed)
            {
                // Two raw flips close together = standing on a shadow edge: require the state to hold briefly.
                bool flickering = lastFlip - prevFlip < 0.3f;
                float needed = flickering ? debounce : 0f;
                pending += dt;
                if (pending >= needed)
                {
                    Exposed = wantExposed;
                    pending = 0f;
                    SecondsInShade = 0f;
                }
            }
            else pending = 0f;

            if (Exposed)
            {
                Value = Mathf.Max(0f, Value - damagePerSecond * dt);
                SecondsInShade = 0f;
            }
            else
            {
                SecondsInShade += dt;
                if (regenPerSecond > 0f && SecondsInShade >= regenDelay)
                    Value = Mathf.Min(Max, Value + regenPerSecond * dt);
            }
        }

        public void Damage(float amount) => Value = Mathf.Max(0f, Value - amount);

        public void Heal(float amount) => Value = Mathf.Min(Max, Value + Mathf.Max(0f, amount));

        /// <summary>Restores full value (player re-forming after melting).</summary>
        public void Refill() { Value = Max; Exposed = false; SecondsInShade = 0f; pending = 0f; }
    }
}
