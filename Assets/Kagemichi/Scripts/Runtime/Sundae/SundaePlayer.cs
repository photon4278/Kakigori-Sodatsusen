using System;
using Kagemichi.CameraRig;
using Kagemichi.Core;
using Kagemichi.Input;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// 설이, the snow delivery girl. Moves exactly like the prototype's shadow being (camera-relative input
    /// re-expressed on the current surface, so "forward" keeps its meaning around corners and upside down),
    /// but sunlight slows (15%) and melts her instead of blocking her. At 0 cold she collapses and re-forms
    /// after a delay in the nearest shade that is safe at that moment (re-validated right before).
    /// </summary>
    public class SundaePlayer : SundaeCharacter
    {
        [SerializeField] PlayerInputReader input;
        [SerializeField] ShadowFollowCamera cameraRig;

        Transform figure;
        Transform hand;
        Vector3 figureBaseScale = Vector3.one;
        float dripTimer;

        public bool Downed { get; private set; }
        public float DownedRemaining { get; private set; }
        public int RespawnCount { get; private set; }
        public Transform Hand => hand;
        public float ParasolRemaining { get; private set; }
        Transform parasol;
        protected override bool PersonalShade => ParasolRemaining > 0f;

        /// <summary>양산: personal shade (no sun damage or slowdown) for a few seconds.</summary>
        public void OpenParasol(float seconds)
        {
            ParasolRemaining = Mathf.Max(ParasolRemaining, seconds);
            if (parasol == null && figure != null) parasol = SundaeItems.BuildParasol(figure, true);
            if (parasol != null) parasol.gameObject.SetActive(true);
        }
        public ShadowFollowCamera CameraRig => cameraRig;

        /// <summary>Supplied by the match: finds a safe shaded surface point near a position (null if none).</summary>
        public Func<Vector3, SurfacePoint?> RespawnFinder { get; set; }
        public event Action Collapsed;
        public event Action Reformed;

        public void Setup(PlayerInputReader reader, ShadowFollowCamera rig)
        {
            input = reader;
            cameraRig = rig;
            if (figure == null)
            {
                figure = SundaeArt.BuildPlayer(transform);
                figureBaseScale = figure.localScale;
                hand = figure.Find("Hand");
            }
        }

        public void ResetPlayer(SundaeShadowService service, SurfacePoint p, Vector3 facing)
        {
            InitCharacter(service, p, facing, Tuning.playerMaxCold);
            Downed = false;
            DownedRemaining = 0f;
            ParasolRemaining = 0f;
            if (parasol != null) parasol.gameObject.SetActive(false);
            if (figure != null) figure.gameObject.SetActive(true);
        }

        /// <summary>Same mapping as ShadowPlayerController.ComputeDesiredMove (camera frame → surface).</summary>
        public Vector3 ComputeDesiredMove(Vector2 axes)
        {
            if (axes.sqrMagnitude < 1e-6f) return Vector3.zero;
            Vector3 up, forward, right;
            if (cameraRig != null && cameraRig.isActiveAndEnabled)
            {
                up = cameraRig.ControlUp;
                forward = cameraRig.ControlForward;
                right = cameraRig.ControlRight;
            }
            else
            {
                up = Motor.Normal;
                forward = Motor.Facing;
                right = Vector3.Cross(up, forward);
            }
            Vector3 v = forward * axes.y + right * axes.x;
            float magnitude = Mathf.Clamp01(v.magnitude);
            Vector3 aligned = Quaternion.FromToRotation(up, Motor.Normal) * v;
            Vector3 tangent = Vector3.ProjectOnPlane(aligned, Motor.Normal);
            if (tangent.sqrMagnitude < 1e-8f) return Vector3.zero;
            return tangent.normalized * magnitude;
        }

        /// <summary>One simulation step (driven by the match, in its fixed order).</summary>
        public void Tick(float dt, bool controls)
        {
            if (!Initialized) return;
            if (Downed)
            {
                DownedRemaining -= dt;
                if (DownedRemaining <= 0f) Reform();
                UpdateFigure(dt);
                return;
            }

            if (controls && input != null)
            {
                Vector3 desired = ComputeDesiredMove(input.Move);
                float speed = (input.Sprint ? Tuning.playerSprintSpeed : Tuning.playerWalkSpeed) * SpeedMultiplier;
                Motor.Move(desired, desired.magnitude * speed * dt);
            }

            if (ParasolRemaining > 0f)
            {
                ParasolRemaining -= dt;
                if (ParasolRemaining <= 0f) { ParasolRemaining = 0f; if (parasol != null) parasol.gameObject.SetActive(false); }
            }
            SimulateSun(dt, Tuning.playerRegenPerSecond, Tuning.playerRegenDelay);
            if (Melt.Depleted) Collapse();
            UpdateVisualPose(dt);
            UpdateFigure(dt);
        }

        /// <summary>Visual-only update while the simulation is frozen (countdown, result).</summary>
        public void TickFrozen(float dt)
        {
            if (!Initialized) return;
            UpdateVisualPose(dt);
            UpdateFigure(dt);
        }

        void Collapse()
        {
            Downed = true;
            DownedRemaining = Tuning.playerRespawnDelay;
            SundaeAudio.PlayAt(Sfx.Sizzle, Position);
            Collapsed?.Invoke();
        }

        void Reform()
        {
            // Re-validate right before re-forming: the shade chosen must be shade NOW.
            SurfacePoint? target = RespawnFinder?.Invoke(Position);
            if (target.HasValue && !shadows.IsShadowed(target.Value)) target = RespawnFinder?.Invoke(target.Value.position);
            if (!target.HasValue)
            {
                DownedRemaining = 0.5f; // nothing shaded nearby right now: try again shortly
                return;
            }
            PlaceAt(target.Value, Motor.Facing);
            Melt.Refill();
            Downed = false;
            RespawnCount++;
            if (SundaeFx.Instance != null) SundaeFx.Instance.Burst(Position + Up * 0.6f, Color.white, 16, 1.2f, 0.1f, 0.6f);
            if (cameraRig != null) cameraRig.SnapToTarget();
            Reformed?.Invoke();
        }

        void UpdateFigure(float dt)
        {
            if (figure == null) return;
            float cold = Melt != null ? Melt.Value01 : 1f;
            if (Downed)
            {
                float k = Mathf.Clamp01(DownedRemaining / Mathf.Max(0.01f, Tuning.playerRespawnDelay));
                figure.localScale = Vector3.Scale(figureBaseScale, new Vector3(1.6f, 0.08f + 0.1f * k, 1.6f));
                figure.localPosition = Vector3.zero;
                return;
            }
            float squash = Mathf.Lerp(0.55f, 1f, cold);
            figure.localScale = Vector3.Scale(figureBaseScale, new Vector3(Mathf.Lerp(1.15f, 1f, cold), squash, Mathf.Lerp(1.15f, 1f, cold)));
            bool exposed = Melt != null && Melt.Exposed;
            float t = Time.time * 35f;
            figure.localPosition = exposed ? new Vector3(Mathf.PerlinNoise(t, 0.2f) - 0.5f, 0f, Mathf.PerlinNoise(0.6f, t) - 0.5f) * 0.08f : Vector3.zero;
            if (exposed && SundaeFx.Instance != null)
            {
                dripTimer -= dt;
                if (dripTimer <= 0f)
                {
                    dripTimer = 0.07f;
                    SundaeFx.Instance.Drip(Position + Up * (0.3f + UnityEngine.Random.value * 0.9f), new Color(0.85f, 0.95f, 1f));
                }
            }
        }
    }
}
