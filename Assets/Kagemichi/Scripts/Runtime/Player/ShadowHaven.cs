using System.Collections.Generic;
using Kagemichi.Core;
using UnityEngine;

namespace Kagemichi.Player
{
    /// <summary>
    /// A designer-placed recovery point, usually somewhere that is shaded at every hour (under a bridge,
    /// on a ceiling). Havens are checkpoints: one only becomes usable after the player has reached it
    /// through the shadows. It is used only when every breadcrumb on the player's trail has turned lit
    /// (for example when the sun sweeps across the whole path), so it can never be used as a shortcut
    /// to a place the player hasn't already reached.
    ///
    /// Placement: the transform's position lies on the surface and its up axis is the surface normal.
    /// </summary>
    public class ShadowHaven : MonoBehaviour
    {
        static readonly List<ShadowHaven> registry = new List<ShadowHaven>();
        public static IReadOnlyList<ShadowHaven> All => registry;

        [Tooltip("The player activates the haven by coming this close while in shadow.")]
        [SerializeField, Min(0.1f)] float activationRadius = 1.5f;

        public bool Activated { get; private set; }
        /// <summary>Order of activation (larger = more recent).</summary>
        public int ActivationOrder { get; private set; }
        public float ActivationRadius => activationRadius;
        public SurfacePoint Point => new SurfacePoint(transform.position, transform.up);

        static int activationCounter;

        void OnEnable() => Register();
        void OnDisable() => Unregister();

        public void Unregister() => registry.Remove(this);

        /// <summary>Adds the haven to the registry (called from OnEnable; tests call it directly in edit mode).</summary>
        public void Register()
        {
            if (!registry.Contains(this)) registry.Add(this);
        }

        public void Activate()
        {
            if (Activated) return;
            Activated = true;
            ActivationOrder = ++activationCounter;
        }

        public void ResetActivation() => Activated = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            registry.Clear();
            activationCounter = 0;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Activated ? new Color(0.3f, 0.9f, 1f) : new Color(0.3f, 0.5f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, activationRadius);
            Gizmos.DrawRay(transform.position, transform.up * 0.8f);
        }
    }
}
