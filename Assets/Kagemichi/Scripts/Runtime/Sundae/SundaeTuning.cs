using System;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Every play-test number of 그늘 한 스푼 in one place. Lives on the SundaeMatch component (Inspector:
    /// Systems → SundaeMatch → Tuning). Other systems read it through <see cref="SundaeTuning.Active"/>.
    /// </summary>
    [Serializable]
    public class SundaeTuning
    {
        /// <summary>The tuning of the running match (or defaults when no match exists, e.g. in tests).</summary>
        public static SundaeTuning Active { get; set; } = new SundaeTuning();

        [Header("시간 · 태양")]
        [Tooltip("새 판 시작 시각 추첨 범위(분, 하루 0~1440). 07:00 이상 14:00 미만.")]
        public int startMinuteMin = 7 * 60;
        public int startMinuteMaxExclusive = 14 * 60;
        [Tooltip("낮에 현실 1초당 흐르는 게임 시간(분).")]
        [Min(0.01f)] public float dayMinutesPerSecond = 2f;
        [Tooltip("18:00 → 다음 날 06:00 밤이 지나가는 데 걸리는 현실 시간(초).")]
        [Min(1f)] public float nightRealSeconds = 20f;
        [Tooltip("태양 최고 고도(정오, 도).")]
        [Range(10f, 89f)] public float maxSunElevation = 65f;
        [Tooltip("낮 동안 태양 고도의 하한(도). 해가 지평선에 붙어 그림자가 무한히 길어지지 않게.")]
        [Range(0.5f, 20f)] public float minDaySunElevation = 4f;
        [Tooltip("일출 몇 분 전부터 예고할지(게임 분).")]
        [Min(0f)] public float sunriseWarningMinutes = 40f;

        [Header("그늘 예보")]
        [Tooltip("숨기기 중 예보: 추격 시작 후 몇 초 뒤의 그늘을 보여 줄지(현실 초).")]
        [Min(0f)] public float hideForecastSeconds = 30f;
        [Tooltip("추격 중 발밑 경고: 몇 초 뒤 햇볕이면 경고할지(현실 초).")]
        [Min(0f)] public float footWarningSeconds = 2f;

        [Header("이동")]
        [Min(0.1f)] public float playerWalkSpeed = 4.2f;
        [Min(0.1f)] public float playerSprintSpeed = 6.5f;
        [Min(0.1f)] public float botSpeed = 3.8f;
        [Tooltip("봇이 경로에 허용하는 햇볕 구간 길이(m). 지금 햇볕 + 도착할 때 햇볕이 될 곳(예보) 합계.")]
        [Min(0f)] public float botAllowedLitMeters = 0.4f;
        [Tooltip("25초 넘게 그늘이 끊겨 기다린 봇이 감수하는 햇볕 구간(m).")]
        [Min(0f)] public float botDesperateLitMeters = 2f;
        [Tooltip("발밑이 이 시간(실제 초) 안에 햇볕이 된다는 예보면 봇이 미리 움직인다.")]
        [Min(0f)] public float botSunLookahead = 2.5f;
        [Tooltip("봇이 도망칠 그늘은 이 시간(실제 초) 뒤에도 그늘이어야 한다(예보).")]
        [Min(0f)] public float botSafeShadeSeconds = 8f;
        [Tooltip("햇볕 속 이동 속도 배율.")]
        [Range(0.01f, 1f)] public float sunSpeedMultiplier = 0.15f;
        [Tooltip("그늘 경계에서 판정이 빠르게 뒤집힐 때 상태를 바꾸기 전 기다리는 시간(초).")]
        [Range(0f, 0.5f)] public float exposureDebounce = 0.12f;

        [Header("냉기 · 머리빙수")]
        [Min(1f)] public float playerMaxCold = 100f;
        [Min(0f)] public float sunDamagePerSecond = 25f;
        [Min(0f)] public float playerRegenPerSecond = 20f;
        [Min(0f)] public float playerRegenDelay = 1f;
        [Min(0f)] public float playerRespawnDelay = 3f;
        [Min(1f)] public float botMaxSundae = 100f;

        [Header("구름빙수 · 먹기")]
        [Range(1, 32)] public int spoonsPerBowl = 8;
        [Min(0.1f)] public float spoonInterval = 1.5f;
        [Tooltip("봇 손에서 그릇까지 숟가락이 닿는 거리(m).")]
        [Min(0.3f)] public float eatReach = 1.35f;
        [Range(1, 8)] public int bowlCount = 5;
        [Min(0.2f)] public float bowlMinSeparation = 0.9f;
        [Min(1f)] public float placementRange = 30f;

        [Header("봇 감각")]
        [Min(1f)] public float botViewRange = 14f;
        [Tooltip("햇볕에 드러나 반짝이는 그릇을 발견하는 거리.")]
        [Min(1f)] public float botSparkleViewRange = 30f;
        [Tooltip("숟가락 긁는 소리를 다른 봇이 듣는 거리.")]
        [Min(0f)] public float botHearingRange = 16f;
        [Tooltip("아무 그릇도 못 찾은 채 이 시간이 지나면 덜 살핀 구역으로 유도(초).")]
        [Min(5f)] public float searchNudgeSeconds = 40f;

        [Header("아이템")]
        [Range(1, 50)] public int mirrorDurability = 10;
        [Min(0f)] public float mirrorDamage = 40f;
        [Min(0.05f)] public float mirrorChargeSeconds = 0.5f;
        [Min(1f)] public float mirrorRange = 32f;
        [Tooltip("자동 조준 보정 각도(도).")]
        [Range(0f, 15f)] public float mirrorAimAssistDegrees = 4f;
        [Min(0f)] public float lighterDamage = 50f;
        [Min(0.1f)] public float lighterRadius = 2.5f;
        [Min(1f)] public float lighterThrowSpeed = 15f;
        [Min(0.5f)] public float awningSeconds = 8f;
        public Vector2 awningSize = new Vector2(3.2f, 2.6f);
        [Tooltip("던지는 라이터 한 번 주울 때 개수.")]
        [Range(1, 5)] public int lighterPerPickup = 1;
        [Tooltip("회중시계 한 번에 돌리는 게임 시간(분). 좌클릭 +, 우클릭 −.")]
        [Range(10f, 240f)] public float watchMinutes = 60f;
        [Tooltip("시곗바늘이 다 돌아가는 데 걸리는 실제 시간(초): 해와 그림자가 그동안 눈에 보이게 휙 돈다.")]
        [Range(0.2f, 6f)] public float watchWarpSeconds = 2f;
        [Min(0.5f)] public float parasolSeconds = 8f;
        [Min(1f)] public float icePackAmount = 60f;
        [Min(1f)] public float cloudSeconds = 10f;
        [Min(0.5f)] public float cloudRadius = 3.5f;
        [Tooltip("먹구름이 떠 있는 높이(조준 지점 기준, m).")]
        [Min(2f)] public float cloudHeight = 10f;
        [Min(2f)] public float cloudRange = 40f;
        [Tooltip("숟가락 종소리를 봇이 듣는 거리(m).")]
        [Min(1f)] public float bellRadius = 22f;
        [Tooltip("종소리를 들은 봇이 다른 목표를 미루는 시간(초).")]
        [Min(0.5f)] public float bellLureSeconds = 6f;
        [Tooltip("가방 칸 수.")]
        [Range(1, 6)] public int inventorySlots = 3;

        [Header("아이템 스폰 가중치 (클수록 자주)")]
        [Min(0f)] public float weightMirror = 3f;
        [Min(0f)] public float weightLighter = 3f;
        [Min(0f)] public float weightAwning = 2f;
        [Min(0f)] public float weightWatch = 1.2f;
        [Min(0f)] public float weightParasol = 2f;
        [Min(0f)] public float weightIcePack = 2.5f;
        [Min(0f)] public float weightCloudJar = 1.5f;
        [Min(0f)] public float weightBell = 2f;
        [Min(1f)] public float supplyRespawnSeconds = 20f;
        [Min(0.5f)] public float pickupRange = 2f;

        [Header("진행")]
        [Min(0f)] public float countdownSeconds = 3f;
    }
}
