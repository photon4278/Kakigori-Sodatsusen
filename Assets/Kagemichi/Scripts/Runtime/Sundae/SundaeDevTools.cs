using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Visualization;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Developer view (hidden in normal play; F1 toggles). Time freeze / fast forward / jumps, seed entry,
    /// and overlays: sun direction, contact points + normals of every character, the shade judgement grid
    /// around the player (the same common test everyone uses), and each bot's next path + reason.
    /// </summary>
    public class SundaeDevTools : MonoBehaviour
    {
        [SerializeField] SundaeMatch match;
        [SerializeField] SundaeInput extra;
        [SerializeField] Material shadeSampleMaterial;
        [SerializeField] Material litSampleMaterial;
        [SerializeField] Material lineMaterial;

        public bool PanelVisible { get; private set; }
        public bool ShowSun, ShowContacts, ShowShade, ShowBotPaths;

        readonly InstancedMarkers shadeMarkers = new InstancedMarkers();
        readonly InstancedMarkers litMarkers = new InstancedMarkers();
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        int lineCursor;
        string seedText = "";
        GUIStyle style, box;
        float shadeTimer;

        void Awake()
        {
            if (match == null) match = FindAnyObjectByType<SundaeMatch>();
            if (extra == null) extra = FindAnyObjectByType<SundaeInput>();
        }

        void Update()
        {
            if (extra != null && extra.DevPanelPressed)
            {
                PanelVisible = !PanelVisible;
                if (PanelVisible) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                else if (!GamePause.IsPaused && match.Phase != MatchPhase.Result) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            }
            if (match == null || match.Clock == null) return;
            if (PanelVisible && extra != null && extra.DevScrub != 0)
                match.DevSetTime(match.Clock.MinuteOfDay + extra.DevScrub * 60f * Time.unscaledDeltaTime);
            DrawOverlays();
        }

        LineRenderer Line(Color c, float width)
        {
            if (lineCursor >= lines.Count)
            {
                var go = new GameObject("DevLine");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = lineMaterial != null ? lineMaterial : SundaeArt.Line;
                lr.useWorldSpace = true;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lines.Add(lr);
            }
            LineRenderer l = lines[lineCursor++];
            l.enabled = true;
            l.startColor = l.endColor = c;
            l.widthMultiplier = width;
            return l;
        }

        void Segment(Vector3 a, Vector3 b, Color c, float w = 0.04f)
        {
            LineRenderer l = Line(c, w);
            l.positionCount = 2;
            l.SetPosition(0, a);
            l.SetPosition(1, b);
        }

        void DrawOverlays()
        {
            lineCursor = 0;
            bool any = ShowSun || ShowContacts || ShowShade || ShowBotPaths;
            if (any && match.Phase != MatchPhase.Opening)
            {
                SundaePlayer p = match.Player;
                Vector3 focus = p != null && p.Initialized && p.gameObject.activeInHierarchy ? p.Position
                    : Camera.main != null ? Camera.main.transform.position + Camera.main.transform.forward * 8f : Vector3.zero;

                if (ShowSun && match.Clock.HasDirectSun) Segment(focus, focus + match.Clock.DirectionToSun * 12f, new Color(1f, 0.8f, 0.2f), 0.08f);

                if (ShowContacts)
                {
                    if (p != null && p.Initialized && p.gameObject.activeInHierarchy) Contact(p);
                    foreach (SundaeBot b in match.Bots) if (b != null && b.Initialized && !b.IsDead && b.gameObject.activeInHierarchy) Contact(b);
                }

                if (ShowBotPaths)
                    foreach (SundaeBot b in match.Bots)
                    {
                        if (b == null || !b.Initialized || b.IsDead || !b.gameObject.activeInHierarchy) continue;
                        IReadOnlyList<Vector3> w = b.Waypoints;
                        if (w.Count - b.WaypointIndex <= 0) continue;
                        LineRenderer l = Line(SundaeArt.FlavorColor(b.flavor), 0.07f);
                        int n = Mathf.Min(w.Count - b.WaypointIndex, 60);
                        l.positionCount = n + 1;
                        l.SetPosition(0, b.Position + b.Up * 0.1f);
                        for (int i = 0; i < n; i++) l.SetPosition(i + 1, w[b.WaypointIndex + i]);
                    }

                if (ShowShade)
                {
                    shadeTimer -= Time.unscaledDeltaTime;
                    if (shadeTimer <= 0f) { shadeTimer = 0.2f; BuildShadeGrid(focus); }
                    shadeMarkers.Draw(shadeSampleMaterial);
                    litMarkers.Draw(litSampleMaterial);
                }
            }
            for (int i = lineCursor; i < lines.Count; i++) lines[i].enabled = false;
        }

        void Contact(SundaeCharacter c)
        {
            Color col = c.RawShadowed ? new Color(0.4f, 0.9f, 1f) : new Color(1f, 0.3f, 0.2f);
            Segment(c.Position, c.Position + c.Up * 1.2f, col, 0.04f);
            Segment(c.Position - c.Facing * 0.15f, c.Position + c.Facing * 0.5f, Color.white, 0.03f);
        }

        /// <summary>Samples the common shade test on the surfaces around a point (same call the rules use).</summary>
        void BuildShadeGrid(Vector3 focus)
        {
            shadeMarkers.Clear();
            litMarkers.Clear();
            SurfaceNavGraph g = match.Graph;
            if (g == null || !g.IsComplete) return;
            var near = new List<int>();
            g.NodesNear(focus, 9f, near);
            foreach (int i in near)
            {
                bool s = match.Shadows.IsShadowed(g.Positions[i], g.Normals[i]);
                (s ? shadeMarkers : litMarkers).Add(g.Positions[i], g.Normals[i], 0.35f, 0.03f);
            }
        }

        void OnGUI()
        {
            if (match == null) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true, normal = { textColor = Color.white } };
                box = new GUIStyle(GUI.skin.box);
                if (KagemichiGuiFont.Font != null) style.font = KagemichiGuiFont.Font;
            }

            if (ShowBotPaths && Camera.main != null)
                foreach (SundaeBot b in match.Bots)
                {
                    if (b == null || !b.Initialized || !b.gameObject.activeInHierarchy) continue;
                    Vector3 sp = Camera.main.WorldToScreenPoint(b.HeadCenter + b.Up * 0.6f);
                    if (sp.z <= 0f) continue;
                    GUI.color = new Color(0, 0, 0, 0.6f);
                    GUI.DrawTexture(new Rect(sp.x - 110, Screen.height - sp.y - 22, 220, 38), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(sp.x - 106, Screen.height - sp.y - 22, 216, 38), $"{b.DisplayName} [{b.State}] {(b.IsDead ? "" : $"{b.Sundae01 * 100:0}")}\n{b.Reason}", style);
                }

            if (!PanelVisible) return;
            if (KagemichiGuiFont.Font != null) GUI.skin.font = KagemichiGuiFont.Font;
            SundaeClock c = match.Clock;
            GUILayout.BeginArea(new Rect(Screen.width - 340, 260, 330, 440), box);
            GUILayout.Label($"<b>개발 도구</b> (F1)   {c.ClockText}  az {c.Azimuth:0}° el {c.Elevation:0}°", style);
            GUILayout.Label($"시드 {match.Seed} · 시작 {SunMath.Clock(match.StartMinute)} · 그래프 {match.GraphStatus} · 질의 {match.Shadows.Query.QueryCount}/프레임", style);
            c.devFrozen = GUILayout.Toggle(c.devFrozen, " 시각 고정", GUILayout.Height(20));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"속도 ×{c.devSpeed:0}", style, GUILayout.Width(70));
            if (GUILayout.Button("×1")) c.devSpeed = 1f;
            if (GUILayout.Button("×10")) c.devSpeed = 10f;
            if (GUILayout.Button("×60")) c.devSpeed = 60f;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            foreach (int h in new[] { 5, 7, 12, 16, 18 })
                if (GUILayout.Button($"{h:00}:{(h == 5 ? 50 : 0):00}")) match.DevSetTime(h * 60 + (h == 5 ? 50 : 0));
            GUILayout.EndHorizontal();
            GUILayout.Label("[ / ] 키: 시각 앞뒤로 이동", style);
            ShowSun = GUILayout.Toggle(ShowSun, " 태양 방향");
            ShowContacts = GUILayout.Toggle(ShowContacts, " 접촉점 · 법선 (하늘색=그늘, 빨강=햇볕)");
            ShowShade = GUILayout.Toggle(ShowShade, " 그늘 판정 격자 (공통 판정)");
            ShowBotPaths = GUILayout.Toggle(ShowBotPaths, " 봇 다음 경로 · 상태 · 원인");
            GUILayout.BeginHorizontal();
            GUILayout.Label("시드", style, GUILayout.Width(36));
            seedText = GUILayout.TextField(seedText, GUILayout.Width(120));
            if (GUILayout.Button("이 시드로 새 판") && int.TryParse(seedText, out int seed)) match.Restart(false, seed);
            GUILayout.EndHorizontal();
            if (match.Phase == MatchPhase.Chase)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("봇 1 녹이기")) foreach (SundaeBot b in match.Bots) if (!b.IsDead) { b.TakeHit(999f, b.Position); break; }
                GUILayout.Label("아이템 지급 (가방이 차면 안 들어감):");
                GUILayout.BeginHorizontal();
                for (int i = 0; i < SundaeItems.All.Length; i++)
                {
                    if (i == 4) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                    if (GUILayout.Button(SundaeItems.Name(SundaeItems.All[i]))) match.Loadout.Give(SundaeItems.All[i]);
                }
                GUILayout.EndHorizontal();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }
    }
}
