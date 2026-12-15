using Kagemichi.Player;
using Kagemichi.World;
using UnityEngine;

namespace Kagemichi.Interaction
{
    /// <summary>
    /// Cycles the speed of one or more moving shadow casters (e.g. a windmill brake lever). Slowing the
    /// blades makes their sweeping shadows linger long enough to cross on.
    /// </summary>
    public class SpeedControlDevice : ShadowInteractable
    {
        [SerializeField] MovingShadowCaster[] targets = System.Array.Empty<MovingShadowCaster>();
        [Tooltip("Speed multipliers cycled by each press. The first entry is applied on load.")]
        [SerializeField] float[] speeds = { 1f, 0.3f };
        [SerializeField] string[] prompts = { "풍차 늦추기", "풍차 원래대로" };

        int index;

        public int Index => index;
        public float CurrentSpeed => speeds.Length > 0 ? speeds[index] : 1f;
        public override string Prompt => prompts.Length > 0 ? prompts[Mathf.Min(index, prompts.Length - 1)] : base.Prompt;

        void Start() => Apply();

        public override void Interact(ShadowPlayerController player)
        {
            if (speeds.Length == 0) return;
            index = (index + 1) % speeds.Length;
            Apply();
        }

        /// <summary>Sets the speed step directly (level reset, tests).</summary>
        public void SetIndex(int i)
        {
            if (speeds.Length == 0) return;
            index = Mathf.Clamp(i, 0, speeds.Length - 1);
            Apply();
        }

        void Apply()
        {
            foreach (var t in targets) if (t != null) t.SpeedMultiplier = CurrentSpeed;
        }
    }
}
