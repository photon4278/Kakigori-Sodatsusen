using System.Collections.Generic;
using Kagemichi.CameraRig;
using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Movement;
using Kagemichi.Shadows;
using Kagemichi.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Kagemichi.Sundae
{
    public enum MatchPhase { Opening, Hide, Countdown, Chase, Result, Title }

    /// <summary>
    /// Runs one match of 그늘 한 스푼: 준비 → 숨기기 → 카운트다운 → 추격 → 결과.
    ///
    /// The chase is simulated in ONE fixed order per frame, so simultaneous events resolve deterministically:
    ///   1 clock (the sun moves)        2 nav shade refresh (budgeted)
    ///   3 player (move, sun)           4 player tools (mirror / lighter hits)
    ///   5 bots: sunlight damage        6 eliminations → victory check
    ///   7 surviving bots act and eat   8 empty-bowl check → defeat
    /// Damage and elimination therefore always come before the bites of the same step, and the result is
    /// decided exactly once.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public class SundaeMatch : MonoBehaviour, ISundaeBotWorld
    {
        [SerializeField] SundaeTuning tuning = new SundaeTuning();

        [Header("Systems")]
        [SerializeField] SundaeClock clock;
        [SerializeField] SundaeSun sun;
        [SerializeField] SundaeShadowService shadowService;
        [SerializeField] PlayerInputReader input;
        [SerializeField] SundaeInput extra;
        [SerializeField] ShadowFollowCamera followCamera;
        [SerializeField] SundaeHideController hideController;
        [SerializeField] SundaeOpening opening;

        [Header("Actors")]
        [SerializeField] SundaePlayer player;
        [SerializeField] SundaeLoadout loadout;
        [SerializeField] SundaeBot[] bots = new SundaeBot[0];

        [Header("Map")]
        [SerializeField] Transform playerSpawn;
        [SerializeField] Transform[] botSpawns = new Transform[0];
        [SerializeField] Transform[] graphSeeds = new Transform[0];
        [SerializeField] Transform wellPoint;
        [SerializeField] Transform runtimeRoot;
        [Tooltip("Spacing of the bot navigation graph (m).")]
        [SerializeField, Min(0.4f)] float graphCell = 1f;
        [SerializeField, Range(10, 4000)] int graphBuildBudget = 220;
        [SerializeField, Range(10, 5000)] int shadeRefreshPerFrame = 500;

        readonly List<CloudBowl> bowls = new List<CloudBowl>();
        readonly List<SundaeAwning> awnings = new List<SundaeAwning>();
        readonly List<SundaeCloud> clouds = new List<SundaeCloud>();
        readonly List<Bell> bells = new List<Bell>();
        float warpLeft, warpRate, cloudRefreshTimer;

        sealed class Bell { public Transform model; public Vector3 at; public float left, next; }

        /// <summary>회중시계 in progress: game minutes still to turn (sign = direction).</summary>
        public float WarpMinutesLeft => warpLeft;
        public bool Warping => Mathf.Abs(warpLeft) > 1e-3f;
        public IReadOnlyList<SundaeCloud> Clouds => clouds;
        readonly List<int> scratch = new List<int>();
        SurfaceNavGraph graph;
        SurfaceWalker geometryWalker;
        SundaeBotBlackboard blackboard = new SundaeBotBlackboard();
        System.Random rng;
        bool resultDecided;
        float phaseTime, exposureTimer, footTimer;
        string lastAnnouncement = "";
        float announcementTime = -99f;

        public static SundaeMatch Instance { get; private set; }

        public MatchPhase Phase { get; private set; } = MatchPhase.Opening;
        public SundaeTuning Tuning => tuning;
        public int Seed { get; private set; }
        public int StartMinute { get; private set; }
        public bool Victory { get; private set; }
        public float ResultTime { get; private set; }
        public float ChaseSeconds { get; private set; }
        public float PhaseTime => phaseTime;
        public float CountdownRemaining => Phase == MatchPhase.Countdown ? Mathf.Max(0f, tuning.countdownSeconds - phaseTime) : 0f;
        public bool FootWarning { get; private set; }
        public string Announcement => Time.time - announcementTime < 5f ? lastAnnouncement : "";
        public string GraphStatus => graph == null ? "" : graph.IsComplete ? $"{graph.Count}" : Loc.T($"정리 중 {graph.Count}", $"整理中 {graph.Count}");
        public bool GraphReady => graph != null && graph.IsComplete;

        public SundaePlayer Player => player;
        public SundaeLoadout Loadout => loadout;
        public IReadOnlyList<SundaeBot> Bots => bots;
        public SurfaceNavGraph Graph => graph;
        public IReadOnlyList<CloudBowl> Bowls => bowls;
        public SundaeShadowService Shadows => shadowService;
        public SundaeClock Clock => clock;
        public SundaeBotBlackboard Blackboard => blackboard;
        public System.Random Rng => rng;
        public float SimTime => ChaseSeconds;
        public SundaeInput Extra => extra;
        public PlayerInputReader Input => input;
        public SundaeHideController HideController => hideController;
        public SundaeOpening Opening => opening;
        public Transform WellPoint => wellPoint;
        public int AliveBots { get { int n = 0; foreach (SundaeBot b in bots) if (b != null && !b.IsDead) n++; return n; } }
        public int BowlsWithIce { get { int n = 0; foreach (CloudBowl b in bowls) if (b != null && !b.IsEmpty) n++; return n; } }

        // ================================================================== startup

        void Awake()
        {
            Instance = this;
            SundaeTuning.Active = tuning;
            if (clock == null) clock = FindAnyObjectByType<SundaeClock>();
            if (shadowService == null) shadowService = FindAnyObjectByType<SundaeShadowService>();
            if (runtimeRoot == null) runtimeRoot = new GameObject("Runtime").transform;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GamePause.SetPaused(false);
        }

        /// <summary>Start time of a match from its seed: uniform per minute in [start min, start max) (07:00–13:59 by default).</summary>
        public static int PickStartMinute(int seed, SundaeTuning t)
        {
            var r = new System.Random(seed);
            return t.startMinuteMin + r.Next(Mathf.Max(1, t.startMinuteMaxExclusive - t.startMinuteMin));
        }

        void Start()
        {
            // 1. Seed and start time (new random time, a chosen seed, or the same conditions again).
            bool retry = SundaeSession.RetrySame && SundaeSession.LastPlacements.Count >= tuning.bowlCount;
            if (retry)
            {
                Seed = SundaeSession.LastSeed;
                StartMinute = SundaeSession.LastStartMinute;
            }
            else
            {
                Seed = SundaeSession.PendingSeed ?? System.Environment.TickCount & 0x7fffffff;
                StartMinute = PickStartMinute(Seed, tuning);
            }
            SundaeSession.PendingSeed = null;
            SundaeSession.RetrySame = false;
            rng = new System.Random(Seed ^ 0x5bd1e995);

            // 2. Sky, real light and shade rule agree before anything else happens.
            clock.ResetTo(StartMinute);
            if (sun != null) sun.Apply();
            Physics.SyncTransforms();
            if (!shadowService.IsBuilt) shadowService.Build(clock);

            // 3. Navigation geometry (built incrementally while the player hides the bowls).
            BeginGraph();

            player.gameObject.SetActive(false);
            foreach (SundaeBot b in bots) if (b != null) b.gameObject.SetActive(false);
            if (followCamera != null) followCamera.enabled = false;
            if (hideController != null) hideController.enabled = false;

            if (retry)
            {
                foreach (SundaeSession.Placement p in SundaeSession.LastPlacements)
                    AddBowl(new SurfacePoint(p.position, p.normal, FindColliderAt(p.position, p.normal)));
                BeginChase();
            }
            else if (!SundaeSession.TitleDone) SetPhase(MatchPhase.Title); // waits for 시작하기
            else AfterTitle();
        }

        /// <summary>Title screen → 시작하기: the opening (first time only), then hiding.</summary>
        public void StartFromTitle()
        {
            if (Phase != MatchPhase.Title) return;
            SundaeSession.TitleDone = true;
            SundaeAudio.Play(Sfx.Go, 0.6f);
            AfterTitle();
        }

        /// <summary>Back to the title screen (a fresh scene, new random time).</summary>
        public void ReturnToTitle()
        {
            SundaeSession.TitleDone = false;
            Restart(false);
        }

        void AfterTitle()
        {
            if (!SundaeSession.OpeningSeen && opening != null)
            {
                SetPhase(MatchPhase.Opening);
                opening.Play(() => { SundaeSession.OpeningSeen = true; EnterHide(); });
            }
            else EnterHide();
        }

        void BeginGraph()
        {
            var geoSettings = new ShadowSettings
            {
                casterMask = shadowService.ShadowSettings.casterMask,
                sampleSpacing = 0.2f,
            };
            geometryWalker = new SurfaceWalker(shadowService.WalkerSettings, shadowService.Query, geoSettings);
            graph = new SurfaceNavGraph(geometryWalker, graphCell, shadowService.mapBounds, SundaeZone.IdAt);
            var seeds = new List<SurfacePoint>();
            foreach (Transform t in graphSeeds)
            {
                if (t == null) continue;
                if (geometryWalker.TryProjectToSurface(t.position + t.up * 0.3f, t.up, 2f, out SurfacePoint p)) seeds.Add(p);
            }
            graph.Begin(seeds);
        }

        /// <summary>Finishes the navigation graph now (tests, start of the chase).</summary>
        public void CompleteGraph()
        {
            if (graph == null) BeginGraph();
            graph.RunToCompletion();
        }

        static Collider FindColliderAt(Vector3 p, Vector3 n)
        {
            return Physics.Raycast(p + n * 0.2f, -n, out RaycastHit h, 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? h.collider : null;
        }

        void SetPhase(MatchPhase p)
        {
            Phase = p;
            phaseTime = 0f;
        }

        void EnterHide()
        {
            SetPhase(MatchPhase.Hide);
            if (hideController != null) hideController.enabled = true;
            GamePause.SetPaused(false);
        }

        // ================================================================== hiding API

        public bool CanStartChase => Phase == MatchPhase.Hide && bowls.Count == tuning.bowlCount;

        /// <summary>
        /// Validates a bowl placement on a raycast hit. Reasons are short Korean strings for the HUD.
        /// Any shaded surface is allowed: floors, walls, column backs, soffits, ceilings.
        /// </summary>
        public bool ValidatePlacement(Vector3 viewer, bool hasHit, RaycastHit hit, CloudBowl ignore, out SurfacePoint point, out string reason)
        {
            point = default;
            reason = "";
            int mask = shadowService.WalkerSettings.surfaceMask;
            if (Physics.CheckSphere(viewer, 0.1f, mask, QueryTriggerInteraction.Ignore)) { reason = Loc.T("시점이 구조물 안에 있다 — 밖으로 나와서 조준", "視点が建物の中にある — 外に出て狙おう"); return false; }
            if (!hasHit) { reason = Loc.T("조준한 면이 없다", "狙った面がない"); return false; }
            if (hit.distance > tuning.placementRange) { reason = Loc.T("너무 멀다", "遠すぎる"); return false; }
            point = new SurfacePoint(hit.point, hit.normal, hit.collider);
            if (!shadowService.InsideMap(hit.point)) { reason = Loc.T("맵 밖", "マップの外"); return false; }
            if (NonWalkableSurface.IsNonWalkable(hit.collider)) { reason = Loc.T("붙을 수 없는 면(물·매끈한 면)", "張り付けない面(水・つるつるの面)"); return false; }
            if (!shadowService.Walker.IsOpenSurface(point)) { reason = Loc.T("구조물 내부", "建物の内部"); return false; }
            Vector3 n = hit.normal;
            if (Physics.CheckCapsule(hit.point + n * 0.5f, hit.point + n * 1.05f, 0.26f, mask, QueryTriggerInteraction.Ignore))
            { reason = Loc.T("몸이 들어갈 공간이 없다", "体が入る隙間がない"); return false; }
            if (!shadowService.IsShadowed(point)) { reason = Loc.T("햇볕이 드는 곳", "日なただ"); return false; }
            foreach (CloudBowl b in bowls)
                if (b != null && b != ignore && (b.Point.position - hit.point).sqrMagnitude < tuning.bowlMinSeparation * tuning.bowlMinSeparation)
                { reason = Loc.T("다른 그릇과 겹친다", "ほかの器と重なる"); return false; }
            if (bowls.Count >= tuning.bowlCount && ignore == null) { reason = Loc.T($"그릇은 {tuning.bowlCount}개까지 (우클릭으로 회수)", $"器は{tuning.bowlCount}個まで (右クリックで回収)"); return false; }
            return true;
        }

        public CloudBowl AddBowl(SurfacePoint p)
        {
            int number = 1;
            while (bowls.Exists(b => b.Number == number)) number++;
            CloudBowl bowl = CloudBowl.Create(number, p, tuning.spoonsPerBowl, runtimeRoot);
            bowls.Add(bowl);
            bowls.Sort((a, b) => a.Number.CompareTo(b.Number));
            return bowl;
        }

        public void RemoveBowl(CloudBowl b)
        {
            if (b == null || Phase != MatchPhase.Hide) return;
            bowls.Remove(b);
            Destroy(b.gameObject);
        }

        /// <summary>Enter: starts the chase once all five bowls are placed.</summary>
        public bool TryStartChase()
        {
            if (!CanStartChase) return false;
            SundaeSession.LastSeed = Seed;
            SundaeSession.LastStartMinute = StartMinute;
            SundaeSession.LastPlacements.Clear();
            foreach (CloudBowl b in bowls)
                SundaeSession.LastPlacements.Add(new SundaeSession.Placement { position = b.Point.position, normal = b.Point.normal });
            BeginChase();
            return true;
        }

        void BeginChase()
        {
            if (hideController != null) hideController.enabled = false;
            CompleteGraph();
            graph.RefreshAllShade(shadowService.IsAreaShadowed);
            blackboard.Build(graph);
            blackboard.LastDiscoveryTime = 0f;
            SundaeSession.MatchesPlayed++;

            // Player in safe shade.
            player.gameObject.SetActive(true);
            player.Setup(input, followCamera);
            Vector3 ps = playerSpawn != null ? playerSpawn.position : Vector3.zero;
            SurfacePoint pp = SafeSpawn(ps, null);
            player.ResetPlayer(shadowService, pp, playerSpawn != null ? playerSpawn.forward : Vector3.forward);
            player.RespawnFinder = FindRespawn;
            loadout.Setup(this, player);
            loadout.ResetLoadout();

            // Five bots, each in safe shade in its own area.
            var used = new List<Vector3> { pp.position };
            for (int i = 0; i < bots.Length; i++)
            {
                SundaeBot b = bots[i];
                if (b == null) continue;
                b.gameObject.SetActive(true);
                b.Setup(this);
                Vector3 s = i < botSpawns.Length && botSpawns[i] != null ? botSpawns[i].position : ps + Vector3.right * (3 + i);
                SurfacePoint bp = SafeSpawn(s, used);
                used.Add(bp.position);
                b.ResetBot(shadowService, bp, Vector3.forward);
            }

            SupplyPoint.Rng = new System.Random(Seed ^ 0x2f6b1d3);  // same seed → same items (retry)
            foreach (SupplyPoint s in SupplyPoint.All) s.ResetSupply();
            warpLeft = 0f;
            foreach (CloudBowl b in bowls) { b.Eater = null; b.Exposed = !shadowService.IsShadowed(b.Point); }

            if (followCamera != null)
            {
                followCamera.TargetOverride = player.transform;
                followCamera.enabled = true;
                followCamera.SnapToTarget();
            }
            resultDecided = false;
            ChaseSeconds = 0f;
            SetPhase(MatchPhase.Countdown);
            SundaeAudio.Play(Sfx.Beep);
            GamePause.SetPaused(false);
        }

        SurfacePoint SafeSpawn(Vector3 near, List<Vector3> avoid)
            => FindSafeShade(graph, shadowService, clock, near, avoid, true, scratch) ?? graph.Point(Mathf.Max(0, graph.Nearest(near, 6f, false)));

        SurfacePoint? FindRespawn(Vector3 near) => FindSafeShade(graph, shadowService, clock, near, null, false, scratch);

        /// <summary>
        /// Nearest safe shade to a point: shaded now (cache AND live test with the same rule as everything else),
        /// preferably inside a shadow rather than on its rim and still shaded a little later (forecast), away from
        /// the given points. Used for chase spawns and the player's respawn.
        /// </summary>
        public static SurfacePoint? FindSafeShade(SurfaceNavGraph graph, SundaeShadowService svc, SundaeClock clock,
            Vector3 near, List<Vector3> avoid, bool floorOnly, List<int> scratch)
        {
            int start = graph.Nearest(near, 6f, false);
            if (start < 0) start = graph.Nearest(near, 20f, false);
            if (start < 0) return null;
            float later = clock != null ? clock.ForecastMinuteOfDay(SundaeTuning.Active.countdownSeconds + SundaeTuning.Active.botSafeShadeSeconds) : -1f;
            var cost = new SurfaceNavGraph.PathCost { litMultiplier = 1f };
            for (int pass = 0; pass < 2; pass++)
            {
                bool strict = pass == 0;
                bool found = graph.FindNearest(start, n =>
                {
                    if (floorOnly && graph.Normals[n].y < 0.5f) return false; // start on a floor-like surface
                    if (strict ? !graph.IsDeepShaded(n) : !graph.IsShaded(n)) return false;
                    if (avoid != null) foreach (Vector3 a in avoid) if ((a - graph.Positions[n]).sqrMagnitude < 4f) return false;
                    if (!svc.IsShadowed(graph.Positions[n], graph.Normals[n])) return false;
                    return !strict || later < 0f || svc.IsShadowedAt(graph.Positions[n], graph.Normals[n], later);
                }, cost, scratch, 40000);
                if (found) return graph.Point(scratch[scratch.Count - 1]);
            }
            return null;
        }

        // ================================================================== main loop

        void Update()
        {
            float dt = Time.deltaTime;
            if (GamePause.IsPaused) dt = 0f;
            phaseTime += dt;

            if ((Phase == MatchPhase.Hide || Phase == MatchPhase.Chase || Phase == MatchPhase.Countdown) && input != null && input.PausePressed)
                GamePause.SetPaused(!GamePause.IsPaused);

            switch (Phase)
            {
                case MatchPhase.Title:
                    if (opening != null) opening.PoseBackdrop(phaseTime);
                    if (graph != null && !graph.IsComplete) graph.Step(graphBuildBudget);
                    break;
                case MatchPhase.Opening:
                case MatchPhase.Hide:
                    if (graph != null && !graph.IsComplete) graph.Step(graphBuildBudget);
                    foreach (CloudBowl b in bowls) if (b != null) b.TickVisual(dt);
                    break;
                case MatchPhase.Countdown:
                    player.TickFrozen(dt);
                    foreach (SundaeBot b in bots) if (b != null) b.TickFrozen(dt);
                    if (dt > 0f && Mathf.FloorToInt(phaseTime - dt) != Mathf.FloorToInt(phaseTime) && phaseTime < tuning.countdownSeconds) SundaeAudio.Play(Sfx.Beep);
                    if (phaseTime >= tuning.countdownSeconds)
                    {
                        // Controls, bot search and the sun all start on this same frame.
                        SetPhase(MatchPhase.Chase);
                        SundaeAudio.Play(Sfx.Go);
                    }
                    break;
                case MatchPhase.Chase:
                    if (dt > 0f) SimulateChase(dt);
                    break;
                case MatchPhase.Result:
                    player.TickFrozen(dt);
                    break;
            }
        }

        /// <summary>One chase step in the fixed order (public for tests).</summary>
        public void SimulateChase(float dt)
        {
            if (Phase != MatchPhase.Chase || resultDecided) return;
            ChaseSeconds += dt;

            // 1. Time and sun (plus a pocket-watch turn in progress: the sun visibly sweeps).
            clock.Tick(dt);
            bool warpEnded = false;
            if (Warping)
            {
                float d = Mathf.Sign(warpLeft) * Mathf.Min(Mathf.Abs(warpRate) * dt, Mathf.Abs(warpLeft));
                clock.Shift(d);
                warpLeft -= d;
                if (!Warping) { warpLeft = 0f; warpEnded = true; }
            }
            Physics.SyncTransforms();
            // 2. Navigation shade cache (budgeted round-robin; everything at once when a watch turn ends).
            if (warpEnded) graph.RefreshAllShade(shadowService.IsAreaShadowed);
            else graph.RefreshShade(shadowService.IsAreaShadowed, Warping ? shadeRefreshPerFrame * 4 : shadeRefreshPerFrame);
            exposureTimer -= dt;
            if (exposureTimer <= 0f)
            {
                exposureTimer = 0.25f;
                foreach (CloudBowl b in bowls) if (b != null) b.Exposed = !b.IsEmpty && !shadowService.IsShadowed(b.Point);
            }

            // 3. Player.
            player.Tick(dt, true);
            UpdateFootWarning(dt);
            // 4. Player tools: hits land before any bite of this step.
            loadout.Tick(dt, true, extra, input != null && input.InteractPressed);
            // 5. Sunlight on bots.
            foreach (SundaeBot b in bots) if (b != null) b.ApplySun(dt);
            // 6. Eliminations, then victory (decided once).
            foreach (SundaeBot b in bots) if (b != null) b.CheckElimination();
            if (AliveBots == 0) { Finish(true); return; }
            // 7. Surviving bots perceive, move and eat.
            foreach (SundaeBot b in bots) if (b != null && !b.IsDead) b.Act(dt);
            // 8. Defeat: every bowl scraped clean.
            if (BowlsWithIce == 0) { Finish(false); return; }

            // Upkeep.
            foreach (CloudBowl b in bowls) if (b != null) b.TickVisual(dt);
            foreach (SupplyPoint s in SupplyPoint.All) s.Tick(dt);
            TickClouds(dt);
            for (int i = awnings.Count - 1; i >= 0; i--)
            {
                SundaeAwning a = awnings[i];
                if (a == null) { awnings.RemoveAt(i); continue; }
                if (a.Tick(dt))
                {
                    Vector3 c = a.transform.position;
                    a.gameObject.SetActive(false); // collider gone now (shade and support update this step)
                    Destroy(a.gameObject);
                    awnings.RemoveAt(i);
                    Physics.SyncTransforms();
                    graph.RefreshAround(c, 14f, shadowService.IsAreaShadowed);
                }
            }
        }

        void TickClouds(float dt)
        {
            cloudRefreshTimer -= dt;
            bool refresh = cloudRefreshTimer <= 0f;
            if (refresh) cloudRefreshTimer = 1f;
            for (int i = clouds.Count - 1; i >= 0; i--)
            {
                SundaeCloud c = clouds[i];
                if (c == null) { clouds.RemoveAt(i); continue; }
                if (c.Tick(dt))
                {
                    Vector3 target = c.ShadowTarget;
                    c.gameObject.SetActive(false);
                    Destroy(c.gameObject);
                    clouds.RemoveAt(i);
                    Physics.SyncTransforms();
                    graph.RefreshAround(target, tuning.cloudRadius + 8f, shadowService.IsAreaShadowed);
                }
                else if (refresh) graph.RefreshAround(c.ShadowTarget, tuning.cloudRadius + 6f, shadowService.IsAreaShadowed);
            }
            for (int i = bells.Count - 1; i >= 0; i--)
            {
                Bell b = bells[i];
                b.left -= dt;
                b.next -= dt;
                if (b.model != null) b.model.localRotation = Quaternion.Euler(Mathf.Sin(b.left * 18f) * 25f, 0f, 0f);
                if (b.next <= 0f && b.left > 0f)
                {
                    b.next = 0.45f;
                    SundaeAudio.PlayAt(Sfx.Clink, b.at, 0.8f);
                    if (SundaeFx.Instance != null) SundaeFx.Instance.Sparkle(b.at, new Color(1f, 0.95f, 0.6f), 0.8f, 0.1f);
                }
                if (b.left <= 0f)
                {
                    if (b.model != null) Destroy(b.model.gameObject);
                    bells.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 회중시계: turns the one clock by game minutes over a couple of real seconds. Everything that reads
        /// the clock — the sun, the rendered light, every shade test, the bots' routes — follows.
        /// </summary>
        public bool TryWarpTime(float gameMinutes, out string why)
        {
            why = "";
            if (Phase != MatchPhase.Chase) { why = Loc.T("추격 중에만 쓸 수 있다", "追跡中にしか使えない"); return false; }
            if (Warping) { why = Loc.T("시곗바늘이 이미 돌아가는 중", "もう針が回っている"); return false; }
            warpLeft = gameMinutes;
            warpRate = gameMinutes / Mathf.Max(0.05f, tuning.watchWarpSeconds);
            Announce(gameMinutes > 0f ? Loc.T($"설이가 회중시계를 감았다 — 해가 {gameMinutes / 60f:0.#}시간 앞으로!", $"ソルが懐中時計を巻いた — 太陽が{gameMinutes / 60f:0.#}時間先へ!") : Loc.T($"설이가 회중시계를 거꾸로 — 해가 {-gameMinutes / 60f:0.#}시간 전으로!", $"ソルが懐中時計を逆回し — 太陽が{-gameMinutes / 60f:0.#}時間前へ!"));
            return true;
        }

        public void DeployCloud(Vector3 center, Vector3 shadowTarget)
        {
            SundaeCloud c = SundaeCloud.Deploy(center, shadowTarget, tuning.cloudRadius, tuning.cloudSeconds, runtimeRoot);
            clouds.Add(c);
            graph.RefreshAround(shadowTarget, tuning.cloudRadius + 6f, shadowService.IsAreaShadowed);
        }

        /// <summary>숟가락 종 landed: bots in earshot may go and look. Returns how many went.</summary>
        public int RingBell(Vector3 at)
        {
            int n = 0;
            foreach (SundaeBot b in bots) if (b != null && b.HearBell(at, ChaseSeconds)) n++;
            Transform model = SundaeItems.BuildBell(runtimeRoot);
            model.position = at;
            model.localScale = Vector3.one * 2f;
            bells.Add(new Bell { model = model, at = at, left = tuning.bellLureSeconds, next = 0f });
            return n;
        }

        void UpdateFootWarning(float dt)
        {
            footTimer -= dt;
            if (footTimer > 0f) return;
            footTimer = 0.2f;
            FootWarning = false;
            if (player.Downed || !clock.HasDirectSun && clock.MinutesToSunrise > tuning.footWarningSeconds * 36f) return;
            if (!player.RawShadowed) return;
            float future = clock.ForecastMinuteOfDay(tuning.footWarningSeconds);
            FootWarning = !shadowService.IsShadowedAt(player.Position, player.Up, future);
        }

        public void DeployAwning(Vector3 center, Quaternion rotation, Vector3 scale)
        {
            SundaeAwning a = SundaeAwning.Deploy(center, rotation, scale, tuning.awningSeconds, runtimeRoot);
            awnings.Add(a);
            graph.RefreshAround(center, 14f, shadowService.IsAreaShadowed);
        }

        public IReadOnlyList<SundaeAwning> Awnings => awnings;

        public void NotifyEatingStarted(SundaeBot bot, CloudBowl bowl)
        {
            // Other spoons hear the scraping.
            foreach (SundaeBot b in bots)
                if (b != null && b != bot && !b.IsDead && (b.Position - bowl.Point.position).sqrMagnitude < tuning.botHearingRange * tuning.botHearingRange)
                    b.Learn(bowl, SimTime, "숟가락 소리");

            if (SimTime - bowl.LastAnnounceTime < 8f) return;
            bowl.LastAnnounceTime = SimTime;
            Vector3 d = bowl.Point.position - player.Position;
            string dir = SunMath.CompassName(SunMath.AzimuthOf(d));
            Announce(Loc.T($"{bowl.Number}번 그릇이 먹히고 있다! — {SundaeZone.NameAt(bowl.Point.position)} · {dir}쪽 {d.magnitude:0}m ({bot.DisplayName})", $"{bowl.Number}番の器が食べられている! — {SundaeZone.NameAt(bowl.Point.position)} · {dir} {d.magnitude:0}m ({bot.DisplayName})"));
            SundaeAudio.PlayAt(Sfx.Clink, bowl.EatPoint, 0.7f);
        }

        public void Announce(string text)
        {
            lastAnnouncement = text;
            announcementTime = Time.time;
        }

        void Finish(bool win)
        {
            if (resultDecided) return;
            resultDecided = true;
            Victory = win;
            ResultTime = ChaseSeconds;
            SetPhase(MatchPhase.Result);
            foreach (CloudBowl b in bowls) if (b != null) { b.StopSounds(); b.Eater = null; }
            loadout.HidePreviews();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (SundaeFx.Instance != null) SundaeFx.Instance.Raining = false;
        }

        /// <summary>Starts a new match: a new random time (or a dev seed) / the same time and placement.</summary>
        public void Restart(bool sameConditions, int? seed = null)
        {
            SundaeSession.RetrySame = sameConditions;
            SundaeSession.PendingSeed = sameConditions ? null : seed;
            GamePause.SetPaused(false);
            SceneManager.LoadScene(gameObject.scene.name);
        }

        // ================================================================== developer helpers

        /// <summary>Developer: jump the clock (refreshes the shade cache so bots react at once).</summary>
        public void DevSetTime(float minuteOfDay)
        {
            clock.DevSetMinuteOfDay(minuteOfDay);
            if (sun != null) sun.Apply();
            if (graph != null && graph.IsComplete) graph.RefreshAllShade(shadowService.IsAreaShadowed);
        }

        /// <summary>Tests: start the chase immediately with the given placements.</summary>
        public void DebugStartWith(IEnumerable<SurfacePoint> placements)
        {
            foreach (SurfacePoint p in placements) AddBowl(p);
            BeginChase();
            SetPhase(MatchPhase.Chase);
        }
    }
}
