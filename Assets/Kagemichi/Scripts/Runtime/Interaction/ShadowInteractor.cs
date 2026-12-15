using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Player;
using UnityEngine;

namespace Kagemichi.Interaction
{
    /// <summary>Lets the player operate the nearest device with E while standing in shadow.</summary>
    [RequireComponent(typeof(ShadowPlayerController))]
    public class ShadowInteractor : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;

        ShadowPlayerController player;

        /// <summary>Device currently in reach (null if none). Shown by the HUD.</summary>
        public IShadowInteractable Target { get; private set; }

        void Awake()
        {
            player = GetComponent<ShadowPlayerController>();
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        void Update()
        {
            if (GamePause.IsPaused) return;
            Target = FindTarget();
            if (Target != null && input != null && input.InteractPressed)
                Target.Interact(player);
        }

        IShadowInteractable FindTarget()
        {
            if (player.Presence != ShadowPresence.InShadow) return null;
            IShadowInteractable best = null;
            float bestSqr = float.MaxValue;
            var all = ShadowInteractable.All;
            for (int i = 0; i < all.Count; i++)
            {
                var it = all[i];
                float sqr = (it.InteractionPosition - player.Position).sqrMagnitude;
                if (sqr <= it.InteractionRadius * it.InteractionRadius && sqr < bestSqr && it.CanInteract(player))
                {
                    best = it;
                    bestSqr = sqr;
                }
            }
            return best;
        }
    }
}
