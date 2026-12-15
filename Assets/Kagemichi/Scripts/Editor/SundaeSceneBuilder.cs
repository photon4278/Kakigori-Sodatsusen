using System.Collections.Generic;
using System.IO;
using Kagemichi.CameraRig;
using Kagemichi.Input;
using Kagemichi.Sundae;
using Kagemichi.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Builds the playable scene of 그늘 한 스푼 — the desert market 바싹골 (menu: Kagemichi → 그늘 한 스푼 →
    /// 1. 바싹골 씬 만들기). Creates a NEW scene file; the prototype scenes are never opened for writing.
    /// Re-running is safe: materials / meshes are reused, an existing 바싹골 scene is backed up first, and
    /// the build settings only gain an entry (existing entries stay).
    ///
    /// Orientation: +X east, +Z north. Morning sun from the east (shadows point west, toward the tent
    /// market), afternoon sun from the west (shadows point east, toward the colonnade).
    /// </summary>
    public static class SundaeSceneBuilder
    {
        public const string Root = "Assets/Kagemichi/Sundae";
        public const string ScenePath = "Assets/Kagemichi/Scenes/ShadowSundae_Baksakgol.unity";
        const string MatDir = Root + "/Materials";
        const string MeshDir = Root + "/Generated";

        // Key coordinates shared with the verification tool.
        public static readonly Vector3 GnomonBase = new Vector3(0f, 0f, 6f);
        public const float GnomonHeight = 16f;
        public static readonly float[] PierX = { -19f, -12.65f, -6.3f, 0f, 6.3f, 12.65f, 19f };
        public const float AqZ0 = 15.2f, AqZ1 = 18.8f, AqSpring = 3f, AqDeckBottom = 5f, AqDeckTop = 6.6f, PierHalf = 0.8f;
        public static readonly Vector3 PlayerSpawn = new Vector3(0f, 0f, -3.2f);

        static Material sand, paving, stone, stoneLight, stoneDark, teal, tealDark, wood, water, plaster;

        [MenuItem("Kagemichi/그늘 한 스푼/1. 바싹골 씬 만들기 (Build Baksakgol)", priority = 20)]
        public static void BuildMenu()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !Application.isBatchMode &&
                !EditorUtility.DisplayDialog("그늘 한 스푼", "바싹골 씬이 이미 있습니다. 백업을 만든 뒤 새로 생성할까요?\n(원본 影路 씬은 건드리지 않습니다)", "백업 후 생성", "취소"))
                return;
            Build();
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Kagemichi/그늘 한 스푼/2. 바싹골 씬 열기", priority = 21)]
        public static void OpenMenu()
        {
            if (!File.Exists(ScenePath)) { BuildMenu(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        public static void Build()
        {
            KagemichiProjectSetup.SetupAll(); // reuses the prototype's URP asset and shared materials (idempotent)
            KagemichiProjectSetup.EnsureFolder(MatDir);
            KagemichiProjectSetup.EnsureFolder(MeshDir);
            KagemichiProjectSetup.EnsureFolder("Assets/Kagemichi/Scenes");
            BackupExisting();
            CreateMaterials(out SundaePaletteData pal);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Light light = Phase1SceneBuilder.CreateLighting(90f, 220f);
            light.intensity = 2f;
            RenderSettings.ambientLight = new Color(0.47f, 0.42f, 0.58f);

            var world = new GameObject("World_Baksakgol").transform;
            Phase1SceneBuilder.Box("Ground", world, new Vector3(0f, -0.5f, 0f), new Vector3(110f, 1f, 110f), sand);
            BuildPlaza(world);
            BuildMarket(world);
            BuildAqueduct(world);
            BuildColonnade(world);
            BuildCistern(world);
            BuildHouses(world);
            BuildCloister(world);
            BuildPlazaArcade(world);
            BuildMarketTarps(world);
            BuildQuarters(world);
            BuildHighRoutes(world);
            BuildZones();
            BuildSupplies();
            BuildRig(light, pal);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Sundae] 바싹골 scene built: {ScenePath}");
        }

        static void BackupExisting()
        {
            if (!File.Exists(ScenePath)) return;
            string backup = $"Assets/Kagemichi/Scenes/Backup/ShadowSundae_Baksakgol_{System.DateTime.Now:yyyyMMdd_HHmmss}.unity";
            KagemichiProjectSetup.EnsureFolder("Assets/Kagemichi/Scenes/Backup");
            AssetDatabase.CopyAsset(ScenePath, backup);
            Debug.Log($"[Sundae] Existing scene backed up to {backup}");
        }

        static void AddToBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (list.Exists(s => s.path == ScenePath)) return;
            list.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        // ================================================================== materials

        struct SundaePaletteData
        {
            public Material snow, scarf, bag, bowlBlue, cloudIce, cloudPattern, spoon, botSkin, bean,
                strawberry, mango, matcha, grape, milk, mirror, lighterRed, lighterCap, awning, previewOk, previewBad, beam, flame, line, particle;
        }

        static void CreateMaterials(out SundaePaletteData p)
        {
            sand = Lit("Sand_Bright", new Color(0.95f, 0.84f, 0.64f));
            paving = Lit("Paving", new Color(0.9f, 0.77f, 0.58f));
            stone = Lit("Sandstone", new Color(0.86f, 0.66f, 0.46f));
            stoneLight = Lit("Sandstone_Light", new Color(0.93f, 0.8f, 0.62f));
            stoneDark = Lit("Sandstone_Dark", new Color(0.74f, 0.53f, 0.37f));
            plaster = Lit("Plaster", new Color(0.96f, 0.9f, 0.8f));
            teal = Lit("Teal_Canopy", new Color(0.07f, 0.58f, 0.58f));
            tealDark = Lit("Teal_Deep", new Color(0.05f, 0.4f, 0.45f));
            wood = Lit("Wood", new Color(0.55f, 0.36f, 0.22f));
            water = Lit("Cistern_Water", new Color(0.25f, 0.55f, 0.62f), 0.9f);

            p = new SundaePaletteData
            {
                snow = Lit("Seol_Snow", new Color(0.97f, 0.99f, 1f), 0.4f),
                scarf = Lit("Seol_Scarf", new Color(0.2f, 0.52f, 0.9f)),
                bag = Lit("Seol_Bag", new Color(0.55f, 0.35f, 0.2f)),
                bowlBlue = Lit("Bowl_Blue", new Color(0.16f, 0.4f, 0.88f), 0.6f),
                cloudIce = Lit("Cloud_Ice", new Color(0.94f, 0.97f, 1f), 0.3f),
                cloudPattern = Unlit("Cloud_Pattern", Color.white),
                spoon = Lit("Spoon_Metal", new Color(0.82f, 0.84f, 0.9f), 0.85f, 0.8f),
                botSkin = Lit("Bot_Skin", new Color(0.8f, 0.82f, 0.88f), 0.7f, 0.6f),
                bean = Lit("Red_Bean", new Color(0.42f, 0.1f, 0.08f), 0.5f),
                strawberry = Lit("Fruit_Strawberry", new Color(0.95f, 0.25f, 0.35f), 0.5f),
                mango = Lit("Fruit_Mango", new Color(1f, 0.66f, 0.1f), 0.5f),
                matcha = Lit("Fruit_Matcha", new Color(0.42f, 0.66f, 0.24f), 0.3f),
                grape = Lit("Fruit_Grape", new Color(0.5f, 0.24f, 0.72f), 0.6f),
                milk = Lit("Fruit_Milk", new Color(0.99f, 0.96f, 0.88f), 0.4f),
                mirror = Lit("Mirror_Glass", new Color(0.85f, 0.95f, 1f), 0.95f, 0.9f),
                lighterRed = Lit("Lighter_Red", new Color(0.92f, 0.2f, 0.2f), 0.6f),
                lighterCap = Lit("Lighter_Cap", new Color(1f, 0.82f, 0.2f), 0.7f, 0.6f),
                awning = Lit("Awning_Cloth", new Color(0.1f, 0.62f, 0.6f)),
                previewOk = Unlit("Preview_Ok", new Color(0.4f, 1f, 0.8f)),
                previewBad = Unlit("Preview_Bad", new Color(1f, 0.35f, 0.3f)),
                beam = Unlit("Mirror_Beam", new Color(1f, 0.96f, 0.6f)),
                flame = Unlit("Flame", new Color(1f, 0.55f, 0.15f)),
                line = Unlit("Dev_Line", Color.white, "Universal Render Pipeline/Particles/Unlit"),
                particle = Unlit("Particle", Color.white, "Universal Render Pipeline/Particles/Unlit"),
            };
        }

        static Material Lit(string name, Color c, float smooth = 0.12f, float metal = 0f)
        {
            Material m = GetOrCreate(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Unlit(string name, Color c, string shader = "Universal Render Pipeline/Unlit")
        {
            Material m = GetOrCreate(name, shader);
            m.SetColor("_BaseColor", c);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material GetOrCreate(string name, string shaderName)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader s = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (m == null) { m = new Material(s) { name = name }; AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != s) m.shader = s;
            m.enableInstancing = true;
            return m;
        }

        // ================================================================== geometry helpers

        static GameObject Box(string n, Transform p, Vector3 c, Vector3 s, Material m) => Phase1SceneBuilder.Box(n, p, c, s, m);

        static GameObject BoxMinMax(string n, Transform p, Vector3 min, Vector3 max, Material m) => Box(n, p, (min + max) * 0.5f, max - min, m);

        /// <summary>Round column with a mesh collider that matches the rendered cylinder.</summary>
        static GameObject Column(string n, Transform p, Vector3 basePos, float radius, float height, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = n;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(p, false);
            go.transform.position = basePos + Vector3.up * height * 0.5f;
            go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            go.GetComponent<Renderer>().sharedMaterial = m;
            go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            return go;
        }

        static GameObject Decor(PrimitiveType t, string n, Transform p, Vector3 pos, Vector3 scale, Material m) =>
            Phase1SceneBuilder.Primitive(t, n, p, pos, scale, m, false);

        /// <summary>
        /// Extruded polygon (x/y outline, extruded along Z from z0 to z1) with a matching mesh collider.
        /// The polygon must be star-shaped from its first vertex (fan triangulation of the caps).
        /// </summary>
        static GameObject Prism(string n, Transform p, Vector2[] poly, float z0, float z1, Material m, string meshName)
        {
            var mesh = new Mesh { name = meshName };
            var v = new List<Vector3>();
            var nn = new List<Vector3>();
            var tris = new List<int>();
            float area = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                area += a.x * b.y - b.x * a.y;
            }
            bool ccw = area > 0f;

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, c) = (c, b);
                int k = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                nn.Add(normal); nn.Add(normal); nn.Add(normal);
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
            }

            for (int i = 1; i < poly.Length - 1; i++)
            {
                Tri(new Vector3(poly[0].x, poly[0].y, z0), new Vector3(poly[i].x, poly[i].y, z0), new Vector3(poly[i + 1].x, poly[i + 1].y, z0), Vector3.back);
                Tri(new Vector3(poly[0].x, poly[0].y, z1), new Vector3(poly[i].x, poly[i].y, z1), new Vector3(poly[i + 1].x, poly[i + 1].y, z1), Vector3.forward);
            }
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                Vector2 d = b - a;
                Vector3 normal = (ccw ? new Vector3(d.y, -d.x, 0f) : new Vector3(-d.y, d.x, 0f)).normalized;
                Vector3 a0 = new Vector3(a.x, a.y, z0), a1 = new Vector3(a.x, a.y, z1), b0 = new Vector3(b.x, b.y, z0), b1 = new Vector3(b.x, b.y, z1);
                Tri(a0, b0, b1, normal);
                Tri(a0, b1, a1, normal);
            }
            mesh.SetVertices(v);
            mesh.SetNormals(nn);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            string path = $"{MeshDir}/{meshName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { existing.Clear(); EditorUtility.CopySerialized(mesh, existing); mesh = existing; EditorUtility.SetDirty(existing); }
            else AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject(n);
            go.transform.SetParent(p, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>Arch haunches between two pier faces (xL, xR): quarter-ellipse soffits up to the underside D.</summary>
        static void ArchBay(string n, Transform p, float xL, float xR, float spring, float deck, float z0, float z1, Material m)
        {
            float a = Mathf.Min(1.7f, (xR - xL) * 0.36f), b = deck - spring;
            const int seg = 5;
            var left = new List<Vector2> { new Vector2(xL, deck + 0.02f), new Vector2(xL, spring) };
            var right = new List<Vector2> { new Vector2(xR, deck + 0.02f) };
            for (int i = 1; i <= seg; i++)
            {
                float th = Mathf.PI - i * (Mathf.PI * 0.5f / seg);
                left.Add(new Vector2(xL + a + a * Mathf.Cos(th), spring + b * Mathf.Sin(th)));
            }
            left[left.Count - 1] = new Vector2(xL + a, deck + 0.02f);
            // Mirror for the right haunch (keep the corner vertex first).
            right.Add(new Vector2(xR - a, deck + 0.02f));
            for (int i = seg - 1; i >= 1; i--)
            {
                float th = Mathf.PI - i * (Mathf.PI * 0.5f / seg);
                right.Add(new Vector2(xR - a - a * Mathf.Cos(th), spring + b * Mathf.Sin(th)));
            }
            right.Add(new Vector2(xR, spring));
            string key = $"{n}_{xL:0.00}_{xR:0.00}_{spring:0.0}_{deck:0.0}_{z0:0.0}_{z1:0.0}".Replace('.', 'p').Replace('-', 'm');
            Prism(n + "_HaunchL", p, left.ToArray(), z0, z1, m, key + "_L");
            Prism(n + "_HaunchR", p, right.ToArray(), z0, z1, m, key + "_R");
        }

        static void Eaves(string n, Transform p, Vector3 min, Vector3 max, float overhang, float thickness, Material m)
        {
            BoxMinMax(n + "_Roof", p, new Vector3(min.x - overhang, max.y, min.z - overhang), new Vector3(max.x + overhang, max.y + thickness, max.z + overhang), m);
        }

        static void Stall(string n, Transform p, Vector3 center, Vector2 size, float height, float tiltX, Material cloth, bool counter)
        {
            var root = new GameObject(n).transform;
            root.SetParent(p, false);
            float hx = size.x * 0.5f - 0.15f, hz = size.y * 0.5f - 0.15f;
            foreach (Vector2 c in new[] { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(-hx, hz), new Vector2(hx, hz) })
            {
                float h = height + Mathf.Tan(tiltX * Mathf.Deg2Rad) * c.y;
                Box("Post", root, center + new Vector3(c.x, h * 0.5f, c.y), new Vector3(0.16f, h, 0.16f), wood);
            }
            var canopy = Box("Canopy", root, center + Vector3.up * (height + 0.06f), new Vector3(size.x + 0.3f, 0.12f, size.y / Mathf.Cos(tiltX * Mathf.Deg2Rad) + 0.3f), cloth);
            canopy.transform.rotation = Quaternion.Euler(-tiltX, 0f, 0f);
            if (counter) Box("Counter", root, center + new Vector3(0f, 0.45f, -hz + 0.45f), new Vector3(size.x - 0.6f, 0.9f, 0.7f), wood);
        }

        // ================================================================== areas

        static void BuildPlaza(Transform world)
        {
            var root = new GameObject("Plaza_Sundial").transform;
            root.SetParent(world, false);
            var pave = Decor(PrimitiveType.Cylinder, "Paving", root, new Vector3(0f, 0.004f, 0f), new Vector3(24f, 0.004f, 24f), paving);
            pave.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Well: stone ring (walkable top rim), water inside (cannot be walked on), frame.
            Column("Well_Ring", root, Vector3.zero, 1.7f, 0.9f, stoneDark);
            var w = Column("Well_Water", root, new Vector3(0f, 0.9f, 0f), 1.3f, 0.03f, water);
            w.AddComponent<NonWalkableSurface>();
            Box("Well_PostW", root, new Vector3(-1.45f, 1.6f, 0f), new Vector3(0.22f, 3.2f, 0.22f), wood);
            Box("Well_PostE", root, new Vector3(1.45f, 1.6f, 0f), new Vector3(0.22f, 3.2f, 0.22f), wood);
            Box("Well_Beam", root, new Vector3(0f, 3.3f, 0f), new Vector3(3.4f, 0.25f, 0.3f), wood);
            Box("Well_Roof", root, new Vector3(0f, 3.55f, 0f), new Vector3(3.6f, 0.15f, 1.8f), teal);

            // Sundial gnomon: its long shadow sweeps the alleys through the day.
            Box("Gnomon_Pedestal", root, GnomonBase + new Vector3(0f, 0.6f, 0f), new Vector3(3.4f, 1.2f, 3.4f), stone);
            Box("Gnomon", root, GnomonBase + new Vector3(0f, GnomonHeight * 0.5f, 0f), new Vector3(1.6f, GnomonHeight, 1.6f), stoneLight);
            Box("Gnomon_Cap", root, GnomonBase + new Vector3(0f, GnomonHeight + 0.4f, 0f), new Vector3(2.2f, 0.8f, 2.2f), stone);
            for (int h = 0; h < 12; h++)
            {
                float a = h / 12f * Mathf.PI * 2f;
                Decor(PrimitiveType.Cube, $"HourStone_{h}", root, GnomonBase + new Vector3(Mathf.Sin(a) * 7.5f, 0.05f, Mathf.Cos(a) * 7.5f), new Vector3(0.45f, 0.1f, 0.45f), stoneDark);
            }
            // South gate: an arch between the plaza and the cistern.
            Box("SouthGate_PierW", root, new Vector3(-3.1f, 2.25f, -13f), new Vector3(1.2f, 4.5f, 2f), stone);
            Box("SouthGate_PierE", root, new Vector3(3.1f, 2.25f, -13f), new Vector3(1.2f, 4.5f, 2f), stone);
            BoxMinMax("SouthGate_Deck", root, new Vector3(-3.7f, 4.5f, -14f), new Vector3(3.7f, 5.4f, -12f), stoneLight);
            var gate = new GameObject("SouthGate_Arch").transform;
            gate.SetParent(root, false);
            ArchBay("SouthGate", gate, -2.5f, 2.5f, 2.6f, 4.5f, -14f, -12f, stoneLight);
        }

        static void BuildMarket(Transform world)
        {
            var root = new GameObject("West_TentMarket").transform;
            root.SetParent(world, false);
            BoxMinMax("MarketHall", root, new Vector3(-27f, 0f, -6f), new Vector3(-21f, 5.5f, 6f), stone);
            Eaves("MarketHall", root, new Vector3(-27f, 0f, -6f), new Vector3(-21f, 5.5f, 6f), 0.9f, 0.3f, stoneDark);
            Box("MarketHall_Sign", root, new Vector3(-20.6f, 4.2f, 0f), new Vector3(0.2f, 1.2f, 4f), tealDark);
            Box("MarketHall_Shelf", root, new Vector3(-20.8f, 1.6f, -3f), new Vector3(0.4f, 0.1f, 1.4f), wood);

            float[] zs = { -8.6f, -5f, -1.4f, 2.2f, 5.8f, 9.2f };
            float[] h1 = { 2.6f, 3.3f, 2.4f, 3.7f, 2.8f, 3.2f };
            float[] tilt1 = { 0f, 8f, 0f, -8f, 0f, 10f };
            for (int i = 0; i < zs.Length; i++)
                Stall($"StallA_{i}", root, new Vector3(-17f, 0f, zs[i]), new Vector2(3.2f, 3.1f), h1[i], tilt1[i], i % 2 == 0 ? teal : tealDark, i % 2 == 1);
            float[] z2 = { -6.8f, -3.2f, 0.4f, 4f, 7.6f };
            float[] h2 = { 3.0f, 2.5f, 3.4f, 2.7f, 3.1f };
            for (int i = 0; i < z2.Length; i++)
                Stall($"StallB_{i}", root, new Vector3(-13.2f, 0f, z2[i]), new Vector2(3f, 3f), h2[i], i == 2 ? -9f : 0f, i % 2 == 0 ? tealDark : teal, i % 2 == 0);
            Box("Crate_1", root, new Vector3(-19.6f, 0.5f, -9.6f), Vector3.one, wood);
            Box("Crate_2", root, new Vector3(-19.6f, 1.25f, -9.6f), Vector3.one * 0.5f, wood);
            Box("Crate_3", root, new Vector3(-11f, 0.4f, 10.4f), new Vector3(1.2f, 0.8f, 0.8f), wood);
            // Long market wall to the south-west (keeps some shade all day on its north face).
            BoxMinMax("MarketWall", root, new Vector3(-29f, 0f, -11.5f), new Vector3(-12f, 2.8f, -10.9f), stoneDark);
        }

        static void BuildAqueduct(Transform world)
        {
            var root = new GameObject("North_Aqueduct").transform;
            root.SetParent(world, false);
            foreach (float x in PierX)
                BoxMinMax($"Pier_{x:0}", root, new Vector3(x - PierHalf, 0f, AqZ0), new Vector3(x + PierHalf, AqDeckBottom, AqZ1), stone);
            BoxMinMax("Deck", root, new Vector3(PierX[0] - PierHalf, AqDeckBottom, AqZ0), new Vector3(PierX[PierX.Length - 1] + PierHalf, AqDeckTop, AqZ1), stoneLight);
            BoxMinMax("Parapet_S", root, new Vector3(PierX[0] - PierHalf, AqDeckTop, AqZ0), new Vector3(PierX[PierX.Length - 1] + PierHalf, AqDeckTop + 0.5f, AqZ0 + 0.3f), stone);
            BoxMinMax("Parapet_N", root, new Vector3(PierX[0] - PierHalf, AqDeckTop, AqZ1 - 0.3f), new Vector3(PierX[PierX.Length - 1] + PierHalf, AqDeckTop + 0.5f, AqZ1), stone);
            var ch = BoxMinMax("Channel_Water", root, new Vector3(PierX[0] - PierHalf, AqDeckTop, 16.5f), new Vector3(PierX[PierX.Length - 1] + PierHalf, AqDeckTop + 0.06f, 17.5f), water);
            ch.AddComponent<NonWalkableSurface>();
            var arches = new GameObject("Arches").transform;
            arches.SetParent(root, false);
            for (int i = 0; i < PierX.Length - 1; i++)
                ArchBay($"Arch_{i}", arches, PierX[i] + PierHalf, PierX[i + 1] - PierHalf, AqSpring, AqDeckBottom, AqZ0, AqZ1, stoneLight);
            // Storage crate hanging under the deck (supply "under the ceiling").
            BoxMinMax("HangingStore", root, new Vector3(2.65f, 4.5f, 16.5f), new Vector3(3.65f, 5.01f, 17.5f), wood);
            // A ramp from the plaza side onto the east end of the deck (slope).
            var ramp = Prism("Aqueduct_Ramp", root, new[] { new Vector2(0f, 0f), new Vector2(9f, 0f), new Vector2(0f, AqDeckTop) }, 0f, 2.4f, stone, "Aqueduct_Ramp");
            ramp.transform.position = new Vector3(PierX[PierX.Length - 1] + PierHalf, 0f, AqZ0 + 0.6f);
        }

        static void BuildColonnade(Transform world)
        {
            var root = new GameObject("East_Colonnade").transform;
            root.SetParent(world, false);
            BoxMinMax("Portico_Roof", root, new Vector3(15f, 4.5f, -3.6f), new Vector3(27.8f, 5.1f, 3.6f), stoneLight);
            BoxMinMax("Portico_BackWall", root, new Vector3(27f, 0f, -3.6f), new Vector3(27.8f, 4.5f, 3.6f), stone);
            Box("Portico_Shelf", root, new Vector3(26.75f, 1.6f, 1.5f), new Vector3(0.5f, 0.1f, 1.4f), wood);
            for (int i = 0; i < 5; i++)
            {
                float x = 15.7f + i * 2.8f;
                foreach (float z in new[] { -3f, 3f })
                {
                    if ((i + (z > 0 ? 1 : 0)) % 2 == 0) Column($"PorticoCol_{i}_{z:0}", root, new Vector3(x, 0f, z), 0.42f, 4.5f, plaster);
                    else Box($"PorticoSq_{i}_{z:0}", root, new Vector3(x, 2.25f, z), new Vector3(0.8f, 4.5f, 0.8f), plaster);
                }
            }
            // Free-standing rows linked by lintels (beam undersides are ceilings between the columns).
            foreach (float z in new[] { -8.5f, 8.5f })
            {
                for (int i = 0; i < 5; i++)
                {
                    float x = 15f + i * 3f;
                    if (i % 2 == 0) Column($"Col_{z:0}_{i}", root, new Vector3(x, 0f, z), 0.48f, 5.2f, stoneLight);
                    else Box($"Sq_{z:0}_{i}", root, new Vector3(x, 2.6f, z), new Vector3(0.95f, 5.2f, 0.95f), stoneLight);
                }
                BoxMinMax($"Lintel_{z:0}", root, new Vector3(14.3f, 5.2f, z - 0.45f), new Vector3(27.7f, 5.8f, z + 0.45f), stone);
            }
            // Cross beams linking the rows to the portico roof (overhead route).
            foreach (float x in new[] { 18f, 24f })
            {
                BoxMinMax($"CrossBeam_N_{x:0}", root, new Vector3(x - 0.35f, 5.1f, 3.6f), new Vector3(x + 0.35f, 5.6f, 8.1f), stone);
                BoxMinMax($"CrossBeam_S_{x:0}", root, new Vector3(x - 0.35f, 5.1f, -8.1f), new Vector3(x + 0.35f, 5.6f, -3.6f), stone);
            }
        }

        static void BuildCistern(Transform world)
        {
            var root = new GameObject("South_Cistern").transform;
            root.SetParent(world, false);
            const float h = 3.6f, t = 0.8f;
            // North wall with two doors.
            BoxMinMax("N_Wall_W", root, new Vector3(-11f, 0f, -15.8f), new Vector3(-6.2f, h, -15f), stone);
            BoxMinMax("N_Wall_C", root, new Vector3(-3.8f, 0f, -15.8f), new Vector3(3.8f, h, -15f), stone);
            BoxMinMax("N_Wall_E", root, new Vector3(6.2f, 0f, -15.8f), new Vector3(11f, h, -15f), stone);
            BoxMinMax("N_Lintel_W", root, new Vector3(-6.2f, 2.6f, -15.8f), new Vector3(-3.8f, h, -15f), stoneDark);
            BoxMinMax("N_Lintel_E", root, new Vector3(3.8f, 2.6f, -15.8f), new Vector3(6.2f, h, -15f), stoneDark);
            // South wall with one door.
            BoxMinMax("S_Wall_W", root, new Vector3(-11f, 0f, -27f), new Vector3(-1.2f, h, -26.2f), stone);
            BoxMinMax("S_Wall_E", root, new Vector3(1.2f, 0f, -27f), new Vector3(11f, h, -26.2f), stone);
            BoxMinMax("S_Lintel", root, new Vector3(-1.2f, 2.6f, -27f), new Vector3(1.2f, h, -26.2f), stoneDark);
            // West / east walls with a door each.
            foreach (float sx in new[] { -1f, 1f })
            {
                float x0 = sx < 0 ? -11f : 10.2f, x1 = x0 + t;
                string s = sx < 0 ? "W" : "E";
                BoxMinMax($"{s}_Wall_S", root, new Vector3(x0, 0f, -26.2f), new Vector3(x1, h, -22.2f), stone);
                BoxMinMax($"{s}_Wall_N", root, new Vector3(x0, 0f, -19.8f), new Vector3(x1, h, -15.8f), stone);
                BoxMinMax($"{s}_Lintel", root, new Vector3(x0, 2.6f, -22.2f), new Vector3(x1, h, -19.8f), stoneDark);
            }
            BoxMinMax("Roof", root, new Vector3(-11.4f, h, -27.4f), new Vector3(11.4f, h + 0.4f, -14.6f), stoneLight);
            foreach (Vector2 c in new[] { new Vector2(-4.5f, -18.5f), new Vector2(4.5f, -18.5f), new Vector2(-4.5f, -23.5f), new Vector2(4.5f, -23.5f) })
                Column($"Cistern_Col_{c.x:0}_{c.y:0}", root, new Vector3(c.x, 0f, c.y), 0.4f, h, plaster);
            var pool = BoxMinMax("Cistern_Pool", root, new Vector3(-2.5f, -0.3f, -23f), new Vector3(2.5f, 0.04f, -18.8f), water);
            pool.AddComponent<NonWalkableSurface>();
            Box("Cistern_Shelf", root, new Vector3(-9.95f, 1.6f, -24f), new Vector3(0.5f, 0.1f, 1.4f), wood);
            BoxMinMax("Cistern_HangingStore", root, new Vector3(6.4f, 3.1f, -24.6f), new Vector3(7.6f, h + 0.01f, -23.4f), wood);
        }

        static void BuildHouses(Transform world)
        {
            var root = new GameObject("Houses").transform;
            root.SetParent(world, false);
            BoxMinMax("House_NW", root, new Vector3(-11f, 0f, 7f), new Vector3(-7f, 6f, 12f), plaster);
            Eaves("House_NW", root, new Vector3(-11f, 0f, 7f), new Vector3(-7f, 6f, 12f), 0.6f, 0.3f, stoneDark);
            BoxMinMax("House_NE", root, new Vector3(7f, 0f, 7f), new Vector3(11f, 7.5f, 11f), plaster);
            Eaves("House_NE", root, new Vector3(7f, 0f, 7f), new Vector3(11f, 7.5f, 11f), 0.6f, 0.3f, stoneDark);
            BoxMinMax("House_SW", root, new Vector3(-11f, 0f, -12f), new Vector3(-7f, 4f, -7f), plaster);
            var gable = Prism("House_SW_Gable", root, new[] { new Vector2(2.6f, 2f), new Vector2(0f, 0f), new Vector2(5.2f, 0f) }, 0f, 5.8f, stoneDark, "House_SW_Gable");
            gable.transform.position = new Vector3(-11.6f, 4f, -12.4f);
            BoxMinMax("House_SE", root, new Vector3(7f, 0f, -12f), new Vector3(11.5f, 5f, -7f), plaster);
            Eaves("House_SE", root, new Vector3(7f, 0f, -12f), new Vector3(11.5f, 5f, -7f), 0.7f, 0.3f, stoneDark);
            // Covered passage from the NE house toward the aqueduct (ceiling route).
            BoxMinMax("Passage_Roof", root, new Vector3(8f, 3.4f, 11f), new Vector3(10f, 3.7f, 15.2f), teal);
            Box("Passage_Post", root, new Vector3(8.15f, 1.7f, 14.9f), new Vector3(0.2f, 3.4f, 0.2f), wood);
            Box("Passage_Post2", root, new Vector3(9.85f, 1.7f, 14.9f), new Vector3(0.2f, 3.4f, 0.2f), wood);
        }

        static void BuildCloister(Transform world)
        {
            var root = new GameObject("Outer_Cloister").transform;
            root.SetParent(world, false);
            const float inner = 32f, outer = 36.4f, wall = 0.8f, h = 4f, roofT = 0.35f;
            BoxMinMax("Wall_N", root, new Vector3(-outer - wall, 0f, outer), new Vector3(outer + wall, h + 0.4f, outer + wall), stoneDark);
            BoxMinMax("Wall_S", root, new Vector3(-outer - wall, 0f, -outer - wall), new Vector3(outer + wall, h + 0.4f, -outer), stoneDark);
            BoxMinMax("Wall_E", root, new Vector3(outer, 0f, -outer), new Vector3(outer + wall, h + 0.4f, outer), stoneDark);
            BoxMinMax("Wall_W", root, new Vector3(-outer - wall, 0f, -outer), new Vector3(-outer, h + 0.4f, outer), stoneDark);
            BoxMinMax("Roof_N", root, new Vector3(-outer, h, inner), new Vector3(outer, h + roofT, outer), teal);
            BoxMinMax("Roof_S", root, new Vector3(-outer, h, -outer), new Vector3(outer, h + roofT, -inner), teal);
            BoxMinMax("Roof_E", root, new Vector3(inner, h, -inner), new Vector3(outer, h + roofT, inner), teal);
            BoxMinMax("Roof_W", root, new Vector3(-outer, h, -inner), new Vector3(-inner, h + roofT, inner), teal);
            for (float s = -inner; s <= inner + 0.01f; s += 4f)
            {
                Box($"Post_N_{s:0}", root, new Vector3(s, h * 0.5f, inner + 0.25f), new Vector3(0.5f, h, 0.5f), stone);
                Box($"Post_S_{s:0}", root, new Vector3(s, h * 0.5f, -inner - 0.25f), new Vector3(0.5f, h, 0.5f), stone);
                if (Mathf.Abs(s) < inner - 0.1f)
                {
                    Box($"Post_E_{s:0}", root, new Vector3(inner + 0.25f, h * 0.5f, s), new Vector3(0.5f, h, 0.5f), stone);
                    Box($"Post_W_{s:0}", root, new Vector3(-inner - 0.25f, h * 0.5f, s), new Vector3(0.5f, h, 0.5f), stone);
                }
            }
            Stall("Cloister_Stall_NE", root, new Vector3(30f, 0f, 30f), new Vector2(2.6f, 2.6f), 2.6f, 0f, tealDark, true);

            // Covered spokes: roofed passages flush with the cloister roof that reach each district, so the
            // all-day shade of the loop stays connected to the districts even at noon (short shadows).
            // Their undersides continue the cloister ceiling: an upside-down route into every district.
            void Spoke(string name, Vector3 min, Vector3 max, Vector3 postA, Vector3 postB)
            {
                BoxMinMax($"Spoke_{name}_Roof", root, new Vector3(min.x, h, min.z), new Vector3(max.x, h + roofT, max.z), tealDark);
                Box($"Spoke_{name}_PostA", root, new Vector3(postA.x, h * 0.5f, postA.z), new Vector3(0.35f, h, 0.35f), wood);
                Box($"Spoke_{name}_PostB", root, new Vector3(postB.x, h * 0.5f, postB.z), new Vector3(0.35f, h, 0.35f), wood);
            }
            Spoke("N", new Vector3(1.6f, 0f, AqZ1), new Vector3(4.7f, 0f, inner), new Vector3(1.8f, 0f, AqZ1 + 0.5f), new Vector3(4.5f, 0f, AqZ1 + 0.5f));
            Spoke("W", new Vector3(-inner, 0f, -1.6f), new Vector3(-27f, 0f, 1.6f), new Vector3(-27.5f, 0f, -1.4f), new Vector3(-27.5f, 0f, 1.4f));
            Spoke("E", new Vector3(27.8f, 0f, -1.6f), new Vector3(inner, 0f, 1.6f), new Vector3(28.3f, 0f, -1.4f), new Vector3(28.3f, 0f, 1.4f));
            Spoke("S", new Vector3(-1.6f, 0f, -inner), new Vector3(1.6f, 0f, -27.4f), new Vector3(-1.4f, 0f, -27.9f), new Vector3(1.4f, 0f, -27.9f));
        }

        // ================================================================== shade network (v2)

        const float ArcadeY = 3.6f, ArcadeT = 0.35f;

        /// <summary>
        /// A covered walk around the plaza (해시계 회랑) that ties the four plaza houses, the south gate and the
        /// aqueduct piers together, plus covered streets east (colonnade) — so every district is reachable in
        /// ground shade at any hour, while the open plaza in the middle stays the risky shortcut.
        /// Its underside is one continuous ceiling loop.
        /// </summary>
        static void BuildPlazaArcade(Transform world)
        {
            var root = new GameObject("Plaza_Arcade").transform;
            root.SetParent(world, false);
            void Walk(string n, float x0, float z0, float x1, float z1, Vector2[] posts)
            {
                BoxMinMax($"Arcade_{n}_Roof", root, new Vector3(x0, ArcadeY, z0), new Vector3(x1, ArcadeY + ArcadeT, z1), tealDark);
                BoxMinMax($"Arcade_{n}_Fascia", root, new Vector3(x0, ArcadeY + ArcadeT, z0), new Vector3(x1, ArcadeY + ArcadeT + 0.12f, z1), stoneLight);
                int i = 0;
                foreach (Vector2 p in posts) Box($"Arcade_{n}_Post{i++}", root, new Vector3(p.x, ArcadeY * 0.5f, p.y), new Vector3(0.36f, ArcadeY, 0.36f), stone);
            }
            Walk("N", -7f, 11.4f, 8f, 15.2f, new[] { new Vector2(-6.2f, 11.7f), new Vector2(-3.1f, 11.7f), new Vector2(3.1f, 11.7f), new Vector2(6.2f, 11.7f) });
            Walk("S", -7f, -12f, 7f, -9.4f, new[] { new Vector2(-4.6f, -9.7f), new Vector2(-1.5f, -9.7f), new Vector2(1.5f, -9.7f), new Vector2(4.6f, -9.7f) });
            Walk("W", -11f, -7f, -8.6f, 7f, new[] { new Vector2(-8.9f, -4.6f), new Vector2(-8.9f, -1.5f), new Vector2(-8.9f, 1.5f), new Vector2(-8.9f, 4.6f) });
            Walk("E", 8.6f, -7f, 11.2f, 7f, new[] { new Vector2(8.9f, -4.6f), new Vector2(8.9f, -1.5f), new Vector2(8.9f, 1.5f), new Vector2(8.9f, 4.6f) });
            // Covered street to the colonnade portico.
            // Its roof climbs from the arcade (3.6 m) to the portico (4.5 m) so the underside is one ceiling path.
            {
                Vector3 from = new Vector3(10.9f, ArcadeY + ArcadeT * 0.5f, 0f), to = new Vector3(15.6f, 4.5f + ArcadeT * 0.5f, 0f);
                var street = Box("Arcade_EastStreet_Roof", root, (from + to) * 0.5f, new Vector3(3.2f, ArcadeT, (to - from).magnitude), tealDark);
                street.transform.rotation = Quaternion.LookRotation((to - from).normalized, Vector3.up) ;
                Box("Arcade_EastStreet_PostS", root, new Vector3(13.2f, 2f, -1.4f), new Vector3(0.3f, 4f, 0.3f), stone);
                Box("Arcade_EastStreet_PostN", root, new Vector3(13.2f, 2f, 1.4f), new Vector3(0.3f, 4f, 0.3f), stone);
            }
            // Low benches / planters along the arcade: extra climbable edges, shade pockets at their feet.
            Box("Arcade_Planter_W", root, new Vector3(-9.8f, 0.35f, 0f), new Vector3(0.9f, 0.7f, 3.2f), stoneDark);
            Box("Arcade_Planter_E", root, new Vector3(9.8f, 0.35f, 4f), new Vector3(0.9f, 0.7f, 2.6f), stoneDark);
            Box("Arcade_Bench_S", root, new Vector3(-3f, 0.25f, -11.2f), new Vector3(2.4f, 0.5f, 0.7f), wood);

            // Laundry-line cloths across the open plaza, flush with the arcade roofs: their shadow is a
            // strip that sweeps with the sun but always runs arcade to arcade, and their underside is a
            // ceiling path straight across the square. The four quarters of the square stay sunny.
            BoxMinMax("Laundry_NS", root, new Vector3(-4.1f, ArcadeY, -9.4f), new Vector3(-2.3f, ArcadeY + 0.12f, 11.4f), plaster);
            BoxMinMax("Laundry_EW", root, new Vector3(-8.6f, ArcadeY, -3.9f), new Vector3(8.6f, ArcadeY + 0.12f, -2.1f), teal);
            foreach (Vector2 p in new[] { new Vector2(-3.2f, 4.2f), new Vector2(-3.2f, -6.6f), new Vector2(4.4f, -3f), new Vector2(-6.2f, -3f) })
                Box($"Laundry_Pole_{p.x:0}_{p.y:0}", root, new Vector3(p.x, ArcadeY * 0.5f, p.y), new Vector3(0.16f, ArcadeY, 0.16f), wood);
        }

        /// <summary>
        /// Cloth strips across the tent market, laid on the west arcade roof and tied to the market hall wall:
        /// they shade the aisles between the stall rows and form ceilings from the plaza into the hall.
        /// </summary>
        static void BuildMarketTarps(Transform world)
        {
            var root = new GameObject("Market_Tarps").transform;
            root.SetParent(world, false);
            float y0 = ArcadeY + ArcadeT, y1 = y0 + 0.1f;
            (float z, float w)[] strips = { (-7.4f, 2.2f), (-3.6f, 2.0f), (0f, 1.1f), (5.4f, 2.0f), (8.9f, 1.8f) };
            int i = 0;
            foreach ((float z, float w) in strips)
            {
                BoxMinMax($"Tarp_{i}", root, new Vector3(-21f, y0, z - w * 0.5f), new Vector3(-11f, y1, z + w * 0.5f), i % 2 == 0 ? teal : tealDark);
                Box($"Tarp_{i}_Pole", root, new Vector3(-15.9f, y0 * 0.5f, z), new Vector3(0.14f, y0, 0.14f), wood);
                i++;
            }
        }

        struct Rect2 { public float x0, z0, x1, z1; public Rect2(float a, float b, float c, float d) { x0 = a; z0 = b; x1 = c; z1 = d; } }

        /// <summary>
        /// Dense alley quarters in the yards between the districts and the cloister: houses of mixed height
        /// with 1.8–2.4 m alleys (shade at every hour), cloth canopies across alleys (ceiling links between
        /// house walls) and plank bridges between roofs. Deterministic per quarter seed (re-runs match).
        /// </summary>
        static void BuildQuarters(Transform world)
        {
            var root = new GameObject("Quarters").transform;
            root.SetParent(world, false);
            var keepClear = new List<Rect2>
            {
                new Rect2(19.4f, 14.6f, 29.6f, 19.4f),   // aqueduct ramp
                new Rect2(28.2f, 28.2f, 31.8f, 31.8f),   // cloister stall
                new Rect2(0.9f, 19f, 5.4f, 32f),         // north spoke + strawberry spawn + graph seed
                new Rect2(-31.8f, -1.8f, -27f, 1.8f),    // west spoke
                new Rect2(-1.8f, -31.8f, 1.8f, -27f),    // south spoke
            };
            Quarter(root, "NW", -30.6f, 13.6f, -21.2f, 30.6f, 11, keepClear);
            Quarter(root, "NE", 21.2f, 13.6f, 30.6f, 30.6f, 23, keepClear);
            Quarter(root, "SW", -30.6f, -30.6f, -13.6f, -13.4f, 37, keepClear);
            Quarter(root, "SE", 13.6f, -30.6f, 30.6f, -13.4f, 41, keepClear);
            Quarter(root, "N", -19f, 20.4f, 19f, 30.6f, 53, keepClear);
        }

        static void Quarter(Transform parent, string name, float x0, float z0, float x1, float z1, int seed, List<Rect2> keepClear)
        {
            var root = new GameObject("Quarter_" + name).transform;
            root.SetParent(parent, false);
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            List<Vector2> Spans(float a0, float a1)
            {
                var l = new List<Vector2>();
                float a = a0;
                while (a1 - a >= 2.6f)
                {
                    float w = Mathf.Round(R(3f, 4.8f) * 10f) / 10f;
                    if (a1 - a - w < 2.6f + 1.8f) w = a1 - a;     // last one takes the rest
                    if (w > 6f) w = 6f;
                    l.Add(new Vector2(a, a + w));
                    a += w + Mathf.Round(R(1.8f, 2.4f) * 10f) / 10f;
                }
                return l;
            }
            List<Vector2> xs = Spans(x0, x1), zs = Spans(z0, z1);
            var h = new float[xs.Count, zs.Count];
            Material[] wallMats = { plaster, stone, stoneLight, plaster };
            Material[] cloth = { teal, tealDark };
            for (int i = 0; i < xs.Count; i++)
                for (int j = 0; j < zs.Count; j++)
                {
                    var r = new Rect2(xs[i].x, zs[j].x, xs[i].y, zs[j].y);
                    bool blocked = keepClear.Exists(k => r.x0 < k.x1 + 0.6f && r.x1 > k.x0 - 0.6f && r.z0 < k.z1 + 0.6f && r.z1 > k.z0 - 0.6f);
                    double roll = rng.NextDouble();
                    if (blocked) { h[i, j] = 0f; continue; }
                    if (roll < 0.14)
                    {
                        // Courtyard with a sail on posts (a shade pool you can also hang under).
                        h[i, j] = -1f;
                        float sy = Mathf.Round(R(2.6f, 3.2f) * 10f) / 10f;
                        BoxMinMax($"Q{name}_{i}_{j}_Sail", root, new Vector3(r.x0 + 0.3f, sy, r.z0 + 0.3f), new Vector3(r.x1 - 0.3f, sy + 0.1f, r.z1 - 0.3f), cloth[(i + j) % 2]);
                        foreach (Vector2 c in new[] { new Vector2(r.x0 + 0.45f, r.z0 + 0.45f), new Vector2(r.x1 - 0.45f, r.z0 + 0.45f), new Vector2(r.x0 + 0.45f, r.z1 - 0.45f), new Vector2(r.x1 - 0.45f, r.z1 - 0.45f) })
                            Box($"Q{name}_{i}_{j}_SailPost", root, new Vector3(c.x, sy * 0.5f, c.y), new Vector3(0.14f, sy, 0.14f), wood);
                        continue;
                    }
                    float hh = Mathf.Round(R(2.8f, 6.4f) * 10f) / 10f;
                    h[i, j] = hh;
                    BoxMinMax($"Q{name}_{i}_{j}_House", root, new Vector3(r.x0, 0f, r.z0), new Vector3(r.x1, hh, r.z1), wallMats[rng.Next(wallMats.Length)]);
                    if (rng.NextDouble() < 0.45)   // a roof kiosk: one more level to climb, one more wall to hide behind
                    {
                        float kx = R(r.x0 + 0.3f, r.x1 - 1.8f), kz = R(r.z0 + 0.3f, r.z1 - 1.8f);
                        BoxMinMax($"Q{name}_{i}_{j}_Kiosk", root, new Vector3(kx, hh, kz), new Vector3(kx + 1.5f, hh + 1.6f, kz + 1.5f), stoneDark);
                    }
                    if (rng.NextDouble() < 0.5)   // street-side eave
                    {
                        bool alongX = rng.NextDouble() < 0.5;
                        float ey = Mathf.Max(2.2f, hh - 0.6f);
                        if (alongX) BoxMinMax($"Q{name}_{i}_{j}_Eave", root, new Vector3(r.x0, ey, r.z0 - 0.9f), new Vector3(r.x1, ey + 0.1f, r.z0), cloth[rng.Next(2)]);
                        else BoxMinMax($"Q{name}_{i}_{j}_Eave", root, new Vector3(r.x1, ey, r.z0), new Vector3(r.x1 + 0.9f, ey + 0.1f, r.z1), cloth[rng.Next(2)]);
                    }
                }
            // Alley links between neighbouring houses: cloth canopies (shade + ceiling) and roof planks.
            for (int i = 0; i < xs.Count; i++)
                for (int j = 0; j < zs.Count; j++)
                {
                    if (h[i, j] <= 0f) continue;
                    if (i + 1 < xs.Count && h[i + 1, j] > 0f) Link(true, xs[i].y, xs[i + 1].x, zs[j].x, zs[j].y, h[i, j], h[i + 1, j], $"{i}_{j}x");
                    if (j + 1 < zs.Count && h[i, j + 1] > 0f) Link(false, zs[j].y, zs[j + 1].x, xs[i].x, xs[i].y, h[i, j], h[i, j + 1], $"{i}_{j}z");
                }

            void Link(bool acrossX, float a0, float a1, float b0, float b1, float ha, float hb, string id)
            {
                float low = Mathf.Min(ha, hb);
                double roll = rng.NextDouble();
                float bc = R(b0 + 0.6f, b1 - 0.6f);
                if (roll < 0.6)
                {
                    float cy = Mathf.Max(2.3f, low - R(0.4f, 1.2f));
                    float half = Mathf.Min((b1 - b0) * 0.5f - 0.2f, R(0.8f, 1.6f));
                    Vector3 mn = acrossX ? new Vector3(a0, cy, bc - half) : new Vector3(bc - half, cy, a0);
                    Vector3 mx = acrossX ? new Vector3(a1, cy + 0.1f, bc + half) : new Vector3(bc + half, cy + 0.1f, a1);
                    BoxMinMax($"Q{name}_{id}_Canopy", root, mn, mx, cloth[rng.Next(2)]);
                }
                if (roll > 0.72 && Mathf.Abs(ha - hb) < 1.3f)
                {
                    Vector3 mn = acrossX ? new Vector3(a0 - 0.2f, low - 0.15f, bc - 0.5f) : new Vector3(bc - 0.5f, low - 0.15f, a0 - 0.2f);
                    Vector3 mx = acrossX ? new Vector3(a1 + 0.2f, low, bc + 0.5f) : new Vector3(bc + 0.5f, low, a1 + 0.2f);
                    BoxMinMax($"Q{name}_{id}_Plank", root, mn, mx, wood);
                }
            }
        }

        /// <summary>Overhead routes between districts: plank bridges and a rope-walk beam.</summary>
        static void BuildHighRoutes(Transform world)
        {
            var root = new GameObject("High_Routes").transform;
            root.SetParent(world, false);
            void Plank(string n, Vector3 a, Vector3 b, float width)
            {
                Vector3 d = b - a;
                var go = Box(n, root, (a + b) * 0.5f, new Vector3(width, 0.16f, d.magnitude), wood);
                go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            // NE house roof → aqueduct deck (over the north arcade).
            Plank("Bridge_NEHouse_Aqueduct", new Vector3(9.4f, 7.5f, 10.6f), new Vector3(9.4f, 6.6f, 15.6f), 1.1f);
            // NW house roof → aqueduct deck.
            Plank("Bridge_NWHouse_Aqueduct", new Vector3(-9f, 6f, 11.6f), new Vector3(-9f, 6.6f, 15.6f), 1.1f);
            // Market hall roof → west arcade roof (down-ramp over the stalls).
            Plank("Bridge_Hall_Arcade", new Vector3(-21.4f, 5.5f, -4.8f), new Vector3(-11.2f, ArcadeY + ArcadeT, -4.8f), 1f);
            // Cistern roof ↔ SE house roof.
            Plank("Bridge_Cistern_SEHouse", new Vector3(9.2f, 4f, -15f), new Vector3(9.2f, 5f, -11.6f), 1f);
            // Colonnade lintel → portico roof is linked by cross beams already; add a beam to the SE quarter.
            Plank("Beam_Colonnade_SE", new Vector3(21f, 5.5f, -8.9f), new Vector3(21f, 4.6f, -13.6f), 0.7f);
        }

        static void BuildZones()
        {
            var root = new GameObject("Zones").transform;
            void Z(ZoneId id, string name, Vector3 min, Vector3 max)
            {
                var go = new GameObject($"Zone_{id}");
                go.transform.SetParent(root, false);
                var z = go.AddComponent<SundaeZone>();
                z.id = id;
                z.displayName = name;
                z.bounds = new Bounds((min + max) * 0.5f, max - min);
            }
            Z(ZoneId.Plaza, "중앙 해시계 광장", new Vector3(-12f, -1f, -12.5f), new Vector3(12f, 23f, 13f));
            Z(ZoneId.WestMarket, "서쪽 천막시장", new Vector3(-30f, -1f, -12.5f), new Vector3(-12f, 23f, 13f));
            Z(ZoneId.NorthAqueduct, "북쪽 수로교", new Vector3(-22f, -1f, 13f), new Vector3(22f, 23f, 30f));
            Z(ZoneId.EastColonnade, "동쪽 기둥 회랑", new Vector3(12f, -1f, -12.5f), new Vector3(30f, 23f, 13f));
            Z(ZoneId.SouthCistern, "남쪽 지하 저수조", new Vector3(-13f, -1f, -30f), new Vector3(13f, 23f, -12.5f));
            Z(ZoneId.OuterCloister, "외곽 회랑", new Vector3(-40f, -1f, -40f), new Vector3(40f, 23f, 40f));
        }

        static void BuildSupplies()
        {
            // Item spawn spots all over town. The item on each one is rolled per match (and re-rolled on
            // respawn), so these are places, not loadouts. Ground spots slide off any wall they ended up in.
            var root = new GameObject("Supplies").transform;
            Physics.SyncTransforms();
            int n = 0;
            void S(Vector3 p, string label, bool snap = false)
            {
                if (snap && !FindFreeSpot(ref p)) { Debug.LogWarning($"[Sundae] 보급 자리 없음: {label}"); return; }
                var go = new GameObject($"Supply_{++n:00}_{label}");
                go.transform.SetParent(root, false);
                go.transform.position = p;
                var s = go.AddComponent<SupplyPoint>();
                s.kind = SundaeItems.All[n % SundaeItems.All.Length];
                s.label = label;
            }
            // Old shelves and stores (known spots on walls / under ceilings).
            S(new Vector3(-17f, 1.0f, -6.1f), "시장 노점");
            S(new Vector3(-13.2f, 1.0f, -8.0f), "시장 노점 2");
            S(new Vector3(-20.8f, 1.75f, -3f), "시장 벽걸이 선반");
            S(new Vector3(-9.95f, 1.75f, -24f), "저수조 벽걸이 선반");
            S(new Vector3(7f, 2.85f, -24f), "저수조 천장 밑 창고");
            S(new Vector3(26.75f, 1.75f, 1.5f), "회랑 벽걸이 선반");
            S(new Vector3(3.15f, 4.3f, 17f), "수로교 천장 밑 창고");
            S(new Vector3(30f, 1.0f, 29.1f), "외곽 노점");
            // Plaza arcade ring and covered street.
            S(new Vector3(-4.5f, 0.9f, 13.3f), "북쪽 아케이드", true);
            S(new Vector3(5.5f, 0.9f, 13.3f), "북쪽 아케이드 2", true);
            S(new Vector3(0f, ArcadeY - 0.7f, 13.3f), "북쪽 아케이드 천장", false);
            S(new Vector3(-3f, 0.9f, -10.7f), "남쪽 아케이드", true);
            S(new Vector3(-9.8f, 0.9f, 3.5f), "서쪽 아케이드", true);
            S(new Vector3(9.9f, 0.9f, -3.5f), "동쪽 아케이드", true);
            S(new Vector3(13.4f, 0.9f, 0f), "지붕 덮인 골목", true);
            S(new Vector3(5f, ArcadeY + ArcadeT + 0.6f, -10.7f), "남쪽 아케이드 지붕 위 (볕)", false);
            // Market tarps.
            S(new Vector3(-17.5f, 0.9f, -3.6f), "시장 차양 밑", true);
            S(new Vector3(-14f, 0.9f, 5.4f), "시장 차양 밑 2", true);
            // Alley quarters (snapped into the alleys between houses).
            S(new Vector3(-26f, 0.9f, 22f), "북서 골목", true);
            S(new Vector3(-24f, 0.9f, 28f), "북서 골목 2", true);
            S(new Vector3(26f, 0.9f, 22f), "북동 골목", true);
            S(new Vector3(24f, 0.9f, 28f), "북동 골목 2", true);
            S(new Vector3(-22f, 0.9f, -22f), "남서 골목", true);
            S(new Vector3(-27f, 0.9f, -27f), "남서 골목 2", true);
            S(new Vector3(22f, 0.9f, -22f), "남동 골목", true);
            S(new Vector3(27f, 0.9f, -27f), "남동 골목 2", true);
            S(new Vector3(-10f, 0.9f, 25f), "북쪽 골목", true);
            S(new Vector3(10f, 0.9f, 25f), "북쪽 골목 2", true);
            S(new Vector3(0f, 0.9f, 28.5f), "북쪽 골목 3", true);
        }

        /// <summary>Moves a ground spot (y = height above floor) to the nearest place not inside geometry.</summary>
        static bool FindFreeSpot(ref Vector3 p)
        {
            for (int ring = 0; ring <= 8; ring++)
            {
                int steps = ring == 0 ? 1 : ring * 8;
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    Vector3 q = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (ring * 0.5f);
                    if (Physics.CheckSphere(q, 0.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(q, Vector3.down, out RaycastHit h, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    p = new Vector3(q.x, h.point.y + 0.9f, q.z);
                    return true;
                }
            }
            return false;
        }

        // ================================================================== systems, actors, cameras

        static void BuildRig(Light light, SundaePaletteData pal)
        {
            var systems = new GameObject("Systems");
            var clock = systems.AddComponent<SundaeClock>();
            var sun = systems.AddComponent<SundaeSun>();
            var shadows = systems.AddComponent<SundaeShadowService>();
            var input = systems.AddComponent<PlayerInputReader>();
            var extra = systems.AddComponent<SundaeInput>();
            var palette = systems.AddComponent<SundaePalette>();
            systems.AddComponent<SundaeFx>();
            systems.AddComponent<SundaeAudio>();
            var match = systems.AddComponent<SundaeMatch>();
            var hud = systems.AddComponent<SundaeHUD>();
            var dev = systems.AddComponent<SundaeDevTools>();
            var opening = systems.AddComponent<SundaeOpening>();

            palette.snow = pal.snow; palette.scarf = pal.scarf; palette.bag = pal.bag; palette.bowlBlue = pal.bowlBlue;
            palette.cloudIce = pal.cloudIce; palette.cloudPattern = pal.cloudPattern; palette.spoonMetal = pal.spoon;
            palette.botSkin = pal.botSkin; palette.bean = pal.bean; palette.strawberry = pal.strawberry; palette.mango = pal.mango;
            palette.matcha = pal.matcha; palette.grape = pal.grape; palette.milk = pal.milk; palette.mirror = pal.mirror;
            palette.lighterRed = pal.lighterRed; palette.lighterCap = pal.lighterCap; palette.awningCloth = pal.awning;
            palette.previewOk = pal.previewOk; palette.previewBad = pal.previewBad; palette.beam = pal.beam; palette.flame = pal.flame;
            palette.line = pal.line; palette.particle = pal.particle;

            // Camera: free flight while hiding, the prototype's follow camera during the chase.
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.8f, 0.93f);
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 600f;
            cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 16f, -30f), Quaternion.Euler(28f, 0f, 0f));
            var follow = camGo.AddComponent<ShadowFollowCamera>();
            follow.enabled = false;
            var hide = camGo.AddComponent<SundaeHideController>();
            hide.enabled = false;

            // Player.
            var playerGo = new GameObject("Seol_Player");
            playerGo.transform.position = PlayerSpawn;
            var player = playerGo.AddComponent<SundaePlayer>();
            var loadout = playerGo.AddComponent<SundaeLoadout>();

            // Bots: shared AI, different flavours and first search areas.
            var botsRoot = new GameObject("Bots").transform;
            var bots = new List<SundaeBot>();
            void Bot(Flavor f, ZoneId zone, bool ceil, bool vert, float speed)
            {
                var go = new GameObject($"Bot_{SundaeArt.FlavorName(f)}");
                go.transform.SetParent(botsRoot, false);
                var b = go.AddComponent<SundaeBot>();
                b.flavor = f; b.homeZone = zone; b.prefersCeilings = ceil; b.prefersVertical = vert; b.speedScale = speed;
                bots.Add(b);
            }
            Bot(Flavor.Strawberry, ZoneId.NorthAqueduct, true, false, 1.0f);
            Bot(Flavor.Mango, ZoneId.OuterCloister, false, false, 1.08f);
            Bot(Flavor.Matcha, ZoneId.SouthCistern, false, false, 0.95f);
            Bot(Flavor.Grape, ZoneId.EastColonnade, false, true, 1.0f);
            Bot(Flavor.Milk, ZoneId.WestMarket, false, false, 0.97f);

            // Markers.
            var markers = new GameObject("Markers").transform;
            Transform M(string n, Vector3 p, Quaternion? r = null)
            {
                var go = new GameObject(n);
                go.transform.SetParent(markers, false);
                go.transform.SetPositionAndRotation(p, r ?? Quaternion.identity);
                return go.transform;
            }
            Transform pSpawn = M("PlayerSpawn", PlayerSpawn);
            Transform[] bSpawns =
            {
                M("BotSpawn_Strawberry", new Vector3(3.15f, 0f, 20.5f)),
                M("BotSpawn_Mango", new Vector3(-34f, 0f, 0f)),
                M("BotSpawn_Matcha", new Vector3(7f, 0f, -20f)),
                M("BotSpawn_Grape", new Vector3(21f, 0f, 0f)),
                M("BotSpawn_Milk", new Vector3(-17f, 0f, 0.5f)),
            };
            Transform[] seeds =
            {
                M("GraphSeed_Plaza", new Vector3(0f, 0f, -6f)),
                M("GraphSeed_Market", new Vector3(-15f, 0f, -11f)),
                M("GraphSeed_Aqueduct", new Vector3(3f, 0f, 21f)),
                M("GraphSeed_Colonnade", new Vector3(21f, 0f, 0f)),
                M("GraphSeed_Cistern", new Vector3(7f, 0f, -20f)),
                M("GraphSeed_Cloister", new Vector3(-34f, 0f, 0f)),
            };
            Transform well = M("WellPoint", new Vector3(0f, 0.9f, 0f));
            Transform wide = M("Shot_Wide", new Vector3(-26f, 17f, -26f), Quaternion.LookRotation(new Vector3(0f, 3f, 4f) - new Vector3(-26f, 17f, -26f)));
            // Cut 2: under the north arcade ceiling; the spoons start hidden above its roof and slide down through it.
            float ceil = ArcadeY - ArcadeT * 0.5f;
            Transform arch = M("Shot_Arch", new Vector3(0f, 1.3f, 8.6f), Quaternion.LookRotation(new Vector3(0f, ceil - 1.4f, 13.3f) - new Vector3(0f, 1.3f, 8.6f)));
            Transform spoonAnchor = M("Opening_SpoonAnchor", new Vector3(0f, ceil + 1.85f, 13.3f));
            // Cut 3: 설이 out in the plaza sun, facing the camera.
            Transform seolStand = M("Opening_SeolStand", new Vector3(0f, 0f, 2.2f), Quaternion.LookRotation(Vector3.back));
            Transform seolShot = M("Shot_Seol", new Vector3(0.7f, 1.5f, -0.9f), Quaternion.LookRotation(new Vector3(0f, 1.05f, 2.2f) - new Vector3(0.7f, 1.5f, -0.9f)));
            var runtime = new GameObject("Runtime").transform;

            // Wiring.
            Set(sun, "clock", clock); Set(sun, "sunLight", light);
            SetArray(sun, "skyCameras", new Object[] { cam });
            Set(shadows, "clock", clock);
            Set(follow, "input", input);
            Phase1SceneBuilder.SetFloat(follow, "initialYaw", 0f);
            Phase1SceneBuilder.SetFloat(follow, "distance", 6.5f);
            Set(hide, "match", match); Set(hide, "input", input); Set(hide, "extra", extra);
            Set(opening, "cameraTransform", camGo.transform); Set(opening, "extra", extra);
            Set(opening, "wideShot", wide); Set(opening, "archShot", arch); Set(opening, "spoonAnchor", spoonAnchor);
            Set(opening, "seolShot", seolShot); Set(opening, "seolStand", seolStand);
            Set(hud, "match", match); Set(hud, "followCamera", follow);
            Set(dev, "match", match); Set(dev, "extra", extra);
            Set(dev, "shadeSampleMaterial", KagemichiProjectSetup.Get("DebugShadowSample"));
            Set(dev, "litSampleMaterial", KagemichiProjectSetup.Get("DebugLitSample"));
            Set(dev, "lineMaterial", pal.line);
            Set(player, "input", input); Set(player, "cameraRig", follow);

            Set(match, "clock", clock); Set(match, "sun", sun); Set(match, "shadowService", shadows);
            Set(match, "input", input); Set(match, "extra", extra); Set(match, "followCamera", follow);
            Set(match, "hideController", hide); Set(match, "opening", opening);
            Set(match, "player", player); Set(match, "loadout", loadout);
            SetArray(match, "bots", bots.ToArray());
            Set(match, "playerSpawn", pSpawn);
            SetArray(match, "botSpawns", bSpawns);
            SetArray(match, "graphSeeds", seeds);
            Set(match, "wellPoint", well);
            Set(match, "runtimeRoot", runtime);
        }

        static void Set(Object target, string field, Object value) => Phase1SceneBuilder.SetRef(target, field, value);

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError($"[Sundae] {target.GetType().Name}.{field} not found"); return; }
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
