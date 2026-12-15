using System;
using UnityEngine;

namespace Kagemichi.Sundae
{
    public enum GameLanguage { Korean = 0, Japanese = 1 }

    /// <summary>
    /// Game language (한국어 / 日本語), chosen on the title screen and remembered between runs.
    /// Player-facing text is written as <c>Loc.T("한국어", "日本語")</c> next to where it is used.
    /// Developer-only text (F1 panel, bot debug reasons, verification) stays Korean.
    /// </summary>
    public static class Loc
    {
        const string PrefKey = "sundae_language";
        static GameLanguage? current;
        static Font koFont, jaFont;

        public static event Action Changed;

        public static GameLanguage Current
        {
            get
            {
                if (!current.HasValue) current = (GameLanguage)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 1);
                return current.Value;
            }
        }

        public static bool Ja => Current == GameLanguage.Japanese;

        public static string T(string ko, string ja) => Ja ? ja : ko;

        public static void Set(GameLanguage lang)
        {
            if (Current == lang) return;
            current = lang;
            PlayerPrefs.SetInt(PrefKey, (int)lang);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Installed OS font with the glyphs of a language (Windows: 맑은 고딕 / Yu Gothic UI, macOS: Apple SD Gothic Neo / Hiragino). Null = Unity default.</summary>
        public static Font FontFor(GameLanguage lang)
        {
            if (lang == GameLanguage.Japanese)
            {
                if (jaFont == null)
                    jaFont = Kagemichi.Visualization.KagemichiGuiFont.FromOS(
                        "Yu Gothic UI", "Meiryo UI", "Meiryo", "MS UI Gothic", "MS Gothic",          // Windows
                        "Hiragino Sans", "Hiragino Kaku Gothic ProN", "ヒラギノ角ゴシック W3",          // macOS
                        "Noto Sans CJK JP", "Noto Sans JP", "Arial Unicode MS", "Arial");          // Linux / extras
                return jaFont;
            }
            if (koFont == null) koFont = Kagemichi.Visualization.KagemichiGuiFont.Font;
            return koFont;
        }

        public static string LanguageName(GameLanguage lang) => lang == GameLanguage.Japanese ? "日本語" : "한국어";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { current = null; Changed = null; }
    }
}

namespace Kagemichi.Sundae
{
    public static class SundaeGame
    {
        /// <summary>Game title shown on the title screen, opening card and pause menu.</summary>
        public static string Title => Loc.T("빙수쟁탈전", "かき氷争奪戦");
    }
}
