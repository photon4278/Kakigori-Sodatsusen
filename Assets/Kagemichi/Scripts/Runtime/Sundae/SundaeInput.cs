using UnityEngine;
#if ENABLE_INPUT_SYSTEM && KAGEMICHI_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Extra buttons of 그늘 한 스푼. Movement, mouse look, wheel, Shift, E, Esc and F1 keep coming from the
    /// prototype's PlayerInputReader (existing bindings are kept); this reader only adds the keys the
    /// prototype did not have. Works with the Input System package and the legacy Input Manager, like the
    /// original reader.
    /// </summary>
    [DefaultExecutionOrder(-199)]
    public class SundaeInput : MonoBehaviour
    {
        public bool Ascend { get; private set; }          // Space (hide phase)
        public bool Descend { get; private set; }         // Ctrl  (hide phase)
        public bool PrimaryPressed { get; private set; }  // LMB
        public bool SecondaryHeld { get; private set; }   // RMB
        public bool SecondaryPressed { get; private set; }
        public bool ConfirmPressed { get; private set; }  // Enter
        public bool ForecastPressed { get; private set; } // T
        public bool SkipPressed { get; private set; }     // Space / Enter / LMB / Esc (cut-scenes)
        public int ToolPressed { get; private set; }      // 1..3, 0 = none
        public int DevScrub { get; private set; }         // [ ]
        public bool CyclePressed { get; private set; }    // Q: next item
        public bool DevPanelPressed { get; private set; } // F1

        void Update()
        {
#if ENABLE_INPUT_SYSTEM && KAGEMICHI_INPUT_SYSTEM
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;
            bool lmb = m != null && m.leftButton.wasPressedThisFrame;
            bool rmbHeld = m != null && m.rightButton.isPressed;
            bool rmbPressed = m != null && m.rightButton.wasPressedThisFrame;
            if (k != null)
            {
                Ascend = k.spaceKey.isPressed;
                Descend = k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed;
                ConfirmPressed = k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame;
                ForecastPressed = k.tKey.wasPressedThisFrame;
                ToolPressed = k.digit1Key.wasPressedThisFrame ? 1 : k.digit2Key.wasPressedThisFrame ? 2 : k.digit3Key.wasPressedThisFrame ? 3 : 0;
                DevScrub = (k.rightBracketKey.isPressed ? 1 : 0) - (k.leftBracketKey.isPressed ? 1 : 0);
                DevPanelPressed = k.f1Key.wasPressedThisFrame;
                CyclePressed = k.qKey.wasPressedThisFrame;
                SkipPressed = k.spaceKey.wasPressedThisFrame || ConfirmPressed || k.escapeKey.wasPressedThisFrame || lmb;
            }
            else
            {
                Ascend = Descend = ConfirmPressed = ForecastPressed = DevPanelPressed = CyclePressed = false;
                ToolPressed = DevScrub = 0;
                SkipPressed = lmb;
            }
            PrimaryPressed = lmb;
            SecondaryHeld = rmbHeld;
            SecondaryPressed = rmbPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            Ascend = UnityEngine.Input.GetKey(KeyCode.Space);
            Descend = UnityEngine.Input.GetKey(KeyCode.LeftControl) || UnityEngine.Input.GetKey(KeyCode.RightControl);
            PrimaryPressed = UnityEngine.Input.GetMouseButtonDown(0);
            SecondaryHeld = UnityEngine.Input.GetMouseButton(1);
            SecondaryPressed = UnityEngine.Input.GetMouseButtonDown(1);
            ConfirmPressed = UnityEngine.Input.GetKeyDown(KeyCode.Return) || UnityEngine.Input.GetKeyDown(KeyCode.KeypadEnter);
            ForecastPressed = UnityEngine.Input.GetKeyDown(KeyCode.T);
            ToolPressed = UnityEngine.Input.GetKeyDown(KeyCode.Alpha1) ? 1 : UnityEngine.Input.GetKeyDown(KeyCode.Alpha2) ? 2 : UnityEngine.Input.GetKeyDown(KeyCode.Alpha3) ? 3 : 0;
            DevScrub = (UnityEngine.Input.GetKey(KeyCode.RightBracket) ? 1 : 0) - (UnityEngine.Input.GetKey(KeyCode.LeftBracket) ? 1 : 0);
            DevPanelPressed = UnityEngine.Input.GetKeyDown(KeyCode.F1);
            CyclePressed = UnityEngine.Input.GetKeyDown(KeyCode.Q);
            SkipPressed = UnityEngine.Input.GetKeyDown(KeyCode.Space) || ConfirmPressed || UnityEngine.Input.GetKeyDown(KeyCode.Escape) || PrimaryPressed;
#endif
        }
    }
}
