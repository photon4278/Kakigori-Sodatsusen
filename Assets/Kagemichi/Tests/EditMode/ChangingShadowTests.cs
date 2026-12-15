using Kagemichi.Player;
using Kagemichi.Shadows;
using Kagemichi.World;
using NUnit.Framework;
using UnityEngine;

namespace Kagemichi.Tests
{
    /// <summary>Phase 2: shadows that change while the player stands still, moving surfaces, the sun model.</summary>
    public class ChangingShadowTests
    {
        const float Dt = 1f / 60f;
        ShadowTestWorld world;

        [SetUp] public void SetUp() => world = new ShadowTestWorld();
        [TearDown] public void TearDown() => world.Dispose();

        static MovingShadowCaster Mover(GameObject go)
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            return go.AddComponent<MovingShadowCaster>();
        }

        static void Wait(ShadowPlayerController p, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt) p.Tick(Dt, Vector3.zero, false);
        }

        // ---------- Moving surfaces ----------

        [Test]
        public void MovingCeiling_CarriesThePlayer()
        {
            GameObject platform = world.BoxMinMax("Platform", new Vector3(-1, 3, -1), new Vector3(1, 3.3f, 1));
            MovingShadowCaster mover = Mover(platform);
            mover.ConfigureOscillation(new Vector3(4, 0, 0), 2f);

            var p = world.CreatePlayer(new Vector3(0, 2.9f, 0), Vector3.forward, Vector3.down);
            Assert.Less(p.SurfaceNormal.y, -0.99f, "starts on the underside");

            for (int i = 0; i < 60; i++) // half a period: the platform travels the full 4 m
            {
                mover.Advance(Dt);
                Physics.SyncTransforms();
                p.Tick(Dt, Vector3.zero, false);
                Assert.AreEqual(ShadowPresence.InShadow, p.Presence, "a ceiling is always shaded");
            }
            Assert.AreEqual(4f, p.Position.x, 0.05f, "carried along");
            Assert.AreEqual(3f, p.Position.y, 0.02f, "still glued to the underside");
            Assert.Less(p.SurfaceNormal.y, -0.99f);
        }

        [Test]
        public void RotatingSurface_CarriesThePlayerAround()
        {
            GameObject disc = world.BoxMinMax("Turntable", new Vector3(-2, 3, -2), new Vector3(2, 3.3f, 2));
            MovingShadowCaster mover = Mover(disc);
            mover.ConfigureRotation(Vector3.up, 90f);

            var p = world.CreatePlayer(new Vector3(1.5f, 2.9f, 0), Vector3.forward, Vector3.down);
            for (int i = 0; i < 60; i++) // 1 s at 90 deg/s
            {
                mover.Advance(Dt);
                Physics.SyncTransforms();
                p.Tick(Dt, Vector3.zero, false);
            }
            // Rotating +90 deg about +Y takes +X to -Z.
            Assert.AreEqual(0f, p.Position.x, 0.08f);
            Assert.AreEqual(-1.5f, p.Position.z, 0.08f);
            Assert.Less(p.SurfaceNormal.y, -0.99f);
        }

        // ---------- Shadows that move away from a still player ----------

        [Test]
        public void MovingShadow_ExposesAStillPlayer_ThenRecoversToReachedHaven()
        {
            world.DirectionToSun = Vector3.up;
            world.BoxMinMax("Roof", new Vector3(-6, 3, -1), new Vector3(-4, 3.3f, 1));
            world.BoxMinMax("FarRoof", new Vector3(14, 3, -1), new Vector3(16, 3.3f, 1));
            GameObject cover = world.BoxMinMax("MovingCover", new Vector3(-1, 3, -1), new Vector3(1, 3.3f, 1));
            MovingShadowCaster mover = Mover(cover);
            mover.ConfigureOscillation(new Vector3(10, 0, 0), 2f);

            ShadowHaven reached = world.Haven(new Vector3(-5, 0, 0), Vector3.up);
            ShadowHaven neverReached = world.Haven(new Vector3(15, 0, 0), Vector3.up);

            var p = world.CreatePlayer(new Vector3(-5, 0, 0), Vector3.right);
            p.Tick(Dt, Vector3.zero, false);
            Assert.IsTrue(reached.Activated, "visiting a haven activates it");
            Assert.IsFalse(neverReached.Activated);

            // Put the player under the moving cover (trail resets to this single point).
            Assert.IsTrue(world.Walker.TryProjectToSurface(new Vector3(0, 0.5f, 0), Vector3.up, 1f, out var under));
            p.Teleport(under, Vector3.right);
            p.Tick(Dt, Vector3.zero, false);
            Assert.AreEqual(ShadowPresence.InShadow, p.Presence);

            for (int i = 0; i < 60; i++) mover.Advance(Dt); // cover slides 10 m away
            Physics.SyncTransforms();

            Vector3 exposedAt = p.Position;
            for (float t = 0f; t < 0.5f; t += Dt) p.Tick(Dt, Vector3.right, false);
            Assert.AreEqual(ShadowPresence.Exposed, p.Presence, "exposed without moving");
            Assert.Less(Vector3.Distance(p.Position, exposedAt), 1e-4f, "and frozen while exposed");

            Wait(p, 0.6f);
            Assert.AreEqual(1, p.RespawnCount);
            Assert.AreEqual(RespawnSource.Haven, p.LastRespawnSource, "the whole trail is lit, so the haven is used");
            Assert.Less(Vector3.Distance(p.Position, reached.transform.position), 0.05f, "the reached haven, not the unvisited one");
            Assert.IsTrue(world.Shadowed(p.Position, p.SurfaceNormal));
        }

        [Test]
        public void NothingShaded_FallsBackToSpawnPoint()
        {
            world.DirectionToSun = Vector3.up;
            GameObject cover = world.BoxMinMax("MovingCover", new Vector3(-1, 3, -1), new Vector3(1, 3.3f, 1));
            MovingShadowCaster mover = Mover(cover);
            mover.ConfigureOscillation(new Vector3(10, 0, 0), 2f);

            var p = world.CreatePlayer(new Vector3(0, 0, 0), Vector3.right);
            for (int i = 0; i < 60; i++) mover.Advance(Dt);
            Physics.SyncTransforms();
            Wait(p, 1.1f);

            Assert.AreEqual(RespawnSource.Spawn, p.LastRespawnSource);
            Assert.Less(Vector3.Distance(p.Position, Vector3.zero), 0.05f);
        }

        // ---------- Sun model ----------

        [Test]
        public void Sun_LightAndGameplayUseTheSameDirection_AndPathIsContinuous()
        {
            var go = new GameObject("Test_Sun");
            try
            {
                var light = go.AddComponent<Light>();
                light.type = LightType.Directional;
                var sun = go.AddComponent<SunController>();
                var so = new UnityEditor.SerializedObject(sun);
                so.FindProperty("sunLight").objectReferenceValue = light;
                so.ApplyModifiedPropertiesWithoutUndo();

                var query = new RaycastShadowQuery(world.ShadowSettings, () => sun.DirectionToSun);
                float maxStepAngle = 0f;
                Vector3 prev = sun.DirectionAt(0f);
                for (int i = 1; i <= 720; i++) // one sample per real second of a 12 minute day
                {
                    sun.TimeOfDay = i / 720f;
                    Vector3 d = sun.DirectionToSun;
                    Assert.Less(Vector3.Angle(light.transform.forward, -d), 0.01f, "light points along the gameplay direction");
                    Assert.Less(Vector3.Angle(d, query.DirectionToSun), 0.001f, "the query reads the sun's direction");
                    Assert.Greater(d.y, 0f, "the sun never sets");
                    maxStepAngle = Mathf.Max(maxStepAngle, Vector3.Angle(prev, d));
                    prev = d;
                }
                Assert.Less(maxStepAngle, 1f, "continuous motion, including across the day wrap");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Sun_OverADay_ShadowAtAPointComesAndGoes()
        {
            var go = new GameObject("Test_Sun");
            try
            {
                var sun = go.AddComponent<SunController>();
                var query = new RaycastShadowQuery(world.ShadowSettings, () => sun.DirectionToSun);
                world.BoxMinMax("Tower", new Vector3(-1, 0, -1), new Vector3(1, 8, 1));
                Vector3 north = new Vector3(0, 0, 3);
                int shaded = 0;
                for (int i = 0; i < 96; i++)
                {
                    sun.TimeOfDay = i / 96f;
                    if (query.IsShadowed(north, Vector3.up)) shaded++;
                }
                Assert.Greater(shaded, 0, "the tower's shadow reaches the point at some hour");
                Assert.Less(shaded, 96, "and leaves it at another");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
