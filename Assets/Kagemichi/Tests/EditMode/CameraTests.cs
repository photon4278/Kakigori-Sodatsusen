using Kagemichi.CameraRig;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kagemichi.Tests
{
    public class CameraTests
    {
        ShadowTestWorld world;
        GameObject camGo;

        [SetUp] public void SetUp() => world = new ShadowTestWorld();

        [TearDown]
        public void TearDown()
        {
            if (camGo != null) Object.DestroyImmediate(camGo);
            world.Dispose();
        }

        ShadowFollowCamera CreateCamera()
        {
            var player = world.CreatePlayer(Vector3.zero, Vector3.back);
            camGo = new GameObject("Test_Camera");
            var cam = camGo.AddComponent<ShadowFollowCamera>();
            var so = new UnityEditor.SerializedObject(cam);
            so.FindProperty("player").objectReferenceValue = player;
            so.ApplyModifiedPropertiesWithoutUndo();
            cam.SnapToTarget();
            return cam;
        }

        static float DistanceToPlayer(ShadowFollowCamera cam) => Vector3.Distance(cam.transform.position, new Vector3(0f, 1.1f, 0f));

        [Test]
        public void ThinPost_IsHiddenButKeepsItsShadow_AndCameraDoesNotZoomIn()
        {
            var cam = CreateCamera();
            float free = DistanceToPlayer(cam);

            // Camera sits on the +Z side (initial yaw 180); put a post on the line of sight.
            GameObject post = world.BoxMinMax("Post", new Vector3(-0.15f, 0f, 2.85f), new Vector3(0.15f, 4f, 3.15f));
            var r = post.GetComponent<Renderer>();
            cam.ManualUpdate(1f / 60f, Vector2.zero, 0f);
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, r.shadowCastingMode, "hidden but still casting its shadow");
            Assert.AreEqual(free, DistanceToPlayer(cam), 0.05f, "no zoom for a thin post");

            post.transform.position += new Vector3(6f, 0f, 0f);
            Physics.SyncTransforms();
            cam.ManualUpdate(1f / 60f, Vector2.zero, 0f);
            Assert.AreEqual(ShadowCastingMode.On, r.shadowCastingMode, "restored once it no longer blocks");
            Assert.AreEqual(0, cam.HiddenOccluderCount);
        }

        [Test]
        public void WideWall_StillPullsTheCameraIn()
        {
            var cam = CreateCamera();
            float free = DistanceToPlayer(cam);
            world.BoxMinMax("Wall", new Vector3(-4f, 0f, 3f), new Vector3(4f, 8f, 3.4f));
            cam.ManualUpdate(1f / 60f, Vector2.zero, 0f);
            Assert.Less(DistanceToPlayer(cam), free - 2f, "camera moved in front of the wall");
            Assert.AreEqual(0, cam.HiddenOccluderCount, "walls are never hidden");
        }
    }
}
