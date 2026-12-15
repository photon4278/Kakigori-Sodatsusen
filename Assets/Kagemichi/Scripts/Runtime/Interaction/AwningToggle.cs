using Kagemichi.Player;
using UnityEngine;

namespace Kagemichi.Interaction
{
    /// <summary>
    /// A market awning that slides out / folds in. The canopy is scaled along one local axis around its
    /// pivot, so its collider (and therefore its gameplay shadow) changes with the visible shadow.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class AwningToggle : ShadowInteractable
    {
        [Tooltip("Pivot of the canopy. Its local scale on 'axis' goes from retractedScale to 1.")]
        [SerializeField] Transform canopyPivot;
        [SerializeField] int axis = 0;
        [SerializeField, Range(0.01f, 1f)] float retractedScale = 0.06f;
        [SerializeField, Min(0.05f)] float animationSeconds = 1.4f;
        [SerializeField] bool startExtended;
        [SerializeField] string extendPrompt = "차양 펼치기";
        [SerializeField] string retractPrompt = "차양 접기";

        bool extended;
        float amount; // 0 = folded, 1 = extended

        public bool IsExtended => extended;
        public override string Prompt => extended ? retractPrompt : extendPrompt;

        void Awake()
        {
            extended = startExtended;
            amount = extended ? 1f : 0f;
            ApplyAmount();
        }

        public override void Interact(ShadowPlayerController player) => SetExtended(!extended);

        public void SetExtended(bool value, bool instant = false)
        {
            extended = value;
            if (instant)
            {
                amount = extended ? 1f : 0f;
                ApplyAmount();
            }
        }

        void Update()
        {
            float target = extended ? 1f : 0f;
            if (Mathf.Approximately(amount, target)) return;
            amount = Mathf.MoveTowards(amount, target, Time.deltaTime / animationSeconds);
            ApplyAmount();
        }

        void ApplyAmount()
        {
            if (canopyPivot == null) return;
            Vector3 s = canopyPivot.localScale;
            s[axis] = Mathf.Lerp(retractedScale, 1f, Mathf.SmoothStep(0f, 1f, amount));
            canopyPivot.localScale = s;
        }
    }
}
