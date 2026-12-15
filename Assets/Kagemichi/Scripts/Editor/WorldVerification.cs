using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kagemichi.Core;
using Kagemichi.Interaction;
using Kagemichi.Movement;
using Kagemichi.Shadows;
using Kagemichi.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Verifies the Phase 5 world (Kagemichi / 5. Verify World):
    ///  1. Connectivity of the area havens (always-shaded waiting points) at 36 times of day, by flood fill.
    ///  2. A time-ordered route search: the player may walk anywhere connected at the current time, or wait
    ///     at a haven; does start A reach the summit of the Sun Tower, and when?
    ///  3. The tutorial awning really gates the market, the tower is reachable through several districts,
    ///     the windmill blades open and close their link, and every area is reachable.
    /// Writes Screenshots/world_report.txt and overview screenshots.
    /// </summary>
    public static class WorldVerification
    {
        const int Samples = 36;          // one per 20 game minutes
        const float Cell = 0.4f;
        const int MaxNodes = 150000;
        static readonly StringBuilder report = new StringBuilder();

        static void Log(string s) => report.AppendLine(s);

        static bool Expect(string label, bool pass)
        {
            Log($"{(pass ? "PASS" : "FAIL")}: {label}");
            return pass;
        }

        [MenuItem("Kagemichi/5. Verify World", priority = 5)]
        public static bool Run()
        {
            report.Clear();
            EditorSceneManager.OpenScene(WorldSceneBuilder.ScenePath);
            Physics.SyncTransforms();
            var shadow = Object.FindAnyObjectByType<ShadowSystem>();
            var sun = Object.FindAnyObjectByType<SunController>();
            var awning = Object.FindAnyObjectByType<AwningToggle>();
            var lever = Object.FindAnyObjectByType<SpeedControlDevice>();
            sun.Apply();
            shadow.Build();
            SurfaceWalker w = shadow.Walker;
            bool ok = true;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            var havens = WorldSceneBuilder.Havens.Select(h => (h.name, p: new SurfacePoint(h.point, Vector3.down))).ToList();
            var start = new SurfacePoint(WorldSceneBuilder.StartA, Vector3.up);
            int marketIdx = havens.FindIndex(h => h.name == "Market");
            int plazaIdx = havens.FindIndex(h => h.name == "Plaza");
            int finalIdx = havens.FindIndex(h => h.name == "Final");
            int upperIdx = havens.FindIndex(h => h.name == "TowerUpper");

            // ---- 1. Start and tutorial gate ----
            sun.TimeOfDay = WorldSceneBuilder.StartTime;
            awning.SetExtended(false, true);
            Physics.SyncTransforms();
            ok &= Expect($"Start A is in shadow at {sun.ClockText}", w.IsShadowed(start));
            ok &= Expect("Start A connects to the market eaves (haven)", Connected(w, start, havens[marketIdx].p));
            ok &= Expect("Tutorial: awning folded -> market NOT linked to the plaza", !Connected(w, havens[marketIdx].p, havens[plazaIdx].p));
            awning.SetExtended(true, true);
            Physics.SyncTransforms();
            ok &= Expect("Tutorial: awning extended -> market linked to the plaza", Connected(w, havens[marketIdx].p, havens[plazaIdx].p));

            // ---- 2. Connectivity over the day (awning extended, mills at rest angle) ----
            Log("");
            Log("Connected groups of havens over the day (awning extended):");
            var labels = new int[Samples][];
            for (int s = 0; s < Samples; s++)
            {
                sun.TimeOfDay = (float)s / Samples;
                labels[s] = Label(w, havens.Select(h => h.p).ToList());
                Log($"  {sun.ClockText}  {Groups(labels[s], havens.Select(h => h.name).ToList())}");
            }

            // ---- 3. Time-ordered route search from the market (start time) ----
            Log("");
            Log("Route search (walk while connected, otherwise wait at a haven):");
            int n = havens.Count;
            var arrival = new float[n];
            var via = new int[n];
            for (int i = 0; i < n; i++) { arrival[i] = -1f; via[i] = -1; }
            arrival[marketIdx] = 0f;
            int s0 = Mathf.RoundToInt(WorldSceneBuilder.StartTime * Samples);
            for (int k = 0; k <= 2 * Samples; k++)
            {
                int[] lab = labels[(s0 + k) % Samples];
                float hours = k * 12f / Samples;
                bool changed = true;
                while (changed)
                {
                    changed = false;
                    for (int i = 0; i < n; i++)
                    {
                        if (arrival[i] < 0f || lab[i] < 0) continue;
                        for (int j = 0; j < n; j++)
                        {
                            if (arrival[j] >= 0f || lab[j] != lab[i]) continue;
                            arrival[j] = hours;
                            via[j] = i;
                            changed = true;
                        }
                    }
                    // Dynamic link verified separately by riding it: the lift carries the player from the
                    // 24 m eaves to the crown (about one lift period, under a minute of game time).
                    if (arrival[upperIdx] >= 0f && arrival[finalIdx] < 0f)
                    {
                        arrival[finalIdx] = hours;
                        via[finalIdx] = upperIdx;
                        changed = true;
                    }
                }
            }
            for (int i = 0; i < n; i++)
            {
                string when = arrival[i] < 0f ? "never" : $"+{arrival[i]:F1} h ({Clock(WorldSceneBuilder.StartTime + arrival[i] / 12f)})";
                Log($"  {havens[i].name,-10} reached {when}{(via[i] >= 0 ? "  from " + havens[via[i]].name : "")}");
            }
            ok &= Expect("Every area haven is reachable from the start", arrival.All(a => a >= 0f));
            ok &= Expect("The Sun Tower summit is reachable from the start", arrival[finalIdx] >= 0f);
            ok &= Expect("The summit is not reachable at the start time (time matters)", arrival[finalIdx] > 0f);

            // ---- 4. Several ways into the Sun Tower ----
            int towerIdx = havens.FindIndex(h => h.name == "Tower");
            var feeders = new[] { "Alley", "Mill" };
            var feedersLinked = feeders.Where(f =>
            {
                int fi = havens.FindIndex(h => h.name == f);
                return labels.Any(lab => lab[fi] >= 0 && lab[fi] == lab[towerIdx]);
            }).ToList();
            Log($"  Districts linked straight to the Sun Tower: {string.Join(", ", feedersLinked)}");
            ok &= Expect("At least two districts lead into the Sun Tower", feedersLinked.Count >= 2);

            // ---- 4b. Evening links: are they made by the long shadows of the viaduct / aqueduct decks? ----
            {
                var eveningSamples = Enumerable.Range(0, Samples)
                    .Where(s => (float)s / Samples >= 0.78f && labels[s][plazaIdx] >= 0 && labels[s][plazaIdx] == labels[s][towerIdx]).ToList();
                var bridges = new[] { GameObject.Find("Viaduct"), GameObject.Find("Aqueduct") };
                var stillLinked = new List<string>();
                foreach (int s in eveningSamples)
                {
                    sun.TimeOfDay = (float)s / Samples;
                    foreach (var b in bridges) b.SetActive(false);
                    Physics.SyncTransforms();
                    // Without the decks the tower itself is unreachable, so test against the district havens instead.
                    bool linked = new[] { "Alley", "Mill" }.Any(d => Connected(w, havens[plazaIdx].p, havens.First(h => h.name == d).p));
                    foreach (var b in bridges) b.SetActive(true);
                    Physics.SyncTransforms();
                    if (linked) stillLinked.Add(sun.ClockText);
                }
                Log($"  Evening plaza<->north links: {eveningSamples.Count} samples; still linked without the decks' shadows: " +
                    (stillLinked.Count == 0 ? "none (the decks' long shadows make them)" : string.Join(" ", stillLinked)));
            }

            // ---- 5. Obelisk windows: plaza <-> district gates ----
            foreach (var g in new[] { "AlleyGate", "WindGate", "GardenGate" })
            {
                int gi = havens.FindIndex(h => h.name == g);
                var open = Enumerable.Range(0, Samples).Where(s => labels[s][gi] >= 0 && labels[s][gi] == labels[s][plazaIdx])
                    .Select(s => Clock((float)s / Samples)).ToList();
                Log($"  Plaza <-> {g}: {(open.Count == 0 ? "never" : string.Join(" ", open))}");
            }

            // ---- 6. Windmill: blade angle opens / closes the gate -> miller link ----
            ok &= WindmillCheck(w, sun, havens, lever);
            ok &= TowerChecks(w, sun, havens);

            sun.TimeOfDay = WorldSceneBuilder.StartTime;
            awning.SetExtended(false, true);
            Physics.SyncTransforms();
            Captures();
            Log($"Elapsed {sw.Elapsed.TotalSeconds:F0} s");

            Directory.CreateDirectory(Phase1Verification.ScreenshotDir);
            File.WriteAllText(Path.Combine(Phase1Verification.ScreenshotDir, "world_report.txt"), report.ToString());
            Debug.Log("[Kagemichi] World verification " + (ok ? "PASSED" : "FAILED") + "\n" + report);
            EditorSceneManager.OpenScene(WorldSceneBuilder.ScenePath);
            return ok;
        }

        static bool WindmillCheck(SurfaceWalker w, SunController sun, List<(string name, SurfacePoint p)> havens, SpeedControlDevice lever)
        {
            var gate = havens.First(h => h.name == "WindGate").p;
            var mill = havens.First(h => h.name == "Mill").p;
            var rotor = GameObject.Find("Panemone").transform.Find("Rotor");
            Quaternion rest = rotor.rotation;
            int open = 0, total = 0;
            var times = new[] { 0.5f, 0.58f, 0.66f };
            var sb = new StringBuilder("  Panemone arm angles linking WindGate -> Mill:");
            foreach (float t in times)
            {
                sun.TimeOfDay = t;
                sb.Append($"  [{sun.ClockText}]");
                for (int a = 0; a < 90; a += 10)
                {
                    rotor.rotation = rest * Quaternion.AngleAxis(a, Vector3.up);
                    Physics.SyncTransforms();
                    bool c = Connected(w, gate, mill);
                    total++;
                    if (c) { open++; sb.Append($" {a}"); }
                }
            }
            rotor.rotation = rest;
            Physics.SyncTransforms();
            Log(sb.ToString());
            Log($"  Windmill link open at {open}/{total} sampled (time, angle) pairs");
            return Expect("Windmill blades open the gate->miller link at some angles", open > 0)
                   & Expect("...and close it at others", open < total);
        }

        /// <summary>
        /// Sun Tower: (1) the ground around the pool never connects to the tower; (2) no frozen lift position
        /// links the 24 m eaves to the crown; (3) a scripted player actually rides the lift to the goal.
        /// </summary>
        static bool TowerChecks(SurfaceWalker w, SunController sun, List<(string name, SurfacePoint p)> havens)
        {
            Log("");
            Log("--- Sun Tower ---");
            bool ok = true;
            var tower = havens.First(h => h.name == "Tower").p;
            var upper = havens.First(h => h.name == "TowerUpper").p;
            var final = havens.First(h => h.name == "Final").p;
            GameObject lift = GameObject.Find("SunLift");
            Vector3 liftStart = lift.transform.position;

            // (1) Ground isolation at several hours. The viaduct and aqueduct are the intended ways in, so
            //     they are switched off for this check: what remains must not reach the tower at all.
            var bridges = new[] { GameObject.Find("Viaduct"), GameObject.Find("Aqueduct") };
            foreach (var b in bridges) b.SetActive(false);
            Physics.SyncTransforms();
            bool groundLink = false;
            var groundPoints = new[] { new Vector3(0f, 0f, 29.5f), new Vector3(16.5f, 0f, 46f), new Vector3(-16.5f, 0f, 46f), new Vector3(0f, 0f, 62.5f) };
            foreach (float t in new[] { 0.25f, 0.45f, 0.65f, 0.85f })
            {
                sun.TimeOfDay = t;
                foreach (var g in groundPoints)
                {
                    var gp = new SurfacePoint(g, Vector3.up);
                    if (w.IsShadowed(gp) && Connected(w, gp, tower))
                    {
                        groundLink = true;
                        Log($"  ground point {g} links to the tower at {sun.ClockText}");
                    }
                }
            }
            foreach (var b in bridges) b.SetActive(true);
            Physics.SyncTransforms();
            ok &= Expect("Without the viaduct and aqueduct, nothing on the ground reaches the tower (4 hours x 4 points)", !groundLink);

            // (2) Static lift positions.
            sun.TimeOfDay = WorldSceneBuilder.StartTime;
            bool staticLink = false;
            for (int k = 0; k <= 6; k++)
            {
                lift.transform.position = liftStart + Vector3.up * ((WorldSceneBuilder.LiftTop - WorldSceneBuilder.LiftBottom) * k / 6f);
                Physics.SyncTransforms();
                staticLink |= Connected(w, upper, final);
            }
            lift.transform.position = liftStart;
            Physics.SyncTransforms();
            ok &= Expect("No frozen lift position links the 24 m eaves to the crown (must ride)", !staticLink);
            ok &= Expect("Tower 12 m eaves connect to the 24 m eaves (stone faces)", Connected(w, tower, upper));

            // (3) Ride it.
            var player = Object.FindAnyObjectByType<Kagemichi.Player.ShadowPlayerController>();
            var shadowSystem = Object.FindAnyObjectByType<ShadowSystem>();
            player.Initialize(shadowSystem.Query, shadowSystem.Walker);
            var goal = GameObject.Find("Goal_Final").GetComponent<GoalZone>();
            goal.ResetGoal();
            var mover = lift.GetComponent<MovingShadowCaster>();
            if (!w.TryProjectToSurface(new Vector3(0f, 23.6f, 41.8f), Vector3.down, 1f, out SurfacePoint onEave))
                return Expect("Lift ride: found the 24 m eave underside", false);
            player.Teleport(onEave, Vector3.back);
            const float dt = 1f / 60f;
            int exposed = 0;
            float t2 = 0f;
            for (; t2 < WorldSceneBuilder.LiftPeriod * 1.5f; t2 += dt)
            {
                mover.Advance(dt);
                Physics.SyncTransforms();
                // Step onto the lift (south), then hold still while it rises.
                Vector3 input = player.Position.z > 40.3f ? Vector3.back : Vector3.zero;
                player.Tick(dt, input, false);
                if (player.Presence == Kagemichi.Player.ShadowPresence.Exposed) exposed++;
                if (goal.Check(player.Position)) break;
            }
            lift.transform.position = liftStart;
            Physics.SyncTransforms();
            Log($"  lift ride: {(goal.Reached ? "reached the crown" : "did not arrive")} after {t2:F1}s at {player.Position:F2}, exposed frames {exposed}");
            ok &= Expect("Lift ride: carried from the 24 m eaves to the goal under the crown", goal.Reached);
            ok &= Expect("Lift ride: never exposed", exposed == 0);
            return ok;
        }

        static bool Connected(SurfaceWalker w, SurfacePoint a, SurfacePoint b)
            => ShadowRegionMapper.AreConnected(w, a, b, Cell, MaxNodes);

        /// <summary>Component label per point (-1 = point is lit). Points in one flood fill share a label.</summary>
        static int[] Label(SurfaceWalker w, List<SurfacePoint> points)
        {
            var lab = Enumerable.Repeat(-2, points.Count).ToArray();
            int comp = 0;
            var mapper = new ShadowRegionMapper(w) { CellSize = Cell, MaxNodes = MaxNodes };
            for (int i = 0; i < points.Count; i++)
            {
                if (lab[i] != -2) continue;
                if (!w.IsShadowed(points[i])) { lab[i] = -1; continue; }
                mapper.Begin(points[i]);
                mapper.RunToCompletion();
                lab[i] = comp;
                for (int j = i + 1; j < points.Count; j++)
                    if (lab[j] == -2 && mapper.ContainsNear(points[j], Cell * 1.1f)) lab[j] = comp;
                if (mapper.HitNodeLimit) Debug.LogWarning($"[Kagemichi] flood fill hit the node limit at point {i}");
                comp++;
            }
            return lab;
        }

        static string Groups(int[] lab, List<string> names)
        {
            var groups = lab.Select((l, i) => (l, i)).Where(x => x.l >= 0).GroupBy(x => x.l)
                .Select(g => "{" + string.Join(" ", g.Select(x => names[x.i])) + "}");
            var lit = lab.Select((l, i) => (l, i)).Where(x => x.l == -1).Select(x => names[x.i]).ToList();
            return string.Join(" ", groups) + (lit.Count > 0 ? "  lit: " + string.Join(" ", lit) : "");
        }

        static string Clock(float t)
        {
            int minutes = Mathf.FloorToInt(Mathf.Repeat(t, 1f) * 720f + 0.001f) % 720;
            return $"{6 + minutes / 60:00}:{minutes % 60:00}";
        }

        static void Captures()
        {
            var cam = Object.FindAnyObjectByType<Camera>();
            Vector3 p = cam.transform.position;
            Quaternion q = cam.transform.rotation;
            void Shot(string name, Vector3 pos, Vector3 look)
            {
                cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
                Phase1Verification.Capture(cam, name);
            }
            Shot("world_overview", new Vector3(-55f, 55f, -60f), new Vector3(0f, 0f, 10f));
            Shot("world_from_market", new Vector3(-40f, 4f, -40f), new Vector3(0f, 12f, 20f));
            Shot("world_alley_tower", new Vector3(-45f, 22f, 8f), new Vector3(-10f, 10f, 40f));
            Shot("world_windmills", new Vector3(10f, 14f, -14f), new Vector3(26f, 6f, 10f));
            cam.transform.SetPositionAndRotation(p, q);
        }
    }
}
