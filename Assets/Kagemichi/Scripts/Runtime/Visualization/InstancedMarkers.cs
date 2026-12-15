using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kagemichi.Visualization
{
    /// <summary>
    /// Draws many small flat markers lying on surfaces with GPU instancing (no GameObjects).
    /// Used by the shadow sense mode and the debug sample grid.
    /// </summary>
    public sealed class InstancedMarkers
    {
        const int BatchSize = 1023;

        // Created lazily on first draw: owners hold this in a field initializer, where Unity forbids
        // creating engine objects (it throws "Internal_Create is not allowed ... from a MonoBehaviour constructor").
        Mesh mesh;
        readonly List<Matrix4x4> matrices = new List<Matrix4x4>();
        readonly Matrix4x4[] batch = new Matrix4x4[BatchSize];

        public int Count => matrices.Count;

        public void Clear() => matrices.Clear();

        /// <summary>Adds a square marker of side <paramref name="size"/> lying on a surface.</summary>
        public void Add(Vector3 position, Vector3 normal, float size, float lift = 0.02f)
        {
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, normal);
            matrices.Add(Matrix4x4.TRS(position + normal * lift, rot, new Vector3(size, 1f, size)));
        }

        public void Draw(Material material, MaterialPropertyBlock properties = null)
        {
            if (material == null || matrices.Count == 0) return;
            if (mesh == null) mesh = CreateQuad();
            var rp = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 10000f),
                matProps = properties,
            };
            for (int start = 0; start < matrices.Count; start += BatchSize)
            {
                int n = Mathf.Min(BatchSize, matrices.Count - start);
                matrices.CopyTo(start, batch, 0, n);
                Graphics.RenderMeshInstanced(rp, mesh, 0, batch, n);
            }
        }

        static Mesh CreateQuad()
        {
            var m = new Mesh { name = "KagemichiMarkerQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f),
            };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            m.RecalculateBounds();
            return m;
        }
    }
}
