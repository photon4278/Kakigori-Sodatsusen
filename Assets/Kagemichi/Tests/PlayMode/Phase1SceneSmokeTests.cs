using System.Collections;
using Kagemichi.Player;
using Kagemichi.Visualization;
using Kagemichi.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Kagemichi.Tests
{
    /// <summary>
    /// Runs the real scene in Play mode. Any error or exception logged during the run fails the test
    /// (Unity Test Framework behaviour), which catches problems edit-mode tools cannot see:
    /// component start-up order, runtime-only rendering paths, HUD code.
    /// </summary>
    public class Phase1SceneSmokeTests
    {
        const string SceneName = "Phase1_ShadowPrototype";

        [UnityTest]
        public IEnumerator Scene_RunsWithSenseAndDebugViews_WithoutErrors()
        {
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            yield return null;

            var player = Object.FindAnyObjectByType<ShadowPlayerController>();
            var sense = Object.FindAnyObjectByType<ShadowSenseView>();
            var debug = Object.FindAnyObjectByType<ShadowDebugOverlay>();
            var sun = Object.FindAnyObjectByType<SunController>();
            Assert.IsNotNull(player);
            Assert.IsTrue(player.IsInitialized, "player found its surface and shadow system");
            Assert.IsTrue(player.IsShadowed, "spawned in shadow");

            sense.SetActive(true);
            debug.ShowPanel = true;
            debug.ShowProbes = true;

            float startTime = sun.TimeOfDay;
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) yield return null;

            Assert.Greater(sense.RegionNodeCount, 50, "shadow sense mapped the connected region");
            Assert.AreNotEqual(startTime, sun.TimeOfDay, "time is flowing");
            Assert.AreEqual(ShadowPresence.InShadow, player.Presence);
        }

        [UnityTest]
        public IEnumerator WorldScene_StartsInShadow_AndRunsWithoutErrors()
        {
            yield return SceneManager.LoadSceneAsync("Kagemichi_World", LoadSceneMode.Single);
            yield return null;

            var player = Object.FindAnyObjectByType<ShadowPlayerController>();
            Assert.IsNotNull(player);
            Assert.IsTrue(player.IsInitialized);
            Assert.IsTrue(player.IsShadowed, "start A is in shade at the start time");
            Assert.IsNotNull(WorldArea.Find(player.Position), "the start lies inside a named area");

            Object.FindAnyObjectByType<ShadowSenseView>().SetActive(true);
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) yield return null;
            Assert.AreEqual(ShadowPresence.InShadow, player.Presence);
        }
    }
}
