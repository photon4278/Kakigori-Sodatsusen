using UnityEditor;
using UnityEngine;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Command line entry points for 그늘 한 스푼, e.g.
    ///   Unity.exe -batchmode -projectPath Kagemichi -executeMethod Kagemichi.EditorTools.SundaeBatch.BuildAndVerify -logFile log.txt
    /// </summary>
    public static class SundaeBatch
    {
        public static void Build() => Run(() => { SundaeSceneBuilder.Build(); return true; });
        public static void BuildAndVerify() => Run(() => { SundaeSceneBuilder.Build(); return SundaeVerification.Run(); });
        public static void VerifyOnly() => Run(SundaeVerification.Run);

        /// <summary>Interactive launch helper: opens the Shadow Sundae scene (Unity.exe -executeMethod ...OpenScene).</summary>
        public static void OpenScene() =>
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Kagemichi/Scenes/ShadowSundae_Baksakgol.unity");

        static void Run(System.Func<bool> f)
        {
            int code = 0;
            try { if (!f()) code = 2; }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }
    }
}
