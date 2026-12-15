using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// A deployed folding awning: a real collider + shadow-casting cloth panel sticking out of a wall for a
    /// few seconds. Because it is an ordinary structure, it shades the surfaces below for rendering AND for
    /// the common shade rule, so player and bots can both use the new shade (and walk on it).
    /// </summary>
    public class SundaeAwning : MonoBehaviour
    {
        float lifetime;
        float age;
        Transform panel;
        Vector3 panelScale;

        public float Remaining => Mathf.Max(0f, lifetime - age);
        public bool Expired => age >= lifetime;

        /// <summary>Computes the panel pose for a wall hit. Returns false if the surface is not wall-like.</summary>
        public static bool ComputePose(Vector3 hitPoint, Vector3 hitNormal, Vector2 size, out Vector3 center, out Quaternion rotation, out Vector3 scale)
        {
            Vector3 nh = Vector3.ProjectOnPlane(hitNormal, Vector3.up);
            center = default; rotation = Quaternion.identity; scale = Vector3.one;
            if (Mathf.Abs(hitNormal.y) > 0.6f || nh.sqrMagnitude < 0.05f) return false;
            nh.Normalize();
            rotation = Quaternion.LookRotation(nh, Vector3.up);
            scale = new Vector3(size.x, 0.1f, size.y);
            center = hitPoint + nh * (size.y * 0.5f - 0.03f); // slightly embedded: no seam at the wall
            return true;
        }

        public static SundaeAwning Deploy(Vector3 center, Quaternion rotation, Vector3 scale, float seconds, Transform parent)
        {
            var root = new GameObject("DeployedAwning");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(center, rotation);
            var a = root.AddComponent<SundaeAwning>();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Cloth";
            cube.transform.SetParent(root.transform, false);
            cube.transform.localScale = scale;
            cube.GetComponent<Renderer>().sharedMaterial = SundaeArt.AwningCloth;
            // Stripes (decor, no collider, no shadow: the cloth already casts the shadow).
            for (int i = -1; i <= 1; i++)
                SundaeArt.Part(PrimitiveType.Cube, "Stripe", root.transform, new Vector3(i * scale.x * 0.3f, 0.055f, 0f),
                    new Vector3(scale.x * 0.08f, 0.01f, scale.z * 0.98f), SundaeArt.CloudIce);
            a.panel = cube.transform;
            a.panelScale = scale;
            a.lifetime = seconds;
            Physics.SyncTransforms();
            SundaeAudio.PlayAt(Sfx.Whoosh, center);
            return a;
        }

        /// <summary>Game-time tick; returns true when it just expired.</summary>
        public bool Tick(float dt)
        {
            if (Expired) return false;
            age += dt;
            float left = lifetime - age;
            if (panel != null && left < 0.6f)
            {
                // Folds away during the last moment (the collider shrinks with it, the shade recedes).
                float k = Mathf.Clamp01(left / 0.6f);
                panel.localScale = new Vector3(panelScale.x, panelScale.y, Mathf.Max(0.02f, panelScale.z * k));
                panel.localPosition = new Vector3(0f, 0f, -panelScale.z * 0.5f * (1f - k));
            }
            return Expired;
        }
    }
}
