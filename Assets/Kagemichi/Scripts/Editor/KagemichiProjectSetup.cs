using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Kagemichi.EditorTools
{
    /// <summary>
    /// Creates and activates the URP pipeline asset and the shared materials. Idempotent: running it again
    /// reuses existing assets. Menu: Kagemichi / 1. Setup URP + Materials.
    /// </summary>
    public static class KagemichiProjectSetup
    {
        public const string Root = "Assets/Kagemichi";
        public const string SettingsDir = Root + "/Settings";
        public const string MaterialsDir = Root + "/Materials";
        public const string PipelinePath = SettingsDir + "/Kagemichi_URP.asset";
        public const string RendererPath = SettingsDir + "/Kagemichi_URP_Renderer.asset";

        [MenuItem("Kagemichi/1. Setup URP + Materials", priority = 1)]
        public static void SetupAll()
        {
            EnsureFolder(SettingsDir);
            EnsureFolder(MaterialsDir);
            SetupPipeline();
            CreateMaterials();
            AssetDatabase.SaveAssets();
            Debug.Log("[Kagemichi] URP + materials ready.");
        }

        static void SetupPipeline()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create();
                AssetDatabase.CreateAsset(asset, PipelinePath);
                // Creates Assets/UniversalRenderer.asset with default post-processing data, then move it.
                asset.LoadBuiltinRendererData();
                AssetDatabase.SaveAssets();
                if (AssetDatabase.LoadAssetAtPath<Object>("Assets/UniversalRenderer.asset") != null)
                    AssetDatabase.MoveAsset("Assets/UniversalRenderer.asset", RendererPath);
            }

            // Shadow quality: crisp, readable shadows over the whole play space.
            asset.shadowDistance = 140f;
            asset.shadowCascadeCount = 4;
            asset.mainLightShadowmapResolution = 4096;
            var so = new SerializedObject(asset);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetFloat(so, "m_RenderScale", 1f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        static void CreateMaterials()
        {
            Lit("Sand", new Color(0.91f, 0.85f, 0.74f));
            Lit("Stone", new Color(0.95f, 0.93f, 0.89f));
            Lit("Terracotta", new Color(0.86f, 0.64f, 0.5f));
            Lit("Canopy", new Color(0.78f, 0.36f, 0.3f));
            Lit("Distant", new Color(0.88f, 0.84f, 0.78f));
            Lit("Gilded", new Color(0.93f, 0.76f, 0.36f), 0.65f, 0.6f);   // non-walkable polished gold
            Lit("Marble", new Color(0.97f, 0.96f, 0.94f), 0.75f, 0f);     // non-walkable smooth piers
            Lit("Water", new Color(0.42f, 0.56f, 0.64f), 0.92f, 0f);      // non-walkable reflecting pool
            Unlit("PlayerShadow", new Color(0.02f, 0.02f, 0.025f));
            Unlit("SenseMarker", new Color(0.45f, 0.9f, 1f));
            Unlit("DebugShadowSample", new Color(0.2f, 0.95f, 0.35f));
            Unlit("DebugLitSample", new Color(1f, 0.2f, 0.2f));
            Unlit("DebugLine", Color.white, "Universal Render Pipeline/Particles/Unlit");
            Unlit("GoalMarker", new Color(1f, 0.82f, 0.3f));
            Unlit("StartMarker", new Color(0.35f, 0.55f, 0.95f));
        }

        public static Material Get(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/{name}.mat");

        static void Lit(string name, Color color, float smoothness = 0.12f, float metallic = 0f)
        {
            Material m = GetOrCreate(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(m);
        }

        static void Unlit(string name, Color color, string shader = "Universal Render Pipeline/Unlit")
        {
            Material m = GetOrCreate(name, shader);
            m.SetColor("_BaseColor", color);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        static Material GetOrCreate(string name, string shaderName)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[Kagemichi] Shader not found: {shaderName}");
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (m == null)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader) m.shader = shader;
            m.enableInstancing = true;
            return m;
        }

        static void SetBool(SerializedObject so, string prop, bool v)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.boolValue = v; else Debug.LogWarning($"[Kagemichi] URP property {prop} not found");
        }

        static void SetFloat(SerializedObject so, string prop, float v)
        {
            var p = so.FindProperty(prop);
            if (p != null) p.floatValue = v;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
