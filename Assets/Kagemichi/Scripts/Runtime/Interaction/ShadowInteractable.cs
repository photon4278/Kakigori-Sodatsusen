using System.Collections.Generic;
using Kagemichi.Player;
using UnityEngine;

namespace Kagemichi.Interaction
{
    /// <summary>Something the shadow can operate from within the shadows (it cannot push objects).</summary>
    public interface IShadowInteractable
    {
        string Prompt { get; }
        Vector3 InteractionPosition { get; }
        float InteractionRadius { get; }
        bool CanInteract(ShadowPlayerController player);
        void Interact(ShadowPlayerController player);
    }

    /// <summary>
    /// Base class for devices. Registers itself in a small static list so the interactor never searches
    /// the scene. Derive and implement <see cref="Interact"/> to add new device types (rotating panels,
    /// windmill brakes, shutters ...).
    /// </summary>
    public abstract class ShadowInteractable : MonoBehaviour, IShadowInteractable
    {
        static readonly List<ShadowInteractable> registry = new List<ShadowInteractable>();
        public static IReadOnlyList<ShadowInteractable> All => registry;

        [Tooltip("Where the player must stand (in shadow) to operate the device. Defaults to this transform.")]
        [SerializeField] Transform interactionAnchor;
        [SerializeField, Min(0.1f)] float interactionRadius = 1.8f;
        [SerializeField] string prompt = "조작하기";

        public virtual string Prompt => prompt;
        public Vector3 InteractionPosition => interactionAnchor != null ? interactionAnchor.position : transform.position;
        public float InteractionRadius => interactionRadius;

        protected virtual void OnEnable() => registry.Add(this);
        protected virtual void OnDisable() => registry.Remove(this);

        public virtual bool CanInteract(ShadowPlayerController player) => true;
        public abstract void Interact(ShadowPlayerController player);
    }
}
