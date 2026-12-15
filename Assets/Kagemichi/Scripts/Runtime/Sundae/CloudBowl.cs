using Kagemichi.Core;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// One of the five hidden cloud-ice bowls (the thing to protect). Sticks to any surface, oriented by the
    /// surface normal (hangs upside down on a ceiling). Has no collider, so it never blocks light or paths.
    /// Only bot spoons reduce it; sunlight just makes it sparkle (easier to spot).
    /// </summary>
    public class CloudBowl : MonoBehaviour
    {
        [SerializeField] int number = 1;
        [SerializeField] int spoons = 8;
        [SerializeField] int maxSpoons = 8;

        Transform model, ice;
        AudioSource scrapeLoop;
        float sparkleTimer;

        public int Number => number;
        public int Spoons => spoons;
        public int MaxSpoons => maxSpoons;
        public bool IsEmpty => spoons <= 0;
        public SurfacePoint Point { get; private set; }
        /// <summary>Bot currently eating (at most one).</summary>
        public SundaeBot Eater { get; set; }
        /// <summary>True while direct sun touches the bowl (refreshed by the match).</summary>
        public bool Exposed { get; set; }
        public float LastAnnounceTime { get; set; } = -999f;
        public bool BeingEaten => Eater != null;
        /// <summary>Point a spoon must reach (just above the ice).</summary>
        public Vector3 EatPoint => Point.position + Point.normal * 0.3f;

        public static CloudBowl Create(int number, SurfacePoint p, int spoons, Transform parent)
        {
            var go = new GameObject($"CloudBowl_{number}");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<CloudBowl>();
            b.number = number;
            b.spoons = b.maxSpoons = spoons;
            b.model = SundaeArt.BuildCloudBowl(go.transform, out b.ice);
            b.scrapeLoop = SundaeAudio.CreateLoop(Sfx.Scrape, go.transform, 0.9f);
            b.Place(p);
            return b;
        }

        public void Place(SurfacePoint p)
        {
            Point = p;
            SurfaceMath.BuildTangents(p.normal, out Vector3 t1, out _);
            transform.SetPositionAndRotation(p.position, Quaternion.LookRotation(t1, p.normal));
            UpdateIce();
        }

        /// <summary>A spoonful reached a bot's mouth.</summary>
        public void TakeSpoon()
        {
            if (spoons <= 0) return;
            spoons--;
            UpdateIce();
            SundaeAudio.PlayAt(Sfx.Bite, transform.position, 0.9f);
            if (SundaeFx.Instance != null)
                SundaeFx.Instance.Burst(EatPoint, new Color(0.9f, 0.95f, 1f), 6, 0.8f, 0.07f, 0.5f);
        }

        void UpdateIce()
        {
            if (ice == null) return;
            float k = maxSpoons > 0 ? spoons / (float)maxSpoons : 0f;
            ice.gameObject.SetActive(spoons > 0);
            ice.localScale = Vector3.one * Mathf.Lerp(0.35f, 1f, k);
        }

        /// <summary>Visual / audio upkeep; dt is game (scaled) time.</summary>
        public void TickVisual(float dt)
        {
            if (scrapeLoop != null)
            {
                bool want = Eater != null && !IsEmpty && Time.timeScale > 0f;
                if (want && !scrapeLoop.isPlaying) scrapeLoop.Play();
                else if (!want && scrapeLoop.isPlaying) scrapeLoop.Stop();
            }
            if (Exposed && !IsEmpty && SundaeFx.Instance != null)
            {
                sparkleTimer -= dt;
                if (sparkleTimer <= 0f)
                {
                    sparkleTimer = 0.08f;
                    SundaeFx.Instance.Sparkle(EatPoint, new Color(1f, 1f, 0.8f), 0.5f, 0.12f);
                }
            }
        }

        public void StopSounds()
        {
            if (scrapeLoop != null) scrapeLoop.Stop();
        }
    }
}
