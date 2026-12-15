using System.Collections.Generic;
using System.Text;
using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Movement;
using Kagemichi.Player;
using Kagemichi.Shadows;
using Kagemichi.World;
using UnityEngine;

namespace Kagemichi.Visualization
{
    /// <summary>
    /// Developer views.
    ///  F1: text panel - shadow state at the player, normal, sun direction, last step / transition results,
    ///      queries per frame.
    ///  F2: in-world probes - a grid of shadow samples on the player's current surface (green = walkable
    ///      shadow, red = lit), plus lines for the surface normal (yellow) and the sun direction (orange),
    ///      and the last refused sample (magenta).
    /// </summary>
    public class ShadowDebugOverlay : MonoBehaviour
    {
        [SerializeField] ShadowPlayerController player;
        [SerializeField] ShadowSystem shadowSystem;
        [SerializeField] PlayerInputReader input;
        [SerializeField] Material shadowSampleMaterial;
        [SerializeField] Material litSampleMaterial;
        [SerializeField] Material lineMaterial;

        [Header("Sample grid")]
        [SerializeField, Range(1, 20)] int gridHalfExtent = 10;
        [SerializeField, Min(0.05f)] float gridSpacing = 0.3f;
        [SerializeField, Min(0.01f)] float sampleMarkerSize = 0.1f;
        [SerializeField, Min(0.02f)] float gridRefreshInterval = 0.1f;

        [SerializeField] bool showPanel;
        [SerializeField] bool showProbes;

        readonly InstancedMarkers shadowMarkers = new InstancedMarkers();
        readonly InstancedMarkers litMarkers = new InstancedMarkers();
        readonly Queue<string> transitionLog = new Queue<string>();
        readonly StringBuilder sb = new StringBuilder(512);
        LineRenderer normalLine, sunLine, blockedLine;
        float gridTimer;
        GUIStyle panelStyle;

        public bool ShowPanel { get => showPanel; set => showPanel = value; }
        public bool ShowProbes { get => showProbes; set => showProbes = value; }

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<ShadowPlayerController>();
            if (shadowSystem == null) shadowSystem = FindAnyObjectByType<ShadowSystem>();
            if (input == null) input = FindAnyObjectByType<PlayerInputReader>();
            normalLine = CreateLine("DebugNormal", new Color(1f, 0.9f, 0.1f));
            sunLine = CreateLine("DebugSun", new Color(1f, 0.55f, 0.1f));
            blockedLine = CreateLine("DebugBlocked", new Color(1f, 0.1f, 0.9f));
        }

        void OnEnable()
        {
            if (player != null) player.SurfaceTransition += OnTransition;
        }

        void OnDisable()
        {
            if (player != null) player.SurfaceTransition -= OnTransition;
        }

        void OnTransition(StepResult s)
        {
            string from = DescribeNormal(s.from.normal), to = DescribeNormal(s.to.normal);
            string kind = s.kind == StepKind.InnerCorner ? "오목 모서리" : "볼록 모서리";
            transitionLog.Enqueue($"{Time.time,7:F1}s  {kind}: {from} → {to}  (그림자 연결 OK)");
            while (transitionLog.Count > 6) transitionLog.Dequeue();
        }

        void Update()
        {
            if (input != null)
            {
                if (input.DebugHudPressed) showPanel = !showPanel;
                if (input.DebugGridPressed) showProbes = !showProbes;
            }

            bool lines = showProbes && player != null && player.IsInitialized;
            normalLine.enabled = sunLine.enabled = lines;
            blockedLine.enabled = lines && player.LastBlockedStep.blockReason == StepBlockReason.Lit;
            if (!lines) return;

            Vector3 p = player.Position;
            normalLine.SetPosition(0, p);
            normalLine.SetPosition(1, p + player.SurfaceNormal * 1.5f);
            Vector3 sun = shadowSystem.Query.DirectionToSun;
            sunLine.SetPosition(0, p + player.SurfaceNormal * 0.1f);
            sunLine.SetPosition(1, p + player.SurfaceNormal * 0.1f + sun * 3f);
            if (blockedLine.enabled)
            {
                Vector3 lit = player.LastBlockedStep.litPoint;
                blockedLine.SetPosition(0, lit);
                blockedLine.SetPosition(1, lit + player.LastBlockedStep.from.normal * 0.6f);
            }

            gridTimer -= Time.unscaledDeltaTime;
            if (gridTimer <= 0f)
            {
                gridTimer = gridRefreshInterval;
                RebuildGrid();
            }
            shadowMarkers.Draw(shadowSampleMaterial);
            litMarkers.Draw(litSampleMaterial);
        }

        /// <summary>Samples a grid on the player's current surface plane, projected onto real geometry.</summary>
        void RebuildGrid()
        {
            shadowMarkers.Clear();
            litMarkers.Clear();
            Vector3 p = player.Position, n = player.SurfaceNormal;
            SurfaceMath.BuildTangents(n, out Vector3 t1, out Vector3 t2);
            int mask = shadowSystem.WalkerSettings.surfaceMask;
            for (int i = -gridHalfExtent; i <= gridHalfExtent; i++)
            for (int j = -gridHalfExtent; j <= gridHalfExtent; j++)
            {
                Vector3 q = p + (t1 * i + t2 * j) * gridSpacing;
                if (!Physics.Raycast(q + n * 0.6f, -n, out RaycastHit hit, 1.2f, mask, QueryTriggerInteraction.Ignore))
                    continue;
                bool shadowed = shadowSystem.Query.IsShadowed(hit.point, hit.normal);
                (shadowed ? shadowMarkers : litMarkers).Add(hit.point, hit.normal, sampleMarkerSize, 0.03f);
            }
        }

        LineRenderer CreateLine(string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.widthMultiplier = 0.04f;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (lineMaterial != null) lr.sharedMaterial = lineMaterial;
            lr.startColor = lr.endColor = color;
            lr.enabled = false;
            return lr;
        }

        void OnGUI()
        {
            if (!showPanel || player == null || shadowSystem == null || !shadowSystem.IsBuilt) return;
            panelStyle ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 13,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(10, 10, 8, 8),
                normal = { textColor = Color.white },
            };
            if (KagemichiGuiFont.Font != null) panelStyle.font = KagemichiGuiFont.Font;

            SunController sun = shadowSystem.Sun;
            StepResult last = player.LastStep, blocked = player.LastBlockedStep, tr = player.LastTransition;
            sb.Clear();
            sb.AppendLine("<b>影路 · 디버그 (F1)</b>");
            sb.AppendLine($"상태: {(player.IsShadowed ? "<color=#7fffd4>그림자 안</color>" : "<color=#ff6060>빛에 노출</color>")}  노출 {player.Exposure01:P0}  복귀 {player.RespawnCount}회");
            sb.AppendLine($"위치: {player.Position:F2}");
            sb.AppendLine($"표면 법선: {player.SurfaceNormal:F2}  ({DescribeNormal(player.SurfaceNormal)})");
            sb.AppendLine($"태양 방향(→태양): {shadowSystem.Query.DirectionToSun:F2}");
            if (sun != null) sb.AppendLine($"시간: {sun.ClockText} {PeriodName(sun.Period)}  고도 {sun.CurrentElevation:F1}°  흐름 {(sun.TimeFlows ? "ON" : "OFF")}");
            sb.AppendLine($"마지막 이동: {last.kind}");
            sb.AppendLine($"마지막 거부: {blocked.blockReason} {(blocked.blockReason == StepBlockReason.Lit ? "@" + blocked.litPoint.ToString("F2") : "")}");
            sb.AppendLine($"마지막 표면 전환: {tr.kind} {DescribeNormal(tr.from.normal)} → {DescribeNormal(tr.to.normal)}");
            sb.AppendLine($"그림자 쿼리/프레임: {shadowSystem.QueriesLastFrame}   허용 틈 {shadowSystem.ShadowSettings.gapTolerance * 100f:F1}cm, 확실 차단 > {shadowSystem.ShadowSettings.GuaranteedBlockingGap * 100f:F1}cm");
            sb.AppendLine("F2: 샘플 격자/법선/태양선   T: 시간 정지   [ ]: 시간 이동");
            foreach (string line in transitionLog) sb.AppendLine(line);

            var content = new GUIContent(sb.ToString());
            Vector2 size = panelStyle.CalcSize(content);
            GUI.Box(new Rect(Screen.width - size.x - 12f, 12f, size.x, size.y), content, panelStyle);
        }

        public static string DescribeNormal(Vector3 n)
        {
            if (n.sqrMagnitude < 0.5f) return "-";
            if (n.y > 0.7f) return "바닥";
            if (n.y < -0.7f) return "천장";
            return "벽";
        }

        public static string PeriodName(DayPeriod p) => p switch
        {
            DayPeriod.Morning => "오전",
            DayPeriod.Noon => "정오",
            DayPeriod.Afternoon => "오후",
            _ => "황혼",
        };
    }
}
