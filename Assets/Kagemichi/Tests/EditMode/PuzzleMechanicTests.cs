using Kagemichi.Interaction;
using Kagemichi.Player;
using Kagemichi.World;
using NUnit.Framework;
using UnityEngine;

namespace Kagemichi.Tests
{
    /// <summary>Phase 3 mechanics in minimal worlds (sun straight overhead: a roof shades exactly its footprint).</summary>
    public class PuzzleMechanicTests
    {
        const float Dt = 1f / 60f;
        ShadowTestWorld world;

        [SetUp]
        public void SetUp()
        {
            world = new ShadowTestWorld();
            world.DirectionToSun = Vector3.up;
        }

        [TearDown] public void TearDown() => world.Dispose();

        [Test]
        public void RotatingDevice_BridgesTwoIslands_OnlyWhenTurnedIntoPlace()
        {
            world.BoxMinMax("IslandL", new Vector3(-4, 3, -1), new Vector3(-2, 3.3f, 1));
            world.BoxMinMax("IslandR", new Vector3(2, 3, -1), new Vector3(4, 3.3f, 1));

            var rotor = new GameObject("Test_Rotor");
            rotor.transform.position = new Vector3(0, 5, 0);
            var plank = world.Box("Plank", new Vector3(0, 5, 0), new Vector3(5f, 0.2f, 1f)); // along X = bridging
            plank.transform.SetParent(rotor.transform, true);
            var device = rotor.AddComponent<RotatingShadowDevice>();
            var so = new UnityEditor.SerializedObject(device);
            so.FindProperty("rotor").objectReferenceValue = rotor.transform;
            so.FindProperty("stepDegrees").floatValue = 45f;
            so.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                Vector3 left = new Vector3(-3, 0, 0), right = new Vector3(3, 0, 0);

                device.SetAngle(90f);
                Physics.SyncTransforms();
                Assert.IsFalse(world.Connected(left, right), "plank across the gap direction: closed");

                device.Interact(null);
                Assert.IsTrue(device.IsTurning);
                Assert.IsFalse(device.CanInteract(null), "no re-trigger while turning");
                for (int i = 0; i < 600 && device.IsTurning; i++) device.Advance(Dt);
                Assert.AreEqual(135f, device.CurrentAngle, 0.01f);
                Physics.SyncTransforms();
                Assert.IsFalse(world.Connected(left, right), "diagonal: still too short");

                device.Interact(null);
                for (int i = 0; i < 600 && device.IsTurning; i++) device.Advance(Dt);
                Physics.SyncTransforms();
                Assert.AreEqual(180f, device.CurrentAngle, 0.01f);
                Assert.IsTrue(world.Connected(left, right), "plank along the gap: bridged");
            }
            finally
            {
                Object.DestroyImmediate(rotor);
            }
        }

        [Test]
        public void NonWalkableSurface_BlocksEvenWhenShaded()
        {
            world.BoxMinMax("Roof", new Vector3(-6, 3, -1), new Vector3(6, 3.3f, 1)); // shades x[-6,6]
            GameObject pool = world.BoxMinMax("Pool", new Vector3(-1, -0.4f, -3), new Vector3(1, 0.03f, 3));
            Vector3 left = new Vector3(-4, 0, 0), right = new Vector3(4, 0, 0);
            Assert.IsTrue(world.Shadowed(new Vector3(0, 0.03f, 0), Vector3.up), "the pool itself is in shade");
            Assert.IsTrue(world.Connected(left, right), "ordinary (walkable) pool top: connected");

            pool.AddComponent<NonWalkableSurface>();
            Assert.IsFalse(world.Connected(left, right), "non-walkable pool cuts the shaded strip");

            var p = world.CreatePlayer(left, Vector3.right);
            for (int i = 0; i < 180; i++) p.Tick(Dt, Vector3.right, false);
            Assert.Less(p.Position.x, -0.95f, "stops at the pool edge");
            Assert.AreEqual(ShadowPresence.InShadow, p.Presence);
        }

        [Test]
        public void MovingShadowFerry_CarriesAWalkingPlayerAcrossALitGap()
        {
            world.BoxMinMax("Start", new Vector3(-1, 3, -1), new Vector3(1, 3.3f, 1));
            world.BoxMinMax("End", new Vector3(-1, 3, 9), new Vector3(1, 3.3f, 11));
            GameObject sail = world.BoxMinMax("Sail", new Vector3(-1, 5, -1), new Vector3(1, 5.1f, 1));
            var rb = sail.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            var mover = sail.AddComponent<MovingShadowCaster>();
            mover.ConfigureOscillation(new Vector3(0, 0, 10), 20f);

            var p = world.CreatePlayer(new Vector3(0, 0, 0.5f), Vector3.forward);

            // Without the ferry moving, the far side is unreachable.
            for (int i = 0; i < 120; i++) p.Tick(Dt, Vector3.forward, false);
            Assert.Less(p.Position.z, 1.05f, "stopped at the edge of the start shade");

            int exposed = 0;
            for (float t = 0f; t < 14f; t += Dt)
            {
                mover.Advance(Dt);
                Physics.SyncTransforms();
                p.Tick(Dt, Vector3.forward, false);
                if (p.Presence == ShadowPresence.Exposed) exposed++;
            }
            Assert.Greater(p.Position.z, 9.5f, "arrived under the far shade");
            Assert.AreEqual(0, exposed, "rode inside the moving shadow the whole way");
        }
    }
}
