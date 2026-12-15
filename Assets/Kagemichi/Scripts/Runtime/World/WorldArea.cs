using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.World
{
    /// <summary>
    /// A named region of the world (Tent Market, Sundial Plaza ...). Used by the HUD to show where the
    /// player is. Membership is a simple horizontal radius test; the closest containing area wins.
    /// </summary>
    public class WorldArea : MonoBehaviour
    {
        static readonly List<WorldArea> registry = new List<WorldArea>();

        [SerializeField] string displayName = "구역";
        [SerializeField, Min(1f)] float radius = 20f;

        public string DisplayName => displayName;
        public float Radius => radius;

        void OnEnable() { if (!registry.Contains(this)) registry.Add(this); }
        void OnDisable() => registry.Remove(this);

        /// <summary>The area containing the position (nearest centre wins), or null.</summary>
        public static WorldArea Find(Vector3 position)
        {
            WorldArea best = null;
            float bestSqr = float.MaxValue;
            foreach (var a in registry)
            {
                if (a == null) continue;
                Vector3 d = a.transform.position - position;
                d.y = 0f;
                float sqr = d.sqrMagnitude;
                if (sqr <= a.radius * a.radius && sqr < bestSqr)
                {
                    best = a;
                    bestSqr = sqr;
                }
            }
            return best;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => registry.Clear();

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.9f, 0.7f, 0.3f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
