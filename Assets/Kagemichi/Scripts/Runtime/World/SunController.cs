using UnityEngine;

namespace Kagemichi.World
{
    public enum DayPeriod { Morning, Noon, Afternoon, Dusk }

    /// <summary>
    /// Drives the sun across a stylised, endless day (no night: the sun circles the sky and never sets).
    ///
    /// The analytic sun direction computed here is the ONE light direction of the game: it rotates the
    /// Directional Light (rendered shadows) and is read by ShadowSystem (gameplay shadows), so both always
    /// agree.
    ///
    /// Path: azimuth turns a full 360 degrees per day, elevation swings between min (at t = 0 / 1, dusk to
    /// morning) and max (t = 0.5, noon). Both are continuous across the wrap, so shadows never jump.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public class SunController : MonoBehaviour
    {
        [SerializeField] Light sunLight;

        [Header("Time")]
        [Tooltip("0..1 position in the day cycle.")]
        [SerializeField, Range(0f, 1f)] float timeOfDay = 0.4f;
        [Tooltip("Real seconds per in-game day.")]
        [SerializeField, Min(10f)] float dayLengthSeconds = 720f;
        [SerializeField] bool timeFlows = true;
        [Tooltip("Time multiplier while fast-forwarding (resting in a safe shadow).")]
        [SerializeField, Min(1f)] float fastForwardMultiplier = 24f;
        [Tooltip("Speed of the developer [ / ] time scrub, in day fractions per second.")]
        [SerializeField, Min(0f)] float scrubSpeed = 0.05f;

        [Header("Sun path")]
        [Tooltip("Azimuth (degrees, clockwise from +Z) at t = 0.")]
        [SerializeField] float azimuthOffset = 59f;
        [SerializeField, Range(1f, 89f)] float minElevation = 15f;
        [SerializeField, Range(1f, 89f)] float maxElevation = 55f;

        [Header("Periods (start of each, in day fraction)")]
        [SerializeField, Range(0f, 1f)] float noonStart = 0.35f;
        [SerializeField, Range(0f, 1f)] float afternoonStart = 0.62f;
        [SerializeField, Range(0f, 1f)] float duskStart = 0.85f;

        [Header("Light look")]
        [SerializeField] Color lowSunColor = new Color(1f, 0.78f, 0.58f);
        [SerializeField] Color highSunColor = new Color(1f, 0.97f, 0.92f);
        [SerializeField, Min(0f)] float lowSunIntensity = 0.85f;
        [SerializeField, Min(0f)] float highSunIntensity = 1.15f;

        public Vector3 DirectionToSun { get; private set; } = Vector3.up;

        public float TimeOfDay
        {
            get => timeOfDay;
            set { timeOfDay = Mathf.Repeat(value, 1f); Apply(); }
        }

        public bool TimeFlows { get => timeFlows; set => timeFlows = value; }
        public bool FastForward { get; set; }
        public float DayLengthSeconds => dayLengthSeconds;
        public Light SunLight => sunLight;

        public DayPeriod Period
        {
            get
            {
                if (timeOfDay >= duskStart) return DayPeriod.Dusk;
                if (timeOfDay >= afternoonStart) return DayPeriod.Afternoon;
                if (timeOfDay >= noonStart) return DayPeriod.Noon;
                return DayPeriod.Morning;
            }
        }

        /// <summary>Elevation of the sun (degrees) at the current time.</summary>
        public float CurrentElevation => ElevationAt(timeOfDay);

        public float ElevationAt(float t)
        {
            float k = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t); // 0 at t=0/1, 1 at noon
            return Mathf.Lerp(minElevation, maxElevation, k);
        }

        /// <summary>Direction toward the sun at day fraction t.</summary>
        public Vector3 DirectionAt(float t)
        {
            float az = (azimuthOffset + t * 360f) * Mathf.Deg2Rad;
            float el = ElevationAt(t) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el)).normalized;
        }

        void Awake() => Apply();
        void OnValidate() => Apply();

        void Update()
        {
            if (timeFlows)
            {
                float mult = FastForward ? fastForwardMultiplier : 1f;
                timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime * mult / dayLengthSeconds, 1f);
            }
            Apply();
        }

        /// <summary>Developer scrub: direction -1, 0 or +1.</summary>
        public void Scrub(int direction, float deltaTime)
        {
            if (direction == 0) return;
            TimeOfDay = timeOfDay + direction * scrubSpeed * deltaTime;
        }

        /// <summary>Recomputes the sun direction and orients the light. Call after changing time from code.</summary>
        public void Apply()
        {
            DirectionToSun = DirectionAt(timeOfDay);
            if (sunLight == null) return;

            sunLight.transform.rotation = Quaternion.LookRotation(-DirectionToSun, Vector3.up);
            float k = Mathf.InverseLerp(minElevation, maxElevation, CurrentElevation);
            sunLight.color = Color.Lerp(lowSunColor, highSunColor, k);
            sunLight.intensity = Mathf.Lerp(lowSunIntensity, highSunIntensity, k);
        }

        /// <summary>"Clock" text for the HUD: the day is mapped onto 06:00 - 18:00.</summary>
        public string ClockText
        {
            get
            {
                // Whole minutes first, so float rounding can never produce "11:-01".
                int minutes = Mathf.FloorToInt(timeOfDay * 12f * 60f + 0.001f) % (12 * 60);
                return $"{6 + minutes / 60:00}:{minutes % 60:00}";
            }
        }
    }
}
