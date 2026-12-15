using Kagemichi.Player;
using UnityEngine;

namespace Kagemichi.Interaction
{
    /// <summary>
    /// A shadow-casting part (louver, plank, shade panel) that turns by a fixed step each time the player
    /// operates it from the shadows. The rotor's collider turns with it, so its gameplay shadow follows the
    /// rendered one. Angle 0 is the rotor's pose as placed in the scene; <see cref="startAngle"/> is
    /// applied on load.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class RotatingShadowDevice : ShadowInteractable
    {
        [Tooltip("The part that turns (with its collider).")]
        [SerializeField] Transform rotor;
        [SerializeField] Vector3 localAxis = Vector3.up;
        [SerializeField] float stepDegrees = 45f;
        [SerializeField, Min(1f)] float degreesPerSecond = 50f;
        [Tooltip("Angle applied on load, relative to the placed pose.")]
        [SerializeField] float startAngle;
        [SerializeField] string turningPrompt = "회전 중…";

        Quaternion zeroRotation;
        float current, target;
        bool initialized;

        public float CurrentAngle => current;
        public float TargetAngle => target;
        public bool IsTurning => !Mathf.Approximately(current, target);
        public override string Prompt => IsTurning ? turningPrompt : base.Prompt;

        void Awake() => EnsureInitialized();

        void EnsureInitialized()
        {
            if (initialized || rotor == null) return;
            zeroRotation = rotor.localRotation;
            current = target = startAngle;
            ApplyRotation();
            initialized = true;
        }

        public override bool CanInteract(ShadowPlayerController player) => !IsTurning;

        public override void Interact(ShadowPlayerController player)
        {
            EnsureInitialized();
            if (IsTurning) return;
            target = current + stepDegrees;
        }

        void Update() => Advance(Time.deltaTime);

        /// <summary>Animates toward the target angle (public for tests / tools).</summary>
        public void Advance(float dt)
        {
            EnsureInitialized();
            if (!IsTurning) return;
            current = Mathf.MoveTowards(current, target, degreesPerSecond * dt);
            ApplyRotation();
        }

        /// <summary>Jumps to an angle without animation (level reset, tests).</summary>
        public void SetAngle(float angle)
        {
            EnsureInitialized();
            current = target = angle;
            ApplyRotation();
        }

        void ApplyRotation()
        {
            if (rotor != null) rotor.localRotation = zeroRotation * Quaternion.AngleAxis(current, localAxis);
        }
    }
}
