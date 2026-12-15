using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>Pooled particle effects: falling bits (red beans from the ceiling, melt drips), sparkles, rain.</summary>
    [DefaultExecutionOrder(-90)]
    public class SundaeFx : MonoBehaviour
    {
        ParticleSystem fall, sparkle, rain;
        public static SundaeFx Instance { get; private set; }
        public bool Raining { get; set; }

        void Awake()
        {
            Instance = this;
            Material mat = SundaePalette.Instance != null ? SundaePalette.Instance.particle : null;
            if (mat == null)
            {
                Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (s != null) mat = new Material(s);
            }
            fall = Create("FX_Fall", mat, 1f, true, ParticleSystemRenderMode.Billboard);
            sparkle = Create("FX_Sparkle", mat, 0f, false, ParticleSystemRenderMode.Billboard);
            rain = Create("FX_Rain", mat, 0f, false, ParticleSystemRenderMode.Stretch);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        ParticleSystem Create(string name, Material mat, float gravity, bool collide, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = 4000;
            main.startLifetime = 4f;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            if (collide)
            {
                var col = ps.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.mode = ParticleSystemCollisionMode.Collision3D;
                col.bounce = 0.15f;
                col.dampen = 0.85f;
                col.lifetimeLoss = 0f;
                col.quality = ParticleSystemCollisionQuality.Medium;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            if (mode == ParticleSystemRenderMode.Stretch) { r.velocityScale = 0.04f; r.lengthScale = 1f; }
            if (mat != null) r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        public void Bean(Vector3 at)
        {
            Emit(fall, at, Random.insideUnitSphere * 0.3f, new Color(0.45f, 0.1f, 0.08f), 0.07f, 6f);
        }

        public void Drip(Vector3 at, Color color)
        {
            Emit(fall, at, Random.insideUnitSphere * 0.4f, color, 0.06f, 1.5f);
        }

        public void Sparkle(Vector3 at, Color color, float radius = 0.4f, float size = 0.08f)
        {
            Emit(sparkle, at + Random.insideUnitSphere * radius, Random.insideUnitSphere * 0.3f, color, size, 0.6f);
        }

        public void Burst(Vector3 at, Color color, int count, float speed, float size, float life)
        {
            for (int i = 0; i < count; i++) Emit(sparkle, at, Random.insideUnitSphere * speed, color, size, life);
        }

        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, Color c, float size, float life)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = pos, velocity = vel, startColor = c, startSize = size, startLifetime = life,
                applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
        }

        void Update()
        {
            if (!Raining || rain == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 c = cam.transform.position;
            int n = Mathf.CeilToInt(500f * Time.unscaledDeltaTime);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = c + new Vector3(Random.Range(-14f, 14f), Random.Range(6f, 12f), Random.Range(-14f, 14f));
                Emit(rain, p, new Vector3(0.6f, -16f, 0.2f), new Color(0.7f, 0.82f, 1f, 0.7f), 0.04f, 1.2f);
            }
        }
    }
}
