using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Player;
using Kagemichi.Shadows;
using UnityEngine;

namespace Kagemichi.Visualization
{
    /// <summary>
    /// "Shadow sense" (Tab). Highlights the connected shadow region the player is standing in - on floors,
    /// walls and ceilings alike - so the player can see how far their current shadow reaches.
    ///
    /// It deliberately shows only the region, never a route or the destination: finding the way is
    /// still the player's job. The fill is refreshed periodically because shadows move.
    /// </summary>
    public class ShadowSenseView : MonoBehaviour
    {
        [SerializeField] ShadowPlayerController player;
        [SerializeField] ShadowSystem shadowSystem;
        [SerializeField] PlayerInputReader input;
        [SerializeField] Material markerMaterial;

        [Header("Fill")]
        [SerializeField, Min(0.1f)] float cellSize = 0.5f;
        [SerializeField, Min(16)] int maxNodes = 2500;
        [Tooltip("Nodes expanded per frame (each costs ~8 walker steps).")]
        [SerializeField, Min(1)] int expansionsPerFrame = 50;
        [SerializeField, Min(0.1f)] float refreshInterval = 0.8f;

        [Header("Look")]
        [SerializeField, Min(0.01f)] float markerSize = 0.16f;
        [Tooltip("Breathing pulse of the markers (cycles per second) and its depth.")]
        [SerializeField, Min(0f)] float pulseSpeed = 0.8f;
        [SerializeField, Range(0f, 1f)] float pulseDepth = 0.35f;
        [Tooltip("Seconds for the markers to fade in when the sense is switched on.")]
        [SerializeField, Min(0.01f)] float fadeInSeconds = 0.4f;

        MaterialPropertyBlock pulseProps;
        float activeTime;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        ShadowRegionMapper mapper;
        readonly InstancedMarkers markers = new InstancedMarkers();
        float refreshTimer;
        bool filling;

        public bool Active { get; private set; }
        public int RegionNodeCount => markers.Count;
        public bool RegionTruncated { get; private set; }

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
            if (shadowSystem == null) shadowSystem = FindAnyObjectByType<ShadowSystem>();
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
        }

        void Update()
        {
            if (!GamePause.IsPaused && input != null && input.SensePressed) SetActive(!Active);
            if (!Active || player == null || shadowSystem == null || !shadowSystem.IsBuilt) return;

            mapper ??= new ShadowRegionMapper(shadowSystem.Walker);
            mapper.CellSize = cellSize;
            mapper.MaxNodes = maxNodes;

            refreshTimer -= Time.unscaledDeltaTime;
            if (!filling && refreshTimer <= 0f)
            {
                mapper.Begin(player.Current);
                filling = true;
            }

            if (filling && mapper.Step(expansionsPerFrame))
            {
                // Swap in the finished region in one go (no half-drawn flicker).
                markers.Clear();
                var nodes = mapper.Nodes;
                for (int i = 0; i < nodes.Count; i++) markers.Add(nodes[i].position, nodes[i].normal, markerSize);
                RegionTruncated = mapper.HitNodeLimit;
                filling = false;
                refreshTimer = refreshInterval;
            }

            // Gentle breathing + fade-in, darkening toward the background rather than flashing.
            activeTime += Time.unscaledDeltaTime;
            if (markerMaterial != null)
            {
                pulseProps ??= new MaterialPropertyBlock();
                Color baseColor = markerMaterial.GetColor(BaseColorId);
                float pulse = 1f - pulseDepth * (0.5f + 0.5f * Mathf.Sin(activeTime * pulseSpeed * 2f * Mathf.PI));
                float fade = Mathf.Clamp01(activeTime / fadeInSeconds);
                pulseProps.SetColor(BaseColorId, baseColor * (pulse * fade));
            }
            markers.Draw(markerMaterial, pulseProps);
        }

        public void SetActive(bool value)
        {
            Active = value;
            filling = false;
            refreshTimer = 0f;
            activeTime = 0f;
            if (!value) markers.Clear();
        }
    }
}
