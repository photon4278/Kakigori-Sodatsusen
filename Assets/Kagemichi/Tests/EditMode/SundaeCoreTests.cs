using System;
using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Movement;
using Kagemichi.Shadows;
using Kagemichi.Sundae;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kagemichi.Tests
{
    /// <summary>
    /// 그늘 한 스푼 — the two non-negotiable systems:
    /// (1) random start time + a sun that really moves during the chase and drives the shade / safe area live;
    /// (2) in shade, gravity does not apply: floor → wall → ceiling with one held input, for the player and the
    ///     bots alike (both move with the same <see cref="SurfaceMotor"/> and the same shade rule).
    /// Plus the melt / bowl rules that sit directly on top of them.
    /// </summary>
    public class SundaeCoreTests
    {
        readonly List<GameObject> objects = new List<GameObject>();
        SundaeTuning previousTuning;

        [SetUp]
        public void SetUp()
        {
            previousTuning = SundaeTuning.Active;
            SundaeTuning.Active = new SundaeTuning();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in objects) if (go != null) Object.DestroyImmediate(go);
            objects.Clear();
            Physics.SyncTransforms();
            SundaeTuning.Active = previousTuning;
        }

        GameObject Box(string name, Vector3 min, Vector3 max)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "SundaeTest_" + name;
            go.transform.position = (min + max) * 0.5f;
            go.transform.localScale = max - min;
            objects.Add(go);
            Physics.SyncTransforms();
            return go;
        }

        (SundaeClock clock, SundaeShadowService shadows) Systems(int minute)
        {
            var go = new GameObject("SundaeTest_Systems");
            objects.Add(go);
            var clock = go.AddComponent<SundaeClock>();
            var shadows = go.AddComponent<SundaeShadowService>();
            shadows.mapBounds = new Bounds(new Vector3(0f, 5f, 0f), new Vector3(40f, 14f, 40f));
            shadows.Build(clock);
            clock.ResetTo(minute);
            return (clock, shadows);
        }

        static Vector3 Ground(float azimuthDeg, float distance)
        {
            float a = azimuthDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * distance, 0f, Mathf.Cos(a) * distance);
        }

        // ================================================================== 1. time & sun

        [Test]
        public void Clock_NineOClock_PlusThirtyRealSeconds_IsTen()
        {
            var (clock, _) = Systems(9 * 60);
            for (int i = 0; i < 600; i++) clock.Tick(0.05f);
            Assert.AreEqual(10 * 60, clock.MinuteOfDay, 0.01f, clock.ClockText);
        }

        [Test]
        public void Night_FromSixPmToSixAm_TakesTwentyRealSeconds_AndRollsTheDay()
        {
            SundaeTuning t = SundaeTuning.Active;
            double at19 = SunMath.Advance(18 * 60, 19f, t);
            double at20 = SunMath.Advance(18 * 60, 20f, t);
            Assert.IsFalse(SunMath.HasDirectSun(SunMath.MinuteOfDay(at19)), "still night after 19 s");
            Assert.AreEqual(1440 + 360, at20, 0.5, "06:00 of the next day after 20 s");
            Assert.IsTrue(SunMath.HasDirectSun(SunMath.MinuteOfDay(at20 + 0.1)));
        }

        [Test]
        public void Sun_RisesEast_HighSouthAtNoon_SetsWest_NeverAbove65()
        {
            SundaeTuning t = SundaeTuning.Active;
            Assert.That(SunMath.Azimuth(7 * 60), Is.InRange(90f, 120f), "morning sun in the east");
            Assert.AreEqual(180f, SunMath.Azimuth(12 * 60), 0.01f, "noon sun due south");
            Assert.AreEqual(65f, SunMath.Elevation(12 * 60, t), 0.01f, "highest at noon, 65°");
            Assert.That(SunMath.Azimuth(16 * 60), Is.InRange(225f, 255f), "afternoon sun in the south-west / west");
            for (int m = 360; m < 1080; m += 7)
            {
                float e = SunMath.Elevation(m, t);
                Assert.That(e, Is.InRange(t.minDaySunElevation - 0.01f, 65.01f), $"elevation at {SunMath.Clock(m)}");
                Assert.Greater(SunMath.DirectionToSun(m, t).y, 0f);
            }
            Assert.IsFalse(SunMath.HasDirectSun(3 * 60));
            Assert.IsFalse(SunMath.HasDirectSun(20 * 60));
        }

        [Test]
        public void Sun_MovesSmoothly_NoJumpsBetweenFrames()
        {
            var (clock, _) = Systems(6 * 60);
            Vector3 prev = clock.DirectionToSun;
            float worst = 0f;
            while (clock.HasDirectSun && clock.Day == 0)
            {
                clock.Tick(1f / 30f);
                if (!clock.HasDirectSun) break;
                worst = Mathf.Max(worst, Vector3.Angle(prev, clock.DirectionToSun));
                prev = clock.DirectionToSun;
            }
            Assert.Less(worst, 0.6f, "degrees per 1/30 s frame");
        }

        [Test]
        public void StartTime_IsRandomPerSeed_UniformByMinute_Between7And14()
        {
            SundaeTuning t = SundaeTuning.Active;
            var seen = new HashSet<int>();
            for (int seed = 1; seed <= 200; seed++)
            {
                int m = SundaeMatch.PickStartMinute(seed * 7919, t);
                Assert.That(m, Is.InRange(7 * 60, 14 * 60 - 1));
                seen.Add(m);
                Assert.AreEqual(m, SundaeMatch.PickStartMinute(seed * 7919, t), "same seed → same start (retry)");
            }
            Assert.Greater(seen.Count, 120, "different matches start at different times");
        }

        [Test]
        public void LiveShadow_FollowsTheRunningClock_MorningWestAfternoonNorthEast()
        {
            Box("Ground", new Vector3(-20f, -1f, -20f), new Vector3(20f, 0f, 20f));
            Box("Tower", new Vector3(-1f, 0f, -1f), new Vector3(1f, 6f, 1f));
            var (clock, shadows) = Systems(7 * 60);

            Vector3 west = Ground(285f, 5f), northEast = Ground(60f, 4f);
            Assert.IsTrue(shadows.IsShadowed(west, Vector3.up), "07:00: long shadow to the west");
            Assert.IsFalse(shadows.IsShadowed(northEast, Vector3.up), "07:00: north-east in the sun");

            // Nothing is set by hand: the clock simply runs (9 h = 270 real seconds).
            for (int i = 0; i < 270 * 20; i++) clock.Tick(0.05f);
            Assert.AreEqual(16 * 60, clock.MinuteOfDay, 0.05f);
            Assert.IsFalse(shadows.IsShadowed(west, Vector3.up), "16:00: the west spot is now in the sun");
            Assert.IsTrue(shadows.IsShadowed(northEast, Vector3.up), "16:00: the shadow swung to the north-east");
        }

        [Test]
        public void Night_EverythingIsShade_EvenOpenGround()
        {
            Box("Ground", new Vector3(-20f, -1f, -20f), new Vector3(20f, 0f, 20f));
            var (clock, shadows) = Systems(22 * 60);
            Assert.IsTrue(shadows.IsShadowed(new Vector3(3f, 0f, 3f), Vector3.up));
            Assert.IsTrue(shadows.IsAreaShadowed(new Vector3(3f, 0f, 3f), Vector3.up));
            Assert.IsFalse(shadows.IsFreePointLit(new Vector3(3f, 2f, 3f)));
            clock.ResetTo(12 * 60);
            Assert.IsFalse(shadows.IsShadowed(new Vector3(3f, 0f, 3f), Vector3.up), "same ground at noon is lit");
        }

        [Test]
        public void Forecast_DoesNotTouchClockSunOrLiveShade()
        {
            Box("Ground", new Vector3(-20f, -1f, -20f), new Vector3(20f, 0f, 20f));
            Box("Tower", new Vector3(-1f, 0f, -1f), new Vector3(1f, 6f, 1f));
            var (clock, shadows) = Systems(12 * 60);
            Vector3 p = Ground(60f, 4f);
            bool liveBefore = shadows.IsShadowed(p, Vector3.up);
            Vector3 dirBefore = shadows.Query.DirectionToSun;
            double totalBefore = clock.TotalMinutes;

            bool forecast16 = shadows.IsShadowedAt(p, Vector3.up, 16 * 60);
            float forecastMinute = clock.ForecastMinuteOfDay(30f);

            Assert.IsTrue(forecast16, "forecast sees the afternoon shadow");
            Assert.AreEqual(12 * 60 + 60, forecastMinute, 0.01f, "+30 s of chase = +1 h");
            Assert.AreEqual(totalBefore, clock.TotalMinutes, "clock unchanged");
            Assert.AreEqual(dirBefore, shadows.Query.DirectionToSun, "live sun unchanged");
            Assert.AreEqual(liveBefore, shadows.IsShadowed(p, Vector3.up), "live shade unchanged");
        }

        // ================================================================== 2. gravity-free shade movement

        /// <summary>Holds one world direction, carried across surface changes (as the camera mapping does).</summary>
        static List<Vector3> Hold(SurfaceMotor motor, Vector3 worldDir, float seconds, float speed, List<float> heights = null)
        {
            var normals = new List<Vector3>();
            Vector3 intent = worldDir.normalized;
            Vector3 lastNormal = motor.Normal;
            const float dt = 1f / 60f;
            for (float t = 0f; t < seconds; t += dt)
            {
                intent = SurfaceMath.TransportDirection(intent, lastNormal, motor.Normal);
                lastNormal = motor.Normal;
                motor.Move(intent, speed * dt);
                normals.Add(motor.Normal);
                heights?.Add(motor.Position.y);
            }
            return normals;
        }

        [Test]
        public void Motor_OneHeldInput_FloorToWallToCeiling_NoFall()
        {
            Box("Ground", new Vector3(-10f, -1f, -10f), new Vector3(10f, 0f, 10f));
            Box("Wall", new Vector3(-3f, 0f, 5f), new Vector3(3f, 4f, 5.5f));
            Box("Ceiling", new Vector3(-3f, 3f, 0f), new Vector3(3f, 3.4f, 5f));
            var (_, shadows) = Systems(22 * 60); // night: all shade (shade itself is tested above)

            Assert.IsTrue(shadows.Walker.TryProjectToSurface(new Vector3(0f, 0.3f, 1f), Vector3.up, 1f, out SurfacePoint start));
            var motor = new SurfaceMotor(shadows.Walker);
            motor.Place(start, Vector3.forward);

            var heights = new List<float>();
            List<Vector3> normals = Hold(motor, Vector3.forward, 2.6f, 4.2f, heights); // ~11 m: 4 floor + 3 wall + ~4 ceiling

            Assert.IsTrue(normals.Exists(n => Vector3.Angle(n, Vector3.back) < 15f), "walked up the wall");
            Assert.IsTrue(normals.Exists(n => Vector3.Angle(n, Vector3.down) < 15f), "walked onto the ceiling");
            Assert.Less(Vector3.Angle(motor.Normal, Vector3.down), 15f, "still upside-down on the ceiling");
            Assert.AreEqual(3f, motor.Position.y, 0.1f, "hanging under the ceiling, not falling");
            Assert.Less(motor.Position.z, 4.5f, "kept going along the ceiling (back over the start)");
            // Once on the ceiling it never dropped: every later sample stays at ceiling height.
            int firstCeiling = normals.FindIndex(n => Vector3.Angle(n, Vector3.down) < 15f);
            for (int i = firstCeiling; i < heights.Count; i++) Assert.AreEqual(3f, heights[i], 0.1f, $"sample {i}");
        }

        [Test]
        public void PlayerAndBots_ShareTheSameMotorAndShadeRule()
        {
            Assert.IsTrue(typeof(SundaeCharacter).IsAssignableFrom(typeof(SundaePlayer)));
            Assert.IsTrue(typeof(SundaeCharacter).IsAssignableFrom(typeof(SundaeBot)));
            Assert.AreEqual(typeof(SurfaceMotor), typeof(SundaeCharacter).GetProperty("Motor")?.PropertyType);
            Assert.AreEqual(typeof(MeltState), typeof(SundaeCharacter).GetProperty("Melt")?.PropertyType);
        }

        // ================================================================== melt & bowls

        [Test]
        public void Melt_SunDamage25PerSecond_PlayerRegenAfter1s_BotNever()
        {
            SundaeTuning t = SundaeTuning.Active;
            var player = new MeltState(t.playerMaxCold);
            var bot = new MeltState(t.botMaxSundae);
            for (int i = 0; i < 60; i++)
            {
                player.Tick(1f / 60f, false, t.sunDamagePerSecond, t.playerRegenPerSecond, t.playerRegenDelay, t.exposureDebounce);
                bot.Tick(1f / 60f, false, t.sunDamagePerSecond, 0f, 0f, t.exposureDebounce);
            }
            Assert.IsTrue(player.Exposed);
            Assert.AreEqual(75f, player.Value, 0.6f);
            Assert.AreEqual(75f, bot.Value, 0.6f);

            for (int i = 0; i < 120; i++) // 2 s in shade: 1 s delay, then 1 s × 20
            {
                player.Tick(1f / 60f, true, t.sunDamagePerSecond, t.playerRegenPerSecond, t.playerRegenDelay, t.exposureDebounce);
                bot.Tick(1f / 60f, true, t.sunDamagePerSecond, 0f, 0f, t.exposureDebounce);
            }
            Assert.IsFalse(player.Exposed, "speed returns to normal standing still in shade");
            Assert.AreEqual(95f, player.Value, 1f);
            Assert.AreEqual(75f, bot.Value, 0.6f, "head sundae never grows back");
        }

        [Test]
        public void Melt_EdgeFlicker_IsDebounced()
        {
            SundaeTuning t = SundaeTuning.Active;
            var m = new MeltState(100f);
            int flips = 0;
            bool last = m.Exposed;
            for (int i = 0; i < 120; i++)
            {
                m.Tick(1f / 60f, i % 2 == 0, t.sunDamagePerSecond, t.playerRegenPerSecond, t.playerRegenDelay, t.exposureDebounce);
                if (m.Exposed != last) { flips++; last = m.Exposed; }
            }
            Assert.LessOrEqual(flips, 2, "state does not flip every frame on a shadow edge");
        }

        [Test]
        public void Bowl_HasEightSpoons_SunNeverTouchesIt()
        {
            var parent = new GameObject("SundaeTest_Bowls");
            objects.Add(parent);
            CloudBowl bowl = CloudBowl.Create(1, new SurfacePoint(Vector3.zero, Vector3.up), SundaeTuning.Active.spoonsPerBowl, parent.transform);
            bowl.Exposed = true;
            for (int i = 0; i < 100; i++) bowl.TickVisual(0.1f);
            Assert.AreEqual(8, bowl.Spoons, "exposed bowls only sparkle");
            for (int i = 0; i < 7; i++) bowl.TakeSpoon();
            Assert.IsFalse(bowl.IsEmpty);
            bowl.TakeSpoon();
            Assert.IsTrue(bowl.IsEmpty);
            bowl.StopSounds();
        }

        // ================================================================== bots on the same rules

        sealed class TestWorld : ISundaeBotWorld
        {
            public SurfaceNavGraph Graph { get; set; }
            public List<CloudBowl> List = new List<CloudBowl>();
            public IReadOnlyList<CloudBowl> Bowls => List;
            public SundaeShadowService Shadows { get; set; }
            public SundaeClock Clock { get; set; }
            public SundaeBotBlackboard Blackboard { get; } = new SundaeBotBlackboard();
            public System.Random Rng { get; } = new System.Random(7);
            public float SimTime { get; set; }
            public int Eats;
            public void NotifyEatingStarted(SundaeBot bot, CloudBowl bowl) => Eats++;
        }

        [Test]
        public void Bot_SeesCeilingBowl_ClimbsPillarToCeiling_Eats_AndAHitCancelsOnlyTheBite()
        {
            Box("Ground", new Vector3(-12f, -1f, -12f), new Vector3(12f, 0f, 12f));
            Box("Pillar", new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 3f, 0.5f));
            Box("Roof", new Vector3(-4f, 3f, -4f), new Vector3(4f, 3.4f, 4f));
            var (clock, shadows) = Systems(12 * 60);
            shadows.mapBounds = new Bounds(new Vector3(0f, 2f, 0f), new Vector3(24f, 8f, 24f));

            var geo = new SurfaceWalker(shadows.WalkerSettings, shadows.Query, new ShadowSettings { casterMask = shadows.ShadowSettings.casterMask, sampleSpacing = 0.2f });
            var graph = new SurfaceNavGraph(geo, 1f, shadows.mapBounds, _ => 0);
            Assert.IsTrue(geo.TryProjectToSurface(new Vector3(-2f, 0.3f, 1.5f), Vector3.up, 1f, out SurfacePoint spawn));
            graph.Begin(new[] { spawn });
            graph.RunToCompletion();
            graph.RefreshAllShade(shadows.IsAreaShadowed);
            var world = new TestWorld { Graph = graph, Shadows = shadows, Clock = clock };
            world.Blackboard.Build(graph);

            var parent = new GameObject("SundaeTest_BotWorld");
            objects.Add(parent);
            CloudBowl bowl = CloudBowl.Create(1, new SurfacePoint(new Vector3(2.5f, 3f, 2.5f), Vector3.down), 8, parent.transform);
            world.List.Add(bowl);
            Assert.IsTrue(shadows.IsShadowed(bowl.Point), "bowl under the roof is in shade");

            var botGo = new GameObject("SundaeTest_Bot");
            botGo.transform.SetParent(parent.transform, false);
            var bot = botGo.AddComponent<SundaeBot>();
            bot.flavor = Flavor.Strawberry;
            bot.Setup(world);
            bot.ResetBot(shadows, spawn, Vector3.right);
            Assert.IsTrue(shadows.IsShadowed(spawn), "starts in the roof's shade");

            bool ateUpsideDown = false;
            const float dt = 0.05f;
            for (float t = 0f; t < 60f && bowl.Spoons > 6; t += dt)
            {
                world.SimTime = t;
                bot.ApplySun(dt);
                bot.CheckElimination();
                bot.Act(dt);
                if (bot.State == BotState.Eat && bot.Up.y < -0.9f) ateUpsideDown = true;
            }
            Assert.IsTrue(bot.Knows(bowl), "found by sight");
            Assert.Less(bowl.Spoons, 8, "the bot reached the ceiling bowl and ate");
            Assert.IsTrue(ateUpsideDown, "it ate hanging from the ceiling (no gravity in shade)");

            // Let a bite start, then hit it: the bite in progress is cancelled, eaten spoons stay eaten.
            for (float t = 0f; t < 5f && bot.State != BotState.Eat; t += dt) { world.SimTime += dt; bot.Act(dt); }
            Assert.AreEqual(BotState.Eat, bot.State);
            world.SimTime += 0.7f; bot.Act(0.7f); // half way to the next spoon
            int before = bowl.Spoons;
            bot.TakeHit(SundaeTuning.Active.mirrorDamage, bot.Position + Vector3.right * 5f);
            Assert.AreNotEqual(BotState.Eat, bot.State, "bite cancelled");
            Assert.IsNull(bowl.Eater);
            Assert.AreEqual(before, bowl.Spoons, "no spoon restored or taken by the hit");
            Assert.AreEqual(100f - SundaeTuning.Active.mirrorDamage, bot.Sundae01 * 100f, 0.5f);
            bowl.StopSounds();
        }
    
        // ================================================================== 6. items

        [Test]
        public void Bag_StartsEmpty_StacksSameKind_FullBagSwapsSelected_EmptySlotDisappears()
        {
            var bag = new SundaeInventory(3);
            Assert.AreEqual(0, bag.Count, "nobody starts with anything");
            Assert.IsFalse(bag.HasSelection);
            Assert.AreEqual(SundaeInventory.AddResult.Added, bag.Add(ItemKind.Lighter, 1, false));
            Assert.AreEqual(SundaeInventory.AddResult.Stacked, bag.Add(ItemKind.Lighter, 1, false));
            Assert.AreEqual(2, bag.Slots[0].uses);
            bag.Add(ItemKind.Watch, 1, false);
            bag.Add(ItemKind.Mirror, 10, true);
            Assert.IsTrue(bag.IsFull);
            Assert.AreEqual(SundaeInventory.AddResult.Full, bag.Add(ItemKind.Parasol, 1, false));
            bag.Select(1);
            SundaeInventory.Slot old = bag.SwapSelected(ItemKind.Parasol, 1, false);
            Assert.AreEqual(ItemKind.Watch, old.kind, "the selected item comes out to be left on the spot");
            Assert.AreEqual(ItemKind.Parasol, bag.Selected.kind);
            bag.ConsumeSelected();
            Assert.AreEqual(2, bag.Count, "used-up item leaves the bag");
            Assert.AreEqual(-1, bag.IndexOf(ItemKind.Parasol));
            Assert.IsTrue(bag.HasSelection);
        }

        [Test]
        public void ItemRolls_AreSeeded_CoverEveryKind_AndRespectZeroWeight()
        {
            var t = new SundaeTuning();
            var a = new System.Random(77);
            var b = new System.Random(77);
            var seen = new HashSet<ItemKind>();
            for (int i = 0; i < 2000; i++)
            {
                ItemKind k = SundaeItems.PickRandom(a, t);
                Assert.AreEqual(k, SundaeItems.PickRandom(b, t), "same seed, same items");
                seen.Add(k);
            }
            Assert.AreEqual(SundaeItems.All.Length, seen.Count, "every kind can spawn (watch included)");
            t.weightWatch = 0f;
            for (int i = 0; i < 2000; i++) Assert.AreNotEqual(ItemKind.Watch, SundaeItems.PickRandom(a, t));
        }

        [Test]
        public void PocketWatch_ShiftTurnsTheOneClock_SunAndShadeFollow_BothWays()
        {
            Box("Ground", new Vector3(-20f, -1f, -20f), new Vector3(20f, 0f, 20f));
            Box("Tower", new Vector3(-1f, 0f, -1f), new Vector3(1f, 6f, 1f));
            var (clock, shadows) = Systems(10 * 60);
            Vector3 sunBefore = clock.DirectionToSun;
            clock.Shift(-180f); // back to 07:00
            Assert.AreEqual(7 * 60, clock.MinuteOfDay, 0.01f);
            Vector3 west = Ground(285f, 5f);
            Assert.IsTrue(shadows.IsShadowed(west, Vector3.up), "07:00 again: the long morning shadow is back to the west");
            clock.Shift(9 * 60f); // forward to 16:00
            Assert.AreEqual(16 * 60, clock.MinuteOfDay, 0.01f);
            Assert.IsFalse(shadows.IsShadowed(west, Vector3.up), "16:00: west is in the sun");
            Assert.Greater(Vector3.Angle(sunBefore, clock.DirectionToSun), 20f);
            clock.Shift(-1e6f);
            Assert.GreaterOrEqual(clock.MinuteOfDay, 0f, "never before the start of day 0");
        }

        [Test]
        public void CloudJar_CloudIsARealCaster_ItsShadowLandsOnTheAimedSpot()
        {
            Box("Floor", new Vector3(-20f, -1f, -20f), new Vector3(20f, 0f, 20f));
            var (clock, shadows) = Systems(9 * 60 + 30);
            Vector3 target = new Vector3(2f, 0f, 3f);
            Assert.IsFalse(shadows.IsShadowed(target, Vector3.up), "open ground in the morning sun");
            Assert.IsTrue(SundaeCloud.ComputeCenter(target, clock.DirectionToSun, 10f, out Vector3 center));
            SundaeCloud cloud = SundaeCloud.Deploy(center, target, 3.5f, 10f, null);
            objects.Add(cloud.gameObject);
            Assert.IsTrue(shadows.IsShadowed(target, Vector3.up), "the aimed spot is shade now — for everyone");
            Assert.IsFalse(shadows.IsShadowed(target + new Vector3(9f, 0f, 9f), Vector3.up), "only around it");
            for (int i = 0; i < 12; i++) cloud.Tick(1f);
            Assert.IsTrue(cloud.Expired);
        }
}
}
