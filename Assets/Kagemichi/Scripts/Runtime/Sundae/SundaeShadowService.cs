using Kagemichi.Core;
using Kagemichi.Movement;
using Kagemichi.Shadows;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// IShadowQuery for the moving sun: the original raycast test (attached shadow + occluder cast toward
    /// the sun) plus the rule "no direct sun (night) = everything is shade".
    /// </summary>
    public sealed class SundaeShadowQuery : IShadowQuery
    {
        readonly RaycastShadowQuery raycast;
        readonly System.Func<bool> hasSun;

        public SundaeShadowQuery(RaycastShadowQuery raycast, System.Func<bool> hasSun)
        {
            this.raycast = raycast;
            this.hasSun = hasSun;
        }

        public Vector3 DirectionToSun => raycast.DirectionToSun;
        public bool HasSun => hasSun();
        public int QueryCount => raycast.QueryCount;
        public void ResetCounter() => raycast.ResetCounter();

        public bool IsShadowed(Vector3 surfacePosition, Vector3 surfaceNormal)
        {
            if (!hasSun()) return true;
            return raycast.IsShadowed(surfacePosition, surfaceNormal);
        }
    }

    /// <summary>
    /// Scene owner of THE shadow rule of 그늘 한 스푼. Player, bots, bowl placement, forecasts, the nav
    /// graph and the debug view all call into this object, so the same position at the same time always
    /// gets the same answer. The light direction comes from <see cref="SundaeClock"/> (the same vector that
    /// rotates the rendered sun in <see cref="SundaeSun"/>).
    ///
    /// Characters, bowls, previews and pickups have no colliders on the caster layers, so they can never
    /// shade themselves. Structures (including a deployed awning) have colliders and renderers, so they
    /// block light for both rendering and rules.
    /// </summary>
    [DefaultExecutionOrder(-120)]
    [DisallowMultipleComponent]
    public class SundaeShadowService : MonoBehaviour
    {
        [SerializeField] SundaeClock clock;
        [SerializeField] ShadowSettings shadowSettings = new ShadowSettings();
        [SerializeField] SurfaceWalkerSettings walkerSettings = new SurfaceWalkerSettings();

        [Header("Map")]
        [Tooltip("Placement / navigation bounds of the map.")]
        public Bounds mapBounds = new Bounds(new Vector3(0f, 10f, 0f), new Vector3(76f, 26f, 76f));
        [Tooltip("내비 그래프의 그늘(안전 구역) 캐시를 보수적으로 판정할 때 중심 주변으로 함께 검사하는 거리(m).")]
        [Range(0f, 0.6f)] public float areaMargin = 0.35f;

        RaycastShadowQuery liveRaycast;
        RaycastShadowQuery forecastRaycast;
        Vector3 forecastDirection = Vector3.up;

        public static SundaeShadowService Instance { get; private set; }

        public SundaeShadowQuery Query { get; private set; }
        public SurfaceWalker Walker { get; private set; }
        public ShadowSettings ShadowSettings => shadowSettings;
        public SurfaceWalkerSettings WalkerSettings => walkerSettings;
        public SundaeClock Clock => clock;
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

        /// <summary>(Re)creates the queries and walker. Safe in edit mode (tests / tools).</summary>
        public void Build(SundaeClock clockOverride = null)
        {
            if (clockOverride != null) clock = clockOverride;
            if (clock == null) clock = FindAnyObjectByType<SundaeClock>();
            liveRaycast = new RaycastShadowQuery(shadowSettings, () => clock != null ? clock.DirectionToSun : Vector3.up);
            Query = new SundaeShadowQuery(liveRaycast, () => clock == null || clock.HasDirectSun);
            Walker = new SurfaceWalker(walkerSettings, Query, shadowSettings);
            forecastRaycast = new RaycastShadowQuery(shadowSettings, () => forecastDirection);
            Instance = this;
        }

        void LateUpdate() => Query?.ResetCounter();

        // ------------------------------------------------------------------ common judgement

        /// <summary>Shade test now.</summary>
        public bool IsShadowed(Vector3 position, Vector3 normal) => Query.IsShadowed(position, normal);

        public bool IsShadowed(in SurfacePoint p) => Query.IsShadowed(p.position, p.normal);

        /// <summary>
        /// Conservative shade of a small patch (for the nav graph's cached safe area): the point and four points
        /// <see cref="areaMargin"/> around it on the surface must all be in shade, so a 1 m graph cell is never
        /// called "shade" when a foot beside its centre would stand in the sun. Same rule as <see cref="IsShadowed(Vector3, Vector3)"/>.
        /// </summary>
        public bool IsAreaShadowed(Vector3 position, Vector3 normal)
        {
            if (!Query.IsShadowed(position, normal)) return false;
            if (clock != null && !clock.HasDirectSun) return true;
            Vector3 t1 = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized * areaMargin;
            Vector3 t2 = Vector3.Cross(normal, t1);
            return Query.IsShadowed(position + t1, normal) && Query.IsShadowed(position - t1, normal)
                && Query.IsShadowed(position + t2, normal) && Query.IsShadowed(position - t2, normal);
        }

        /// <summary>
        /// Shade test at another time of day (forecast). Only this one point is tested with that sun; the
        /// clock, the real light, the nav graph and the bots are not touched.
        /// </summary>
        public bool IsShadowedAt(Vector3 position, Vector3 normal, float minuteOfDay)
        {
            if (!SunMath.HasDirectSun(minuteOfDay)) return true;
            forecastDirection = SunMath.DirectionToSun(minuteOfDay, SundaeTuning.Active);
            return forecastRaycast.IsShadowed(position, normal);
        }

        /// <summary>
        /// True if a free point in the air (e.g. the tip of a hand mirror) receives direct sun right now:
        /// nothing blocks the straight line from it toward the sun.
        /// </summary>
        public bool IsFreePointLit(Vector3 point)
        {
            if (clock != null && !clock.HasDirectSun) return false;
            Vector3 toSun = Query.DirectionToSun;
            return !Physics.Raycast(point, toSun, shadowSettings.maxCastDistance, shadowSettings.casterMask,
                QueryTriggerInteraction.Ignore);
        }

        public bool InsideMap(Vector3 p) => mapBounds.Contains(p);
    }
}
