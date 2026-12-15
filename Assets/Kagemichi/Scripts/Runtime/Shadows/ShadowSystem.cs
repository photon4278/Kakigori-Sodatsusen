using Kagemichi.Movement;
using Kagemichi.World;
using UnityEngine;

namespace Kagemichi.Shadows
{
    /// <summary>
    /// Scene-level owner of the gameplay shadow test and the surface walker.
    /// Every system that needs "is this in shadow?" asks this component, so the shadow test has exactly
    /// one configuration and one light direction (the SunController's).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class ShadowSystem : MonoBehaviour
    {
        [Tooltip("Sun that defines the light direction. The same vector rotates the Directional Light.")]
        [SerializeField] SunController sun;

        [SerializeField] ShadowSettings shadowSettings = new ShadowSettings();
        [SerializeField] SurfaceWalkerSettings walkerSettings = new SurfaceWalkerSettings();

        RaycastShadowQuery raycastQuery;

        public static ShadowSystem Instance { get; private set; }

        public IShadowQuery Query { get; private set; }
        public SurfaceWalker Walker { get; private set; }
        public SunController Sun => sun;
        public ShadowSettings ShadowSettings => shadowSettings;
        public SurfaceWalkerSettings WalkerSettings => walkerSettings;

        /// <summary>Number of shadow queries issued during the previous frame (debug HUD).</summary>
        public int QueriesLastFrame { get; private set; }

        public bool IsBuilt => Query != null;

        void Awake()
        {
            Instance = this;
            Build();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>(Re)creates the query and walker. Safe to call from edit-mode tools.</summary>
        public void Build()
        {
            if (sun == null) sun = FindAnyObjectByType<SunController>();
            raycastQuery = new RaycastShadowQuery(shadowSettings, GetDirectionToSun);
            Query = raycastQuery;
            Walker = new SurfaceWalker(walkerSettings, Query, shadowSettings);
        }

        Vector3 GetDirectionToSun() => sun != null ? sun.DirectionToSun : Vector3.up;

        void LateUpdate()
        {
            if (raycastQuery == null) return;
            QueriesLastFrame = raycastQuery.QueryCount;
            raycastQuery.ResetCounter();
        }
    }
}
