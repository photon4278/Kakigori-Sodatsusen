using System.Collections.Generic;
using Kagemichi.CameraRig;
using Kagemichi.Core;
using Kagemichi.Input;
using Kagemichi.Interaction;
using Kagemichi.Player;
using Kagemichi.Shadows;
using Kagemichi.UI;
using Kagemichi.Visualization;
using Kagemichi.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Builds the Phase 1 test plaza procedurally (Kagemichi / 2. Build Phase 1 Scene).
    ///
    /// Geometry is laid out for the starting sun (t = 0.40: from the south-south-west, elevation ~51 deg),
    /// i.e. shadows fall toward +Z / slightly +X. Horizontal shadow offset per metre of height there is
    /// about (0.32, 0, 0.75). Stations:
    ///  S1 Gate house G + start A ............ connected floor shadow, floor -> wall (G north face)
    ///  S2 Bridge slab + tower T + goal B .... wall -> ceiling -> (goal on the ceiling) -> wall (T south face)
    ///  S3 Awning + pillars Pa / Pb (east) ... E extends the awning; its shadow links G's shadow to Pa's.
    ///                                         Pa and Pb shadows are separated by a 0.5 m lit gap (never connected).
    ///  S4 Sliding sign + pillar Pw (west) ... moving shadow periodically links / unlinks G and Pw.
    ///  S5 The sun moves (12 min day): every connection above changes over time.
    /// </summary>
    public static class Phase1SceneBuilder
    {
        public const string ScenePath = KagemichiProjectSetup.Root + "/Scenes/Phase1_ShadowPrototype.unity";

        // Key positions (shared with the verification tool).
        public static readonly Vector3 StartA = new Vector3(-0.8f, 0f, 4.5f);
        public static readonly Vector3 GoalB = new Vector3(0f, 5f, 8f);        // underside of the bridge slab
        public static readonly Vector3 HavenPoint = new Vector3(0f, 5f, 4.5f); // also on the underside
        public static readonly Vector3 PaShadowPoint = new Vector3(9.6f, 0f, 6.5f);
        public static readonly Vector3 PbShadowPoint = new Vector3(11.5f, 0f, 6.0f);
        public const float PillarYawDegrees = 23f;

        // ---------- Phase 3 puzzle court (north of tower T) ----------
        // Floor shadow offset per metre of height at the start time t = 0.40.
        public static readonly Vector3 ShadowPerMetre = new Vector3(0.3145f, 0f, 0.7407f);
        public static readonly Vector3 CourtEntry = new Vector3(2f, 0f, 18f);          // in T's shadow
        public static readonly Vector3 FerryOffset = new Vector3(0f, 0f, 8f);
        public const float FerryHeight = 5.5f;
        public const float FerryPeriod = 24f;
        public static readonly Vector3 P2Point = new Vector3(3f, 0f, 30.5f);           // P2 pergola shadow
        public static readonly Vector3 RPoint = new Vector3(10.5f, 0f, 30.5f);         // R pergola shadow
        public static readonly Vector3 RCeiling = new Vector3(9.24f, 4f, 27.29f);      // R roof underside
        public static readonly Vector3 GoalC = new Vector3(17.0f, 2.5f, 22.3f);          // kiosk roof underside
        public const float PlankHeight = 4.8f;

        // ---------- Phase 4: arcade (second route to the final goal) ----------
        // Lies along the starting shadow direction (yaw 23 deg) from Pa's shadow strip to the kiosk.
        // Its floor shadow overlaps Pa's strip at one end and the kiosk's post at the other.
        public static readonly Vector3 ArcadeCenter = new Vector3(11.905f, 0f, 12.97f);
        public const float ArcadeYaw = 23f, ArcadeWidth = 1.75f, ArcadeLength = 14f, ArcadeHeight = 3f;
        public static readonly Vector3 AwningAnchor = new Vector3(4.2f, 0f, 3.3f);
        public static readonly Vector3 PaCenter = new Vector3(8.5f, 3f, 4f);
        // 2.0 m across the shadow direction: 1.5 m pillar + 0.5 m gap.
        public static readonly Vector3 PbCenter = PaCenter + new Vector3(0.92f, 0f, -0.39f) * 2.0f;
        public static readonly Vector3 PwShadowPoint = new Vector3(-7.5f, 0f, 10f);
        public static readonly Vector3 SignOffset = new Vector3(-4f, 0f, 0f);

        [MenuItem("Kagemichi/2. Build Phase 1 Scene", priority = 2)]
        public static void Build()
        {
            KagemichiProjectSetup.SetupAll();
            KagemichiProjectSetup.EnsureFolder(KagemichiProjectSetup.Root + "/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Material sand = KagemichiProjectSetup.Get("Sand");
            Material stone = KagemichiProjectSetup.Get("Stone");
            Material terracotta = KagemichiProjectSetup.Get("Terracotta");
            Material canopyMat = KagemichiProjectSetup.Get("Canopy");
            Material distant = KagemichiProjectSetup.Get("Distant");

            Light light = CreateLighting(70f, 190f);

            // ---------- World ----------
            var world = new GameObject("World").transform;
            Box("Ground", world, new Vector3(0f, -0.5f, 0f), new Vector3(140f, 1f, 140f), sand);

            // S1 / S2
            Box("G_GateHouse", world, new Vector3(0f, 4f, 0f), new Vector3(6f, 8f, 6f), stone);
            Box("BridgeSlab", world, new Vector3(0f, 5.25f, 7f), new Vector3(3f, 0.5f, 8.2f), terracotta);
            Box("T_Tower", world, new Vector3(0f, 5f, 12.5f), new Vector3(4f, 10f, 3f), stone);

            // S3 awning + pillars
            // Pa / Pb are yawed to line up with the starting shadow direction and placed side by side across
            // it, so their shadows are two parallel strips with a constant 0.5 m lit gap (at the start time;
            // as the sun turns, the strips swing and may touch - by design).
            Quaternion pillarYaw = Quaternion.Euler(0f, PillarYawDegrees, 0f);
            Box("Pa_Pillar", world, PaCenter, new Vector3(1.5f, 6f, 1.5f), stone).transform.rotation = pillarYaw;
            Box("Pb_Pillar_LitGap", world, PbCenter, new Vector3(1.5f, 6f, 1.5f), stone).transform.rotation = pillarYaw;
            var stall = new GameObject("AwningStall").transform;
            stall.SetParent(world, false);
            Box("Post_S", stall, new Vector3(3.74f, 2f, 1.82f), new Vector3(0.15f, 4f, 0.15f), terracotta);
            Box("Post_N", stall, new Vector3(3.74f, 2f, 4.82f), new Vector3(0.15f, 4f, 0.15f), terracotta);
            Box("Rail", stall, new Vector3(3.74f, 4.05f, 3.32f), new Vector3(0.22f, 0.2f, 3.2f), terracotta);
            var pivot = new GameObject("CanopyPivot").transform;
            pivot.SetParent(stall, false);
            pivot.position = new Vector3(3.74f, 4.0f, 3.32f);
            var canopy = Box("Canopy", pivot, Vector3.zero, Vector3.one, canopyMat);
            canopy.transform.localPosition = new Vector3(1.93f, 0f, 0f);
            canopy.transform.localScale = new Vector3(3.86f, 0.12f, 3.0f);
            var anchor = new GameObject("InteractAnchor").transform;
            anchor.SetParent(stall, false);
            anchor.position = new Vector3(4.2f, 0f, 3.3f);
            var awning = stall.gameObject.AddComponent<AwningToggle>();
            SetRef(awning, "canopyPivot", pivot);
            SetRef(awning, "interactionAnchor", anchor);
            SetBool(awning, "startExtended", false);
            pivot.localScale = new Vector3(0.06f, 1f, 1f);

            // S4 moving sign + west pillar
            Box("Pw_Pillar", world, new Vector3(-8f, 3f, 8f), new Vector3(1.5f, 6f, 1.5f), stone);
            var sign = Box("SlidingSign", world, new Vector3(-5.275f, 3.2f, 5.2f), new Vector3(7.45f, 0.4f, 2.5f), terracotta);
            var rb = sign.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var mover = sign.AddComponent<MovingShadowCaster>();
            SetVector(mover, "offset", SignOffset);
            SetFloat(mover, "period", 20f);

            BuildPuzzleCourt(world, stone, terracotta, canopyMat);
            BuildArcade(world, stone, terracotta);

            // Distant city silhouettes (visible from the plaza, outside the play space).
            var far = new GameObject("DistantCity").transform;
            far.SetParent(world, false);
            var rng = new System.Random(7);
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f + 0.2f;
                float r = 48f + (float)rng.NextDouble() * 16f;
                float h = 6f + (float)rng.NextDouble() * 18f;
                float w = 5f + (float)rng.NextDouble() * 6f;
                Box($"Far_{i:00}", far, new Vector3(Mathf.Sin(a) * r, h * 0.5f, Mathf.Cos(a) * r), new Vector3(w, h, w * 0.8f), distant)
                    .transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 90f, 0f);
            }
            Box("Far_SunTower", far, new Vector3(-20f, 20f, 70f), new Vector3(5f, 40f, 5f), stone); // future goal on the horizon

            // ---------- Markers ----------
            var markers = new GameObject("Markers").transform;
            var startDisc = Primitive(PrimitiveType.Cylinder, "Start_A", markers, StartA + Vector3.up * 0.01f, new Vector3(1.2f, 0.005f, 1.2f), KagemichiProjectSetup.Get("StartMarker"), false);
            startDisc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var goalGo = new GameObject("Goal_B");
            goalGo.transform.SetParent(markers, false);
            goalGo.transform.position = GoalB;
            var goalMarker = Primitive(PrimitiveType.Sphere, "GoalMarker", goalGo.transform, GoalB + Vector3.down * 0.45f, Vector3.one * 0.35f, KagemichiProjectSetup.Get("GoalMarker"), false);
            goalMarker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var goal = goalGo.AddComponent<GoalZone>();
            SetRef(goal, "marker", goalMarker.transform);
            SetString(goal, "displayName", "중간 표식 · 다리 천장");

            // Haven: the underside of the bridge is a ceiling, so it is shaded at every hour. Reaching it
            // makes it the fallback recovery point when the sun sweeps over the player's whole trail.
            var haven = new GameObject("Haven_UnderBridge");
            haven.transform.SetParent(markers, false);
            haven.transform.SetPositionAndRotation(HavenPoint, Quaternion.Euler(180f, 0f, 0f)); // up = -Y
            haven.AddComponent<ShadowHaven>();

            CreateRig(light, StartA, Quaternion.LookRotation(Vector3.back), 0.4f, 180f);

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Kagemichi] Phase 1 scene built: {ScenePath}");
        }

        /// <summary>Directional sun + flat ambient + linear fog (shared by all scenes).</summary>
        internal static Light CreateLighting(float fogStart, float fogEnd)
        {
            var sunGo = new GameObject("Sun");
            var light = sunGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 1f;
            light.intensity = 2f;

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.40f, 0.42f, 0.48f);
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            RenderSettings.fogColor = new Color(0.78f, 0.86f, 0.93f);
            RenderSettings.sun = light;
            return light;
        }

        /// <summary>
        /// Systems (sun, shadow system, input, time, sense, debug, HUD, pause, physics sync), the player, its
        /// visual and the follow camera, fully wired. Every GoalZone already in the scene is pointed at the player.
        /// </summary>
        internal static ShadowPlayerController CreateRig(Light light, Vector3 start, Quaternion startRotation, float timeOfDay, float cameraYaw)
        {
            var systems = new GameObject("Systems");
            var sun = systems.AddComponent<SunController>();
            SetRef(sun, "sunLight", light);
            SetFloat(sun, "timeOfDay", timeOfDay);
            var shadow = systems.AddComponent<ShadowSystem>();
            SetRef(shadow, "sun", sun);
            var input = systems.AddComponent<PlayerInputReader>();
            var timeControls = systems.AddComponent<TimeControls>();
            var sense = systems.AddComponent<ShadowSenseView>();
            SetRef(sense, "markerMaterial", KagemichiProjectSetup.Get("SenseMarker"));
            var debug = systems.AddComponent<ShadowDebugOverlay>();
            SetRef(debug, "shadowSampleMaterial", KagemichiProjectSetup.Get("DebugShadowSample"));
            SetRef(debug, "litSampleMaterial", KagemichiProjectSetup.Get("DebugLitSample"));
            SetRef(debug, "lineMaterial", KagemichiProjectSetup.Get("DebugLine"));
            var hud = systems.AddComponent<GameHUD>();
            systems.AddComponent<PauseMenu>();
            systems.AddComponent<PhysicsSync>();
            sun.Apply();

            // ---------- Player ----------
            var playerGo = new GameObject("Player");
            playerGo.transform.SetPositionAndRotation(start, startRotation);
            var player = playerGo.AddComponent<ShadowPlayerController>();
            var interactor = playerGo.AddComponent<ShadowInteractor>();

            var visualGo = new GameObject("PlayerVisual");
            visualGo.transform.SetPositionAndRotation(start, startRotation);
            var figure = new GameObject("Figure").transform;
            figure.SetParent(visualGo.transform, false);
            Material shadowMat = KagemichiProjectSetup.Get("PlayerShadow");
            Primitive(PrimitiveType.Capsule, "Body", figure, Vector3.zero, Vector3.one, shadowMat, true)
                .transform.SetLocalPositionAndRotation(new Vector3(0f, 0.55f, 0f), Quaternion.identity);
            figure.Find("Body").localScale = new Vector3(0.38f, 0.4f, 0.32f);
            var head = Primitive(PrimitiveType.Sphere, "Head", figure, Vector3.zero, Vector3.one, shadowMat, true);
            head.transform.localPosition = new Vector3(0f, 1.13f, 0f);
            head.transform.localScale = Vector3.one * 0.3f;
            var visual = visualGo.AddComponent<PlayerVisual>();
            SetRef(visual, "player", player);
            SetRef(visual, "figure", figure);

            // ---------- Camera ----------
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.72f, 0.84f, 0.94f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 500f;
            cam.fieldOfView = 55f;
            camGo.AddComponent<AudioListener>();
            var follow = camGo.AddComponent<ShadowFollowCamera>();
            SetRef(follow, "player", player);
            SetRef(follow, "visual", visual);
            SetRef(follow, "input", input);
            SetFloat(follow, "initialYaw", cameraYaw);

            // ---------- Wiring ----------
            SetRef(player, "shadowSystem", shadow);
            SetRef(player, "cameraRig", follow);
            SetRef(player, "input", input);
            SetRef(interactor, "input", input);
            SetRef(timeControls, "sun", sun);
            SetRef(timeControls, "player", player);
            SetRef(timeControls, "input", input);
            SetRef(sense, "player", player);
            SetRef(sense, "shadowSystem", shadow);
            SetRef(sense, "input", input);
            SetRef(debug, "player", player);
            SetRef(debug, "shadowSystem", shadow);
            SetRef(debug, "input", input);
            SetRef(hud, "player", player);
            SetRef(hud, "interactor", interactor);
            SetRef(hud, "sun", sun);
            SetRef(hud, "senseView", sense);
            SetRef(hud, "timeControls", timeControls);
            foreach (var g in Object.FindObjectsByType<GoalZone>(FindObjectsSortMode.None)) SetRef(g, "player", player);
            return player;
        }

        /// <summary>Build settings: the full world first (if built), then the Phase 1 test scene.</summary>
        internal static void RegisterBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            if (System.IO.File.Exists(WorldSceneBuilder.ScenePath)) scenes.Add(new EditorBuildSettingsScene(WorldSceneBuilder.ScenePath, true));
            if (System.IO.File.Exists(ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>
        /// Phase 3 puzzle chain, entered from the shadow north of tower T:
        ///   T north --(ride the moving sail's shadow)--> P2 pergola
        ///   P2 --(E turns the plank until its shadow bridges)--> R pergola
        ///   R --(the gnomon's shadow points south-east only around 14:24)--> C kiosk, goal C on its ceiling.
        /// Each pergola roof underside is a ceiling (always shaded) and its thin posts are climbable.
        /// </summary>
        static void BuildPuzzleCourt(Transform world, Material stone, Material terracotta, Material canopyMat)
        {
            var court = new GameObject("PuzzleCourt").transform;
            court.SetParent(world, false);
            Transform markers = GameObject.Find("Markers") != null ? GameObject.Find("Markers").transform : court;

            // 1) Ferry sail: floating fabric whose floor shadow travels from T's shadow to P2's.
            //    Shadow rect at start: x[1.5,4.5] z[18.2,21.2]  -> sail = shadow - height * ShadowPerMetre.
            Vector3 ferryShadowCenter = new Vector3(3f, 0f, 19.7f);
            Vector3 ferryCenter = ferryShadowCenter - ShadowPerMetre * FerryHeight + Vector3.up * (FerryHeight + 0.075f);
            var ferry = Box("Ferry_Sail", court, ferryCenter, new Vector3(3f, 0.15f, 3f), canopyMat);
            var frb = ferry.AddComponent<Rigidbody>();
            frb.isKinematic = true;
            frb.useGravity = false;
            var ferryMover = ferry.AddComponent<MovingShadowCaster>();
            SetVector(ferryMover, "offset", FerryOffset);
            SetFloat(ferryMover, "period", FerryPeriod);

            // 2) P2 pergola: shadow x[1.5,4.5] z[28.5,32].
            Pergola("P2_Pergola", court, ShadowRectToRoof(new Vector2(1.5f, 28.5f), new Vector2(4.5f, 32f), 4f), 4f, terracotta);

            // 3) Rotating plank on a centre post. Placed at angle 0 (along X): shadow x[4,9.5] z[29.65,30.85]
            //    bridges P2 and R. Starts at 90 deg (closed).
            Vector3 plankShadowCenter = new Vector3(6.75f, 0f, 30.25f);
            Vector3 plankCenter = plankShadowCenter - ShadowPerMetre * PlankHeight + Vector3.up * (PlankHeight + 0.1f);
            Box("Plank_Post", court, new Vector3(plankCenter.x, PlankHeight * 0.5f, plankCenter.z), new Vector3(0.25f, PlankHeight, 0.25f), stone);
            var rotor = new GameObject("Plank_Rotor").transform;
            rotor.SetParent(court, false);
            rotor.position = plankCenter;
            var plank = Box("Plank", rotor, Vector3.zero, Vector3.one, canopyMat);
            plank.transform.localPosition = Vector3.zero;
            plank.transform.localScale = new Vector3(5.5f, 0.2f, 1.2f);
            var prb = rotor.gameObject.AddComponent<Rigidbody>();
            prb.isKinematic = true;
            prb.useGravity = false;
            var deviceGo = new GameObject("PlankDevice");
            deviceGo.transform.SetParent(court, false);
            var deviceAnchor = new GameObject("InteractAnchor").transform;
            deviceAnchor.SetParent(deviceGo.transform, false);
            deviceAnchor.position = new Vector3(3.5f, 0f, 30.5f); // inside P2's shadow
            var device = deviceGo.AddComponent<RotatingShadowDevice>();
            SetRef(device, "rotor", rotor);
            SetRef(device, "interactionAnchor", deviceAnchor);
            SetFloat(device, "startAngle", 90f);
            SetString(device, "prompt", "판자 돌리기");

            // 4) R pergola: shadow x[9,12] z[28.5,32].
            Pergola("R_Pergola", court, ShadowRectToRoof(new Vector2(9f, 28.5f), new Vector2(12f, 32f), 4f), 4f, terracotta);

            // 5) Gnomon: a 9 m sundial pillar beside R. Its shadow sweeps around the day and reaches C
            //    only when it points south-east (bearing 131 deg: sun in the north-west, t = 0.70, about 14:24).
            Box("Gnomon", court, new Vector3(11.24f, 4.5f, 27.3f), new Vector3(1f, 9f, 1f), stone);

            // 6) C kiosk: a low (2.5 m) pergola ~7.7 m south-east of the gnomon. Low, so its own shadow stays
            //    near it; far, so only the gnomon's long shadow can reach it, and only from one bearing.
            Pergola("C_Kiosk", court, new Rect(15.75f, 21.05f, 2.5f, 2.5f), 2.5f, terracotta);
            var goalC = new GameObject("Goal_C");
            goalC.transform.SetParent(markers, false);
            goalC.transform.position = GoalC;
            var goalCMarker = Primitive(PrimitiveType.Sphere, "GoalMarker", goalC.transform, GoalC + Vector3.down * 0.45f,
                Vector3.one * 0.35f, KagemichiProjectSetup.Get("GoalMarker"), true);
            var gz = goalC.AddComponent<GoalZone>();
            SetRef(gz, "marker", goalCMarker.transform);
            SetString(gz, "displayName", "최종 목적지 · 해시계 정자");
            SetBool(gz, "isFinal", true);

            // Beacon: a thin light pillar above the final goal, visible from the start plaza.
            var beacon = Primitive(PrimitiveType.Cylinder, "Beacon", goalC.transform, new Vector3(GoalC.x, 9f, GoalC.z),
                new Vector3(0.12f, 6.2f, 0.12f), KagemichiProjectSetup.Get("GoalMarker"), true);
            beacon.name = "FinalGoal_Beacon";

            // Havens on the pergola ceilings (always shaded checkpoints).
            foreach (Vector3 hp in new[] { new Vector3(1.74f, 4f, 27.29f), RCeiling })
            {
                var h = new GameObject("Haven_Pergola");
                h.transform.SetParent(markers, false);
                h.transform.SetPositionAndRotation(hp, Quaternion.Euler(180f, 0f, 0f));
                h.AddComponent<ShadowHaven>();
            }
        }

        /// <summary>Roof rectangle (x/z) whose floor shadow at the start time is the given rectangle.</summary>
        internal static Rect ShadowRectToRoof(Vector2 shadowMin, Vector2 shadowMax, float height)
        {
            Vector2 o = new Vector2(ShadowPerMetre.x, ShadowPerMetre.z) * height;
            return Rect.MinMaxRect(shadowMin.x - o.x, shadowMin.y - o.y, shadowMax.x - o.x, shadowMax.y - o.y);
        }

        /// <summary>A flat roof on four thin posts. rect is in x/z; the roof underside sits at height.</summary>
        internal static void Pergola(string name, Transform parent, Rect rect, float height, Material mat)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            const float thickness = 0.25f, post = 0.2f;
            Box("Roof", root, new Vector3(rect.center.x, height + thickness * 0.5f, rect.center.y),
                new Vector3(rect.width, thickness, rect.height), mat);
            float inset = post * 0.5f + 0.05f;
            foreach (Vector2 c in new[]
                     {
                         new Vector2(rect.xMin + inset, rect.yMin + inset), new Vector2(rect.xMax - inset, rect.yMin + inset),
                         new Vector2(rect.xMin + inset, rect.yMax - inset), new Vector2(rect.xMax - inset, rect.yMax - inset),
                     })
            {
                Box("Post", root, new Vector3(c.x, height * 0.5f, c.y), new Vector3(post, height, post), mat);
            }
        }

        /// <summary>
        /// Covered colonnade from Pa's shadow toward the kiosk. Its roof underside is a ceiling (always shaded)
        /// and, at midday, its floor is a shaded corridor. Reachable only once the awning links G to Pa.
        /// </summary>
        static void BuildArcade(Transform world, Material stone, Material terracotta)
        {
            var root = new GameObject("Arcade").transform;
            root.SetParent(world, false);
            root.SetPositionAndRotation(ArcadeCenter, Quaternion.Euler(0f, ArcadeYaw, 0f));

            const float thickness = 0.25f, post = 0.2f;
            Box("Roof", root, root.TransformPoint(new Vector3(0f, ArcadeHeight + thickness * 0.5f, 0f)),
                new Vector3(ArcadeWidth, thickness, ArcadeLength), terracotta);
            float px = ArcadeWidth * 0.5f - 0.15f;
            int bays = Mathf.CeilToInt((ArcadeLength - 0.3f) / 3.5f);
            for (int i = 0; i <= bays; i++)
            {
                float z = Mathf.Lerp(-ArcadeLength * 0.5f + 0.15f, ArcadeLength * 0.5f - 0.15f, (float)i / bays);
                foreach (float x in new[] { -px, px })
                    Box("Column", root, root.TransformPoint(new Vector3(x, ArcadeHeight * 0.5f, z)),
                        new Vector3(post, ArcadeHeight, post), stone);
            }
        }

        internal static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Kagemichi] {target.GetType().Name}.{field} not found"); return; }
            p.stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- helpers ----------

        internal static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = false;
            return go;
        }

        /// <summary>Primitive without collider (decor / player figure). Shadow casting off when noShadows.</summary>
        internal static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool noShadows)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            if (noShadows)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        internal static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Kagemichi] {target.GetType().Name}.{field} not found"); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Kagemichi] {target.GetType().Name}.{field} not found"); return; }
            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetBool(Object target, string field, bool value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Kagemichi] {target.GetType().Name}.{field} not found"); return; }
            p.boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetVector(Object target, string field, Vector3 value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Kagemichi] {target.GetType().Name}.{field} not found"); return; }
            p.vector3Value = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
