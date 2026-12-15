using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Visualization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Kagemichi.UI
{
    /// <summary>Esc pause menu: resume, restart, quit.</summary>
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] PlayerInputReader input;

        GUIStyle title, button;

        void Awake()
        {
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        void Update()
        {
            if (input != null && input.PausePressed) GamePause.SetPaused(!GamePause.IsPaused);
        }

        void OnGUI()
        {
            if (!GamePause.IsPaused) return;
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 40, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                button = new GUIStyle(GUI.skin.button) { fontSize = 20 };
                if (KagemichiGuiFont.Font != null) title.font = button.font = KagemichiGuiFont.Font;
            }

            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float w = 260f, h = 46f, x = (Screen.width - w) * 0.5f, y = Screen.height * 0.38f;
            GUI.Label(new Rect(0, y - 90f, Screen.width, 60f), "影路 — 일시정지", title);
            if (GUI.Button(new Rect(x, y, w, h), "계속하기", button)) GamePause.SetPaused(false);
            if (GUI.Button(new Rect(x, y + 58f, w, h), "처음부터", button))
            {
                GamePause.SetPaused(false);
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
            if (GUI.Button(new Rect(x, y + 116f, w, h), "종료", button))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
