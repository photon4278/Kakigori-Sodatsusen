using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Player;
using UnityEngine;

namespace Kagemichi.World
{
    /// <summary>
    /// Player / developer time controls.
    ///  - Hold F while standing still in shadow: time passes quickly ("rest in a safe shadow").
    ///  - T: pause / resume the sun (developer).
    ///  - [ / ]: scrub time backwards / forwards (developer).
    /// </summary>
    public class TimeControls : MonoBehaviour
    {
        [SerializeField] SunController sun;
        [SerializeField] ShadowPlayerController player;
        [SerializeField] PlayerInputReader input;
        [Tooltip("Allow the developer keys T, [ and ].")]
        [SerializeField] bool developerKeys = true;

        public bool IsFastForwarding { get; private set; }

        void Awake()
        {
            if (sun == null) sun = FindAnyObjectByType<SunController>();
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        void Update()
        {
            if (sun == null || input == null || GamePause.IsPaused) return;

            // Resting is only allowed in a safe spot: in shadow, not exposed, not moving.
            bool canRest = player != null && player.Presence == ShadowPresence.InShadow && player.Exposure01 <= 0f
                           && input.Move.sqrMagnitude < 0.01f;
            IsFastForwarding = input.FastForwardHeld && canRest && sun.TimeFlows;
            sun.FastForward = IsFastForwarding;

            if (!developerKeys) return;
            if (input.TimeTogglePressed) sun.TimeFlows = !sun.TimeFlows;
            sun.Scrub(input.TimeScrub, Time.deltaTime);
        }
    }
}
