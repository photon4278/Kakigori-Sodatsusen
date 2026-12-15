using Kagemichi.Core;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Common base of the player and the bots: the same <see cref="SurfaceMotor"/> (gravity-free surface
    /// movement), the same shade test at the feet, the same <see cref="MeltState"/> (sun damage, 15% speed).
    /// The logical pose lives in the motor; this transform is the smoothed visual pose (camera target), so
    /// corner transitions read as a roll rather than a snap.
    /// </summary>
    public abstract class SundaeCharacter : MonoBehaviour
    {
        [SerializeField, Min(0f)] float positionSharpness = 20f;
        [SerializeField, Min(0f)] float rotationSharpness = 11f;

        protected SundaeShadowService shadows;
        public SurfaceMotor Motor { get; private set; }
        public MeltState Melt { get; private set; }
        public bool RawShadowed { get; private set; } = true;
        public bool Initialized => Motor != null;
        protected SundaeTuning Tuning => SundaeTuning.Active;

        public Vector3 Position => Motor.Position;
        public Vector3 Up => Motor.Normal;
        public Vector3 Facing => Motor.Facing;
        /// <summary>Body centre (hit tests, line of sight).</summary>
        public Vector3 Center => Motor.Position + Motor.Normal * 0.85f;
        public Vector3 Eye => Motor.Position + Motor.Normal * 1.35f;
        public float SpeedMultiplier => Melt.Exposed ? Tuning.sunSpeedMultiplier : 1f;

        public void InitCharacter(SundaeShadowService service, SurfacePoint p, Vector3 facing, float maxMelt)
        {
            shadows = service;
            Motor = new SurfaceMotor(service.Walker);
            Motor.Place(p, facing);
            Melt = new MeltState(maxMelt);
            RawShadowed = service.IsShadowed(p);
            SnapVisual();
        }

        /// <summary>Teleports (spawn / recovery) and snaps the visual.</summary>
        public void PlaceAt(SurfacePoint p, Vector3 facing)
        {
            Motor.Place(p, facing);
            SnapVisual();
        }

        /// <summary>Shade carried along (the player's open parasol). The ground rule itself is unchanged.</summary>
        protected virtual bool PersonalShade => false;

        /// <summary>Re-tests the feet against the live sun and applies melting.</summary>
        protected void SimulateSun(float dt, float regenPerSecond, float regenDelay)
        {
            Motor.EnsureSupported();
            RawShadowed = shadows.IsShadowed(Motor.Current);
            Melt.Tick(dt, RawShadowed || PersonalShade, Tuning.sunDamagePerSecond, regenPerSecond, regenDelay, Tuning.exposureDebounce);
        }

        protected Quaternion LogicalRotation
        {
            get
            {
                Vector3 f = Vector3.ProjectOnPlane(Motor.Facing, Motor.Normal);
                if (f.sqrMagnitude < 1e-8f) SurfaceMath.BuildTangents(Motor.Normal, out f, out _);
                return Quaternion.LookRotation(f.normalized, Motor.Normal);
            }
        }

        public void SnapVisual()
        {
            if (Motor == null) return;
            transform.SetPositionAndRotation(Motor.Position, LogicalRotation);
        }

        /// <summary>Smooths the visible transform toward the logical pose.</summary>
        protected void UpdateVisualPose(float dt)
        {
            if (Motor == null) return;
            float pt = 1f - Mathf.Exp(-positionSharpness * dt);
            float rt = 1f - Mathf.Exp(-rotationSharpness * dt);
            transform.position = Vector3.Lerp(transform.position, Motor.Position, pt);
            transform.rotation = Quaternion.Slerp(transform.rotation, LogicalRotation, rt);
        }
    }
}
