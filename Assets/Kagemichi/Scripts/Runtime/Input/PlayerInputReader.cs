using UnityEngine;
#if ENABLE_INPUT_SYSTEM && KAGEMICHI_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Kagemichi.Input
{
    /// <summary>
    /// Reads raw device input once per frame and exposes it as plain values. Gameplay code only reads
    /// this component, so input can be rebound (or replaced by an Input Actions asset) in one place.
    /// Works with both the Input System package and the legacy Input Manager.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class PlayerInputReader : MonoBehaviour
    {
        [Header("Mouse")]
        [Tooltip("Degrees of camera rotation per pixel of mouse movement (Input System).")]
        [SerializeField, Min(0f)] float mouseSensitivity = 0.12f;
        [Tooltip("Multiplier for the legacy Input Manager's Mouse X / Mouse Y axes.")]
        [SerializeField, Min(0f)] float legacyMouseSensitivity = 2.5f;
        [SerializeField] bool invertY;

        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }
        public float Zoom { get; private set; }
        public bool Sprint { get; private set; }
        public bool InteractPressed { get; private set; }
        public bool SensePressed { get; private set; }
        public bool PausePressed { get; private set; }
        public bool DebugHudPressed { get; private set; }
        public bool DebugGridPressed { get; private set; }
        public bool TimeTogglePressed { get; private set; }
        public bool FastForwardHeld { get; private set; }
        /// <summary>-1 / 0 / +1 from the [ and ] keys (developer time scrub).</summary>
        public int TimeScrub { get; private set; }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM && KAGEMICHI_INPUT_SYSTEM
            ReadInputSystem();
#elif ENABLE_LEGACY_INPUT_MANAGER
            ReadLegacy();
#endif
        }

#if ENABLE_INPUT_SYSTEM && KAGEMICHI_INPUT_SYSTEM
        void ReadInputSystem()
        {
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;

            if (k != null)
            {
                float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
                float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);
                Move = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
                Sprint = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
                InteractPressed = k.eKey.wasPressedThisFrame;
                SensePressed = k.tabKey.wasPressedThisFrame;
                PausePressed = k.escapeKey.wasPressedThisFrame;
                DebugHudPressed = k.f1Key.wasPressedThisFrame;
                DebugGridPressed = k.f2Key.wasPressedThisFrame;
                TimeTogglePressed = k.tKey.wasPressedThisFrame;
                FastForwardHeld = k.fKey.isPressed;
                TimeScrub = (k.rightBracketKey.isPressed ? 1 : 0) - (k.leftBracketKey.isPressed ? 1 : 0);
            }
            else
            {
                ClearButtons();
            }

            if (m != null)
            {
                Vector2 d = m.delta.ReadValue() * mouseSensitivity;
                if (invertY) d.y = -d.y;
                Look = d;
                Zoom = m.scroll.ReadValue().y / 120f;
            }
            else
            {
                Look = Vector2.zero;
                Zoom = 0f;
            }
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        void ReadLegacy()
        {
            float x = (UnityEngine.Input.GetKey(KeyCode.D) || UnityEngine.Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                      - (UnityEngine.Input.GetKey(KeyCode.A) || UnityEngine.Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            float y = (UnityEngine.Input.GetKey(KeyCode.W) || UnityEngine.Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                      - (UnityEngine.Input.GetKey(KeyCode.S) || UnityEngine.Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            Move = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
            Sprint = UnityEngine.Input.GetKey(KeyCode.LeftShift) || UnityEngine.Input.GetKey(KeyCode.RightShift);
            InteractPressed = UnityEngine.Input.GetKeyDown(KeyCode.E);
            SensePressed = UnityEngine.Input.GetKeyDown(KeyCode.Tab);
            PausePressed = UnityEngine.Input.GetKeyDown(KeyCode.Escape);
            DebugHudPressed = UnityEngine.Input.GetKeyDown(KeyCode.F1);
            DebugGridPressed = UnityEngine.Input.GetKeyDown(KeyCode.F2);
            TimeTogglePressed = UnityEngine.Input.GetKeyDown(KeyCode.T);
            FastForwardHeld = UnityEngine.Input.GetKey(KeyCode.F);
            TimeScrub = (UnityEngine.Input.GetKey(KeyCode.RightBracket) ? 1 : 0) - (UnityEngine.Input.GetKey(KeyCode.LeftBracket) ? 1 : 0);

            Vector2 d = new Vector2(UnityEngine.Input.GetAxis("Mouse X"), UnityEngine.Input.GetAxis("Mouse Y")) * legacyMouseSensitivity;
            if (invertY) d.y = -d.y;
            Look = d;
            Zoom = UnityEngine.Input.mouseScrollDelta.y;
        }
#endif

        void ClearButtons()
        {
            Move = Vector2.zero;
            Sprint = InteractPressed = SensePressed = PausePressed = false;
            DebugHudPressed = DebugGridPressed = TimeTogglePressed = FastForwardHeld = false;
            TimeScrub = 0;
        }
    }
}
