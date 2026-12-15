using UnityEngine;

namespace Kagemichi.Visualization
{
    /// <summary>Shared OS font for IMGUI text so Korean renders reliably on Windows.</summary>
    public static class KagemichiGuiFont
    {
        static Font font;
        static bool tried;

        public static Font Font
        {
            get
            {
                if (!tried)
                {
                    tried = true;
                    font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Segoe UI", "Arial" }, 16);
                }
                return font;
            }
        }
    }
}
