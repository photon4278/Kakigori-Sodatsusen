using UnityEngine;
using UnityEngine.Rendering;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Applies the clock to the scene's main directional light every frame: the SAME direction vector the
    /// gameplay shadow test uses (SundaeShadowService), so the rendered shadow and the safe area agree.
    /// At night the light is switched off (no direct sun = every surface is shade, for rendering and rules).
    /// </summary>
    [DefaultExecutionOrder(-140)]
    [DisallowMultipleComponent]
    public class SundaeSun : MonoBehaviour
    {
        [SerializeField] SundaeClock clock;
        [SerializeField] Light sunLight;
        [SerializeField] Camera[] skyCameras;

        [Header("Look")]
        [SerializeField] Color lowSunColor = new Color(1f, 0.74f, 0.52f);
        [SerializeField] Color highSunColor = new Color(1f, 0.96f, 0.88f);
        [SerializeField, Min(0f)] float lowIntensity = 1.2f;
        [SerializeField, Min(0f)] float highIntensity = 2.1f;
        [SerializeField] Color dayAmbient = new Color(0.47f, 0.42f, 0.58f);   // violet shade = readable shadow
        [SerializeField] Color nightAmbient = new Color(0.16f, 0.17f, 0.30f);
        [SerializeField] Color daySky = new Color(0.62f, 0.80f, 0.93f);
        [SerializeField] Color lowSky = new Color(0.98f, 0.72f, 0.52f);
        [SerializeField] Color nightSky = new Color(0.05f, 0.06f, 0.14f);

        public Light SunLight => sunLight;

        void Awake()
        {
            if (clock == null) clock = FindAnyObjectByType<SundaeClock>();
            Apply();
        }

        void LateUpdate() => Apply();

        /// <summary>Orients and tints the light for the clock's current time.</summary>
        public void Apply()
        {
            if (clock == null || sunLight == null) return;
            SundaeTuning t = SundaeTuning.Active;
            float m = clock.MinuteOfDay;
            Vector3 toSun = SunMath.DirectionToSun(m, t);
            sunLight.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);

            bool sun = SunMath.HasDirectSun(m);
            float el = SunMath.Elevation(m, t);
            float k = Mathf.InverseLerp(t.minDaySunElevation, t.maxSunElevation, el);
            sunLight.enabled = sun;
            sunLight.shadows = sun ? LightShadows.Soft : LightShadows.None;
            sunLight.color = Color.Lerp(lowSunColor, highSunColor, k);
            sunLight.intensity = Mathf.Lerp(lowIntensity, highIntensity, k);

            // Twilight blend (purely cosmetic) around sunrise / sunset.
            float raw = SunMath.RawElevation(m, t.maxSunElevation);
            float day01 = Mathf.Clamp01((raw + 6f) / 16f);
            RenderSettings.ambientLight = Color.Lerp(nightAmbient, dayAmbient, day01);
            Color sky = Color.Lerp(nightSky, Color.Lerp(lowSky, daySky, k), day01);
            if (skyCameras != null)
                foreach (Camera c in skyCameras)
                    if (c != null) c.backgroundColor = sky;
            if (RenderSettings.fog) RenderSettings.fogColor = sky;
        }
    }
}
