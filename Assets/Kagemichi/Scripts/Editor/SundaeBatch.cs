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

        /// <summary>
        /// Windows player of the game scene only (Builds/Binsu/Binsu.exe). Build settings are not changed.
        /// Unity.exe -batchmode -quit -executeMethod Kagemichi.EditorTools.SundaeBatch.BuildWindows
        /// </summary>
        public static void BuildWindows()
        {
            var options = new UnityEditor.BuildPlayerOptions
            {
                scenes = new[] { "Assets/Kagemichi/Scenes/ShadowSundae_Baksakgol.unity" },
                locationPathName = "Builds/Binsu/Binsu.exe",
                target = UnityEditor.BuildTarget.StandaloneWindows64,
                options = UnityEditor.BuildOptions.None,
            };
            string oldName = UnityEditor.PlayerSettings.productName;
            UnityEditor.PlayerSettings.productName = "빙수쟁탈전";
            UnityEditor.Build.Reporting.BuildReport report;
            try { report = UnityEditor.BuildPipeline.BuildPlayer(options); }
            finally { UnityEditor.PlayerSettings.productName = oldName; }
            UnityEngine.Debug.Log($"[Sundae] Build {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} errors");
            if (UnityEngine.Application.isBatchMode) UnityEditor.EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 2);
        }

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
