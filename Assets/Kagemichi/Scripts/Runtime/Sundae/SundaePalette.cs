using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Shared materials of 그늘 한 스푼 (assigned by the scene builder; missing ones are generated). Every
    /// character / bowl / pickup model is built from primitives by <see cref="SundaeArt"/> and never casts a
    /// shadow (gameplay shadows come only from structures).
    /// </summary>
    public class SundaePalette : MonoBehaviour
    {
        public Material snow, scarf, bag, bowlBlue, cloudIce, cloudPattern, spoonMetal, botSkin, bean;
        public Material strawberry, mango, matcha, grape, milk;
        public Material mirror, lighterRed, lighterCap, awningCloth, previewOk, previewBad, beam, flame, line;
        public Material particle;

        public static SundaePalette Instance { get; private set; }

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        static readonly Dictionary<string, Material> generated = new Dictionary<string, Material>();

        public static Material Get(Material m, string fallbackName, Color color, bool unlit = false)
        {
            if (m != null) return m;
            if (generated.TryGetValue(fallbackName, out Material g) && g != null) return g;
            Shader s = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            g = new Material(s) { name = fallbackName };
            if (g.HasProperty("_BaseColor")) g.SetColor("_BaseColor", color);
            else if (g.HasProperty("_Color")) g.SetColor("_Color", color);
            generated[fallbackName] = g;
            return g;
        }
    }
}
