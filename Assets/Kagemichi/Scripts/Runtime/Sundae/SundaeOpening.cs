using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Three-cut opening (skippable any time with Space / Enter / click / Esc):
    ///  1. 바싹골 crane shot — the legend: one rain a year, the cloud ice, and the thieves who come for it.
    ///  2. Under the north arcade: five spoons slide down out of the ceiling FIRST (clink, clink…), then the
    ///     "한입만 오총사" roll call — each spoon wiggles as it speaks, 포도's grows, all cheer, camera shakes.
    ///  3. 설이 under the sun: remembers last year, flashes a hand mirror, "…햇빛으로." Then the title card.
    /// Captions type out; speakers are coloured by flavour.
    /// </summary>
    public class SundaeOpening : MonoBehaviour
    {
        [SerializeField] Transform cameraTransform;
        [SerializeField] SundaeInput extra;
        [SerializeField] Transform wideShot;
        [SerializeField] Transform archShot;
        [SerializeField] Transform spoonAnchor;
        [SerializeField] Transform seolShot;
        [SerializeField] Transform seolStand;

        public string Caption { get; private set; } = "";
        public string Speaker { get; private set; } = "";
        public Color SpeakerColor { get; private set; } = Color.white;
        public bool Playing { get; private set; }
        public int Cut { get; private set; }
        public string Title { get; private set; } = "";
        public string Subtitle { get; private set; } = "";
        public float TitleAlpha { get; private set; }
        public float Flash { get; private set; }

        Action done;
        float time;
        int lastLine = -1;
        readonly List<Transform> spoons = new List<Transform>();
        Transform seol, mirror;

        struct Line
        {
            public float at;
            public int cut;
            public string speaker, speakerJa;
            public int flavor; // -1 narration, -2 설이, -3 everyone, 0..4 flavour
            public string text, textJa;
            public Line(int cut, float at, int flavor, string speaker, string speakerJa, string text, string textJa)
            {
                this.cut = cut; this.at = at; this.flavor = flavor;
                this.speaker = speaker; this.speakerJa = speakerJa; this.text = text; this.textJa = textJa;
            }
        }

        const float Cut1 = 9f, Cut2 = 11.5f, Cut3 = 8.5f;
        const float SpoonDrop = 1.9f;

        static readonly Line[] Script =
        {
            new Line(1, 0.0f, -1, "", "", "사막 마을 바싹골. 비는 일 년에 딱 하루 온다.", "砂漠の村バサッコル。雨は一年にたった一日だけ降る。"),
            new Line(1, 3.0f, -1, "", "", "그 마지막 빗방울을 얼려 곱게 간 것이 구름빙수. 먹으면 내년에도 비가 온다는데…", "その最後の雨粒を凍らせて細かく削ったのが雲かき氷。食べれば来年も雨が降るというが…"),
            new Line(1, 6.3f, -1, "", "", "해마다 그 빙수를 노리는 녀석들이 있다.", "毎年、そのかき氷を狙うやつらがいる。"),
            new Line(2, 0.0f, -1, "", "", "(달그락… 달그락…)", "(カチャ… カチャ…)"),
            new Line(2, 2.2f, 0, "딸기", "いちご", "“한 입만.”", "「ひと口だけ。」"),
            new Line(2, 3.6f, 1, "망고", "マンゴー", "“진짜 한 입만.”", "「ほんとにひと口だけ。」"),
            new Line(2, 5.0f, 2, "녹차", "抹茶", "“…작년에도 ‘한 입’이었잖아.”", "「…去年も『ひと口』だったよね。」"),
            new Line(2, 6.6f, 3, "포도", "ぶどう", "“한 입의 크기는 숟가락이 정하는 법.”", "「ひと口の大きさはスプーンが決めるものさ。」"),
            new Line(2, 8.2f, 4, "우유", "ミルク", "“나눠 먹자~! (너 빼고)”", "「みんなで分けよ~! (きみ以外で)」"),
            new Line(2, 9.6f, -3, "다 같이", "みんな", "“한입만 오총사, 출동!”", "「ひと口だけ五人衆、出動!」"),
            new Line(3, 0.0f, -2, "설이", "ソル", "“작년엔 그 ‘한 입’에 우물 바닥까지 핥아 갔지.”", "「去年はその『ひと口』で、井戸の底までなめられたっけ。」"),
            new Line(3, 2.8f, -2, "설이", "ソル", "“올해는 다섯 그릇, 그늘마다 숨겨 두고 — 내가 떠먹여 줄게.”", "「今年は五杯、日陰ごとに隠して — わたしが食べさせてあげる。」"),
            new Line(3, 5.0f, -2, "설이", "ソル", "“…햇빛으로.”", "「…日光でね。」"),
        };

        public void Play(Action onDone)
        {
            done = onDone;
            time = 0f;
            lastLine = -1;
            Playing = true;
            Title = Subtitle = "";
            TitleAlpha = Flash = 0f;
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (spoonAnchor != null && spoons.Count == 0)
            {
                for (int i = 0; i < 5; i++)
                {
                    Transform s = SundaeArt.BuildSpoon(spoonAnchor, 2.2f);
                    s.localRotation = Quaternion.Euler(180f, 0f, 0f); // hanging down from the ceiling, bowl first
                    // A flavour bead on the handle tells them apart.
                    SundaeArt.Part(PrimitiveType.Sphere, "Bead", s, new Vector3(0f, 0.5f, 0f), Vector3.one * 0.12f, SundaeArt.FlavorMat((Flavor)i));
                    spoons.Add(s);
                }
            }
            for (int i = 0; i < spoons.Count; i++) { spoons[i].gameObject.SetActive(true); spoons[i].localScale = Vector3.one; }
            if (seolStand != null && seol == null)
            {
                seol = SundaeArt.BuildPlayer(seolStand);
                mirror = SundaeArt.BuildMirror(seol.Find("Hand"));
                mirror.localPosition = new Vector3(0f, 0.3f, 0.1f);
            }
            if (seol != null) seol.gameObject.SetActive(true);
            if (mirror != null) mirror.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!Playing) return;
            float dt = Time.unscaledDeltaTime;
            time += dt;
            Flash = Mathf.Max(0f, Flash - dt * 2.2f);
            if (extra != null && extra.SkipPressed && time > 0.3f) { Finish(); return; }

            float t;
            if (time < Cut1) { Cut = 1; t = time; }
            else if (time < Cut1 + Cut2) { Cut = 2; t = time - Cut1; }
            else if (time < Cut1 + Cut2 + Cut3) { Cut = 3; t = time - Cut1 - Cut2; }
            else { Finish(); return; }

            UpdateLine(t);
            Vector3 shake = Vector3.zero;
            switch (Cut)
            {
                case 1:
                    Pose(wideShot, t / Cut1, new Vector3(0.6f, -0.35f, 0.6f), Vector3.zero);
                    break;
                case 2:
                    AnimateSpoons(t);
                    if (t > 9.6f && t < 10.4f) shake = UnityEngine.Random.insideUnitSphere * 0.06f * (10.4f - t);
                    Pose(archShot, t / Cut2, new Vector3(0f, 0f, 0.12f), shake);
                    break;
                case 3:
                    if (mirror != null && t >= 2.8f && !mirror.gameObject.activeSelf)
                    {
                        mirror.gameObject.SetActive(true);
                        Flash = 1f;
                        SundaeAudio.Play(Sfx.Sparkle);
                    }
                    if (t >= 5.6f)
                    {
                        Title = SundaeGame.Title;
                        Subtitle = Loc.T("그늘이면 벽도 천장도 길이 된다  ·  해는 한순간도 멈추지 않는다", "日陰なら壁も天井も道になる  ·  太陽は一瞬も止まらない");
                        TitleAlpha = Mathf.Clamp01((t - 5.6f) / 0.6f);
                        if (lastLine < 99) { lastLine = 99; SundaeAudio.Play(Sfx.Go, 0.7f); }
                    }
                    Pose(seolShot, t / Cut3, new Vector3(0f, 0.05f, -0.1f), Vector3.zero);
                    break;
            }
        }

        void UpdateLine(float t)
        {
            int idx = -1;
            for (int i = 0; i < Script.Length; i++)
                if (Script[i].cut == Cut && t >= Script[i].at) idx = i;
            if (idx < 0) { Caption = Speaker = ""; return; }
            Line l = Script[idx];
            if (idx != lastLine && lastLine < 99)
            {
                lastLine = idx;
                if (l.flavor >= 0) SundaeAudio.Play(Sfx.Clink, 0.6f);
                else if (l.flavor == -3) SundaeAudio.Play(Sfx.Hiccup, 0.8f);
            }
            Speaker = Loc.Ja ? l.speakerJa : l.speaker;
            string lineText = Loc.Ja ? l.textJa : l.text;
            SpeakerColor = l.flavor >= 0 ? SundaeArt.FlavorColor((Flavor)l.flavor)
                : l.flavor == -2 ? new Color(0.55f, 0.85f, 1f)
                : l.flavor == -3 ? new Color(1f, 0.85f, 0.4f) : Color.white;
            // Typewriter: 26 characters a second.
            int shown = Mathf.Clamp(Mathf.FloorToInt((t - l.at) * 26f) + 1, 0, lineText.Length);
            Caption = lineText.Substring(0, shown);
        }

        void AnimateSpoons(float t)
        {
            for (int i = 0; i < spoons.Count; i++)
            {
                Transform s = spoons[i];
                // Slide down out of the ceiling before anyone speaks, one after another.
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.2f - i * 0.3f) / 1.2f));
                float y = -k * SpoonDrop;
                float x = (i - 2) * 0.8f;
                float rollAt = 2.2f + i * 1.5f + (i >= 3 ? 0.1f * (i - 2) : 0f);
                // Each spoon wiggles while it speaks.
                float talk = t > rollAt && t < rollAt + 1.2f ? Mathf.Sin((t - rollAt) * 22f) * 12f : 0f;
                // Everyone bounces on "출동!".
                if (t > 9.6f) y += Mathf.Abs(Mathf.Sin((t - 9.6f) * 9f)) * 0.25f;
                s.localPosition = new Vector3(x, y, 0f);
                s.localRotation = Quaternion.Euler(180f, 0f, talk);
                // 포도: "the spoon decides" — and it grows.
                if (i == (int)Flavor.Grape)
                {
                    float g = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 7.2f) / 0.6f));
                    s.localScale = Vector3.one * (1f + 0.7f * g);
                }
            }
        }

        /// <summary>Title-screen backdrop: a slow orbit high over the town (unscaled, no props).</summary>
        public void PoseBackdrop(float t)
        {
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (cameraTransform == null) return;
            float a = -2.36f + t * 0.035f; // starts where the opening's wide shot looks from (south-west)
            Vector3 focus = new Vector3(0f, 3f, 2f);
            Vector3 pos = focus + new Vector3(Mathf.Cos(a) * 36f, 16f, Mathf.Sin(a) * 36f);
            cameraTransform.SetPositionAndRotation(pos, Quaternion.LookRotation(focus - pos));
        }

        void Pose(Transform shot, float k, Vector3 drift, Vector3 shake)
        {
            if (shot == null || cameraTransform == null) return;
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
            cameraTransform.SetPositionAndRotation(shot.position + drift * e * 10f + shake, shot.rotation);
        }

        void Finish()
        {
            Playing = false;
            Caption = "";
            Speaker = "";
            Title = Subtitle = "";
            TitleAlpha = Flash = 0f;
            foreach (Transform s in spoons) if (s != null) s.gameObject.SetActive(false);
            if (seol != null) seol.gameObject.SetActive(false);
            Action d = done;
            done = null;
            d?.Invoke();
        }
    }
}
