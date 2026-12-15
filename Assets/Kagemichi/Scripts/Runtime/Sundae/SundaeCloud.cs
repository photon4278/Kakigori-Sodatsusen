using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// A cloud let out of a 먹구름 병: a flat disc with a real (convex mesh) collider hanging in the sky. It is
    /// an ordinary structure for the shade rule, so the shadow it casts — exactly the shadow you see — is
    /// shade for the player and the bots alike. Placed up-sun of the aimed point so its shadow lands there.
    /// Shrinks away during its last second.
    /// </summary>
    public class SundaeCloud : MonoBehaviour
    {
        float lifetime, age;
        Transform disc;
        Vector3 discScale;
        Vector3 drift;

        public float Remaining => Mathf.Max(0f, lifetime - age);
        public bool Expired => age >= lifetime;
        /// <summary>Where its shadow was aimed (for refreshing the shade cache).</summary>
        public Vector3 ShadowTarget { get; private set; }

        /// <summary>Centre of the cloud so that its shadow falls on <paramref name="target"/>.</summary>
        public static bool ComputeCenter(Vector3 target, Vector3 toSun, float height, out Vector3 center)
        {
            center = target + Vector3.up * height;
            if (toSun.y < 0.07f) return false;
            float along = Mathf.Min(height / toSun.y, height * 3.5f);
            center = target + toSun * along;
            return true;
        }

        public static SundaeCloud Deploy(Vector3 center, Vector3 shadowTarget, float radius, float seconds, Transform parent)
        {
            var root = new GameObject("RainCloud");
            root.transform.SetParent(parent, false);
            root.transform.position = center;
            var c = root.AddComponent<SundaeCloud>();
            c.lifetime = seconds;
            c.ShadowTarget = shadowTarget;

            var cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "CloudBody";
            Object.DestroyImmediate(cyl.GetComponent<Collider>());
            cyl.transform.SetParent(root.transform, false);
            c.discScale = new Vector3(radius * 2f, 0.35f, radius * 2f);
            cyl.transform.localScale = c.discScale;
            cyl.GetComponent<Renderer>().sharedMaterial = SundaePalette.Get(null, "rain_cloud", new Color(0.55f, 0.58f, 0.72f));
            var mc = cyl.AddComponent<MeshCollider>();
            mc.sharedMesh = cyl.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
            c.disc = cyl.transform;

            // Puffs on top (decor: no collider, no shadow — the disc casts the shadow).
            Material puff = SundaePalette.Get(null, "rain_cloud_puff", new Color(0.72f, 0.74f, 0.86f));
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2f / 7f;
                float r = radius * (i % 2 == 0 ? 0.55f : 0.3f);
                float s = radius * (0.55f + 0.12f * (i % 3));
                SundaeArt.Part(PrimitiveType.Sphere, "Puff", cyl.transform, new Vector3(Mathf.Cos(a) * r / (radius * 2f), 0.9f, Mathf.Sin(a) * r / (radius * 2f)),
                    new Vector3(s / (radius * 2f), s / 0.35f * 0.5f, s / (radius * 2f)), puff);
            }
            c.drift = new Vector3(0.15f, 0f, 0.08f);
            Physics.SyncTransforms();
            SundaeAudio.PlayAt(Sfx.Thunder, shadowTarget, 0.6f);
            if (SundaeFx.Instance != null) SundaeFx.Instance.Burst(center, new Color(0.75f, 0.78f, 0.9f), 40, radius * 1.5f, 0.3f, 0.8f);
            return c;
        }

        /// <summary>Game-time tick; returns true when it just expired.</summary>
        public bool Tick(float dt)
        {
            if (Expired) return false;
            age += dt;
            transform.position += drift * dt; // a lazy drift: the shadow creeps, as clouds do
            float left = lifetime - age;
            if (disc != null && left < 1f)
            {
                float k = Mathf.Clamp01(left);
                disc.localScale = new Vector3(discScale.x * Mathf.Max(0.05f, k), discScale.y, discScale.z * Mathf.Max(0.05f, k));
            }
            return Expired;
        }
    }
}
