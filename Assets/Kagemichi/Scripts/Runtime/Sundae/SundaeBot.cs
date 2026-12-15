using System.Collections.Generic;
using Kagemichi.Core;
using UnityEngine;

namespace Kagemichi.Sundae
{
    public enum BotState { Idle, Search, Approach, Eat, Flee, Escape, Wait, Dead }

    /// <summary>What a bot can ask of the world (implemented by SundaeMatch; tests can provide their own).</summary>
    public interface ISundaeBotWorld
    {
        SurfaceNavGraph Graph { get; }
        IReadOnlyList<CloudBowl> Bowls { get; }
        SundaeShadowService Shadows { get; }
        SundaeClock Clock { get; }
        SundaeBotBlackboard Blackboard { get; }
        System.Random Rng { get; }
        float SimTime { get; }
        void NotifyEatingStarted(SundaeBot bot, CloudBowl bowl);
    }

    /// <summary>
    /// One of the 한입만 오총사. Uses the player's surface motor and shade rule; plans on the surface graph with
    /// costs that follow the live sunlight (lit edges are very expensive, never forbidden), re-plans every
    /// ~1.5 s or when the next stretch turns bright, waits where shade will soon connect, escapes sunlight
    /// first, and finds bowls only by sight (line of sight, sparkle) or by hearing another bot eat.
    /// States: 탐색 → 발견 → 접근 → 먹기 → (맞으면) 회피 → 탐색.
    /// </summary>
    public class SundaeBot : SundaeCharacter
    {
        [Header("Personality")]
        public Flavor flavor;
        public ZoneId homeZone;
        [Tooltip("Prefers high ceilings when picking search spots.")]
        public bool prefersCeilings;
        [Tooltip("Prefers vertical faces (behind columns).")]
        public bool prefersVertical;
        [Range(0.5f, 1.5f)] public float speedScale = 1f;

        ISundaeBotWorld world;
        Transform figure, sundae, spoonArm;
        Vector3 sundaeBase = Vector3.one;

        readonly HashSet<CloudBowl> known = new HashSet<CloudBowl>();
        readonly Dictionary<CloudBowl, float> unreachableUntil = new Dictionary<CloudBowl, float>();
        readonly Dictionary<long, float> edgePenaltyUntil = new Dictionary<long, float>();
        readonly List<int> pathNodes = new List<int>();
        readonly List<Vector3> waypoints = new List<Vector3>();
        readonly List<Vector3> waypointNormals = new List<Vector3>();
        readonly List<Vector3> waypointDirs = new List<Vector3>();
        readonly List<int> waypointNode = new List<int>();
        readonly List<int> scratch = new List<int>();
        readonly HashSet<int> escapeAvoid = new HashSet<int>();

        // Breadcrumbs: where the bot was over the last few seconds (to step straight back into the shade it left).
        struct Crumb { public Vector3 p, n; public bool shaded; public float t; }
        readonly List<Crumb> crumbs = new List<Crumb>();
        float crumbTimer;
        bool retraceTried;
        int wp;
        bool hasFinal;

        float perceptionTimer, replanTimer, eatTimer, fleeTimer, waitTimer, waitTotal, lastReplan = -99f;
        float stuckClock, bestDist = float.MaxValue;
        int stuckCount, searchZone = -1;
        float zoneEnterTime, beanTimer, dripTimer, flashTimer;
        int lastWp = -1;
        bool escapePreemptive;
        Vector3 fleeFrom;

        public BotState State { get; private set; } = BotState.Idle;
        public string Reason { get; private set; } = "";
        public CloudBowl TargetBowl { get; private set; }
        public CloudBowl EatingBowl { get; private set; }
        public float EatProgress01 => State == BotState.Eat ? eatTimer / Tuning.spoonInterval : 0f;
        public bool IsDead => State == BotState.Dead;
        public float Sundae01 => Melt != null ? Melt.Value01 : 1f;
        public IReadOnlyList<Vector3> Waypoints => waypoints;
        public int WaypointIndex => wp;
        public int KnownBowlCount => known.Count;
        public string DisplayName => SundaeArt.FlavorName(flavor);
        public int StuckEvents { get; private set; }
        public int SpoonsEaten { get; private set; }
        public Vector3 HeadCenter => Motor.Position + Motor.Normal * 1.75f;

        public System.Action<SundaeBot> Died;

        public void Setup(ISundaeBotWorld w)
        {
            world = w;
            if (figure == null)
            {
                figure = SundaeArt.BuildBot(transform, flavor, out sundae, out spoonArm);
                sundaeBase = sundae.localScale;
            }
        }

        public void ResetBot(SundaeShadowService service, SurfacePoint p, Vector3 facing)
        {
            InitCharacter(service, p, facing, Tuning.botMaxSundae);
            State = BotState.Search;
            known.Clear(); unreachableUntil.Clear(); edgePenaltyUntil.Clear(); escapeAvoid.Clear(); crumbs.Clear(); retraceTried = false;
            ClearPath();
            searchZone = (int)homeZone;
            zoneEnterTime = 0f;
            figure.gameObject.SetActive(true);
            UpdateFigure(0f);
        }

        // ================================================================== simulation steps (match order)

        /// <summary>Step 1: sunlight on the feet (same rule as the player, no natural recovery).</summary>
        public void ApplySun(float dt)
        {
            if (IsDead || !Initialized) return;
            SimulateSun(dt, 0f, 0f);
        }

        /// <summary>Mirror beam / lighter blast. Cancels the bite in progress (already eaten spoons stay eaten).</summary>
        public void TakeHit(float amount, Vector3 from)
        {
            if (IsDead) return;
            Melt.Damage(amount);
            flashTimer = 0.35f;
            if (SundaeFx.Instance != null) SundaeFx.Instance.Burst(HeadCenter, SundaeArt.FlavorColor(flavor), 14, 2f, 0.1f, 0.7f);
            SundaeAudio.PlayAt(Sfx.Sizzle, HeadCenter);
            InterruptEat("맞아서 한 입 취소");
            if (!Melt.Depleted) StartFlee(from);
        }

        /// <summary>Step 2 (after all damage): eliminated if the head sundae is gone. Returns true if it died now.</summary>
        public bool CheckElimination()
        {
            if (IsDead || !Initialized || !Melt.Depleted) return false;
            InterruptEat("탈락");
            State = BotState.Dead;
            Reason = "탈락";
            ClearPath();
            figure.gameObject.SetActive(false);
            Transform spoon = SundaeArt.BuildSpoon(null, 2.2f);
            spoon.name = $"Spoon_{flavor}";
            spoon.position = Center;
            spoon.rotation = transform.rotation;
            spoon.gameObject.AddComponent<FallingProp>().Launch(Up * 2f);
            SundaeAudio.PlayAt(Sfx.Clink, Center);
            if (SundaeFx.Instance != null) SundaeFx.Instance.Burst(HeadCenter, SundaeArt.FlavorColor(flavor), 30, 2.5f, 0.12f, 0.9f);
            Died?.Invoke(this);
            return true;
        }

        /// <summary>Step 3: perceive, decide, move, eat.</summary>
        public void Act(float dt)
        {
            if (IsDead || !Initialized || world == null) return;
            float now = world.SimTime;

            perceptionTimer -= dt;
            if (perceptionTimer <= 0f)
            {
                perceptionTimer = 0.25f + (float)world.Rng.NextDouble() * 0.1f;
                Perceive(now);
                world.Blackboard.MarkVisited(Position, now);
                CheckComingSun(now);
            }

            crumbTimer -= dt;
            if (crumbTimer <= 0f)
            {
                crumbTimer = 0.1f;
                crumbs.Add(new Crumb { p = Position, n = Up, shaded = !Melt.Exposed && RawShadowed, t = now });
                if (crumbs.Count > 40) crumbs.RemoveAt(0);
            }

            if (State == BotState.Eat) TickEat(dt);
            else
            {
                Decide(dt, now);
                if (State != BotState.Wait) FollowPath(dt, now);
            }

            UpdateVisualPose(dt);
            UpdateFigure(dt);
        }

        public void TickFrozen(float dt)
        {
            if (!Initialized || IsDead) return;
            UpdateVisualPose(dt);
            UpdateFigure(dt);
        }

        // ================================================================== perception

        void Perceive(float now)
        {
            foreach (CloudBowl b in world.Bowls)
            {
                if (b == null || b.IsEmpty || known.Contains(b)) continue;
                float range = b.Exposed ? Tuning.botSparkleViewRange : Tuning.botViewRange;
                Vector3 eye = Eye;
                if ((b.EatPoint - eye).sqrMagnitude > range * range) continue;
                if (Physics.Linecast(eye, b.EatPoint, shadows.WalkerSettings.surfaceMask, QueryTriggerInteraction.Ignore)) continue;
                Learn(b, now, b.Exposed ? "반짝임 발견" : "발견");
            }
        }

        /// <summary>Learns a bowl's location (sight, or hearing another bot eating).</summary>
        public void Learn(CloudBowl b, float now, string how)
        {
            if (b == null || IsDead || known.Contains(b)) return;
            known.Add(b);
            world.Blackboard.LastDiscoveryTime = now;
            Reason = $"{how}: {b.Number}번 그릇";
            if (State == BotState.Search || State == BotState.Wait || State == BotState.Idle) replanTimer = 0f;
        }

        public bool Knows(CloudBowl b) => known.Contains(b);

        /// <summary>
        /// 숟가락 종: a ring nearby. A bot that is free to (not eating, escaping the sun or fleeing) goes to
        /// look — along a shaded route only; it will not walk into the sun for a sound. Returns true if it went.
        /// </summary>
        public bool HearBell(Vector3 at, float now)
        {
            if (IsDead || !Initialized || world == null) return false;
            if (State == BotState.Eat || State == BotState.Escape || State == BotState.Flee) return false;
            if ((at - Position).sqrMagnitude > Tuning.bellRadius * Tuning.bellRadius) return false;
            int goal = world.Graph.Nearest(at, 4f, false);
            if (goal < 0 || !TryPlan(goal, null, now, out _)) { Reason = "종소리… 그늘로는 못 간다"; return false; }
            TargetBowl = null;
            State = BotState.Search;
            replanTimer = Tuning.bellLureSeconds;
            Reason = "딸랑? 소리 난 곳 확인하러";
            return true;
        }

        /// <summary>
        /// Shadows move with the sun. If the spot under the bot will be in sunlight within a few seconds
        /// (forecast with the same shade rule), it leaves now for shade that will still be there.
        /// </summary>
        void CheckComingSun(float now)
        {
            if (State == BotState.Escape || Melt.Exposed || now - lastReplan < 0.4f) return;
            if (shadows.IsShadowedAt(Position, Up, world.Clock.ForecastMinuteOfDay(Tuning.botSunLookahead))) return;
            if (State == BotState.Eat) InterruptEat("그늘이 곧 걷힘 → 먹기 멈추고 이동");
            StartEscape(now, true);
        }

        // ================================================================== decisions

        /// <summary>Night with sunrise still far away: every surface counts as shade.</summary>
        bool NightAllShade => !world.Clock.HasDirectSun && !SunMath.HasDirectSun(world.Clock.ForecastMinuteOfDay(Tuning.botSafeShadeSeconds));

        SurfaceNavGraph.PathCost Cost(float litMultiplier = 30f, float litFlat = 6f) => new SurfaceNavGraph.PathCost
        {
            litMultiplier = litMultiplier,
            litFlat = litFlat,
            everythingShaded = NightAllShade,
            extra = EdgePenalty,
        };

        float EdgePenalty(int a, int b)
        {
            float p = 0f;
            // Keep off the rim of a shadow: one sidestep there is a step into the sun.
            if (world.Clock.HasDirectSun && !DeepShade(b)) p += 3f;
            if (edgePenaltyUntil.Count == 0) return p;
            return p + (edgePenaltyUntil.TryGetValue(((long)a << 32) | (uint)b, out float until) && until > world.SimTime ? 40f : 0f);
        }

        /// <summary>Shaded, and every neighbour is shaded too (not on the rim of a shadow).</summary>
        bool DeepShade(int n) => world.Graph.IsDeepShaded(n);

        /// <summary>Length (m) of a node path that is in the sun right now (shade cache).</summary>
        float LitLength(List<int> nodes)
        {
            if (!world.Clock.HasDirectSun) return 0f;
            SurfaceNavGraph g = world.Graph;
            float lit = 0f;
            for (int i = 1; i < nodes.Count; i++)
                if (!g.IsShaded(nodes[i]) || !g.IsShaded(nodes[i - 1]))
                    lit += Vector3.Distance(g.Positions[nodes[i]], g.Positions[nodes[i - 1]]);
            return lit;
        }

        void Decide(float dt, float now)
        {
            // Sunlight first: get out.
            if (Melt.Exposed && State != BotState.Escape && now - lastReplan > 0.4f)
            {
                StartEscape(now, false);
                return;
            }

            switch (State)
            {
                case BotState.Escape:
                    if (escapePreemptive && Melt.Exposed) { StartEscape(now, false); return; }
                    if (!Melt.Exposed && RawShadowed && (!escapePreemptive || PathDone)) { State = BotState.Search; replanTimer = 0f; Reason = "그늘로 탈출 완료"; escapeAvoid.Clear(); retraceTried = false; }
                    else if (PathDone && now - lastReplan > 0.6f) StartEscape(now, false);
                    return;
                case BotState.Flee:
                    fleeTimer -= dt;
                    if (fleeTimer <= 0f || PathDone) { State = BotState.Search; replanTimer = 0f; Reason = "회피 끝 → 다시 탐색"; }
                    return;
                case BotState.Wait:
                    waitTimer -= dt;
                    waitTotal += dt;
                    if (waitTimer <= 0f) { State = BotState.Search; replanTimer = 0f; }
                    return;
            }

            // Approaching: close enough to eat?
            if (State == BotState.Approach && TargetBowl != null)
            {
                if (TargetBowl.IsEmpty) { TargetBowl = null; State = BotState.Search; replanTimer = 0f; }
                else if (CanReach(TargetBowl))
                {
                    if (TargetBowl.Eater == null) { StartEat(TargetBowl, now); return; }
                    if (TargetBowl.Eater != this) { Reason = $"{TargetBowl.Number}번 그릇은 다른 봇이 먹는 중"; replanTimer = Mathf.Min(replanTimer, 0.5f); }
                }
            }

            // Next stretch turned bright while we stand in shade -> re-plan now.
            if (!Melt.Exposed && NextNodeLit() && now - lastReplan > 0.5f) replanTimer = 0f;

            replanTimer -= dt;
            if (replanTimer <= 0f || (PathDone && State != BotState.Approach))
            {
                replanTimer = 1.4f + (float)world.Rng.NextDouble() * 0.6f;
                ChooseGoal(now);
            }
        }

        bool PathDone => wp >= waypoints.Count;

        bool NextNodeLit()
        {
            if (!world.Clock.HasDirectSun) return false;
            for (int i = wp; i < waypointNode.Count && i < wp + 3; i++)
            {
                int n = waypointNode[i];
                if (n >= 0 && !world.Graph.IsShaded(n)) return true;
            }
            return false;
        }

        void ChooseGoal(float now)
        {
            lastReplan = now;
            // 1. A known bowl, preferring free, shaded, near ones.
            CloudBowl best = null;
            float bestScore = float.MaxValue;
            foreach (CloudBowl b in known)
            {
                if (b == null || b.IsEmpty) continue;
                if (unreachableUntil.TryGetValue(b, out float until) && until > now) continue;
                float score = Vector3.Distance(Position, b.Point.position);
                if (b.Eater != null && b.Eater != this) score += 40f;
                if (b.Exposed && world.Clock.HasDirectSun) score += 25f;
                if (score < bestScore) { bestScore = score; best = b; }
            }

            if (best != null)
            {
                int goal = world.Graph.Nearest(best.EatPoint, 3f, true, best.Point.normal);
                if (goal < 0) goal = world.Graph.Nearest(best.EatPoint, 5f, false);
                string why = "";
                if (goal >= 0 && TryPlan(goal, best.Point.position, now, out why))
                {
                    TargetBowl = best;
                    State = BotState.Approach;
                    Reason = $"접근: {best.Number}번 그릇";
                    return;
                }
                if (goal < 0 || why == "noroute") { unreachableUntil[best] = now + 15f; Reason = $"{best.Number}번 그릇 근처에 길 없음"; }
                else if (best.Exposed || why == "wait" || why == "lit")
                {
                    // The bowl (or the way to it) is in the sun: wait for shade nearby rather than melt.
                    EnterWait(now, $"{best.Number}번 그릇이 햇볕 속 → 그늘이 돌아오길 대기", 3f);
                    return;
                }
            }

            // 2. Search.
            TargetBowl = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int node = PickSearchNode(now);
                if (node < 0) break;
                if (TryPlan(node, null, now, out string why))
                {
                    State = BotState.Search;
                    if (!Reason.StartsWith("발견") && !Reason.StartsWith("반짝임")) Reason = $"탐색: {SundaeZone.NameOf(searchZone)}";
                    return;
                }
                if (why == "wait") { EnterWait(now, "곧 그늘이 이어질 곳에서 대기", 3f); return; }
            }
            EnterWait(now, "그늘 길이 모두 끊김 → 대기", 2f);
        }

        void EnterWait(float now, string reason, float seconds)
        {
            ClearPath();
            State = BotState.Wait;
            waitTimer = seconds;
            Reason = reason;
        }

        int PickSearchNode(float now)
        {
            SundaeBotBlackboard bb = world.Blackboard;
            // Rotate zones when this one is covered, after a while, or when the team found nothing for long.
            if (searchZone < 0) searchZone = (int)homeZone;
            float sinceDiscovery = now - bb.LastDiscoveryTime;
            if (bb.Coverage(searchZone, now) > 0.75f || now - zoneEnterTime > 45f)
            {
                searchZone = bb.LeastCovered(now, world.Rng, searchZone);
                zoneEnterTime = now;
            }
            if (sinceDiscovery > Tuning.searchNudgeSeconds && now - bb.LastNudgeTime > Tuning.searchNudgeSeconds * 0.5f)
            {
                bb.LastNudgeTime = now;
                searchZone = HintZone(now, sinceDiscovery);
                zoneEnterTime = now;
                Reason = $"오래 못 찾음 → {SundaeZone.NameOf(searchZone)} 쪽으로 유도";
            }

            IReadOnlyList<int> nodes = bb.NodesOf(searchZone);
            if (nodes.Count == 0) nodes = bb.NodesOf(bb.LeastCovered(now, world.Rng));
            if (nodes.Count == 0) return -1;
            SurfaceNavGraph g = world.Graph;
            int best = -1;
            float bestScore = float.MinValue;
            for (int k = 0; k < 18; k++)
            {
                int n = nodes[world.Rng.Next(nodes.Count)];
                float score = (float)world.Rng.NextDouble() * 3f;
                if (!bb.RecentlyVisited(g.Positions[n], now)) score += 10f;
                if (prefersCeilings && g.Normals[n].y < -0.5f) score += 6f + g.Positions[n].y * 0.3f;
                if (prefersVertical && Mathf.Abs(g.Normals[n].y) < 0.4f) score += 5f;
                if (world.Clock.HasDirectSun && !g.IsShaded(n)) score -= 12f;
                else if (world.Clock.HasDirectSun && !DeepShade(n)) score -= 4f;
                score -= Vector3.Distance(g.Positions[n], Position) * 0.12f;
                if (score > bestScore) { bestScore = score; best = n; }
            }
            return best;
        }

        /// <summary>Where to look after a long fruitless search: least-searched zone; much later, a zone that still hides an unfound bowl.</summary>
        int HintZone(float now, float sinceDiscovery)
        {
            if (sinceDiscovery > Tuning.searchNudgeSeconds * 2f)
            {
                var candidates = new List<int>();
                foreach (CloudBowl b in world.Bowls)
                    if (b != null && !b.IsEmpty && !known.Contains(b))
                    {
                        int z = SundaeZone.IdAt(b.Point.position);
                        if (z >= 0) candidates.Add(z);
                    }
                if (candidates.Count > 0) return candidates[world.Rng.Next(candidates.Count)];
            }
            return world.Blackboard.LeastCovered(now, world.Rng, searchZone);
        }

        /// <summary>Plans a path; refuses long sunlit stretches (why = "lit" or "wait" when shade will come).</summary>
        bool TryPlan(int goal, Vector3? final, float now, out string why)
        {
            why = "";
            SurfaceNavGraph g = world.Graph;
            int start = g.Nearest(Position, 2.5f, true, Up);
            if (start < 0) start = g.Nearest(Position, 4.5f, false);
            if (start < 0) { why = "nograph"; Reason = "그래프 밖 → 근처 면으로 이동"; return false; }

            if (!g.FindPath(start, goal, Cost(), scratch)) { why = "noroute"; return false; }

            // Sunlit length of the route: lit now, or (forecast) lit by the time the bot gets there.
            // In the sun a bot crawls at 15% speed and melts 25/s, so even 2 m of sun is nearly fatal.
            float lit = 0f, travelled = 0f;
            int forecastChecks = 0;
            float speed = Mathf.Max(0.5f, Tuning.botSpeed * speedScale);
            for (int i = 1; i < scratch.Count; i++)
            {
                int a = scratch[i - 1], b = scratch[i];
                float seg = Vector3.Distance(g.Positions[b], g.Positions[a]);
                travelled += seg;
                bool litNow = world.Clock.HasDirectSun && (!g.IsShaded(b) || !g.IsShaded(a));
                if (!litNow && i % 3 == 0 && forecastChecks < 40)
                {
                    float eta = travelled / speed;
                    if (eta > 1.5f)
                    {
                        forecastChecks++;
                        litNow = !shadows.IsShadowedAt(g.Positions[b], g.Normals[b], world.Clock.ForecastMinuteOfDay(Mathf.Min(eta + 1f, 90f)));
                        if (litNow) seg *= 3f; // counts for the skipped nodes as well
                    }
                }
                if (litNow) lit += seg;
            }
            float allowed = waitTotal > 25f ? Tuning.botDesperateLitMeters : Tuning.botAllowedLitMeters;
            if (lit > allowed)
            {
                // Will the bright stretch be shaded soon? Then waiting is the smart move.
                float future = world.Clock.ForecastMinuteOfDay(15f);
                int litNodes = 0, soonShade = 0;
                for (int i = 0; i < scratch.Count && litNodes < 24; i++)
                {
                    int n = scratch[i];
                    if (g.IsShaded(n)) continue;
                    litNodes++;
                    if (shadows.IsShadowedAt(g.Positions[n], g.Normals[n], future)) soonShade++;
                }
                why = litNodes > 0 && soonShade >= litNodes * 0.8f ? "wait" : "lit";
                return false;
            }

            waitTotal = 0f;
            SetPath(scratch, final);
            return true;
        }

        void SetPath(List<int> nodes, Vector3? final)
        {
            ClearPath();
            SurfaceNavGraph g = world.Graph;
            pathNodes.AddRange(nodes);
            for (int i = 1; i < nodes.Count; i++)
            {
                int a = nodes[i - 1], b = nodes[i];
                g.TryGetEdge(a, b, out SurfaceNavGraph.Edge e);
                if (e.hasVia)
                {
                    waypoints.Add(e.via);
                    waypointNormals.Add(g.Normals[a]);
                    waypointDirs.Add(e.dir);
                    waypointNode.Add(-1);
                }
                waypoints.Add(g.Positions[b]);
                waypointNormals.Add(g.Normals[b]);
                waypointDirs.Add(e.dir);
                waypointNode.Add(b);
            }
            if (final.HasValue)
            {
                waypoints.Add(final.Value);
                waypointNormals.Add(Vector3.zero); // any face
                waypointDirs.Add(Vector3.zero);
                waypointNode.Add(-1);
                hasFinal = true;
            }
        }

        void ClearPath()
        {
            pathNodes.Clear(); waypoints.Clear(); waypointNormals.Clear(); waypointDirs.Clear(); waypointNode.Clear();
            wp = 0;
            hasFinal = false;
            lastWp = -1;
            bestDist = float.MaxValue;
            stuckClock = 0f;
        }

        void StartEscape(float now, bool preemptive)
        {
            lastReplan = now;
            SurfaceNavGraph g = world.Graph;
            int start = g.Nearest(Position, 3f, true, Up);
            if (start < 0) start = g.Nearest(Position, 5f, false);
            State = BotState.Escape;
            escapePreemptive = preemptive;
            Reason = preemptive ? "그늘이 곧 걷힘 → 오래 남을 그늘로 이동" : "햇볕! 가까운 그늘로 탈출";
            if (start < 0) { ClearPath(); return; }
            // Standing in the sun "on" a shaded node means that node's cell is only partly shaded: never pick it
            // again (otherwise the bot "arrives" where it stands and melts in place).
            if (!preemptive)
            {
                escapeAvoid.Add(start);
                if (pathNodes.Count > 0) escapeAvoid.Add(pathNodes[pathNodes.Count - 1]);
            }
            // Just stepped out of shade? Walk straight back along our own trail: almost always the shortest way.
            if (!preemptive && !retraceTried && TryRetrace(now)) return;

            // Time-true cost: a sunlit metre takes 1/0.15 times as long. Prefer shade that the forecast says will last.
            float later = world.Clock.ForecastMinuteOfDay(Tuning.botSafeShadeSeconds);
            Vector3 me = Position;
            Vector3 me2 = me;
            if (preemptive)
            {
                // Still in shade: only move if the whole way there stays in shade. Try shade that lasts long, then
                // shade that lasts a little; otherwise stay put (moving into the sun early is worse than waiting).
                float[] horizons = { Tuning.botSafeShadeSeconds, Tuning.botSunLookahead * 2f };
                foreach (float horizon in horizons)
                {
                    float when = world.Clock.ForecastMinuteOfDay(horizon);
                    bool ok = g.FindNearest(start, n => !escapeAvoid.Contains(n) && DeepShade(n) && (g.Positions[n] - me2).sqrMagnitude > 0.36f
                            && shadows.IsShadowedAt(g.Positions[n], g.Normals[n], when),
                        Cost(), scratch, 6000);
                    if (ok && LitLength(scratch) <= Tuning.botAllowedLitMeters) { SetPath(scratch, null); return; }
                }
                // Nowhere better reachable through shade: hold here; when the sun does arrive, the normal escape runs.
                ClearPath();
                State = BotState.Wait;
                waitTimer = 0.5f;
                Reason = "그늘이 걷히는 중 → 그늘로만 갈 곳이 없어 버팀";
                return;
            }
            // Already burning: a sunlit metre simply costs its real time (1/0.15 of a shaded one).
            SurfaceNavGraph.PathCost cost = Cost(1f / Mathf.Max(0.05f, Tuning.sunSpeedMultiplier), 0f);
            bool found = g.FindNearest(start, n => !escapeAvoid.Contains(n) && DeepShade(n) && (g.Positions[n] - me).sqrMagnitude > 0.36f
                    && shadows.IsShadowed(g.Positions[n], g.Normals[n]) && shadows.IsShadowedAt(g.Positions[n], g.Normals[n], later),
                cost, scratch, 6000);
            if (!found)
                found = g.FindNearest(start, n => !escapeAvoid.Contains(n) && g.IsShaded(n) && shadows.IsShadowed(g.Positions[n], g.Normals[n]),
                    cost, scratch, 4000);
            if (found) SetPath(scratch, null);
            else ClearPath();
        }

        bool TryRetrace(float now)
        {
            retraceTried = true;
            float along = 0f;
            int target = -1;
            for (int i = crumbs.Count - 1; i >= 0; i--)
            {
                if (now - crumbs[i].t > 2.5f) break;
                Vector3 prev = i == crumbs.Count - 1 ? Position : crumbs[i + 1].p;
                along += Vector3.Distance(prev, crumbs[i].p);
                if (along > 2.2f) break;
                if (crumbs[i].shaded && shadows.IsShadowed(crumbs[i].p, crumbs[i].n)) { target = i; break; }
            }
            if (target < 0) return false;
            ClearPath();
            Vector3 last = Position;
            for (int i = crumbs.Count - 1; i >= target; i--)
            {
                if ((crumbs[i].p - last).sqrMagnitude < 0.04f && i != target) continue;
                waypoints.Add(crumbs[i].p);
                waypointNormals.Add(crumbs[i].n);
                waypointDirs.Add((crumbs[i].p - last).normalized);
                waypointNode.Add(-1);
                last = crumbs[i].p;
            }
            // A little further into the shade than the exact crumb where it began.
            if (target > 0 && crumbs[target - 1].shaded && now - crumbs[target - 1].t < 3f)
            {
                waypoints.Add(crumbs[target - 1].p);
                waypointNormals.Add(crumbs[target - 1].n);
                waypointDirs.Add((crumbs[target - 1].p - last).normalized);
                waypointNode.Add(-1);
            }
            crumbs.Clear();
            Reason = "햇볕! 왔던 길로 그늘에 되돌아감";
            return true;
        }

        void StartFlee(Vector3 from)
        {
            fleeFrom = from;
            SurfaceNavGraph g = world.Graph;
            int start = g.Nearest(Position, 3f, true, Up);
            if (start < 0) start = g.Nearest(Position, 5f, false);
            State = BotState.Flee;
            fleeTimer = 3.5f;
            Reason = "맞음 → 회피";
            if (start < 0) { ClearPath(); return; }
            Vector3 me = Position;
            bool found = g.FindNearest(start,
                n => g.IsShaded(n) && (g.Positions[n] - fleeFrom).sqrMagnitude > 81f && (g.Positions[n] - me).sqrMagnitude > 16f,
                Cost(), scratch, 3000);
            if (found) SetPath(scratch, null);
            else ClearPath();
        }

        // ================================================================== movement

        void FollowPath(float dt, float now)
        {
            if (PathDone)
            {
                stuckClock = 0f;
                return;
            }

            Vector3 target = waypoints[wp];
            Vector3 wantNormal = waypointNormals[wp];
            Vector3 to = target - Position;
            float dist = to.magnitude;
            bool sameFace = wantNormal == Vector3.zero || Vector3.Angle(Up, wantNormal) < 30f;
            bool isFinal = hasFinal && wp == waypoints.Count - 1;
            if ((!isFinal && dist < 0.4f && sameFace) || (isFinal && State == BotState.Approach && TargetBowl != null && CanReach(TargetBowl)))
            {
                wp++;
                bestDist = float.MaxValue;
                stuckClock = 0f;
                return;
            }
            if (isFinal && dist < 0.3f) { wp++; return; }

            Vector3 dir = Vector3.ProjectOnPlane(to, Up);
            if (dir.sqrMagnitude < 0.04f * Mathf.Max(0.01f, dist * dist) || (!sameFace && dir.sqrMagnitude < 0.01f))
            {
                Vector3 alt = Vector3.ProjectOnPlane(waypointDirs[wp], Up);
                dir = alt.sqrMagnitude > 1e-4f ? alt : Facing;
            }
            float speed = Tuning.botSpeed * speedScale * SpeedMultiplier;
            Motor.Move(dir, speed * dt);

            // Stuck / circling detection: the distance to the waypoint must keep shrinking.
            if (wp != lastWp) { lastWp = wp; bestDist = dist; stuckClock = 0f; }
            if (dist < bestDist - 0.15f) { bestDist = dist; stuckClock = 0f; }
            else
            {
                stuckClock += dt;
                if (stuckClock > 1.3f / Mathf.Max(0.2f, SpeedMultiplier)) OnStuck(now);
            }
        }

        void OnStuck(float now)
        {
            stuckClock = 0f;
            bestDist = float.MaxValue;
            stuckCount++;
            StuckEvents++;
            bool lastWaypoint = wp >= waypoints.Count - 1;
            if (stuckCount % 3 == 1 && !lastWaypoint)
            {
                Reason = "제자리 맴돎: 경로점 건너뛰기";
                wp++;
                return;
            }
            // Penalise the stretch we could not cross and look for another contact / route.
            int a = -1, b = -1;
            for (int i = wp; i < waypointNode.Count; i++) if (waypointNode[i] >= 0) { b = waypointNode[i]; break; }
            for (int i = Mathf.Min(wp, waypointNode.Count) - 1; i >= 0; i--) if (waypointNode[i] >= 0) { a = waypointNode[i]; break; }
            if (a >= 0 && b >= 0) edgePenaltyUntil[((long)a << 32) | (uint)b] = now + 25f;
            if (State == BotState.Approach && TargetBowl != null && stuckCount >= 4 && lastWaypoint)
            {
                unreachableUntil[TargetBowl] = now + 20f;
                Reason = $"{TargetBowl.Number}번 그릇 접근 실패 → 다른 목표";
                TargetBowl = null;
                State = BotState.Search;
            }
            else Reason = "모서리 전환 실패 → 다른 접점/경로 탐색";
            replanTimer = 0f;
        }

        // ================================================================== eating

        public bool CanReach(CloudBowl b)
        {
            if (b == null || !Initialized) return false;
            Vector3 hand = Position + Up * 0.8f;
            float reach = Tuning.eatReach;
            if ((hand - b.EatPoint).sqrMagnitude > reach * reach && (Position - b.Point.position).sqrMagnitude > reach * reach) return false;
            Vector3 from = (hand - b.EatPoint).sqrMagnitude <= reach * reach ? hand : Position + Up * 0.3f;
            return !Physics.Linecast(from, b.EatPoint, shadows.WalkerSettings.surfaceMask, QueryTriggerInteraction.Ignore);
        }

        void StartEat(CloudBowl b, float now)
        {
            b.Eater = this;
            EatingBowl = b;
            eatTimer = 0f;
            State = BotState.Eat;
            Reason = $"먹는 중: {b.Number}번 그릇";
            ClearPath();
            Motor.FaceToward(b.Point.position - Position, 360f);
            world.NotifyEatingStarted(this, b);
        }

        void TickEat(float dt)
        {
            CloudBowl b = EatingBowl;
            if (b == null || b.IsEmpty) { InterruptEat("그릇이 비었다"); return; }
            if (!CanReach(b)) { InterruptEat("거리가 벌어져 한 입 취소"); State = BotState.Approach; TargetBowl = b; replanTimer = 0f; return; }
            if (Melt.Exposed) { InterruptEat("햇볕 때문에 먹기 중단"); StartEscape(world.SimTime, false); return; }

            eatTimer += dt;
            if (eatTimer >= Tuning.spoonInterval)
            {
                eatTimer = 0f;
                b.TakeSpoon();         // the spoonful reaches the mouth now
                SpoonsEaten++;
                if (b.IsEmpty) { InterruptEat($"{b.Number}번 그릇을 다 먹음"); TargetBowl = null; return; }
            }
            if (Up.y < -0.5f && SundaeFx.Instance != null)
            {
                beanTimer -= dt;
                if (beanTimer <= 0f) { beanTimer = 0.45f; SundaeFx.Instance.Bean(Position + Up * 0.4f); }
            }
        }

        /// <summary>Cancels the spoonful in progress. Spoons already eaten stay eaten.</summary>
        public void InterruptEat(string why)
        {
            if (State != BotState.Eat) return;
            eatTimer = 0f;
            if (EatingBowl != null && EatingBowl.Eater == this) EatingBowl.Eater = null;
            EatingBowl = null;
            State = BotState.Search;
            Reason = why;
            replanTimer = 0f;
        }

        // ================================================================== visuals

        void UpdateFigure(float dt)
        {
            if (figure == null) return;
            float hp = Sundae01;
            sundae.localScale = sundaeBase * Mathf.Lerp(0.3f, 1.25f, hp);
            bool exposed = Melt != null && Melt.Exposed;
            float t = Time.time * 30f + (int)flavor * 7f;
            figure.localPosition = exposed ? new Vector3(Mathf.PerlinNoise(t, 0.1f) - 0.5f, 0f, Mathf.PerlinNoise(0.4f, t) - 0.5f) * 0.1f : Vector3.zero;
            if (exposed && SundaeFx.Instance != null)
            {
                dripTimer -= dt;
                if (dripTimer <= 0f)
                {
                    dripTimer = 0.06f;
                    SundaeFx.Instance.Drip(HeadCenter, SundaeArt.FlavorColor(flavor));
                }
            }
            if (spoonArm != null)
            {
                float phase = State == BotState.Eat ? EatProgress01 : 0f;
                float angle = State == BotState.Eat ? Mathf.Sin(phase * Mathf.PI) * -95f : Mathf.Sin(Time.time * 6f) * 12f;
                spoonArm.localRotation = Quaternion.Euler(angle, 0f, 0f);
            }
            if (flashTimer > 0f)
            {
                flashTimer -= dt;
                figure.localScale = Vector3.one * (1f + flashTimer * 0.5f);
            }
            else figure.localScale = Vector3.one;

            // Spoon-people on ceilings drop a red bean now and then: audible / visible from below.
            if (Up.y < -0.5f && State != BotState.Eat && SundaeFx.Instance != null && Motor.MovedLastTick)
            {
                beanTimer -= dt;
                if (beanTimer <= 0f) { beanTimer = 1.6f; SundaeFx.Instance.Bean(Position + Up * 0.4f); }
            }
        }
    }
}
