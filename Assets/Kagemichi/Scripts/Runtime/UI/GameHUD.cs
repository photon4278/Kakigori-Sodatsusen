using Kagemichi.Core;
using Kagemichi.Interaction;
using Kagemichi.Player;
using Kagemichi.Visualization;
using Kagemichi.World;
using UnityEngine;

namespace Kagemichi.UI
{
    /// <summary>Minimal IMGUI HUD: time of day, exposure warning, interaction prompt, sense mode, goal, controls.</summary>
    public class GameHUD : MonoBehaviour
    {
        [SerializeField] ShadowPlayerController player;
        [SerializeField] ShadowInteractor interactor;
        [SerializeField] SunController sun;
        [SerializeField] ShadowSenseView senseView;
        [SerializeField] TimeControls timeControls;
        [Tooltip("Seconds the 'reached' banner stays on screen.")]
        [SerializeField, Min(0.5f)] float goalBannerSeconds = 6f;

        GoalZone[] goals = System.Array.Empty<GoalZone>();
        GoalZone lastReached;
        [SerializeField, Min(0f)] float controlsHintSeconds = 25f;

        [Tooltip("Seconds the area name banner stays on screen when entering a new area.")]
        [SerializeField, Min(0.5f)] float areaBannerSeconds = 3.5f;

        GUIStyle label, center, small, banner, panel;
        float goalTime = -1f;

        // Area banner.
        WorldArea currentArea;
        float areaBannerTime = -100f;

        // Journey statistics for the ending panel.
        float journeyStart;
        float journeyTime = -1f;
        string finishClock = "";
        int finishRespawns;

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
            if (interactor == null && player != null) interactor = player.GetComponent<ShadowInteractor>();
            if (sun == null) sun = FindAnyObjectByType<SunController>();
            if (senseView == null) senseView = FindAnyObjectByType<ShadowSenseView>();
            if (timeControls == null) timeControls = FindAnyObjectByType<TimeControls>();
            goals = FindObjectsByType<GoalZone>(FindObjectsSortMode.None);
            journeyStart = Time.time;
        }

        void Update()
        {
            if (player == null) return;
            WorldArea area = WorldArea.Find(player.Position);
            if (area != null && area != currentArea) areaBannerTime = Time.time;
            if (area != null) currentArea = area; // keep the last area while between areas
        }

        void OnEnable() { foreach (var g in goals) if (g != null) g.OnReached += OnGoal; }
        void OnDisable() { foreach (var g in goals) if (g != null) g.OnReached -= OnGoal; }

        void OnGoal(GoalZone g)
        {
            lastReached = g;
            goalTime = Time.time;
            if (g.IsFinal && journeyTime < 0f)
            {
                journeyTime = Time.time - journeyStart;
                finishClock = sun != null ? sun.ClockText : "";
                finishRespawns = player != null ? player.RespawnCount : 0;
            }
        }

        void EnsureStyles()
        {
            if (label != null) return;
            Font f = KagemichiGuiFont.Font;
            label = new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = new Color(0.12f, 0.12f, 0.14f) } };
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
            small = new GUIStyle(label) { fontSize = 14 };
            banner = new GUIStyle(center) { fontSize = 34, fontStyle = FontStyle.Bold };
            panel = new GUIStyle(center) { fontSize = 22, wordWrap = true, normal = { textColor = Color.white } };
            if (f != null) label.font = center.font = small.font = banner.font = panel.font = f;
        }

        void OnGUI()
        {
            if (player == null) return;
            EnsureStyles();

            // Time of day.
            if (sun != null)
            {
                string ff = timeControls != null && timeControls.IsFastForwarding ? "  ▶▶ 휴식 중" : "";
                string paused = sun.TimeFlows ? "" : "  (시간 정지)";
                WorldArea area = WorldArea.Find(player.Position);
                string areaText = area != null ? $"   ·   {area.DisplayName}" : "";
                GUI.Label(new Rect(16, 12, 900, 30), $"{DebugPeriod(sun.Period)}  {sun.ClockText}{ff}{paused}{areaText}", label);
            }

            // Exposure.
            if (player.Exposure01 > 0f)
            {
                float w = 320f;
                Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.18f, w, 12f);
                GUI.color = new Color(0f, 0f, 0f, 0.35f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 0.45f, 0.2f, 0.95f);
                GUI.DrawTexture(new Rect(r.x, r.y, w * player.Exposure01, r.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (player.Presence == ShadowPresence.Exposed)
                    GUI.Label(new Rect(0, r.y - 36f, Screen.width, 30f), "빛에 닿았다 — 형태가 무너진다", center);
            }

            // Interaction prompt.
            if (interactor != null && interactor.Target != null)
                GUI.Label(new Rect(0, Screen.height * 0.72f, Screen.width, 30f), $"[E] {interactor.Target.Prompt}", center);

            // Sense mode.
            if (senseView != null && senseView.Active)
                GUI.Label(new Rect(16, 40, 600, 26), $"그림자 감각 (Tab) — 연결된 영역 {senseView.RegionNodeCount}칸{(senseView.RegionTruncated ? "+" : "")}", small);

            // Area banner: fades in, holds, fades out.
            float sinceArea = Time.time - areaBannerTime;
            if (currentArea != null && sinceArea < areaBannerSeconds)
            {
                float a = Mathf.Clamp01(sinceArea / 0.5f) * Mathf.Clamp01((areaBannerSeconds - sinceArea) / 0.8f);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(new Rect(0, Screen.height * 0.12f, Screen.width, 50f), currentArea.DisplayName, banner);
                GUI.color = Color.white;
            }

            // Ending panel (final goal reached): stays until restart.
            if (journeyTime >= 0f)
            {
                float w = Mathf.Min(620f, Screen.width - 40f), h = 220f;
                Rect r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
                GUI.color = new Color(0f, 0f, 0f, 0.62f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = Color.white;
                int m = Mathf.FloorToInt(journeyTime / 60f), s = Mathf.FloorToInt(journeyTime % 60f);
                GUI.Label(r, $"影路 — 여정 완료\n{lastReached.DisplayName}\n\n걸린 시간 {m:00}:{s:00}   ·   도착 시각 {finishClock}   ·   빛에 무너진 횟수 {finishRespawns}\n\nEsc → 처음부터", panel);
                return;
            }

            // Goal.
            if (lastReached != null && Time.time - goalTime < goalBannerSeconds)
            {
                GoalZone goal = lastReached;
                float a = Mathf.Clamp01((Time.time - goalTime) / 0.6f);
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 40f), $"{goal.DisplayName} 도달", center);
                GUI.color = Color.white;
            }

            // Controls.
            if (Time.time < controlsHintSeconds && !GamePause.IsPaused)
            {
                GUI.Label(new Rect(16, Screen.height - 54, 1200, 22),
                    "WASD 이동 · 마우스 시점 · Shift 빠르게 · E 상호작용 · Tab 그림자 감각 · F(정지 상태 유지) 시간 보내기 · Esc 일시정지", small);
                GUI.Label(new Rect(16, Screen.height - 32, 1200, 22),
                    "개발: F1 디버그 패널 · F2 샘플 격자 · T 시간 정지 · [ ] 시간 이동 · 휠 줌", small);
            }
        }

        static string DebugPeriod(DayPeriod p) => ShadowDebugOverlay.PeriodName(p);
    }
}
