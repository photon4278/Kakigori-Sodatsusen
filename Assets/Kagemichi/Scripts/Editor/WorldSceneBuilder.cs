using System.Collections.Generic;
using Kagemichi.Interaction;
using Kagemichi.Player;
using Kagemichi.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static Kagemichi.EditorTools.Phase1SceneBuilder;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Builds the Phase 5 world: six connected areas around a central sundial (Kagemichi / 4. Build World).
    ///
    ///        [4] Vertical Alley (NW) ==viaduct==> [6] Sun Tower (N, in a pool) <==aqueduct== [3] Windmills
    ///                     alley gate                                                         |
    ///                          \    [2] Sundial Plaza (obelisk) ------- windmill gate -------+
    ///                     market arcade      |
    ///        [1] Tent Market (SW, start)      garden gate — [5] Cliff Garden (SE)
    ///
    /// Design rules that keep the world readable and verifiable:
    ///  - Ceilings are always shaded. Buildings get "rings" (eaves) at fixed heights; bridges, arcades and
    ///    aqueducts join ceiling-to-ceiling at the same height. A ring wraps all four faces, so from it the
    ///    player can always reach the face turned away from the sun. These are the always-open links.
    ///  - Time gates: the 26 m obelisk's shadow points at each district gate at a different hour
    ///    (alley ~09:40-10:20, windmills ~13:00, garden ~15:00).
    ///  - The Sun Tower stands in a non-walkable pool and its piers are smooth marble, so only the viaduct
    ///    and the aqueduct reach it; its gilded top is ridden on a lift.
    ///  - Devices: an awning closes the gap in the market arcade (tutorial); a lever slows the windmill.
    /// </summary>
    public static class WorldSceneBuilder
    {
        public const string ScenePath = KagemichiProjectSetup.Root + "/Scenes/Kagemichi_World.unity";
        public const float ObeliskHeight = 26f;
        public const float LiftBottom = 24f, LiftTop = 38f, LiftPeriod = 24f;
        public const float MinSunElevation = 28f, MaxSunElevation = 60f;
        public const float StartTime = 0.25f; // 09:00 - after the long dawn shadows, before the first obelisk window

        // ---- key points (shared with WorldVerification) ----
        public static readonly Vector3 StartA = new Vector3(-37.6f, 0f, -33f);
        public static readonly Vector3 FinalGoal = new Vector3(0f, 38f, 41f);

        /// <summary>Always-shaded waiting points (ceilings), one or two per area. name -> point on a ceiling.</summary>
        public static readonly (string name, Vector3 point)[] Havens =
        {
            ("Market", new Vector3(-33f, 3f, -37.75f)),
            ("Plaza", new Vector3(3f, 3f, 3f)),
            ("TowerUpper", new Vector3(0f, 24f, 41.75f)),
            ("GardenTop", new Vector3(28f, 10f, -39f)),
            ("Tower", new Vector3(0f, 12f, 41.75f)),
            ("AlleyGate", new Vector3(-15.56f, 3f, 15.56f)),
            ("Alley", new Vector3(-21.75f, 6f, 24f)),
            ("WindGate", new Vector3(12f, 3f, 0f)),
            ("Mill", new Vector3(33f, 3f, -0.5f)),
            ("GardenGate", new Vector3(11f, 3f, -19.05f)),
            ("Garden", new Vector3(20f, 3f, -29.25f)),
            ("Final", FinalGoal),
        };

        static Material sand, stone, terracotta, canopyMat, distant, paving;

        [MenuItem("Kagemichi/4. Build World (Phase 5)", priority = 4)]
        public static void Build()
        {
            KagemichiProjectSetup.SetupAll();
            KagemichiProjectSetup.EnsureFolder(KagemichiProjectSetup.Root + "/Scenes");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            sand = KagemichiProjectSetup.Get("Sand");
            stone = KagemichiProjectSetup.Get("Stone");
            terracotta = KagemichiProjectSetup.Get("Terracotta");
            canopyMat = KagemichiProjectSetup.Get("Canopy");
            distant = KagemichiProjectSetup.Get("Distant");
            paving = KagemichiProjectSetup.Get("Stone");

            Light light = CreateLighting(120f, 330f);
            var world = new GameObject("World").transform;
            Box("Ground", world, new Vector3(0f, -0.5f, 0f), new Vector3(260f, 1f, 260f), sand);

            var markers = new GameObject("Markers").transform;
            SundialPlaza(world);
            TentMarket(world);
            SunTower(world, markers);
            VerticalAlley(world);
            WindmillDistrict(world);
            CliffGarden(world);
            DistantCity(world);

            foreach (var (name, point) in Havens)
            {
                if (name == "Final") continue;
                var h = new GameObject("Haven_" + name);
                h.transform.SetParent(markers, false);
                h.transform.SetPositionAndRotation(point, Quaternion.Euler(180f, 0f, 0f));
                h.AddComponent<ShadowHaven>();
            }

            var startDisc = Primitive(PrimitiveType.Cylinder, "Start_A", markers, StartA + Vector3.up * 0.01f,
                new Vector3(1.2f, 0.005f, 1.2f), KagemichiProjectSetup.Get("StartMarker"), true);
            startDisc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            CreateRig(light, StartA, Quaternion.LookRotation(new Vector3(1f, 0f, 1f)), StartTime, 45f);
            // Higher sun than the test plaza: dawn/dusk shadows stay below ~2x height instead of ~4x.
            var sunCtl = Object.FindAnyObjectByType<SunController>();
            SetFloat(sunCtl, "minElevation", MinSunElevation);
            SetFloat(sunCtl, "maxElevation", MaxSunElevation);
            sunCtl.Apply();

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Kagemichi] World built: {ScenePath}");
        }

        // ===================== Areas =====================

        /// <summary>[2] Sundial Plaza: paving, the 22 m obelisk and a pavilion wrapped around its foot.</summary>
        static void SundialPlaza(Transform world)
        {
            var root = Group(world, "Area2_SundialPlaza");
            Area(root, "해시계 광장", Vector3.zero, 24f);
            var disc = Primitive(PrimitiveType.Cylinder, "Paving", root, new Vector3(0f, 0.01f, 0f), new Vector3(48f, 0.005f, 48f), paving, true);
            disc.GetComponent<Renderer>().receiveShadows = true;
            Box("Obelisk", root, new Vector3(0f, ObeliskHeight * 0.5f, 0f), new Vector3(2.2f, ObeliskHeight, 2.2f), stone);
            // Pavilion roof wraps the obelisk: its ceiling links to the obelisk's shaded face at every hour,
            // and the obelisk's shadow is the plaza's "clock hand" that reaches the district gates.
            Pergola("Pavilion", root, new Rect(-4.5f, -4.5f, 9f, 9f), 3f, terracotta);

            // District gates: small pavilions placed where the obelisk's shadow points at certain hours.
            GatePavilion(root, "Gate_Alley", new Vector3(-15.56f, 0f, 15.56f));
            GatePavilion(root, "Gate_Wind", new Vector3(12f, 0f, 0f));
            GatePavilion(root, "Gate_Garden", new Vector3(11f, 0f, -19.05f));
        }

        /// <summary>[1] Tent Market (start, tutorial): market hall with eaves, tents, and the arcade to the plaza
        /// whose middle bay is an awning the player must extend.</summary>
        static void TentMarket(Transform world)
        {
            var root = Group(world, "Area1_TentMarket");
            Area(root, "천막 시장", new Vector3(-33f, 0f, -33f), 18f);
            RingTower(root, "MarketHall", new Vector3(-33f, 0f, -33f), new Vector3(8f, 6f, 8f), new[] { 3f }, 1.5f, stone, terracotta);

            // Tents and stalls (shade islands; some may link at certain hours).
            Tent(root, new Rect(-46f, -28f, 4f, 4f));
            Tent(root, new Rect(-27f, -47f, 4f, 4f));
            Tent(root, new Rect(-45f, -45f, 4f, 4f));
            Box("Stall_1", root, new Vector3(-40f, 0.6f, -24f), new Vector3(2.5f, 1.2f, 1f), terracotta);
            Box("Stall_2", root, new Vector3(-24f, 0.6f, -41f), new Vector3(1f, 1.2f, 2.5f), terracotta);
            Box("Shop_1", root, new Vector3(-48f, 2.5f, -36f), new Vector3(5f, 5f, 6f), stone);

            // Market street: arcade from the hall eaves to the plaza pavilion, with a 3 m gap at s = 14..17.
            Vector3 a = new Vector3(-30f, 0f, -30f), b = new Vector3(-3.13f, 0f, -3.13f);
            Transform arcade = Colonnade(root, "MarketArcade", a, b, 3f, 2.5f, terracotta, stone, 0.2f, 3.5f, 14f, 17f);

            // Awning in the gap: pivot at s = 14, canopy grows along the arcade (local +Z).
            var stallGo = new GameObject("ArcadeAwning");
            stallGo.transform.SetParent(arcade, false);
            var pivot = new GameObject("CanopyPivot").transform;
            pivot.SetParent(stallGo.transform, false);
            pivot.localPosition = new Vector3(0f, 3f + 0.125f, 14f);
            var canopy = Box("Canopy", pivot, Vector3.zero, Vector3.one, canopyMat);
            canopy.transform.localPosition = new Vector3(0f, 0f, 1.5f);
            canopy.transform.localRotation = Quaternion.identity;
            canopy.transform.localScale = new Vector3(2.5f, 0.25f, 3.02f);
            var anchor = new GameObject("InteractAnchor").transform;
            anchor.SetParent(stallGo.transform, false);
            anchor.localPosition = new Vector3(0f, 1.5f, 13f);
            var awning = stallGo.AddComponent<AwningToggle>();
            SetRef(awning, "canopyPivot", pivot);
            SetRef(awning, "interactionAnchor", anchor);
            SetBool(awning, "startExtended", false);
            SetFloat(awning, "interactionRadius", 2.6f);
            var so = new SerializedObject(awning);
            so.FindProperty("axis").intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            pivot.localScale = new Vector3(1f, 1f, 0.06f);
        }

        /// <summary>
        /// [6] Sun Tower, the finale. It stands in a reflecting pool (non-walkable), so it cannot be reached
        /// from the ground: only the alley viaduct and the windmill aqueduct (both at 12 m) reach its eaves.
        /// Stone faces climb from the 12 m eaves to the 24 m eaves; above that the shaft is polished gold
        /// (non-walkable). The last 14 m are ridden on the underside of a lift that rises and falls beside
        /// the shaft, from the 24 m eaves to the underside of the crown, where the goal is.
        /// </summary>
        static void SunTower(Transform world, Transform markers)
        {
            var root = Group(world, "Area6_SunTower");
            Area(root, "태양탑", new Vector3(0f, 0f, 46f), 16f);
            Box("ReflectingPool", root, new Vector3(0f, -0.185f, 46f), new Vector3(30f, 0.43f, 30f), KagemichiProjectSetup.Get("Water"))
                .AddComponent<NonWalkableSurface>();
            RingTower(root, "SunTower", new Vector3(0f, 0f, 46f), new Vector3(7f, 24f, 7f), new[] { 12f, 24f }, 1.5f, stone, terracotta);
            Box("GildedShaft", root, new Vector3(0f, 31f, 46f), new Vector3(7f, 14f, 7f), KagemichiProjectSetup.Get("Gilded"))
                .AddComponent<NonWalkableSurface>();
            Box("Crown", root, new Vector3(0f, 38.5f, 46f), new Vector3(13f, 1f, 13f), terracotta);

            // Lift: underside at 24 m (flush with the 24 m eaves) at rest, rising to 38 m (flush with the crown).
            var lift = Box("SunLift", root, new Vector3(0f, LiftBottom + 0.2f, 39.45f), new Vector3(3f, 0.4f, 3.1f), canopyMat);
            var lrb = lift.AddComponent<Rigidbody>();
            lrb.isKinematic = true;
            lrb.useGravity = false;
            var mover = lift.AddComponent<MovingShadowCaster>();
            SetVector(mover, "offset", new Vector3(0f, LiftTop - LiftBottom, 0f));
            SetFloat(mover, "period", LiftPeriod);

            var goalGo = new GameObject("Goal_Final");
            goalGo.transform.SetParent(markers, false);
            goalGo.transform.position = FinalGoal;
            var marker = Primitive(PrimitiveType.Sphere, "GoalMarker", goalGo.transform, FinalGoal + Vector3.down * 0.5f,
                Vector3.one * 0.5f, KagemichiProjectSetup.Get("GoalMarker"), true);
            var goal = goalGo.AddComponent<GoalZone>();
            SetRef(goal, "marker", marker.transform);
            SetString(goal, "displayName", "태양탑 정상");
            SetBool(goal, "isFinal", true);
            SetFloat(goal, "radius", 1.6f);
            Primitive(PrimitiveType.Cylinder, "Beacon", goalGo.transform, new Vector3(0f, 52f, 46f), new Vector3(0.25f, 13f, 0.25f),
                KagemichiProjectSetup.Get("GoalMarker"), true);
        }

        /// <summary>[4] Vertical Alley: four tall buildings 3 m apart. Eaves at 3/6/12 m meet across the alleys,
        /// forming a ceiling network; a viaduct at 12 m runs to the Sun Tower.</summary>
        static void VerticalAlley(Transform world)
        {
            var root = Group(world, "Area4_VerticalAlley");
            Area(root, "수직 골목", new Vector3(-30f, 0f, 29f), 16f);
            float[] rings = { 3f, 6f, 12f };
            RingTower(root, "Block_1", new Vector3(-26f, 0f, 24f), new Vector3(6f, 20f, 6f), rings, 1.5f, stone, terracotta);
            RingTower(root, "Block_2", new Vector3(-26f, 0f, 33f), new Vector3(6f, 24f, 6f), rings, 1.5f, stone, terracotta);
            RingTower(root, "Block_3", new Vector3(-35f, 0f, 24f), new Vector3(6f, 16f, 6f), rings, 1.5f, stone, terracotta);
            RingTower(root, "Block_4", new Vector3(-35f, 0f, 33f), new Vector3(6f, 22f, 6f), rings, 1.5f, stone, terracotta);
            // Hanging laundry-like overhangs high in the alleys (extra shade, ceilings).
            Box("Overhang_1", root, new Vector3(-30.5f, 17f, 28.5f), new Vector3(3f, 0.2f, 1.2f), canopyMat);
            Box("Overhang_2", root, new Vector3(-30.5f, 9f, 33f), new Vector3(3f, 0.2f, 2f), canopyMat);

            Colonnade(root, "AlleyArcade", new Vector3(-15.56f, 0f, 15.56f), new Vector3(-23.5f, 0f, 21.5f), 3f, 2.5f, terracotta, stone, 0.3f, 3.5f);
            Span(root, "Viaduct", new Vector3(-22f, 0f, 34f), new Vector3(-4.2f, 0f, 45f), 12f, 2.5f, terracotta, stone, 7f);
        }

        /// <summary>[3] Windmill District. Between the wind gate (west) and the miller's tower (east) turns a
        /// panemone - a vertical-axis windmill whose four wide sail-arms sweep horizontally at 4.5 m.
        /// When an arm lines up with the gate or the tower its shadow is a bridge; the arms' undersides are
        /// ceilings the player can also ride. A lever by the gate slows the mills. An aqueduct at 12 m runs
        /// from the miller's tower to the Sun Tower.</summary>
        static void WindmillDistrict(Transform world)
        {
            var root = Group(world, "Area3_WindmillDistrict");
            Area(root, "풍차 지구", new Vector3(24f, 0f, 2f), 16f);

            MovingShadowCaster mill1 = Panemone(root, "Panemone", new Vector3(20f, 0f, 0f), 4.5f, 10f, 12f);
            MovingShadowCaster mill2 = Windmill(root, "Windmill_Classic", new Vector3(48f, 0f, 14f), 12f, 8.5f, -18f);
            RingTower(root, "MillerTower", new Vector3(33f, 0f, 2f), new Vector3(3.5f, 13f, 3.5f), new[] { 3f, 12f }, 1.5f, stone, terracotta);
            Span(root, "Aqueduct", new Vector3(32f, 0f, 4.5f), new Vector3(4.2f, 0f, 45f), 12f, 2.5f, terracotta, stone, 8f);

            var lever = new GameObject("WindmillLever");
            lever.transform.SetParent(root, false);
            lever.transform.position = new Vector3(12f, 1.5f, 0f);
            Box("LeverPost", lever.transform, new Vector3(12.8f, 0.6f, 0.8f), new Vector3(0.25f, 1.2f, 0.25f), terracotta);
            var device = lever.AddComponent<SpeedControlDevice>();
            SetFloat(device, "interactionRadius", 2.6f);
            var so = new SerializedObject(device);
            var arr = so.FindProperty("targets");
            arr.arraySize = 2;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = mill1;
            arr.GetArrayElementAtIndex(1).objectReferenceValue = mill2;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>[5] Cliff Garden: a 7 m plateau with a rock ledge (eave) at 3 m around it, trees with round
        /// canopies (curved ceilings) and hedges; a pavilion on top.</summary>
        static void CliffGarden(Transform world)
        {
            var root = Group(world, "Area5_CliffGarden");
            Area(root, "절벽 정원", new Vector3(28f, 0f, -39f), 18f);
            RingTower(root, "Cliff", new Vector3(28f, 0f, -39f), new Vector3(24f, 7f, 18f), new[] { 3f }, 1.5f, sand, stone);
            Colonnade(root, "GardenArcade", new Vector3(11f, 0f, -19.05f), new Vector3(17f, 0f, -29.25f), 3f, 2.5f, terracotta, stone, 0.3f, 3.5f);

            var rng = new System.Random(11);
            for (int i = 0; i < 9; i++)
            {
                float x = 19f + (float)rng.NextDouble() * 18f, z = -46f + (float)rng.NextDouble() * 14f;
                Tree(root, new Vector3(x, 7f, z), 2.4f + (float)rng.NextDouble() * 1.2f);
            }
            for (int i = 0; i < 4; i++)
                Tree(root, new Vector3(8f + i * 4.5f, 0f, -26f - (i % 2) * 3f), 2.2f);
            Box("Hedge_1", root, new Vector3(24f, 7.6f, -34f), new Vector3(6f, 1.2f, 0.9f), KagemichiProjectSetup.Get("Canopy"));
            Box("Hedge_2", root, new Vector3(32f, 7.6f, -42f), new Vector3(0.9f, 1.2f, 6f), KagemichiProjectSetup.Get("Canopy"));
            // Pavilion on the plateau (top at 7 m): roof underside at 10 m; its posts start inside the cliff.
            Pergola("GardenPavilion", root, new Rect(25.5f, -41.5f, 5f, 5f), 10f, terracotta);
        }

        static void DistantCity(Transform world)
        {
            var far = Group(world, "DistantCity");
            var rng = new System.Random(5);
            for (int i = 0; i < 28; i++)
            {
                float a = i / 28f * Mathf.PI * 2f;
                float r = 95f + (float)rng.NextDouble() * 20f;
                float h = 8f + (float)rng.NextDouble() * 26f;
                float w = 6f + (float)rng.NextDouble() * 8f;
                Box($"Far_{i:00}", far, new Vector3(Mathf.Sin(a) * r, h * 0.5f, Mathf.Cos(a) * r), new Vector3(w, h, w * 0.8f), distant)
                    .transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 90f, 0f);
            }
        }

        // ===================== Building blocks =====================

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static void Area(Transform parent, string displayName, Vector3 center, float radius)
        {
            var go = new GameObject("WorldArea_" + displayName);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var a = go.AddComponent<WorldArea>();
            SetString(a, "displayName", displayName);
            SetFloat(a, "radius", radius);
        }

        /// <summary>
        /// A box building with flat eaves ("rings") 'ringOut' wide around all four faces at the given heights.
        /// Ring undersides are ceilings flush against the faces.
        /// </summary>
        static void RingTower(Transform parent, string name, Vector3 baseCenter, Vector3 size, float[] ringHeights, float ringOut,
            Material body, Material ring)
        {
            var root = Group(parent, name);
            Box("Body", root, baseCenter + Vector3.up * (size.y * 0.5f), size, body);
            const float t = 0.4f;
            float hx = size.x * 0.5f, hz = size.z * 0.5f;
            foreach (float h in ringHeights)
            {
                float y = h + t * 0.5f;
                Box($"Eave_{h}_S", root, baseCenter + new Vector3(0f, y, -hz - ringOut * 0.5f), new Vector3(size.x + 2f * ringOut, t, ringOut), ring);
                Box($"Eave_{h}_N", root, baseCenter + new Vector3(0f, y, hz + ringOut * 0.5f), new Vector3(size.x + 2f * ringOut, t, ringOut), ring);
                Box($"Eave_{h}_W", root, baseCenter + new Vector3(-hx - ringOut * 0.5f, y, 0f), new Vector3(ringOut, t, size.z), ring);
                Box($"Eave_{h}_E", root, baseCenter + new Vector3(hx + ringOut * 0.5f, y, 0f), new Vector3(ringOut, t, size.z), ring);
            }
        }

        /// <summary>Small district gate pavilion: 4x4 roof at 3 m on four sturdy posts.</summary>
        static void GatePavilion(Transform parent, string name, Vector3 center)
        {
            var root = Group(parent, name);
            Box("Roof", root, center + new Vector3(0f, 3.125f, 0f), new Vector3(4f, 0.25f, 4f), terracotta);
            foreach (var c in new[] { new Vector2(-1.6f, -1.6f), new Vector2(1.6f, -1.6f), new Vector2(-1.6f, 1.6f), new Vector2(1.6f, 1.6f) })
                Box("Post", root, center + new Vector3(c.x, 1.5f, c.y), new Vector3(0.6f, 3f, 0.6f), stone);
        }

        static void Tent(Transform parent, Rect rect) => Pergola("Tent", parent, rect, 2.6f, canopyMat);

        /// <summary>
        /// Roofed colonnade from a to b (x/z) with its roof underside at 'height'. Columns along both sides.
        /// Optional gap [gapStart, gapEnd] (metres from a) has no roof and no columns.
        /// </summary>
        static Transform Colonnade(Transform parent, string name, Vector3 a, Vector3 b, float height, float width,
            Material roofMat, Material postMat, float post, float spacing, float gapStart = -1f, float gapEnd = -1f)
        {
            Vector3 d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            var root = Group(parent, name);
            root.SetPositionAndRotation(new Vector3(a.x, 0f, a.z), Quaternion.LookRotation(d / len));
            const float t = 0.25f;

            void Roof(float s0, float s1)
            {
                if (s1 - s0 < 0.01f) return;
                Box("Roof", root, root.TransformPoint(new Vector3(0f, height + t * 0.5f, (s0 + s1) * 0.5f)),
                    new Vector3(width, t, s1 - s0), roofMat);
            }

            if (gapStart >= 0f) { Roof(0f, gapStart); Roof(gapEnd, len); }
            else Roof(0f, len);

            float px = width * 0.5f - post * 0.5f - 0.05f;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / spacing));
            for (int i = 0; i <= n; i++)
            {
                float s = Mathf.Lerp(post, len - post, (float)i / n);
                if (gapStart >= 0f && s > gapStart - post && s < gapEnd + post) continue;
                foreach (float x in new[] { -px, px })
                    Box("Column", root, root.TransformPoint(new Vector3(x, height * 0.5f, s)), new Vector3(post, height, post), postMat);
            }
            return root;
        }

        /// <summary>A long elevated deck (viaduct / aqueduct) with its underside at 'height' on piers.</summary>
        static void Span(Transform parent, string name, Vector3 a, Vector3 b, float height, float width, Material deckMat,
            Material pierMat, float pierSpacing)
        {
            Vector3 d = b - a;
            d.y = 0f;
            float len = d.magnitude;
            var root = Group(parent, name);
            root.SetPositionAndRotation(new Vector3(a.x, 0f, a.z), Quaternion.LookRotation(d / len));
            const float t = 0.6f;
            Box("Deck", root, root.TransformPoint(new Vector3(0f, height + t * 0.5f, len * 0.5f)), new Vector3(width, t, len), deckMat);
            int n = Mathf.Max(1, Mathf.FloorToInt(len / pierSpacing));
            for (int i = 1; i < n; i++)
                Box("Pier", root, root.TransformPoint(new Vector3(0f, height * 0.5f, len * i / n)), new Vector3(1f, height, 1f), KagemichiProjectSetup.Get("Marble"))
                    .AddComponent<NonWalkableSurface>(); // smooth marble: the deck cannot be climbed onto from the ground
        }

        static void Tree(Transform parent, Vector3 basePos, float canopyRadius)
        {
            var root = Group(parent, "Tree");
            float trunkH = canopyRadius * 1.3f;
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(root, false);
            trunk.transform.position = basePos + Vector3.up * (trunkH * 0.5f);
            trunk.transform.localScale = new Vector3(0.6f, trunkH * 0.5f, 0.6f);
            trunk.GetComponent<Renderer>().sharedMaterial = KagemichiProjectSetup.Get("Terracotta");
            var canopy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            canopy.name = "Canopy";
            canopy.transform.SetParent(root, false);
            canopy.transform.position = basePos + Vector3.up * (trunkH + canopyRadius * 0.7f);
            canopy.transform.localScale = Vector3.one * (canopyRadius * 2f);
            canopy.GetComponent<Renderer>().sharedMaterial = KagemichiProjectSetup.Get("Canopy");
        }

        /// <summary>Vertical-axis windmill: a post and four wide horizontal arms (two crossed beams) turning about Y.</summary>
        static MovingShadowCaster Panemone(Transform parent, string name, Vector3 basePos, float armHeight, float armLength, float degPerSec)
        {
            var root = Group(parent, name);
            Box("Post", root, basePos + Vector3.up * (armHeight * 0.5f), new Vector3(1f, armHeight, 1f), stone);
            var rotor = new GameObject("Rotor").transform;
            rotor.SetParent(root, false);
            rotor.position = basePos + Vector3.up * (armHeight + 0.125f);
            var a = Box("Arm_X", rotor, rotor.position, new Vector3(armLength * 2f, 0.25f, 1.6f), canopyMat);
            var b = Box("Arm_Z", rotor, rotor.position, new Vector3(1.6f, 0.25f, armLength * 2f), canopyMat);
            Box("Mast", rotor, rotor.position + Vector3.up * 1.5f, new Vector3(0.4f, 3f, 0.4f), terracotta);
            var rb = rotor.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var mover = rotor.gameObject.AddComponent<MovingShadowCaster>();
            var so = new SerializedObject(mover);
            so.FindProperty("mode").enumValueIndex = (int)MovingShadowCaster.Mode.Rotate;
            so.FindProperty("localAxis").vector3Value = Vector3.up;
            so.FindProperty("degreesPerSecond").floatValue = degPerSec;
            so.ApplyModifiedPropertiesWithoutUndo();
            return mover;
        }

        /// <summary>Windmill: square tower with a 4-blade rotor on its south face (axis = world Z).</summary>
        static MovingShadowCaster Windmill(Transform parent, string name, Vector3 basePos, float hubHeight, float bladeLength, float degPerSec)
        {
            var root = Group(parent, name);
            Box("Tower", root, basePos + Vector3.up * (hubHeight * 0.5f + 0.5f), new Vector3(3f, hubHeight + 1f, 3f), stone);
            var rotor = new GameObject("Rotor").transform;
            rotor.SetParent(root, false);
            rotor.position = basePos + new Vector3(0f, hubHeight, -1.8f);
            Box("Hub", rotor, rotor.position, new Vector3(0.8f, 0.8f, 0.6f), terracotta);
            for (int i = 0; i < 4; i++)
            {
                var blade = Box("Blade", rotor, Vector3.zero, Vector3.one, canopyMat);
                Quaternion q = Quaternion.Euler(0f, 0f, i * 90f);
                blade.transform.localRotation = q;
                blade.transform.localPosition = q * new Vector3(0f, bladeLength * 0.5f + 0.4f, 0f);
                blade.transform.localScale = new Vector3(1.1f, bladeLength, 0.15f);
            }
            var rb = rotor.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var mover = rotor.gameObject.AddComponent<MovingShadowCaster>();
            var so = new SerializedObject(mover);
            so.FindProperty("mode").enumValueIndex = (int)MovingShadowCaster.Mode.Rotate;
            so.FindProperty("localAxis").vector3Value = Vector3.forward;
            so.FindProperty("degreesPerSecond").floatValue = degPerSec;
            so.ApplyModifiedPropertiesWithoutUndo();
            return mover;
        }
    }
}
