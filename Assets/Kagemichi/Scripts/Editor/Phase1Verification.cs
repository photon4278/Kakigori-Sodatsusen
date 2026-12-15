using System.Collections.Generic;
using System.IO;
using System.Text;
using Kagemichi.CameraRig;
using Kagemichi.Core;
using Kagemichi.Interaction;
using Kagemichi.Movement;
using Kagemichi.Player;
using Kagemichi.Shadows;
using Kagemichi.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Scene-level verification of the Phase 1 plaza without entering play mode:
    ///  1. Route simulation: holds "W" from start A, driving the real controller + camera + visual, and
    ///     checks that the shadow climbs G's wall, crosses onto the bridge ceiling and reaches goal B.
    ///  2. Connectivity checks: awning folded/extended, sliding sign near/far, the 0.5 m lit gap.
    ///  3. Screenshots (Screenshots/ in the project root) of the overview and of each route stage.
    /// Menu: Kagemichi / 3. Verify Phase 1 Scene. Also run by the batch entry point.
    /// </summary>
    public static class Phase1Verification
    {
        const float Dt = 1f / 60f;
        static readonly StringBuilder report = new StringBuilder();

        public static string ScreenshotDir => Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Screenshots");

        [MenuItem("Kagemichi/3. Verify Phase 1 Scene", priority = 3)]
        public static bool Run()
        {
            report.Clear();
            Directory.CreateDirectory(ScreenshotDir);
            EditorSceneManager.OpenScene(Phase1SceneBuilder.ScenePath);
            Physics.SyncTransforms();

            var shadow = Object.FindAnyObjectByType<ShadowSystem>();
            var sun = Object.FindAnyObjectByType<SunController>();
            var player = Object.FindAnyObjectByType<ShadowPlayerController>();
            var visual = Object.FindAnyObjectByType<PlayerVisual>();
            var cam = Object.FindAnyObjectByType<ShadowFollowCamera>();
            var goal = GameObject.Find("Goal_B").GetComponent<GoalZone>();
            var awning = Object.FindAnyObjectByType<AwningToggle>();
            var sign = GameObject.Find("SlidingSign");

            sun.Apply();
            shadow.Build();
            Log($"Sun t={sun.TimeOfDay:F2} dirToSun={sun.DirectionToSun:F3} elevation={sun.CurrentElevation:F1}");

            bool ok = true;
            ok &= ConnectivityChecks(shadow, awning, sign);

            CaptureOverview(cam.GetComponent<Camera>());

            var haven = GameObject.Find("Haven_UnderBridge").GetComponent<ShadowHaven>();
            haven.Register(); // OnEnable does not run in edit mode
            haven.ResetActivation();

            ok &= RouteSimulation(shadow, player, visual, cam, goal);
            ok &= Expect("Route: passing under the bridge activated the haven", haven.Activated, true);
            ok &= DaySweep(shadow, sun, haven);
            ok &= PuzzleCourtChecks(shadow, sun, player, visual, cam);
            ok &= SmallWorldChecks(shadow, sun, player, visual, cam, awning);

            File.WriteAllText(Path.Combine(ScreenshotDir, "verification_report.txt"), report.ToString());
            Debug.Log("[Kagemichi] Verification " + (ok ? "PASSED" : "FAILED") + "\n" + report);
            // Leave the scene file untouched on disk.
            EditorSceneManager.OpenScene(Phase1SceneBuilder.ScenePath);
            return ok;
        }

        static bool ConnectivityChecks(ShadowSystem shadow, AwningToggle awning, GameObject sign)
        {
            SurfaceWalker w = shadow.Walker;
            var a = new SurfacePoint(Phase1SceneBuilder.StartA, Vector3.up);
            var pa = new SurfacePoint(Phase1SceneBuilder.PaShadowPoint, Vector3.up);
            var pb = new SurfacePoint(Phase1SceneBuilder.PbShadowPoint, Vector3.up);
            var pw = new SurfacePoint(Phase1SceneBuilder.PwShadowPoint, Vector3.up);
            var goal = new SurfacePoint(Phase1SceneBuilder.GoalB, Vector3.down);
            bool ok = true;

            ok &= Expect("Start A is in shadow", w.IsShadowed(a), true);
            ok &= Expect("Pa shadow point is shadowed", w.IsShadowed(pa), true);
            ok &= Expect("Pb shadow point is shadowed", w.IsShadowed(pb), true);
            ok &= Expect("Pw shadow point is shadowed", w.IsShadowed(pw), true);

            ok &= Expect("A -> goal B (ceiling) connected via wall", Connected(w, a, goal), true);

            awning.SetExtended(false, true);
            Physics.SyncTransforms();
            ok &= Expect("Awning folded: A -> Pa NOT connected", Connected(w, a, pa), false);
            awning.SetExtended(true, true);
            Physics.SyncTransforms();
            ok &= Expect("Awning extended: A -> Pa connected", Connected(w, a, pa), true);
            ok &= Expect("Awning extended: A -> Pb NOT connected (0.5 m lit gap)", Connected(w, a, pb), false);
            awning.SetExtended(false, true);

            Vector3 signStart = sign.transform.position;
            Physics.SyncTransforms();
            ok &= Expect("Sign at bridging position: A -> Pw connected", Connected(w, a, pw), true);
            sign.transform.position = signStart + Phase1SceneBuilder.SignOffset;
            Physics.SyncTransforms();
            ok &= Expect("Sign moved away: A -> Pw NOT connected", Connected(w, a, pw), false);
            sign.transform.position = signStart;
            Physics.SyncTransforms();
            return ok;
        }

        static bool Connected(SurfaceWalker w, SurfacePoint a, SurfacePoint b)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool r = ShadowRegionMapper.AreConnected(w, a, b, 0.4f, 40000);
            Log($"    (flood fill {sw.ElapsedMilliseconds} ms)");
            return r;
        }

        static bool RouteSimulation(ShadowSystem shadow, ShadowPlayerController player, PlayerVisual visual, ShadowFollowCamera cam, GoalZone goal)
        {
            player.Initialize(shadow.Query, shadow.Walker);
            player.SetCameraRig(cam);
            if (!player.SnapToSurface()) { Log("FAIL: player could not snap to surface"); return false; }
            visual.SnapToPlayer();
            cam.SnapToTarget();
            goal.ResetGoal();

            var transitions = new List<string>();
            player.SurfaceTransition += s => transitions.Add($"{s.kind} {Name(s.from.normal)}->{Name(s.to.normal)} at {s.to.position:F2}");
            Camera camera = cam.GetComponent<Camera>();

            bool wasOnWall = false, wasOnCeiling = false, everExposed = false;
            bool shotWall = false, shotCeiling = false;
            Capture(camera, "route_0_start");

            float t = 0f;
            for (; t < 20f; t += Dt)
            {
                Vector3 move = player.ComputeDesiredMove(new Vector2(0f, 1f));
                player.Tick(Dt, move, false);
                visual.ManualUpdate(Dt);
                cam.ManualUpdate(Dt, Vector2.zero, 0f);

                if (player.Presence == ShadowPresence.Exposed) everExposed = true;
                Vector3 n = player.SurfaceNormal;
                if (Mathf.Abs(n.y) < 0.3f) wasOnWall = true;
                if (n.y < -0.9f) wasOnCeiling = true;

                if (wasOnWall && !shotWall && player.Position.y > 2.5f) { Capture(camera, "route_1_wall"); shotWall = true; }
                if (wasOnCeiling && !shotCeiling && player.Position.z > 5.5f) { Capture(camera, "route_2_ceiling"); shotCeiling = true; }
                if (Mathf.Repeat(t, 1f) < Dt) Log($"  t={t:F1}s pos={player.Position:F2} n={Name(n)} presence={player.Presence}");
                if (goal.Check(player.Position)) break;
            }
            // Let the camera settle for the final shot.
            for (int i = 0; i < 90; i++) { visual.ManualUpdate(Dt); cam.ManualUpdate(Dt, Vector2.zero, 0f); }
            Capture(camera, "route_3_goal");

            foreach (string s in transitions) Log("  transition: " + s);
            bool ok = true;
            ok &= Expect("Route: climbed a wall", wasOnWall, true);
            ok &= Expect("Route: reached a ceiling", wasOnCeiling, true);
            ok &= Expect("Route: never exposed on the way", everExposed, false);
            ok &= Expect($"Route: reached goal B (t={t:F1}s)", goal.Reached, true);
            return ok;
        }

        /// <summary>
        /// Steps the sun through a whole day (24 samples) and reports which routes are open at each hour.
        /// Informational for level design, plus one hard check: the haven must be shaded at every hour.
        /// </summary>
        static bool DaySweep(ShadowSystem shadow, SunController sun, ShadowHaven haven)
        {
            float saved = sun.TimeOfDay;
            SurfaceWalker w = shadow.Walker;
            var a = new SurfacePoint(Phase1SceneBuilder.StartA, Vector3.up);
            var goal = new SurfacePoint(Phase1SceneBuilder.GoalB, Vector3.down);
            SurfacePoint h = haven.Point;
            bool havenAlways = true;
            int openHours = 0;

            Log("Day sweep:  time  period  elev | A shaded | A->B open | haven shaded");
            for (int i = 0; i < 24; i++)
            {
                sun.TimeOfDay = i / 24f;
                bool aShaded = w.IsShadowed(a);
                bool open = aShaded && ShadowRegionMapper.AreConnected(w, a, goal, 0.4f, 40000);
                bool hShaded = w.IsShadowed(h);
                havenAlways &= hShaded;
                if (open) openHours++;
                Log($"  {sun.ClockText} {sun.Period,-9} {sun.CurrentElevation,5:F1} | {Mark(aShaded)} | {Mark(open)} | {Mark(hShaded)}");
            }
            sun.TimeOfDay = saved;
            Log($"  A->B open in {openHours}/24 samples");
            return Expect("Haven under the bridge is shaded at every hour", havenAlways, true);
        }

        static string Mark(bool b) => b ? "yes" : " - ";

        // ---------- Phase 3: puzzle court ----------

        static bool PuzzleCourtChecks(ShadowSystem shadow, SunController sun, ShadowPlayerController player,
            PlayerVisual visual, ShadowFollowCamera cam)
        {
            Log("--- Puzzle court (t=0.40) ---");
            sun.TimeOfDay = 0.4f;
            SurfaceWalker w = shadow.Walker;
            var a = new SurfacePoint(Phase1SceneBuilder.StartA, Vector3.up);
            var entry = new SurfacePoint(Phase1SceneBuilder.CourtEntry, Vector3.up);
            var p2 = new SurfacePoint(Phase1SceneBuilder.P2Point, Vector3.up);
            var r = new SurfacePoint(Phase1SceneBuilder.RPoint, Vector3.up);
            var rCeiling = new SurfacePoint(Phase1SceneBuilder.RCeiling, Vector3.down);
            var goalC = new SurfacePoint(Phase1SceneBuilder.GoalC, Vector3.down);
            var device = Object.FindAnyObjectByType<RotatingShadowDevice>();
            GameObject ferry = GameObject.Find("Ferry_Sail");
            Vector3 ferryStart = ferry.transform.position;
            bool ok = true;

            device.SetAngle(90f);
            Physics.SyncTransforms();
            ok &= Expect("Court entry (T north) reachable from A", Connected(w, a, entry), true);

            // Ferry: no single frozen position links the two sides; the player has to ride it.
            bool staticLink = false;
            for (int k = 0; k <= 6; k++)
            {
                ferry.transform.position = ferryStart + Phase1SceneBuilder.FerryOffset * (k / 6f);
                Physics.SyncTransforms();
                staticLink |= ShadowRegionMapper.AreConnected(w, entry, p2, 0.4f, 40000);
            }
            ferry.transform.position = ferryStart;
            Physics.SyncTransforms();
            ok &= Expect("Ferry: no frozen position links entry and P2 (must ride the moving shadow)", staticLink, false);
            ok &= FerryRide(shadow, player, visual, cam, ferry, ferryStart, p2);

            // Rotating plank.
            ok &= Expect("Plank at 90 deg: P2 -> R closed", Connected(w, p2, r), false);
            device.Interact(null);
            for (int i = 0; i < 300 && device.IsTurning; i++) device.Advance(Dt);
            device.Interact(null);
            for (int i = 0; i < 300 && device.IsTurning; i++) device.Advance(Dt);
            Physics.SyncTransforms();
            ok &= Expect($"Plank turned twice (E, E) to {device.CurrentAngle:F0} deg: P2 -> R open", Connected(w, p2, r), true);
            Capture(cam.GetComponent<Camera>(), "court_overview", new Vector3(-6f, 18f, 14f), new Vector3(0.55f, -0.55f, 0.62f));
            device.SetAngle(90f);
            Physics.SyncTransforms();

            // Sundial gate.
            ok &= Expect("R ceiling is shaded (pergola underside)", w.IsShadowed(rCeiling), true);
            ok &= Expect("Sundial at the start time (10:48): R -> goal C closed", Connected(w, rCeiling, goalC), false);
            Log("Sundial sweep (R ceiling -> goal C), 48 samples:");
            int open = 0;
            var sb = new StringBuilder("  open at:");
            for (int i = 0; i < 48; i++)
            {
                sun.TimeOfDay = i / 48f;
                if (ShadowRegionMapper.AreConnected(w, rCeiling, goalC, 0.4f, 40000))
                {
                    open++;
                    sb.Append(' ').Append(sun.ClockText);
                }
            }
            Log(sb.ToString());
            sun.TimeOfDay = 0.4f;
            ok &= Expect($"Sundial gate opens at some hours ({open}/48)", open > 0, true);
            ok &= Expect("Sundial gate is closed at other hours", open < 48, true);
            return ok;
        }

        // ---------- Phase 4: one small connected world, start A -> final goal, two routes ----------

        static bool SmallWorldChecks(ShadowSystem shadow, SunController sun, ShadowPlayerController player,
            PlayerVisual visual, ShadowFollowCamera cam, AwningToggle awning)
        {
            Log("--- Small world: start A -> final goal (kiosk) ---");
            SurfaceWalker w = shadow.Walker;
            var a = new SurfacePoint(Phase1SceneBuilder.StartA, Vector3.up);
            var goal = new SurfacePoint(Phase1SceneBuilder.GoalC, Vector3.down);
            var entry = new SurfacePoint(Phase1SceneBuilder.CourtEntry, Vector3.up);
            var rCeiling = new SurfacePoint(Phase1SceneBuilder.RCeiling, Vector3.down);
            var device = Object.FindAnyObjectByType<RotatingShadowDevice>();
            bool ok = true;

            // Nothing operated: the goal is not reachable at the start time.
            sun.TimeOfDay = 0.4f;
            awning.SetExtended(false, true);
            device.SetAngle(90f);
            Physics.SyncTransforms();
            ok &= Expect("No devices used, 10:48: A -> final goal closed", Connected(w, a, goal), false);

            // Route 2 (arcade): needs only the awning; robust while the player walks there (10:48-11:30).
            foreach (float t in new[] { 0.40f, 0.4167f, 0.4333f, 0.45f })
            {
                sun.TimeOfDay = t;
                awning.SetExtended(true, true);
                Physics.SyncTransforms();
                bool open = ShadowRegionMapper.AreConnected(w, a, goal, 0.4f, 60000);
                awning.SetExtended(false, true);
                Physics.SyncTransforms();
                bool closedWithout = !ShadowRegionMapper.AreConnected(w, a, goal, 0.4f, 60000);
                ok &= Expect($"Route 2 at {sun.ClockText}: awning out -> goal open, awning in -> closed", open && closedWithout, true);
            }

            // Route 1 (puzzle court) does not use the awning: its links hold with the awning folded.
            foreach (float t in new[] { 0.40f, 0.4167f, 0.4333f, 0.45f })
            {
                sun.TimeOfDay = t;
                ok &= Expect($"Route 1 at {sun.ClockText}: A -> court entry (awning folded)", ShadowRegionMapper.AreConnected(w, a, entry, 0.4f, 60000), true);
            }
            sun.TimeOfDay = 0.7f;
            Physics.SyncTransforms();
            ok &= Expect($"Route 1 at {sun.ClockText}: R pergola -> final goal via the sundial (awning folded)",
                ShadowRegionMapper.AreConnected(w, rCeiling, goal, 0.4f, 60000), true);
            sun.TimeOfDay = 0.4f;
            Physics.SyncTransforms();

            ok &= Route2Bot(shadow, player, visual, cam, awning);
            awning.SetExtended(false, true);
            device.SetAngle(90f);
            Physics.SyncTransforms();
            return ok;
        }

        /// <summary>
        /// Plays route 2 from start A like a player would: walk to the awning, press E, follow waypoints
        /// through the shadows and climb to the goal on the kiosk ceiling. Input each frame = direction to
        /// the next waypoint projected onto the current surface (works on floors, walls and ceilings).
        /// </summary>
        static bool Route2Bot(ShadowSystem shadow, ShadowPlayerController player, PlayerVisual visual,
            ShadowFollowCamera cam, AwningToggle awning)
        {
            var goalZone = GameObject.Find("Goal_C").GetComponent<GoalZone>();
            goalZone.ResetGoal();
            awning.SetExtended(false, true);
            Physics.SyncTransforms();
            shadow.Walker.TryProjectToSurface(Phase1SceneBuilder.StartA + Vector3.up * 0.5f, Vector3.up, 1f, out SurfacePoint start);
            player.Teleport(start, Vector3.right);
            visual.SnapToPlayer();
            cam.SnapToTarget();
            Camera camera = cam.GetComponent<Camera>();

            // (target, arrival tolerance, action on arrival)
            var steps = new List<(Vector3 target, float tol, System.Action arrive)>
            {
                (Phase1SceneBuilder.AwningAnchor, 0.6f, () =>
                {
                    if (Vector3.Distance(player.Position, awning.InteractionPosition) <= awning.InteractionRadius)
                    {
                        awning.Interact(player);          // E
                        awning.SetExtended(true, true);   // finish the slide (Update does not run in edit mode)
                        Physics.SyncTransforms();
                        Log("  bot: pressed E at the awning");
                    }
                }),
                (new Vector3(5.0f, 0f, 5.5f), 0.5f, null),
                (new Vector3(8.3f, 0f, 6.5f), 0.5f, null),
                (Phase1SceneBuilder.PaShadowPoint, 0.5f, () => Capture(camera, "world_route2_pa")),
                (new Vector3(12.85f, 0f, 15.2f), 0.6f, () => Capture(camera, "world_route2_arcade")),
                (new Vector3(14.9f, 0f, 19.5f), 0.6f, null),
                // Kiosk post: stand on its north side (in the arcade's shadow), walk into its shaded north
                // face, climb to the kiosk ceiling.
                (new Vector3(15.9f, 0f, 21.45f), 0.12f, null),
                (new Vector3(15.9f, 2.2f, 21.3f), 0.3f, () => Capture(camera, "world_route2_post")),
                (Phase1SceneBuilder.GoalC, 0.4f, null),
            };

            float t = 0f, limit = 90f;
            int exposed = 0;
            for (int i = 0; i < steps.Count && t < limit; i++)
            {
                var (target, tol, arrive) = steps[i];
                Vector3 lastPos = player.Position;
                float stuck = 0f;
                while (t < limit)
                {
                    if (Vector3.Distance(player.Position, target) <= tol || goalZone.Check(player.Position)) break;
                    Vector3 to = Vector3.ProjectOnPlane(target - player.Position, player.SurfaceNormal);
                    player.Tick(Dt, to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.zero, false);
                    visual.ManualUpdate(Dt);
                    cam.ManualUpdate(Dt, Vector2.zero, 0f);
                    if (player.Presence == ShadowPresence.Exposed) exposed++;
                    t += Dt;
                    stuck = Vector3.Distance(player.Position, lastPos) < 0.01f ? stuck + Dt : 0f;
                    lastPos = player.Position;
                    if (stuck > 3f)
                    {
                        Log($"  bot: stuck before waypoint {i} {target:F1} at {player.Position:F2} n={Name(player.SurfaceNormal)} blocked={player.LastBlockedStep.blockReason}");
                        break;
                    }
                }
                Log($"  bot: waypoint {i} {target:F1} -> at {player.Position:F2} ({Name(player.SurfaceNormal)}) t={t:F1}s");
                arrive?.Invoke();
                if (stuck > 3f || goalZone.Reached) break;
            }
            for (int i = 0; i < 90; i++) { visual.ManualUpdate(Dt); cam.ManualUpdate(Dt, Vector2.zero, 0f); }
            Capture(camera, "world_route2_goal");
            bool ok = Expect($"Route 2 playthrough: A -> final goal by bot ({t:F1}s)", goalZone.Reached, true);
            ok &= Expect("Route 2 playthrough: never exposed", exposed == 0, true);
            return ok;
        }

        /// <summary>Scripted rider: from the entry, keep pushing north while the sail's shadow moves.</summary>
        static bool FerryRide(ShadowSystem shadow, ShadowPlayerController player, PlayerVisual visual, ShadowFollowCamera cam,
            GameObject ferry, Vector3 ferryStart, SurfacePoint p2)
        {
            var mover = ferry.GetComponent<MovingShadowCaster>();
            ferry.transform.position = ferryStart;
            Physics.SyncTransforms();
            if (!shadow.Walker.TryProjectToSurface(Phase1SceneBuilder.CourtEntry + Vector3.up * 0.5f, Vector3.up, 1f, out SurfacePoint start))
            {
                Log("FAIL: entry not on a surface");
                return false;
            }
            player.Teleport(start, Vector3.forward);
            visual.SnapToPlayer();
            cam.SnapToTarget();
            int exposedFrames = 0;
            bool shot = false;
            float t = 0f;
            for (; t < Phase1SceneBuilder.FerryPeriod * 1.5f; t += Dt)
            {
                mover.Advance(Dt);
                Physics.SyncTransforms();
                player.Tick(Dt, Vector3.forward, false);
                visual.ManualUpdate(Dt);
                cam.ManualUpdate(Dt, Vector2.zero, 0f);
                if (player.Presence == ShadowPresence.Exposed) exposedFrames++;
                if (!shot && player.Position.z > 23f)
                {
                    Capture(cam.GetComponent<Camera>(), "court_ferry_ride");
                    shot = true;
                }
                if (player.Position.z > 29f) break;
            }
            ferry.transform.position = ferryStart;
            Physics.SyncTransforms();
            Log($"  ferry ride: end pos {player.Position:F2} after {t:F1}s, exposed frames {exposedFrames}");
            bool arrived = player.Position.z > 29f && shadow.Walker.IsShadowed(player.Current);
            bool ok = Expect("Ferry: rider crossed the lit square inside the moving shadow", arrived, true);
            ok &= Expect("Ferry: rider was never exposed", exposedFrames == 0, true);
            return ok;
        }

        static void Capture(Camera camera, string name, Vector3 position, Vector3 forward)
        {
            Vector3 p = camera.transform.position;
            Quaternion q = camera.transform.rotation;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            Capture(camera, name);
            camera.transform.SetPositionAndRotation(p, q);
        }

        static void CaptureOverview(Camera camera)
        {
            Vector3 p = camera.transform.position;
            Quaternion r = camera.transform.rotation;
            camera.transform.SetPositionAndRotation(new Vector3(22f, 26f, -20f), Quaternion.LookRotation(new Vector3(-0.55f, -0.62f, 0.75f)));
            Capture(camera, "overview_se");
            camera.transform.SetPositionAndRotation(new Vector3(-14f, 14f, 24f), Quaternion.LookRotation(new Vector3(0.55f, -0.5f, -0.7f)));
            Capture(camera, "overview_nw");
            camera.transform.SetPositionAndRotation(p, r);
        }

        /// <summary>Renders a camera into a PNG under Screenshots/.</summary>
        public static void Capture(Camera camera, string name, int width = 1600, int height = 900)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            RenderTexture prevTarget = camera.targetTexture;
            camera.targetTexture = rt;
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(camera, request))
                RenderPipeline.SubmitRenderRequest(camera, request);
            else
                camera.Render();

            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            camera.targetTexture = prevTarget;

            File.WriteAllBytes(Path.Combine(ScreenshotDir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        static bool Expect(string label, bool actual, bool expected)
        {
            bool pass = actual == expected;
            Log($"{(pass ? "PASS" : "FAIL")}: {label} (got {actual})");
            return pass;
        }

        static string Name(Vector3 n) => n.y > 0.7f ? "floor" : n.y < -0.7f ? "ceiling" : "wall";

        static void Log(string s) => report.AppendLine(s);
    }
}
