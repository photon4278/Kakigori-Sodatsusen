using System.Collections.Generic;
using Kagemichi.Core;
using Kagemichi.Input;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// 숨기기 phase: free-flight camera that passes through structures, bowl placement preview glued to the
    /// aimed shaded surface (oriented by its normal, upside down on ceilings), place / retrieve, the shade
    /// forecast (T) and Enter to start. Sun and bots are frozen during this phase.
    /// </summary>
    public class SundaeHideController : MonoBehaviour
    {
        [SerializeField] SundaeMatch match;
        [SerializeField] PlayerInputReader input;
        [SerializeField] SundaeInput extra;
        [SerializeField, Min(0.1f)] float flySpeed = 9f;
        [SerializeField, Min(0.1f)] float fastSpeed = 20f;
        [SerializeField, Min(0f)] float lookSensitivity = 1f;

        public struct ForecastMark
        {
            public Vector3 position;
            public bool shaded;
            public string label;
        }

        float yaw, pitch;
        Transform preview;
        Material[] previewMats;
        Renderer[] previewRenderers;
        float forecastTimer;
        readonly List<ForecastMark> marks = new List<ForecastMark>();

        public bool HasAim { get; private set; }
        public bool PreviewValid { get; private set; }
        public string PreviewReason { get; private set; } = "";
        public CloudBowl AimedBowl { get; private set; }
        public bool ForecastOn { get; private set; }
        public float ForecastMinute { get; private set; }
        public IReadOnlyList<ForecastMark> ForecastMarks => marks;
        public string LastMessage { get; private set; } = "";
        public float LastMessageTime { get; private set; } = -99f;

        void OnEnable()
        {
            Vector3 e = transform.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
            if (preview == null)
            {
                preview = SundaeArt.BuildCloudBowl(null, out _);
                preview.name = "BowlPreview";
                previewRenderers = preview.GetComponentsInChildren<Renderer>();
            }
            preview.gameObject.SetActive(false);
            GamePause.SetPaused(false);
        }

        void OnDisable()
        {
            if (preview != null) preview.gameObject.SetActive(false);
        }

        void Message(string m)
        {
            LastMessage = m;
            LastMessageTime = Time.time;
        }

        void Update()
        {
            if (match == null || GamePause.IsPaused || match.Phase != MatchPhase.Hide) return;
            float dt = Time.unscaledDeltaTime;

            // Free flight (no collision: the view may pass through walls).
            Vector2 look = input != null ? input.Look : Vector2.zero;
            yaw += look.x * lookSensitivity;
            pitch = Mathf.Clamp(pitch - look.y * lookSensitivity, -89f, 89f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector2 mv = input != null ? input.Move : Vector2.zero;
            float vertical = (extra != null && extra.Ascend ? 1f : 0f) - (extra != null && extra.Descend ? 1f : 0f);
            Vector3 v = transform.forward * mv.y + transform.right * mv.x + Vector3.up * vertical;
            float speed = input != null && input.Sprint ? fastSpeed : flySpeed;
            Vector3 next = transform.position + Vector3.ClampMagnitude(v, 1f) * speed * dt;
            Bounds b = match.Shadows.mapBounds;
            b.Expand(new Vector3(30f, 20f, 30f));
            transform.position = b.ClosestPoint(next);

            // Aim + preview.
            int mask = match.Shadows.WalkerSettings.surfaceMask;
            HasAim = Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, 200f, mask, QueryTriggerInteraction.Ignore);
            AimedBowl = FindAimedBowl(hit);
            PreviewValid = match.ValidatePlacement(transform.position, HasAim, hit, null, out SurfacePoint p, out string reason);
            PreviewReason = reason;
            bool showPreview = HasAim && hit.distance <= match.Tuning.placementRange && AimedBowl == null && reason != Loc.T("시점이 구조물 안에 있다 — 밖으로 나와서 조준", "視点が建物の中にある — 外に出て狙おう");
            preview.gameObject.SetActive(showPreview);
            if (showPreview)
            {
                SurfaceMath.BuildTangents(hit.normal, out Vector3 t1, out _);
                preview.SetPositionAndRotation(hit.point + hit.normal * 0.01f, Quaternion.LookRotation(t1, hit.normal));
                Material m = PreviewValid ? SundaeArt.PreviewOk : SundaeArt.PreviewBad;
                foreach (Renderer r in previewRenderers) r.sharedMaterial = m;
            }

            if (extra != null && extra.PrimaryPressed)
            {
                if (PreviewValid)
                {
                    CloudBowl placed = match.AddBowl(p);
                    SundaeAudio.Play(Sfx.Clink, 0.6f);
                    Message(Loc.T($"{placed.Number}번 그릇을 놓았다 — {SundaeZone.NameAt(p.position)}", $"{placed.Number}番の器を置いた — {SundaeZone.NameAt(p.position)}"));
                    forecastTimer = 0f;
                }
                else
                {
                    SundaeAudio.Play(Sfx.Denied);
                    Message(Loc.T($"놓을 수 없다: {PreviewReason}", $"置けない: {PreviewReason}"));
                }
            }
            if (extra != null && extra.SecondaryPressed)
            {
                if (AimedBowl != null)
                {
                    Message(Loc.T($"{AimedBowl.Number}번 그릇 회수", $"{AimedBowl.Number}番の器を回収"));
                    match.RemoveBowl(AimedBowl);
                    AimedBowl = null;
                    SundaeAudio.Play(Sfx.Pickup, 0.6f);
                    forecastTimer = 0f;
                }
                else Message(Loc.T("회수할 그릇을 조준하세요", "回収する器を狙ってください"));
            }
            if (extra != null && extra.ForecastPressed)
            {
                ForecastOn = !ForecastOn;
                forecastTimer = 0f;
            }
            if (ForecastOn)
            {
                forecastTimer -= dt;
                if (forecastTimer <= 0f)
                {
                    forecastTimer = 0.25f;
                    UpdateForecast(HasAim, hit);
                }
            }
            if (extra != null && extra.ConfirmPressed)
            {
                if (!match.TryStartChase())
                {
                    SundaeAudio.Play(Sfx.Denied);
                    Message(Loc.T($"그릇 {match.Tuning.bowlCount}개를 모두 숨겨야 시작할 수 있다 ({match.Bowls.Count}/{match.Tuning.bowlCount})", $"器を{match.Tuning.bowlCount}個すべて隠さないと始められない ({match.Bowls.Count}/{match.Tuning.bowlCount})"));
                }
            }
        }

        CloudBowl FindAimedBowl(RaycastHit hit)
        {
            CloudBowl best = null;
            float bestD = 1.3f;
            Ray ray = new Ray(transform.position, transform.forward);
            foreach (CloudBowl b in match.Bowls)
            {
                if (b == null) continue;
                Vector3 to = b.EatPoint - ray.origin;
                float along = Vector3.Dot(to, ray.direction);
                if (along < 0f || (HasAim && along > hit.distance + 1.5f)) continue;
                float miss = (to - ray.direction * along).magnitude;
                if (miss < 0.6f && miss < bestD) { bestD = miss; best = b; }
            }
            return best;
        }

        /// <summary>
        /// Tests the aimed spot and every placed bowl against the sun of "chase start + N seconds".
        /// Only those points are tested; the clock, the real light and the bots are not touched.
        /// </summary>
        void UpdateForecast(bool hasAim, RaycastHit hit)
        {
            marks.Clear();
            ForecastMinute = SundaeClock.ForecastFrom(match.Clock.TotalMinutes, match.Tuning.hideForecastSeconds);
            SundaeShadowService s = match.Shadows;
            if (hasAim && hit.distance <= match.Tuning.placementRange)
                marks.Add(new ForecastMark { position = hit.point + hit.normal * 0.4f, shaded = s.IsShadowedAt(hit.point, hit.normal, ForecastMinute), label = Loc.T("조준", "照準") });
            foreach (CloudBowl b in match.Bowls)
                if (b != null)
                    marks.Add(new ForecastMark { position = b.EatPoint + b.Point.normal * 0.4f, shaded = s.IsShadowedAt(b.Point.position, b.Point.normal, ForecastMinute), label = Loc.T($"{b.Number}번", $"{b.Number}番") });
        }
    }
}
