using System;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Pure sun math. Convention: +X = east, +Z = north. Azimuth is measured clockwise from north
    /// (90 = east, 180 = south, 270 = west) and grows 0.25 degree per game minute all day and night, so the
    /// light never jumps across midnight or a day change. Elevation follows a sine: 0 at 06:00 and 18:00,
    /// max at 12:00, negative at night.
    /// </summary>
    public static class SunMath
    {
        public const float SunriseMinute = 6 * 60;
        public const float SunsetMinute = 18 * 60;

        public static float MinuteOfDay(double totalMinutes)
        {
            double m = totalMinutes % 1440.0;
            if (m < 0) m += 1440.0;
            return (float)m;
        }

        public static bool HasDirectSun(float minuteOfDay) => minuteOfDay >= SunriseMinute && minuteOfDay < SunsetMinute;

        /// <summary>Degrees clockwise from north. Continuous modulo 360.</summary>
        public static float Azimuth(float minuteOfDay) => Mathf.Repeat(90f + (minuteOfDay - SunriseMinute) * 0.25f, 360f);

        /// <summary>Raw (unclamped) elevation in degrees; negative below the horizon.</summary>
        public static float RawElevation(float minuteOfDay, float maxElevation)
        {
            return maxElevation * Mathf.Sin(Mathf.PI * (minuteOfDay - SunriseMinute) / 720f);
        }

        /// <summary>Elevation used for light and shadows. Clamped to a minimum during the day.</summary>
        public static float Elevation(float minuteOfDay, SundaeTuning t)
        {
            float raw = RawElevation(minuteOfDay, t.maxSunElevation);
            return HasDirectSun(minuteOfDay) ? Mathf.Max(raw, t.minDaySunElevation) : raw;
        }

        /// <summary>Unit vector from the world toward the sun.</summary>
        public static Vector3 DirectionToSun(float minuteOfDay, SundaeTuning t)
        {
            float az = Azimuth(minuteOfDay) * Mathf.Deg2Rad;
            float el = Elevation(minuteOfDay, t) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el)).normalized;
        }

        /// <summary>Game-minutes per real second at the given time of day.</summary>
        public static float Rate(float minuteOfDay, SundaeTuning t)
        {
            return HasDirectSun(minuteOfDay) ? t.dayMinutesPerSecond : 720f / t.nightRealSeconds;
        }

        /// <summary>
        /// Advances total game minutes by a real duration, honouring the day / night rates (and splitting at
        /// 06:00 / 18:00 boundaries, so a long frame never overshoots with the wrong rate).
        /// </summary>
        public static double Advance(double totalMinutes, float realSeconds, SundaeTuning t)
        {
            double total = totalMinutes;
            double left = realSeconds;
            int guard = 0;
            while (left > 1e-9 && guard++ < 16)
            {
                float m = MinuteOfDay(total);
                bool day = HasDirectSun(m);
                double rate = day ? t.dayMinutesPerSecond : 720.0 / t.nightRealSeconds;
                double toBoundary;
                if (day) toBoundary = SunsetMinute - m;
                else toBoundary = m >= SunsetMinute ? 1440.0 - m + SunriseMinute : SunriseMinute - m;
                if (toBoundary <= 1e-7) toBoundary = 1e-6;
                double secondsToBoundary = toBoundary / rate;
                if (secondsToBoundary >= left)
                {
                    total += left * rate;
                    left = 0;
                }
                else
                {
                    total += toBoundary;
                    left -= secondsToBoundary;
                }
            }
            return total;
        }

        public static string Clock(float minuteOfDay)
        {
            int m = Mathf.FloorToInt(minuteOfDay + 0.0001f) % 1440;
            return $"{m / 60:00}:{m % 60:00}";
        }

        static readonly string[] Compass8 = { "북", "북동", "동", "남동", "남", "남서", "서", "북서" };
        static readonly string[] Compass8Ja = { "北", "北東", "東", "南東", "南", "南西", "西", "北西" };

        /// <summary>Korean 8-way compass name for an azimuth in degrees (clockwise from north).</summary>
        public static string CompassName(float azimuthDegrees)
        {
            int i = Mathf.RoundToInt(Mathf.Repeat(azimuthDegrees, 360f) / 45f) % 8;
            return Loc.Ja ? Compass8Ja[i] : Compass8[i];
        }

        /// <summary>Azimuth (degrees clockwise from north) of a horizontal direction.</summary>
        public static float AzimuthOf(Vector3 direction) => Mathf.Repeat(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 360f);
    }

    /// <summary>
    /// The one owner of game time. Holds the start time of the match and the current total game minutes;
    /// time only advances through <see cref="Tick"/>, which the match calls during the chase phase (never
    /// while hiding bowls, paused or on the result screen). Frame-rate independent: it integrates real
    /// seconds, so a day has the same length at any FPS.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-160)]
    public class SundaeClock : MonoBehaviour
    {
        [SerializeField] int startMinuteOfDay = 9 * 60;
        [SerializeField] double totalMinutes = 9 * 60;

        [Header("개발용")]
        [Tooltip("개발용: 시간 고정.")]
        public bool devFrozen;
        [Tooltip("개발용: 빠른 진행 배율.")]
        [Min(0f)] public float devSpeed = 1f;

        /// <summary>Raised after time changes (tick, set, reset).</summary>
        public event Action Changed;

        public int StartMinuteOfDay => startMinuteOfDay;
        public double TotalMinutes => totalMinutes;
        public float MinuteOfDay => SunMath.MinuteOfDay(totalMinutes);
        public int Day => (int)Math.Floor(totalMinutes / 1440.0);
        public bool HasDirectSun => SunMath.HasDirectSun(MinuteOfDay);
        public bool IsNight => !HasDirectSun;
        public string ClockText => SunMath.Clock(MinuteOfDay);
        public Vector3 DirectionToSun => SunMath.DirectionToSun(MinuteOfDay, SundaeTuning.Active);
        public float Azimuth => SunMath.Azimuth(MinuteOfDay);
        public float Elevation => SunMath.Elevation(MinuteOfDay, SundaeTuning.Active);

        /// <summary>Starts a match clock at the given minute of day (day 0).</summary>
        public void ResetTo(int minuteOfDay)
        {
            startMinuteOfDay = Mathf.Clamp(minuteOfDay, 0, 1439);
            totalMinutes = startMinuteOfDay;
            Changed?.Invoke();
        }

        /// <summary>Developer: jump to a time of day (keeps the day count).</summary>
        public void DevSetMinuteOfDay(float minuteOfDay)
        {
            double day = Math.Floor(totalMinutes / 1440.0);
            totalMinutes = day * 1440.0 + Mathf.Repeat(minuteOfDay, 1440f);
            Changed?.Invoke();
        }

        /// <summary>
        /// 회중시계: turns the clock by game minutes (negative = back). The sun, the light and every shade test
        /// follow because they all read this one clock. Never goes before minute 0 of day 0.
        /// </summary>
        public void Shift(double gameMinutes)
        {
            totalMinutes = Math.Max(0.0, totalMinutes + gameMinutes);
            Changed?.Invoke();
        }

        /// <summary>Advance by real seconds. Called only by the match while the chase runs.</summary>
        public void Tick(float realSeconds)
        {
            if (realSeconds <= 0f || devFrozen) return;
            totalMinutes = SunMath.Advance(totalMinutes, realSeconds * Mathf.Max(0f, devSpeed), SundaeTuning.Active);
            Changed?.Invoke();
        }

        /// <summary>Minute of day after <paramref name="realSeconds"/> of running time from now (no side effects).</summary>
        public float ForecastMinuteOfDay(float realSeconds)
        {
            return SunMath.MinuteOfDay(SunMath.Advance(totalMinutes, realSeconds, SundaeTuning.Active));
        }

        /// <summary>Minute of day reached <paramref name="realSeconds"/> after a given start (no side effects).</summary>
        public static float ForecastFrom(double startTotalMinutes, float realSeconds)
        {
            return SunMath.MinuteOfDay(SunMath.Advance(startTotalMinutes, realSeconds, SundaeTuning.Active));
        }

        /// <summary>Game minutes until the next sunrise (only meaningful at night).</summary>
        public float MinutesToSunrise
        {
            get
            {
                float m = MinuteOfDay;
                if (HasDirectSun) return 0f;
                return m >= SunMath.SunsetMinute ? 1440f - m + SunMath.SunriseMinute : SunMath.SunriseMinute - m;
            }
        }
    }
}
