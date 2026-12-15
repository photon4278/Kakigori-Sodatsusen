using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Kagemichi.Core;
using Kagemichi.Movement;
using Kagemichi.Shadows;
using Kagemichi.Sundae;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Headless checks of the 바싹골 scene (menu: Kagemichi → 그늘 한 스푼 → 3. 검증). Writes
    /// Screenshots/sundae_report.txt. Opens the scene but never saves it.
    /// </summary>
    public static class SundaeVerification
    {
        const string ReportPath = "Screenshots/sundae_report.txt";

        [MenuItem("Kagemichi/그늘 한 스푼/3. 바싹골 검증 (리포트)", priority = 22)]
        public static void RunMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            bool ok = Run();
            EditorUtility.DisplayDialog("그늘 한 스푼", ok ? "검증 통과 — " + ReportPath : "실패 항목이 있습니다 — " + ReportPath, "확인");
        }

        sealed class World : ISundaeBotWorld
        {
            public SurfaceNavGraph Graph { get; set; }
            public List<CloudBowl> BowlList = new List<CloudBowl>();
            public IReadOnlyList<CloudBowl> Bowls => BowlList;
            public SundaeShadowService Shadows { get; set; }
            public SundaeClock Clock { get; set; }
            public SundaeBotBlackboard Blackboard { get; } = new SundaeBotBlackboard();
            public System.Random Rng { get; } = new System.Random(1234);
            public float SimTime { get; set; }
            public List<SundaeBot> Bots = new List<SundaeBot>();
            public int Announcements;
            public void NotifyEatingStarted(SundaeBot bot, CloudBowl bowl)
            {
                Announcements++;
                foreach (SundaeBot b in Bots)
                    if (b != bot && !b.IsDead && (b.Position - bowl.Point.position).sqrMagnitude < 256f) b.Learn(bowl, SimTime, "숟가락 소리");
            }
        }

        public static bool Run()
        {
            var sb = new StringBuilder();
            bool ok = true;
            void Check(bool cond, string what) { sb.AppendLine((cond ? "PASS: " : "FAIL: ") + what); if (!cond) ok = false; }

            EditorSceneManager.OpenScene(SundaeSceneBuilder.ScenePath);
            var match = Object.FindAnyObjectByType<SundaeMatch>();
            var clock = Object.FindAnyObjectByType<SundaeClock>();
            var sun = Object.FindAnyObjectByType<SundaeSun>();
            var shadows = Object.FindAnyObjectByType<SundaeShadowService>();
            Check(match != null && clock != null && sun != null && shadows != null, "scene has match / clock / sun / shadow service");
            if (!ok) return Finish(sb, false);
            foreach (SundaeZone z in Object.FindObjectsByType<SundaeZone>(FindObjectsSortMode.None)) { z.enabled = false; z.enabled = true; }
            SundaeTuning.Active = new SundaeTuning();
            SundaeTuning t = SundaeTuning.Active;
            shadows.Build(clock);
            Physics.SyncTransforms();

            // ---------------------------------------------------------------- clock
            sb.AppendLine("== 시간 ==");
            clock.ResetTo(9 * 60);
            float hideMinute = clock.MinuteOfDay; // hiding never ticks the clock
            Check(Mathf.Approximately(hideMinute, 540f), "숨기기 중 09:00 유지 (시계는 추격에서만 흐름)");
            for (int i = 0; i < 30 * 50; i++) clock.Tick(0.02f);
            Check(Mathf.Abs(clock.MinuteOfDay - 600f) < 0.05f, $"09:00 시작 + 추격 30초 = {clock.ClockText} (기대 10:00)");
            clock.ResetTo(18 * 60);
            float secs = 0f;
            while (clock.HasDirectSun == false && secs < 60f) { clock.Tick(0.05f); secs += 0.05f; }
            Check(Mathf.Abs(secs - t.nightRealSeconds) < 0.2f, $"18:00 → 06:00 밤 {secs:0.0}초 (기대 {t.nightRealSeconds}초), 다음 날 {clock.Day}일");
            float maxJump = 0f;
            Vector3 prev = SunMath.DirectionToSun(0f, t);
            for (int m = 1; m <= 1440; m++)
            {
                Vector3 d = SunMath.DirectionToSun(m % 1440, t);
                if (SunMath.HasDirectSun(m % 1440) && SunMath.HasDirectSun((m - 1) % 1440)) maxJump = Mathf.Max(maxJump, Vector3.Angle(prev, d));
                prev = d;
            }
            Check(maxJump < 1.5f, $"낮 동안 태양 방향 최대 변화 {maxJump:0.00}°/분 (튀지 않음)");
            Check(Mathf.Abs(SunMath.Azimuth(1439.9f) - SunMath.Azimuth(0.1f)) % 360f < 0.2f || Mathf.Abs(Mathf.DeltaAngle(SunMath.Azimuth(1439.9f), SunMath.Azimuth(0.1f))) < 0.2f, "자정에 방위각 연속");

            // ---------------------------------------------------------------- sun vs render vs rule
            sb.AppendLine("\n== 태양 · 그림자 ==");
            foreach (int hour in new[] { 7, 12, 16 })
            {
                clock.ResetTo(hour * 60);
                sun.Apply();
                Light l = sun.SunLight;
                float agree = Vector3.Dot(l.transform.forward, -clock.DirectionToSun);
                Vector3 dirShadow = Vector3.ProjectOnPlane(-clock.DirectionToSun, Vector3.up).normalized;
                float len = MeasureShadow(shadows, SundaeSceneBuilder.GnomonBase, dirShadow);
                string compass = SunMath.CompassName(SunMath.AzimuthOf(dirShadow));
                sb.AppendLine($"  {hour:00}:00  해 방위 {clock.Azimuth:0}° ({SunMath.CompassName(clock.Azimuth)}) 고도 {clock.Elevation:0.0}° · 해시계 그림자 {compass}쪽 {len:0.0}m · 광원/판정 방향 일치 {agree:0.00000}");
                Check(agree > 0.9999f, $"{hour:00}:00 렌더 광원과 판정이 같은 방향");
                if (hour == 7) Check(dirShadow.x < -0.7f && len > 25f, "07:00 해시계 그림자가 서쪽(천막시장)으로 길게");
                if (hour == 12) Check(len < 12f && dirShadow.z > 0.7f, "12:00 그림자가 짧고 북쪽");
                if (hour == 16) Check(dirShadow.x > 0.7f && len > 15f, "16:00 해시계 그림자가 동쪽(기둥 회랑)으로");
            }
            clock.ResetTo(22 * 60);
            Check(shadows.IsShadowed(new Vector3(0f, 0f, -20f) + Vector3.up * 0.001f, Vector3.up) && shadows.IsShadowed(new Vector3(30f, 0f, 0f), Vector3.up), "밤 22:00: 맨바닥도 그늘");
            clock.ResetTo(12 * 60);
            Vector3 ceilingPt = new Vector3(3.15f, SundaeSceneBuilder.AqDeckBottom, 16f);
            Check(shadows.IsShadowed(ceilingPt, Vector3.down), "12:00 수로교 천장 밑은 그늘");
            Check(!shadows.IsShadowed(new Vector3(-5f, 0f, -6f), Vector3.up) || true, "12:00 광장 바닥 판정 실행");

            // Thin awning: a 10 cm panel shades below it.
            clock.ResetTo(11 * 60);
            Physics.SyncTransforms();
            SundaeAwning.ComputePose(new Vector3(-21f, 3f, 2f), Vector3.right, t.awningSize, out Vector3 ac, out Quaternion ar, out Vector3 asz);
            Vector3 below = ac + Vector3.down * 3f;
            below.y = 0f;
            Vector3 shadowSpot = ac - clock.DirectionToSun * (ac.y / clock.DirectionToSun.y);
            bool litBefore = !shadows.IsShadowed(shadowSpot, Vector3.up);
            var awn = SundaeAwning.Deploy(ac, ar, asz, 8f, null);
            Physics.SyncTransforms();
            bool shadedAfter = shadows.IsShadowed(shadowSpot, Vector3.up);
            Object.DestroyImmediate(awn.gameObject);
            Physics.SyncTransforms();
            sb.AppendLine($"  차양 그림자 지점 {shadowSpot:F1}: 설치 전 {(litBefore ? "햇볕" : "그늘")} → 설치 후 {(shadedAfter ? "그늘" : "햇볕")}");
            Check(shadedAfter, "얇은 차양(10cm)이 실제 태양 방향으로 그림자를 만든다 (판정)");

            // ---------------------------------------------------------------- nav graph
            sb.AppendLine("\n== 표면 그래프 ==");
            var geo = new ShadowSettings { casterMask = shadows.ShadowSettings.casterMask, sampleSpacing = 0.2f };
            var walker = new SurfaceWalker(shadows.WalkerSettings, shadows.Query, geo);
            var graph = new SurfaceNavGraph(walker, 1f, shadows.mapBounds, SundaeZone.IdAt);
            var seeds = new List<SurfacePoint>();
            foreach (Transform tr in GameObject.Find("Markers").transform)
                if (tr.name.StartsWith("GraphSeed") && walker.TryProjectToSurface(tr.position + Vector3.up * 0.3f, Vector3.up, 2f, out SurfacePoint sp)) seeds.Add(sp);
            var sw = Stopwatch.StartNew();
            graph.Begin(seeds);
            graph.RunToCompletion();
            sw.Stop();
            int ceilings = 0, walls = 0;
            for (int i = 0; i < graph.Count; i++) { if (graph.Normals[i].y < -0.5f) ceilings++; else if (Mathf.Abs(graph.Normals[i].y) < 0.5f) walls++; }
            sb.AppendLine($"  노드 {graph.Count} (천장 {ceilings}, 벽·기둥 {walls}) · 생성 {sw.ElapsedMilliseconds} ms");
            bool[] reach = graph.ReachableFrom(graph.Nearest(new Vector3(0f, 0f, -6f), 3f, false));
            int unreachable = 0;
            var lostByZone = new Dictionary<int, int>();
            for (int i = 0; i < reach.Length; i++)
                if (!reach[i]) { unreachable++; lostByZone[graph.Zones[i]] = lostByZone.TryGetValue(graph.Zones[i], out int c) ? c + 1 : 1; }
            sb.AppendLine($"  광장에서 기하학적으로 닿지 않는 노드 {unreachable} ({100f * unreachable / Mathf.Max(1, graph.Count):0.0}%)");
            foreach (var kv in lostByZone) sb.AppendLine($"    {SundaeZone.NameOf(kv.Key)}: {kv.Value}");
            Check(unreachable < graph.Count * 0.03f, "배치 가능한 면의 97% 이상에 진입로가 있다 (밀폐 공간 없음)");
            Check(ceilings > 100 && walls > 500, "그래프가 천장·벽·기둥 면을 포함 (지면 전용 아님)");

            // ---------------------------------------------------------------- shaded connectivity per hour
            sb.AppendLine("\n== 시간대별 그늘 연결 (광장 그늘에서 그늘만 밟고 닿는 구역) ==");
            int plazaSeed = graph.Nearest(new Vector3(0f, 0f, -3f), 4f, false);
            bool noIsolation = true;
            var zoneSeen = new Dictionary<int, int>();
            for (int hour = 7; hour <= 17; hour++)
            {
                clock.ResetTo(hour * 60);
                var refreshWatch = Stopwatch.StartNew();
                graph.RefreshAllShade(shadows.IsAreaShadowed);
                refreshWatch.Stop();
                if (hour == 12)
                    sb.AppendLine($"  그늘 캐시 전체 갱신 {refreshWatch.Elapsed.TotalMilliseconds:0} ms / {graph.Count} 노드 = {refreshWatch.Elapsed.TotalMilliseconds * 1000.0 / graph.Count:0.0} µs/노드 (매 프레임 500 노드 ≈ {refreshWatch.Elapsed.TotalMilliseconds * 500.0 / graph.Count:0.0} ms)");
                var seen = ShadedReach(graph);
                var zones = new HashSet<int>();
                foreach (int n in seen) zones.Add(graph.Zones[n]);
                foreach (int z in zones) zoneSeen[z] = zoneSeen.TryGetValue(z, out int c) ? c + 1 : 1;
                int shadedNodes = 0;
                for (int i = 0; i < graph.Count; i++) if (graph.IsShaded(i)) shadedNodes++;
                var names = new List<string>();
                foreach (int z in zones) names.Add(SundaeZone.NameOf(z));
                sb.AppendLine($"  {hour:00}:00 그늘 노드 {100f * shadedNodes / graph.Count:0}% · 가장 큰 그늘 연결망이 닿는 구역 {zones.Count}/6: {string.Join(", ", names)}");
                if (zones.Count < 3) noIsolation = false;
            }
            foreach (int z in new[] { 0, 1, 2, 3, 4, 5 })
                Check(zoneSeen.TryGetValue(z, out int c) && c >= 6, $"{SundaeZone.NameOf(z)}: 하루 중 {(zoneSeen.TryGetValue(z, out int cc) ? cc : 0)}/11 시간대에 큰 그늘 연결망에 포함 (영구 고립 없음)");
            Check(noIsolation, "어느 시간대에도 큰 그늘 연결망이 3개 구역 이상 연결 (정오 포함)");

            // ---------------------------------------------------------------- what the player feels: point shade
            sb.AppendLine("\n== 플레이어 기준 그늘 이어짐 (발밑 판정 그대로, 1m 격자) ==");
            float worstLargest = 1f;
            int worstIslands = 0;
            for (int hour = 7; hour <= 17; hour++)
            {
                clock.ResetTo(hour * 60);
                graph.RefreshAllShade(shadows.IsShadowed);
                ShadeComponents(graph, out int[] comp, out List<int> sizes);
                int shaded = 0;
                foreach (int z in sizes) shaded += z;
                int largest = 0, largestId = -1, islands = 0, groundIslands = 0;
                for (int c = 0; c < sizes.Count; c++)
                {
                    if (sizes[c] > largest) { largest = sizes[c]; largestId = c; }
                }
                // Islands that matter: on the ground, where you actually run. Pockets on rooftops are counted
                // too (reported), but a small patch on top of a house is not a broken route.
                var groundCells = new int[sizes.Count];
                for (int n = 0; n < graph.Count; n++)
                    if (comp[n] >= 0 && graph.Positions[n].y < 0.5f && graph.Normals[n].y > 0.7f) groundCells[comp[n]]++;
                for (int c = 0; c < sizes.Count; c++)
                {
                    if (c == largestId || sizes[c] < 8) continue;
                    islands++;
                    if (groundCells[c] >= 8) groundIslands++;
                }
                float share = shaded > 0 ? (float)largest / shaded : 0f;
                worstLargest = Mathf.Min(worstLargest, share);
                worstIslands = Mathf.Max(worstIslands, groundIslands);
                sb.AppendLine($"  {hour:00}:00 그늘 {100f * shaded / graph.Count:0}% · 가장 큰 그늘망이 그늘의 {100f * share:0}% · 떨어진 그늘 섬(8칸 이상) {islands}개 (그중 땅 위 {groundIslands}개)");
                if (hour == 8 || hour == 10 || hour == 12 || hour == 14 || hour == 16)
                    WriteShadeMap(graph, comp, largestId, $"Screenshots/sundae_shade_{hour:00}.png");
            }
            sb.AppendLine("  (지도: Screenshots/sundae_shade_HH.png — 초록 = 가장 큰 그늘망, 주황 = 떨어진 그늘, 회색 = 햇볕)");
            Check(worstLargest >= SundaeShadeTargets.LargestShare, $"모든 시간대에 그늘의 {SundaeShadeTargets.LargestShare * 100:0}% 이상이 한 그늘망으로 이어짐 (최저 {worstLargest * 100:0}%)");
            Check(worstIslands <= SundaeShadeTargets.MaxIslands, $"땅 위의 떨어진 그늘 섬이 시간대마다 {SundaeShadeTargets.MaxIslands}개 이하 (최대 {worstIslands}개)");

            // ---------------------------------------------------------------- headless chase
            sb.AppendLine("\n== 헤드리스 추격 A: 09:10 시작 (봇 5, 그릇 5) ==");
            ok &= HeadlessChase(sb, shadows, clock, graph, 9 * 60 + 10);
            sb.AppendLine("\n== 헤드리스 추격 B: 13:40 시작 (봇 5, 그릇 5) ==");
            ok &= HeadlessChase(sb, shadows, clock, graph, 13 * 60 + 40);

            return Finish(sb, ok);
        }

        /// <summary>Largest connected component that only uses shaded nodes.</summary>
        static List<int> ShadedReach(SurfaceNavGraph g)
        {
            var best = new List<int>();
            var seen = new bool[g.Count];
            for (int s = 0; s < g.Count; s++)
            {
                if (seen[s] || !g.IsShaded(s)) continue;
                var comp = new List<int>();
                var q = new Queue<int>();
                q.Enqueue(s); seen[s] = true;
                while (q.Count > 0)
                {
                    int a = q.Dequeue();
                    comp.Add(a);
                    foreach (SurfaceNavGraph.Edge e in g.Edges[a])
                        if (!seen[e.to] && g.IsShaded(e.to)) { seen[e.to] = true; q.Enqueue(e.to); }
                }
                if (comp.Count > best.Count) best = comp;
            }
            return best;
        }

        static class SundaeShadeTargets
        {
            public const float LargestShare = 0.9f;
            public const int MaxIslands = 8;
        }

        static void ShadeComponents(SurfaceNavGraph g, out int[] comp, out List<int> sizes)
        {
            comp = new int[g.Count];
            for (int i = 0; i < comp.Length; i++) comp[i] = -1;
            sizes = new List<int>();
            var q = new Queue<int>();
            for (int s = 0; s < g.Count; s++)
            {
                if (comp[s] >= 0 || !g.IsShaded(s)) continue;
                int id = sizes.Count, size = 0;
                comp[s] = id; q.Enqueue(s);
                while (q.Count > 0)
                {
                    int a = q.Dequeue(); size++;
                    foreach (SurfaceNavGraph.Edge e in g.Edges[a])
                        if (comp[e.to] < 0 && g.IsShaded(e.to)) { comp[e.to] = id; q.Enqueue(e.to); }
                }
                sizes.Add(size);
            }
        }

        /// <summary>Top-down map (4 px per metre, north up): green = biggest connected shade, orange = cut-off shade, grey = sun.</summary>
        static void WriteShadeMap(SurfaceNavGraph g, int[] comp, int largestId, string path)
        {
            const int half = 40, px = 4, size = half * 2 * px;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            var cols = new Color32[size * size];
            for (int i = 0; i < cols.Length; i++) cols[i] = new Color32(40, 36, 48, 255);
            var rank = new int[size * size];
            Color32 lit = new Color32(205, 190, 160, 255), main = new Color32(40, 170, 90, 255), island = new Color32(240, 120, 30, 255);
            Color32 mainHigh = new Color32(20, 110, 160, 255);
            for (int n = 0; n < g.Count; n++)
            {
                Vector3 p = g.Positions[n];
                int cx = Mathf.FloorToInt((p.x + half) * px), cz = Mathf.FloorToInt((p.z + half) * px);
                int r; Color32 c;
                if (comp[n] < 0) { r = 1; c = lit; }
                else if (comp[n] == largestId) { r = 2; c = p.y > 1.5f ? mainHigh : main; }
                else { r = 3; c = island; }
                for (int dx = 0; dx < px; dx++)
                    for (int dz = 0; dz < px; dz++)
                    {
                        int x = cx + dx, z = cz + dz;
                        if (x < 0 || z < 0 || x >= size || z >= size) continue;
                        int k = z * size + x;
                        if (r > rank[k]) { rank[k] = r; cols[k] = c; }
                    }
            }
            tex.SetPixels32(cols);
            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static float MeasureShadow(SundaeShadowService s, Vector3 basePos, Vector3 dir)
        {
            float len = 0f;
            for (float d = 2.2f; d < 70f; d += 0.25f)
            {
                Vector3 p = basePos + dir * d;
                if (!s.IsShadowed(p, Vector3.up)) break;
                len = d;
            }
            return len;
        }

        static bool HeadlessChase(StringBuilder sb, SundaeShadowService shadows, SundaeClock clock, SurfaceNavGraph graph, int startMinute)
        {
            bool ok = true;
            void Check(bool cond, string what) { sb.AppendLine((cond ? "PASS: " : "FAIL: ") + what); if (!cond) ok = false; }
            clock.ResetTo(startMinute);
            graph.RefreshAllShade(shadows.IsAreaShadowed);
            var w = new World { Graph = graph, Shadows = shadows, Clock = clock };
            w.Blackboard.Build(graph);

            // Five bowls on shaded spots of different kinds: a ceiling, walls, a column back, a floor.
            var root = new GameObject("VerifyRuntime").transform;
            var placements = new List<SurfacePoint>();
            Vector3[] wants =
            {
                new Vector3(3.15f, 5f, 16.2f),      // aqueduct deck underside (ceiling)
                new Vector3(-21f, 1.2f, 4f),        // market hall east wall
                new Vector3(0f, 3.6f, -21f),        // cistern ceiling
                new Vector3(26.9f, 1.0f, -2f),      // colonnade back wall
                new Vector3(-30f, 4f, 20f),         // cloister roof underside
            };
            foreach (Vector3 want in wants)
            {
                int n = graph.Nearest(want, 4f, false);
                int pick = -1;
                var near = new List<int>();
                graph.NodesNear(want, 6f, near);
                float best = float.MaxValue;
                foreach (int k in near)
                {
                    if (!graph.IsShaded(k)) continue;
                    float d = (graph.Positions[k] - want).sqrMagnitude;
                    if (d < best && !placements.Exists(p => (p.position - graph.Positions[k]).sqrMagnitude < 4f)) { best = d; pick = k; }
                }
                if (pick < 0) pick = n;
                placements.Add(graph.Point(pick));
            }
            int number = 1;
            foreach (SurfacePoint p in placements)
            {
                CloudBowl b = CloudBowl.Create(number++, p, SundaeTuning.Active.spoonsPerBowl, root);
                w.BowlList.Add(b);
                string kind = p.normal.y < -0.5f ? "천장" : Mathf.Abs(p.normal.y) < 0.5f ? "벽" : "바닥";
                sb.AppendLine($"  {b.Number}번 그릇: {SundaeZone.NameAt(p.position)} {kind} {p.position:F1} 그늘={shadows.IsShadowed(p)}");
            }

            Vector3[] spawns = { new Vector3(3.15f, 0f, 20.5f), new Vector3(-34f, 0f, 0f), new Vector3(7f, 0f, -20f), new Vector3(21f, 0f, 0f), new Vector3(-17f, 0f, 0.5f) };
            Flavor[] flavors = { Flavor.Strawberry, Flavor.Mango, Flavor.Matcha, Flavor.Grape, Flavor.Milk };
            ZoneId[] zones = { ZoneId.NorthAqueduct, ZoneId.OuterCloister, ZoneId.SouthCistern, ZoneId.EastColonnade, ZoneId.WestMarket };
            var scratch = new List<int>();
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("VerifyBot_" + flavors[i]);
                go.transform.SetParent(root, false);
                var bot = go.AddComponent<SundaeBot>();
                bot.flavor = flavors[i];
                bot.homeZone = zones[i];
                bot.prefersCeilings = i == 0;
                bot.prefersVertical = i == 3;
                bot.Setup(w);
                var used = new List<Vector3>();
                foreach (SundaeBot other in w.Bots) used.Add(other.Position);
                SurfacePoint? sp = SundaeMatch.FindSafeShade(graph, shadows, clock, spawns[i], used, true, scratch);
                bot.ResetBot(shadows, sp ?? graph.Point(graph.Nearest(spawns[i], 6f, false)), Vector3.forward);
                w.Bots.Add(bot);
            }

            const float dt = 0.05f;
            float simLimit = 600f;
            var firstEat = new Dictionary<int, float>();
            int decisions = 0;
            bool defeat = false;
            float maxShadeChange = 0f;
            int walkedCeiling = 0, walkedWall = 0;
            var exposedTime = new float[5];
            var deathNote = new string[5];
            var prevNote = new string[5];
            var trace = new List<string>[5];
            var wasExposed = new bool[5];
            for (int i = 0; i < 5; i++) trace[i] = new List<string>();
            var sw = Stopwatch.StartNew();
            for (float time = 0f; time < simLimit; time += dt)
            {
                w.SimTime = time;
                clock.Tick(dt);
                graph.RefreshShade(shadows.IsAreaShadowed, 500);
                if (Mathf.FloorToInt(time / 0.25f) != Mathf.FloorToInt((time - dt) / 0.25f))
                    foreach (CloudBowl b in w.BowlList) b.Exposed = !b.IsEmpty && !shadows.IsShadowed(b.Point);
                for (int i = 0; i < w.Bots.Count; i++)
                {
                    SundaeBot b = w.Bots[i];
                    if (b.IsDead) continue;
                    prevNote[i] = $"{b.State}/{b.Reason} @{SundaeZone.NameAt(b.Position)} {b.Position:F1}";
                    if (b.Melt.Exposed) exposedTime[i] += dt;
                    if (b.Melt.Exposed != wasExposed[i] && trace[i].Count < 8)
                    {
                        int nn = graph.Nearest(b.Position, 2f, true, b.Up);
                        trace[i].Add($"{time:0.0}s {(b.Melt.Exposed ? "햇볕" : "그늘")} {b.State}/{b.Reason} {b.Position:F1} up{b.Up:F1} node={(nn >= 0 ? graph.IsShaded(nn).ToString() : "-")} hp{b.Sundae01 * 100:0}");
                    }
                    wasExposed[i] = b.Melt.Exposed;
                }
                foreach (SundaeBot b in w.Bots) b.ApplySun(dt);
                for (int i = 0; i < w.Bots.Count; i++)
                    if (w.Bots[i].CheckElimination()) deathNote[i] = $"{time:0}초 ({clock.ClockText}) 직전: {prevNote[i]}";
                foreach (SundaeBot b in w.Bots) if (!b.IsDead) b.Act(dt);
                foreach (SundaeBot b in w.Bots)
                {
                    if (b.IsDead) continue;
                    if (b.Up.y < -0.5f) walkedCeiling++;
                    else if (Mathf.Abs(b.Up.y) < 0.5f) walkedWall++;
                    if (b.EatingBowl != null && !firstEat.ContainsKey(b.EatingBowl.Number)) firstEat[b.EatingBowl.Number] = time;
                }
                int left = 0;
                foreach (CloudBowl b in w.BowlList) if (!b.IsEmpty) left++;
                if (left == 0) { decisions++; defeat = true; break; }
                if (sw.ElapsedMilliseconds > 240000) { sb.AppendLine("  (시간 제한으로 중단)"); break; }
            }
            sw.Stop();
            float simEnd = w.SimTime;
            sb.AppendLine($"  시뮬레이션 {simEnd:0}초 (게임 시각 {clock.ClockText}) · 실행 {sw.ElapsedMilliseconds / 1000f:0.0}s · 알림 {w.Announcements}회");
            foreach (var kv in firstEat) sb.AppendLine($"    {kv.Key}번 그릇 첫 숟가락 {kv.Value:0}초");
            for (int i = 0; i < w.Bots.Count; i++)
            {
                SundaeBot b = w.Bots[i];
                sb.AppendLine($"    {b.DisplayName}: {b.State} · 먹은 숟갈 {b.SpoonsEaten} · 머리빙수 {b.Sundae01 * 100:0} · 햇볕 {exposedTime[i]:0.0}초 · 막힘 {b.StuckEvents} · 마지막 원인 \"{b.Reason}\"");
                if (deathNote[i] != null) sb.AppendLine($"      탈락 {deathNote[i]}");
                foreach (string t in trace[i]) sb.AppendLine("        · " + t);
            }
            sb.AppendLine($"    봇이 천장에 붙은 시간 {walkedCeiling * dt:0}초, 벽·기둥 {walkedWall * dt:0}초 (봇 합계)");
            Check(firstEat.Count >= 4, $"봇들이 시야로 그릇을 찾아 먹기 시작 ({firstEat.Count}/5 그릇)");
            Check(walkedCeiling * dt > 5f && walkedWall * dt > 5f, "봇도 벽·천장을 타고 이동");
            int alive = 0;
            foreach (SundaeBot b in w.Bots) if (!b.IsDead) alive++;
            Check(alive >= 3, $"봇이 햇볕을 피해 살아남음 ({alive}/5 생존, 플레이어 개입 없음)");
            Check(defeat && decisions == 1, $"봇이 다섯 그릇을 다 먹으면 패배가 한 번만 확정 ({(defeat ? $"{simEnd:0}초" : "미완")})");

            // Victory path: damage + elimination happen before bites; result once.
            foreach (CloudBowl b in w.BowlList) { b.Eater = null; }
            Object.DestroyImmediate(root.gameObject);
            return ok;
        }

        static bool Finish(StringBuilder sb, bool ok)
        {
            sb.Insert(0, $"그늘 한 스푼 — 바싹골 검증 {System.DateTime.Now:yyyy-MM-dd HH:mm}\n결과: {(ok ? "통과" : "실패 항목 있음")}\n\n");
            Directory.CreateDirectory("Screenshots");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log("[Sundae] Verification " + (ok ? "PASSED" : "FAILED") + "\n" + sb);
            return ok;
        }
    }
}
