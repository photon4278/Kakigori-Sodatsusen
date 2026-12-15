using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    public enum Sfx { Scrape, Clink, Zap, Boom, Whoosh, Pickup, Beep, Go, Thunder, Rain, Hiccup, Sizzle, Sparkle, Bite, Charge, Denied }

    /// <summary>Procedurally generated placeholder sounds (no audio assets required).</summary>
    [DefaultExecutionOrder(-90)]
    public class SundaeAudio : MonoBehaviour
    {
        const int Rate = 22050;
        readonly Dictionary<Sfx, AudioClip> clips = new Dictionary<Sfx, AudioClip>();
        AudioSource ui;
        readonly List<AudioSource> pool = new List<AudioSource>();
        public static SundaeAudio Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            ui = gameObject.AddComponent<AudioSource>();
            ui.playOnAwake = false;
            ui.spatialBlend = 0f;
            var rng = new System.Random(5);
            clips[Sfx.Scrape] = Make("scrape", 0.55f, (t, r) => Noise(r) * Stroke(t, 0.05f, 0.16f) * 0.5f + Noise(r) * Stroke(t, 0.28f, 0.14f) * 0.4f, rng, 0.35f);
            clips[Sfx.Clink] = Make("clink", 0.7f, (t, r) => (Sin(2350f, t) + 0.6f * Sin(3710f, t) + 0.3f * Sin(5200f, t)) * Mathf.Exp(-t * 7f) * 0.35f, rng);
            clips[Sfx.Bite] = Make("bite", 0.25f, (t, r) => (Sin(1900f, t) * 0.4f + Noise(r) * 0.4f) * Mathf.Exp(-t * 18f), rng);
            clips[Sfx.Zap] = Make("zap", 0.4f, (t, r) => (Sin(1600f - 2600f * t, t) * 0.5f + Noise(r) * 0.15f) * Mathf.Exp(-t * 6f), rng);
            clips[Sfx.Boom] = Make("boom", 0.9f, (t, r) => (Noise(r) * 0.7f + Sin(70f, t) * 0.6f) * Mathf.Exp(-t * 4.5f), rng, 0.15f);
            clips[Sfx.Whoosh] = Make("whoosh", 0.3f, (t, r) => Noise(r) * Mathf.Sin(Mathf.PI * t / 0.3f) * 0.3f, rng, 0.4f);
            clips[Sfx.Pickup] = Make("pickup", 0.32f, (t, r) => Sin(t < 0.1f ? 880f : t < 0.2f ? 1175f : 1568f, t) * 0.3f * Mathf.Exp(-(t % 0.1f) * 10f), rng);
            clips[Sfx.Beep] = Make("beep", 0.16f, (t, r) => Sin(880f, t) * 0.3f, rng);
            clips[Sfx.Go] = Make("go", 0.45f, (t, r) => Sin(1320f, t) * 0.32f * Mathf.Exp(-t * 3f), rng);
            clips[Sfx.Thunder] = Make("thunder", 2.8f, (t, r) => Noise(r) * (Mathf.Exp(-t * 1.4f) + 0.5f * Mathf.Exp(-Mathf.Abs(t - 0.9f) * 4f)) * 0.9f, rng, 0.04f);
            clips[Sfx.Rain] = Make("rain", 2f, (t, r) => Noise(r) * 0.22f, rng, 0.5f);
            clips[Sfx.Hiccup] = Make("hiccup", 0.25f, (t, r) => Sin(300f + 900f * t, t) * Mathf.Sin(Mathf.PI * t / 0.25f) * 0.45f, rng);
            clips[Sfx.Sizzle] = Make("sizzle", 0.5f, (t, r) => Noise(r) * 0.18f * (0.6f + 0.4f * Mathf.Sin(t * 90f)), rng, 0.8f);
            clips[Sfx.Sparkle] = Make("sparkle", 0.5f, (t, r) => (Sin(2637f, t) + Sin(3136f, t + 0.1f)) * 0.15f * Mathf.Exp(-t * 6f), rng);
            clips[Sfx.Charge] = Make("charge", 0.3f, (t, r) => Sin(660f + 900f * t, t) * 0.22f, rng);
            clips[Sfx.Denied] = Make("denied", 0.2f, (t, r) => Sin(180f, t) * 0.3f, rng);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public AudioClip Clip(Sfx s) => clips.TryGetValue(s, out AudioClip c) ? c : null;

        public static void Play(Sfx s, float volume = 1f)
        {
            if (Instance == null || Instance.ui == null) return;
            Instance.ui.PlayOneShot(Instance.Clip(s), volume);
        }

        public static void PlayAt(Sfx s, Vector3 position, float volume = 1f)
        {
            if (Instance == null) return;
            AudioSource src = Instance.GetPooled();
            src.transform.position = position;
            src.clip = Instance.Clip(s);
            src.volume = volume;
            src.Play();
        }

        /// <summary>A looping positional source parented to <paramref name="parent"/> (stopped by default).</summary>
        public static AudioSource CreateLoop(Sfx s, Transform parent, float volume = 0.8f)
        {
            var go = new GameObject("Loop_" + s);
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = Instance != null ? Instance.Clip(s) : null;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = 45f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = volume;
            return src;
        }

        AudioSource GetPooled()
        {
            foreach (AudioSource a in pool) if (a != null && !a.isPlaying) return a;
            var go = new GameObject("SfxSource");
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = 60f;
            src.rolloffMode = AudioRolloffMode.Linear;
            pool.Add(src);
            return src;
        }

        static float Sin(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);
        static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
        static float Stroke(float t, float start, float len) => t < start || t > start + len ? 0f : Mathf.Sin(Mathf.PI * (t - start) / len);

        /// <summary>Builds a clip from a generator; optional one-pole low-pass (0..1, lower = darker).</summary>
        static AudioClip Make(string name, float seconds, System.Func<float, System.Random, float> gen, System.Random rng, float lowpass = 1f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = gen(i / (float)Rate, rng);
                y += (x - y) * lowpass;
                float fade = Mathf.Clamp01((n - i) / (Rate * 0.01f));
                data[i] = Mathf.Clamp(y * fade, -1f, 1f);
            }
            var clip = AudioClip.Create("sfx_" + name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
