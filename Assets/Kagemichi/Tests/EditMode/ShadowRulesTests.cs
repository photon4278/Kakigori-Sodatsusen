using System.Linq;
using Kagemichi.Core;
using Kagemichi.Movement;
using Kagemichi.Player;
using NUnit.Framework;
using UnityEngine;

namespace Kagemichi.Tests
{
    /// <summary>
    /// Rule tests for the gameplay shadow system. Default sun: from the south at 45 degrees, so a box of
    /// height h whose north face is at z = zN shades the floor for z in [zN, zN + h].
    /// </summary>
    public class ShadowRulesTests
    {
        ShadowTestWorld world;

        [SetUp] public void SetUp() => world = new ShadowTestWorld();
        [TearDown] public void TearDown() => world.Dispose();

        // ---------- Shadow query ----------

        [Test]
        public void CastShadow_OnFloor_MatchesGeometry()
        {
            world.BoxMinMax("Block", new Vector3(-1, 0, -1), new Vector3(1, 4, 1));
            Assert.IsTrue(world.Shadowed(new Vector3(0, 0, 3), Vector3.up), "inside the cast shadow");
            Assert.IsTrue(world.Shadowed(new Vector3(0, 0, 4.9f), Vector3.up), "near the shadow tip");
            Assert.IsFalse(world.Shadowed(new Vector3(0, 0, 5.2f), Vector3.up), "past the tip");
            Assert.IsFalse(world.Shadowed(new Vector3(0, 0, -3), Vector3.up), "sunny side");
            Assert.IsFalse(world.Shadowed(new Vector3(1.3f, 0, 3), Vector3.up), "beside the shadow");
        }

        [Test]
        public void AttachedShadow_WallsFacingAway_AndCeilings_AreShadowed()
        {
            world.BoxMinMax("Block", new Vector3(-1, 0, -1), new Vector3(1, 4, 1));
            Assert.IsTrue(world.Shadowed(new Vector3(0, 2, 1), Vector3.forward), "north face (away from sun)");
            Assert.IsFalse(world.Shadowed(new Vector3(0, 2, -1), Vector3.back), "south face (toward sun)");
            Assert.IsTrue(world.Shadowed(new Vector3(0, 20, 20), Vector3.down), "any ceiling");
            Assert.IsFalse(world.Shadowed(new Vector3(0, 4, 0), Vector3.up), "roof");
        }

        // ---------- Rule 2: connection ----------

        [Test]
        public void LitGap_BlocksConnection_EvenThoughBothSidesAreDark()
        {
            world.BoxMinMax("A", new Vector3(-2.2f, 0, -1), new Vector3(-0.2f, 4, 1));
            world.BoxMinMax("B", new Vector3(0.2f, 0, -1), new Vector3(2.2f, 4, 1));
            Vector3 left = new Vector3(-1.2f, 0, 3), right = new Vector3(1.2f, 0, 3);
            Assert.IsTrue(world.Shadowed(left, Vector3.up));
            Assert.IsTrue(world.Shadowed(right, Vector3.up));
            Assert.IsFalse(world.Connected(left, right), "0.4 m lit gap must separate the regions");

            // A single step whose start and end are both dark must still be refused.
            var from = new SurfacePoint(new Vector3(-0.3f, 0, 3), Vector3.up);
            Assert.IsTrue(world.Walker.IsShadowed(new SurfacePoint(new Vector3(0.3f, 0, 3), Vector3.up)), "end point is dark");
            bool ok = world.Walker.TryStep(from, Vector3.right, 0.6f, true, out StepResult r);
            Assert.IsFalse(ok);
            Assert.AreEqual(StepBlockReason.Lit, r.blockReason);
        }

        [Test]
        public void LitGap_PlayerStopsAtBoundary()
        {
            world.BoxMinMax("A", new Vector3(-2.2f, 0, -1), new Vector3(-0.2f, 4, 1));
            world.BoxMinMax("B", new Vector3(0.2f, 0, -1), new Vector3(2.2f, 4, 1));
            var p = world.CreatePlayer(new Vector3(-1.2f, 0, 3), Vector3.right);
            float maxX = float.MinValue;
            for (int i = 0; i < 180; i++)
            {
                p.Tick(1f / 60f, Vector3.right, false);
                maxX = Mathf.Max(maxX, p.Position.x);
                Assert.AreEqual(ShadowPresence.InShadow, p.Presence, "never walks into light");
            }
            Assert.Less(maxX, -0.15f, "stopped at the edge of A's shadow");
            Assert.Greater(maxX, -0.35f, "but reached the edge (natural stop, not early)");
        }

        [Test]
        public void MicroGap_WithinTolerance_IsConnected()
        {
            world.BoxMinMax("A", new Vector3(-2.01f, 0, -1), new Vector3(-0.01f, 4, 1));
            world.BoxMinMax("B", new Vector3(0.01f, 0, -1), new Vector3(2.01f, 4, 1));
            Assert.IsTrue(world.Connected(new Vector3(-1, 0, 3), new Vector3(1, 0, 3)), "2 cm seam is float/render noise");
        }

        [Test]
        public void GapAboveGuaranteedThreshold_IsBlocked()
        {
            float gap = world.ShadowSettings.GuaranteedBlockingGap + 0.02f;
            world.BoxMinMax("A", new Vector3(-2f - gap / 2, 0, -1), new Vector3(-gap / 2, 4, 1));
            world.BoxMinMax("B", new Vector3(gap / 2, 0, -1), new Vector3(2f + gap / 2, 4, 1));
            Assert.IsFalse(world.Connected(new Vector3(-1, 0, 3), new Vector3(1, 0, 3)));
        }

        [Test]
        public void ShadowsOfTwoSeparateObjects_ThatTouch_AreConnected()
        {
            world.BoxMinMax("A", new Vector3(-2, 0, -1), new Vector3(0, 4, 1));        // floor shadow x[-2,0] z[1,5]
            world.BoxMinMax("B", new Vector3(-0.5f, 0, 3.5f), new Vector3(1.5f, 2, 4.5f)); // floor shadow x[-0.5,1.5] z[4.5,6.5]
            Vector3 inA = new Vector3(-1, 0, 2), inBOnly = new Vector3(1, 0, 6);
            Assert.IsTrue(world.Shadowed(inBOnly, Vector3.up), "target lies in B's shadow only");
            Assert.IsTrue(world.Connected(inA, inBOnly));
        }

        [Test]
        public void MovingObject_ConnectsAndDisconnects()
        {
            world.BoxMinMax("A", new Vector3(-2, 0, -1), new Vector3(0, 4, 1));
            GameObject b = world.BoxMinMax("B", new Vector3(-0.5f, 0, 3.5f), new Vector3(1.5f, 2, 4.5f));
            Vector3 inA = new Vector3(-1, 0, 2);
            Assert.IsTrue(world.Connected(inA, new Vector3(1, 0, 6)), "touching");

            b.transform.position += new Vector3(0.8f, 0, 0); // B shadow now x[0.3,2.3]: 0.3 m lit gap
            Physics.SyncTransforms();
            Vector3 inB = new Vector3(1.8f, 0, 6);
            Assert.IsTrue(world.Shadowed(inB, Vector3.up));
            Assert.IsFalse(world.Connected(inA, inB), "separated after the move");

            b.transform.position -= new Vector3(0.8f, 0, 0);
            Physics.SyncTransforms();
            Assert.IsTrue(world.Connected(inA, new Vector3(1, 0, 6)), "touching again");
        }

        [Test]
        public void SunMovement_CutsAnExistingPath_WhileBothEndsStayDark()
        {
            world.BoxMinMax("S1", new Vector3(-1, 3, -5), new Vector3(1, 3.3f, -0.25f));
            world.BoxMinMax("S2", new Vector3(-1, 3, 0.25f), new Vector3(1, 3.3f, 5));
            world.BoxMinMax("Cover", new Vector3(-1, 6, -0.5f), new Vector3(1, 6.3f, 0.5f)); // covers the gap at noon
            Vector3 south = new Vector3(0, 0, -3), north = new Vector3(0, 0, 3);

            world.DirectionToSun = Vector3.up;
            Assert.IsTrue(world.Connected(south, north), "overhead sun: the high cover bridges the gap");

            world.DirectionToSun = new Vector3(0, 1, -0.3f).normalized;
            Assert.IsTrue(world.Shadowed(south, Vector3.up));
            Assert.IsTrue(world.Shadowed(north, Vector3.up));
            Assert.IsFalse(world.Connected(south, north), "tilted sun: the cover's shadow slides away, path cut");
        }

        // ---------- Rule 3: gravity-free surface movement ----------

        [Test]
        public void FloorToWall_ClimbsShadowedWall_AndStopsBelowLitRoof()
        {
            world.BoxMinMax("Wall", new Vector3(-3, 0, 0), new Vector3(3, 6, 2)); // north face z=2 shadowed
            var p = world.CreatePlayer(new Vector3(0, 0, 4), Vector3.back);
            var normals = ShadowTestWorld.Hold(p, Vector3.back, 4f);

            Assert.IsTrue(normals.Any(n => Vector3.Dot(n, Vector3.forward) > 0.95f), "transferred onto the wall");
            Assert.Greater(Vector3.Dot(p.SurfaceNormal, Vector3.forward), 0.95f, "still on the wall at the end");
            Assert.Greater(p.Position.y, 5.0f, "climbed up to the lit roof edge");
            Assert.LessOrEqual(p.Position.y, 6.01f, "did not step onto the lit roof");
            Assert.AreEqual(ShadowPresence.InShadow, p.Presence);
        }

        [Test]
        public void WallToCeiling_CrossesCeiling_AndWrapsOuterEdge()
        {
            world.BoxMinMax("Wall", new Vector3(-3, 0, 0), new Vector3(3, 8, 2));
            world.BoxMinMax("Overhang", new Vector3(-3, 4, 1.9f), new Vector3(3, 4.5f, 6));
            var p = world.CreatePlayer(new Vector3(0, 0, 4), Vector3.back);
            int outer = 0;
            p.SurfaceTransition += s => { if (s.kind == StepKind.OuterCorner) outer++; };
            float maxCeilingZ = 0f;
            Vector3 intent = Vector3.back, last = p.SurfaceNormal;
            for (int i = 0; i < 60 * 6; i++)
            {
                intent = SurfaceMath.TransportDirection(intent, last, p.SurfaceNormal);
                last = p.SurfaceNormal;
                p.Tick(1f / 60f, intent, false);
                if (p.SurfaceNormal.y < -0.95f) maxCeilingZ = Mathf.Max(maxCeilingZ, p.Position.z);
                Assert.AreEqual(ShadowPresence.InShadow, p.Presence);
                Assert.GreaterOrEqual(p.Position.y, -0.01f, "never falls through the world");
            }
            Assert.Greater(maxCeilingZ, 5.5f, "walked along the ceiling to its far edge");
            Assert.GreaterOrEqual(outer, 1, "wrapped around the overhang's outer edge");
        }

        // ---------- Rule 11: exposure and recovery ----------

        [Test]
        public void Exposure_FreezesMovement_ThenReturnsToSafeShadow()
        {
            world.BoxMinMax("Table", new Vector3(-2, 2, -2), new Vector3(2, 2.2f, 2)); // floor shadow z[0,4.2]
            var p = world.CreatePlayer(new Vector3(0, 0, 1), Vector3.forward);
            ShadowTestWorld.Hold(p, Vector3.forward, 0.8f);
            Assert.Greater(p.Position.z, 3.2f);
            Assert.AreEqual(ShadowPresence.InShadow, p.Presence);

            world.DirectionToSun = Vector3.up; // shadow shrinks to z[-2,2]: the player is now in light
            Vector3 exposedAt = p.Position;
            ShadowTestWorld.Hold(p, Vector3.forward, 0.5f);
            Assert.AreEqual(ShadowPresence.Exposed, p.Presence);
            Assert.Less(Vector3.Distance(p.Position, exposedAt), 1e-4f, "no movement while exposed");
            Assert.AreEqual(0, p.RespawnCount);

            ShadowTestWorld.Hold(p, Vector3.back, 0.7f); // pressing toward shadow must not help either
            Assert.AreEqual(1, p.RespawnCount, "returned after the exposure limit");
            Assert.IsTrue(world.Shadowed(p.Position, p.SurfaceNormal), "returned to a currently shadowed point");
            Assert.LessOrEqual(p.Position.z, 2f, "to a breadcrumb on the walked path");
        }
    }
}
