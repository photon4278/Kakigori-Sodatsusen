using UnityEditor;
using UnityEngine;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Command line entry points, e.g.
    ///   Unity.exe -batchmode -projectPath Kagemichi -executeMethod Kagemichi.EditorTools.KagemichiBatch.BuildAndVerify -logFile log.txt
    /// </summary>
    public static class KagemichiBatch
    {
        public static void BuildAndVerify()
        {
            int code = 0;
            try
            {
                Phase1SceneBuilder.Build();
                if (!Phase1Verification.Run()) code = 2;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static void BuildWorldAndVerify()
        {
            int code = 0;
            try
            {
                WorldSceneBuilder.Build();
                if (!WorldVerification.Run()) code = 2;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static void VerifyWorldOnly()
        {
            int code = 0;
            try { if (!WorldVerification.Run()) code = 2; }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void VerifyOnly()
        {
            int code = 0;
            try { if (!Phase1Verification.Run()) code = 2; }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }
    }
}
