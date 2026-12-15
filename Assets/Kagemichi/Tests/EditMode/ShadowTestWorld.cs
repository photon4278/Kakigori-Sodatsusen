using System;
using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Movement;
using Kagemichi.Player;
using Kagemichi.Shadows;
using UnityEngine;

namespace Kagemichi.Tests
{
    /// <summary>
    /// Minimal disposable physics world for tests: a ground slab, boxes and a controllable sun direction.
    /// </summary>
    public sealed class ShadowTestWorld : IDisposable
    {
        readonly List<GameObject> objects = new List<GameObject>();

        public Vector3 DirectionToSun = new Vector3(0f, 1f, -1f).normalized; // sun in the south, 45 deg
        public readonly ShadowSettings ShadowSettings = new ShadowSettings();
        public readonly SurfaceWalkerSettings WalkerSettings = new SurfaceWalkerSettings();
        public readonly RaycastShadowQuery Query;
        public readonly SurfaceWalker Walker;

        public ShadowTestWorld(bool ground = true)
        {
            Query = new RaycastShadowQuery(ShadowSettings, () => DirectionToSun);
            Walker = new SurfaceWalker(WalkerSettings, Query, ShadowSettings);
            if (ground) Box("Ground", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
        }

        public GameObject Box(string name, Vector3 center, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Test_" + name;
            go.transform.position = center;
            go.transform.localScale = size;
            objects.Add(go);
            Physics.SyncTransforms();
            return go;
        }

        /// <summary>Box given by min / max corners (easier to reason about shadow edges).</summary>
        public GameObject BoxMinMax(string name, Vector3 min, Vector3 max) => Box(name, (min + max) * 0.5f, max - min);

        public ShadowPlayerController CreatePlayer(Vector3 position, Vector3 facing) => CreatePlayer(position, facing, Vector3.up);

        /// <summary>Creates a player that snaps to the surface below it along -up (use up = down for a ceiling).</summary>
        public ShadowPlayerController CreatePlayer(Vector3 position, Vector3 facing, Vector3 up)
        {
            var go = new GameObject("Test_Player");
            objects.Add(go);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing, up));
            var p = go.AddComponent<ShadowPlayerController>();
            p.Initialize(Query, Walker);
            if (!p.SnapToSurface()) throw new InvalidOperationException("no surface under test player");
            return p;
        }

        readonly List<ShadowHaven> havens = new List<ShadowHaven>();

        /// <summary>Creates a registered haven lying on a surface at position with the given normal.</summary>
        public ShadowHaven Haven(Vector3 position, Vector3 up)
        {
            var go = new GameObject("Test_Haven");
            objects.Add(go);
            go.transform.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up, up));
            var h = go.AddComponent<ShadowHaven>();
            h.Register();
            havens.Add(h);
            return h;
        }

        public bool Connected(Vector3 a, Vector3 b, float cell = 0.25f)
            => ShadowRegionMapper.AreConnected(Walker, new SurfacePoint(a, Vector3.up), new SurfacePoint(b, Vector3.up), cell, 20000);

        public bool Shadowed(Vector3 p, Vector3 n) => Query.IsShadowed(p, n);

        /// <summary>
        /// Holds an input direction for some seconds, carrying it across surface changes the way the camera
        /// mapping does (so "forward into the wall" becomes "up the wall"). Returns the visited normals.
        /// </summary>
        public static List<Vector3> Hold(ShadowPlayerController p, Vector3 worldDirection, float seconds, float dt = 1f / 60f)
        {
            var normals = new List<Vector3>();
            Vector3 intent = worldDirection.normalized;
            Vector3 lastNormal = p.SurfaceNormal;
            for (float t = 0f; t < seconds; t += dt)
            {
                intent = SurfaceMath.TransportDirection(intent, lastNormal, p.SurfaceNormal);
                lastNormal = p.SurfaceNormal;
                p.Tick(dt, intent, false);
                normals.Add(p.SurfaceNormal);
            }
            return normals;
        }

        public void Dispose()
        {
            foreach (var h in havens) if (h != null) h.Unregister();
            havens.Clear();
            foreach (var go in objects) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            objects.Clear();
            Physics.SyncTransforms();
        }
    }
}
