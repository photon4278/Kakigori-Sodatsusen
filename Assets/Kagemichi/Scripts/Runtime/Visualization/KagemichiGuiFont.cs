using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Visualization
{
    /// <summary>
    /// Shared OS font for IMGUI text so Korean renders reliably on Windows, macOS and Linux.
    /// Only fonts that are actually installed are requested: asking for a missing font (e.g. Malgun Gothic
    /// on a Mac) makes Unity log "Unable to load font face" and IMGUI text turns into garbage.
    /// </summary>
    public static class KagemichiGuiFont
    {
        static readonly string[] KoreanFonts =
        {
            "Malgun Gothic", "맑은 고딕",                         // Windows
            "Apple SD Gothic Neo", "AppleSDGothicNeo-Regular",   // macOS
            "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic",   // Linux / installed extras
            "Arial Unicode MS", "Segoe UI", "Arial",
        };

        static Font font;
        static bool tried;
        static HashSet<string> installed;

        public static Font Font
        {
            get
            {
                if (!tried)
                {
                    tried = true;
                    font = FromOS(KoreanFonts);
                }
                return font;
            }
        }

        /// <summary>A dynamic font from the first installed names in the list, or null if none is installed.</summary>
        public static Font FromOS(params string[] names)
        {
            if (installed == null)
            {
                installed = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
                try { foreach (string n in Font.GetOSInstalledFontNames()) installed.Add(n); }
                catch (System.Exception) { /* platform without font enumeration: fall back to Unity's default font */ }
            }
            var available = new List<string>();
            foreach (string n in names) if (installed.Contains(n)) available.Add(n);
            return available.Count > 0 ? Font.CreateDynamicFontFromOSFont(available.ToArray(), 16) : null;
        }
    }
}
