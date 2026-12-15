using System;
using Kagemichi.Player;
using UnityEngine;

namespace Kagemichi.World
{
    /// <summary>Destination marker. Reached when the player's feet come within radius (on any surface).</summary>
    public class GoalZone : MonoBehaviour
    {
        [SerializeField] ShadowPlayerController player;
        [SerializeField] string displayName = "목적지 B";
        [SerializeField, Min(0.1f)] float radius = 1.3f;
        [Tooltip("Reaching this goal ends the journey (the HUD shows the ending panel).")]
        [SerializeField] bool isFinal;
        [Tooltip("Optional decorative marker that slowly spins.")]
        [SerializeField] Transform marker;
        [SerializeField] float markerSpinSpeed = 45f;

        public bool Reached { get; private set; }
        public string DisplayName => displayName;
        public bool IsFinal => isFinal;
        public event Action<GoalZone> OnReached;

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
        }

        void Update()
        {
            if (marker != null) marker.Rotate(Vector3.up, markerSpinSpeed * Time.deltaTime, Space.Self);
            if (player != null) Check(player.Position);
        }

        /// <summary>Tests a position against the goal (public for editor simulations).</summary>
        public bool Check(Vector3 position)
        {
            if (Reached) return true;
            if ((position - transform.position).sqrMagnitude > radius * radius) return false;
            Reached = true;
            OnReached?.Invoke(this);
            return true;
        }

        public void ResetGoal() => Reached = false;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
