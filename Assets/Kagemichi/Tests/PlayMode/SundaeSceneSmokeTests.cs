using System.Collections;
using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Sundae;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Kagemichi.Tests
{
    /// <summary>
    /// Plays the real 바싹골 scene (any logged error or exception fails the test): hide phase with the clock
    /// frozen, 4 bowls cannot start / 5 can, countdown, a few seconds of chase in which the clock and the real
    /// light move together, then "retry with the same time and placement" reloads without duplicates.
    /// </summary>
    public class SundaeSceneSmokeTests
    {
        const string SceneName = "ShadowSundae_Baksakgol";

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        [UnityTest]
        public IEnumerator Baksakgol_HideChaseRetry_RunsWithoutErrors()
        {
            SundaeSession.OpeningSeen = true;      // the opening is tested by hand (skippable cut scene)
            SundaeSession.TitleDone = false;       // the title screen comes first
            SundaeSession.PendingSeed = 4242;
            SundaeSession.RetrySame = false;
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            yield return null;
            yield return null;

            SundaeMatch match = SundaeMatch.Instance;
            Assert.IsNotNull(match);
            Assert.AreEqual(MatchPhase.Title, match.Phase, "the game waits on the title screen");
            GameLanguage lang = Loc.Current;
            Loc.Set(GameLanguage.Japanese);
            Assert.AreEqual("かき氷争奪戦", SundaeGame.Title);
            Assert.AreEqual("懐中時計", SundaeItems.Name(ItemKind.Watch));
            Loc.Set(GameLanguage.Korean);
            Assert.AreEqual("빙수쟁탈전", SundaeGame.Title);
            Loc.Set(lang);
            yield return Wait(0.5f);
            Assert.AreEqual(MatchPhase.Title, match.Phase, "nothing starts until 시작하기");
            Assert.AreEqual(match.StartMinute, match.Clock.MinuteOfDay, 0.01f);
            match.StartFromTitle();
            yield return null;
            Assert.AreEqual(MatchPhase.Hide, match.Phase);
            Assert.AreEqual(SundaeMatch.PickStartMinute(4242, match.Tuning), match.StartMinute, "seeded random start time");
            Assert.AreEqual(match.StartMinute, match.Clock.MinuteOfDay, 0.01f);
            Light light = Object.FindAnyObjectByType<SundaeSun>().SunLight;
            Assert.IsNotNull(light);
            Assert.Less(Vector3.Angle(-light.transform.forward, match.Clock.DirectionToSun), 0.5f, "rendered sun = judged sun");

            yield return Wait(1f);
            Assert.AreEqual(match.StartMinute, match.Clock.MinuteOfDay, 0.01f, "the sun waits while hiding");

            // Five shaded spots in different districts (same judgement the hide camera uses).
            match.CompleteGraph();
            match.Graph.RefreshAllShade(match.Shadows.IsAreaShadowed);
            Vector3[] wants = { new Vector3(3f, 5f, 16f), new Vector3(-21f, 1f, 4f), new Vector3(0f, 3.6f, -21f), new Vector3(26.9f, 1f, -2f), new Vector3(-30f, 4f, 20f) };
            var used = new List<Vector3>();
            var scratch = new List<int>();
            var spots = new List<SurfacePoint>();
            foreach (Vector3 w in wants)
            {
                SurfacePoint? p = SundaeMatch.FindSafeShade(match.Graph, match.Shadows, match.Clock, w, used, false, scratch);
                Assert.IsTrue(p.HasValue, $"shade near {w}");
                used.Add(p.Value.position);
                spots.Add(p.Value);
            }
            for (int i = 0; i < 4; i++) match.AddBowl(spots[i]);
            Assert.IsFalse(match.TryStartChase(), "four bowls cannot start the chase");
            match.AddBowl(spots[4]);
            Assert.IsTrue(match.TryStartChase(), "five bowls start the chase");
            Assert.AreEqual(MatchPhase.Countdown, match.Phase);

            yield return Wait(match.Tuning.countdownSeconds + 0.2f);
            Assert.AreEqual(MatchPhase.Chase, match.Phase);
            Assert.IsTrue(match.Player.Initialized);
            Assert.IsTrue(match.Player.RawShadowed, "player spawned in safe shade");
            Assert.AreEqual(5, match.AliveBots);

            float minuteBefore = match.Clock.MinuteOfDay;
            Vector3 lightBefore = light.transform.forward;
            float chaseBefore = match.ChaseSeconds;
            yield return Wait(4f);
            float chased = match.ChaseSeconds - chaseBefore;
            float advanced = match.Clock.MinuteOfDay - minuteBefore;
            Assert.AreEqual(chased * match.Tuning.dayMinutesPerSecond, advanced, 0.2f, "2 game minutes per real second");
            Assert.Greater(Vector3.Angle(lightBefore, light.transform.forward), 0.5f, "the real light moved");
            Assert.Less(Vector3.Angle(-light.transform.forward, match.Clock.DirectionToSun), 0.5f, "and still matches the judgement");

            // Items: empty hands, many spawn spots on the map, each showing a rolled item.
            Assert.AreEqual(0, match.Loadout.Bag.Count, "the player starts with nothing");
            Assert.GreaterOrEqual(SupplyPoint.All.Count, 20, "items spawn all over the map");
            Assert.Greater(new System.Collections.Generic.HashSet<ItemKind>(System.Linq.Enumerable.Select(SupplyPoint.All, sp => sp.kind)).Count, 3, "a mix of kinds");

            // Pocket watch: one hour forward, swept visibly over a couple of seconds; light follows.
            float beforeWarp = match.Clock.MinuteOfDay;
            float chaseAtWarp = match.ChaseSeconds;
            Assert.IsTrue(match.TryWarpTime(60f, out _));
            Assert.IsFalse(match.TryWarpTime(60f, out _), "one turn at a time");
            yield return Wait(match.Tuning.watchWarpSeconds + 0.4f);
            Assert.IsFalse(match.Warping);
            float expected = 60f + (match.ChaseSeconds - chaseAtWarp) * match.Tuning.dayMinutesPerSecond;
            Assert.AreEqual(expected, match.Clock.MinuteOfDay - beforeWarp, 0.5f, "the watch turned the clock an hour");
            Assert.Less(Vector3.Angle(-light.transform.forward, match.Clock.DirectionToSun), 0.5f, "the rendered sun followed the watch");

            // Retry with the same time and placement.
            int startMinute = match.StartMinute;
            match.Restart(true);
            yield return null;
            yield return null;
            yield return null;
            SundaeMatch again = SundaeMatch.Instance;
            Assert.IsNotNull(again);
            Assert.AreNotSame(match, again);
            Assert.AreEqual(1, Object.FindObjectsByType<SundaeMatch>(FindObjectsSortMode.None).Length);
            Assert.AreEqual(5, Object.FindObjectsByType<SundaeBot>(FindObjectsSortMode.None).Length, "no duplicated bots");
            Assert.AreEqual(5, Object.FindObjectsByType<CloudBowl>(FindObjectsSortMode.None).Length, "same five bowls, no duplicates");
            Assert.AreEqual(startMinute, again.StartMinute, "same start time");
            Assert.AreEqual(MatchPhase.Countdown, again.Phase);
            yield return Wait(1f);
        }
    }
}
