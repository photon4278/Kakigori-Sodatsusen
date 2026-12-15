using Kagemichi.CameraRig;
using Kagemichi.Core;
using Kagemichi.Visualization;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Screen-space IMGUI HUD (always upright, even when the camera rolls onto a ceiling): time, sun
    /// direction, bots left, the five bowls, cold, tools, warnings, pause menu, cut-scene captions and the
    /// short endings with sound.
    /// </summary>
    public class SundaeHUD : MonoBehaviour
    {
        [SerializeField] SundaeMatch match;
        [SerializeField] ShadowFollowCamera followCamera;

        GUIStyle text, small, big, title, caption, button, center, shadowStyle;
        Texture2D white;
        AudioSource rainLoop;
        int endingStep = -1;

        static readonly Color Ink = new Color(0.12f, 0.1f, 0.16f);
        static readonly Color Panel = new Color(0.08f, 0.06f, 0.14f, 0.55f);
        static readonly Color Violet = new Color(0.55f, 0.45f, 0.85f);
        static readonly Color SunCol = new Color(1f, 0.78f, 0.3f);
        static readonly Color IceCol = new Color(0.55f, 0.82f, 1f);

        void Awake()
        {
            if (match == null) match = FindAnyObjectByType<SundaeMatch>();
        }

        void EnsureStyles()
        {
            if (text != null && styleLanguage == Loc.Current) return;
            styleLanguage = Loc.Current;
            white = Texture2D.whiteTexture;
            Font f = Loc.FontFor(Loc.Current);
            text = new GUIStyle(GUI.skin.label) { fontSize = 18, normal = { textColor = Color.white }, richText = true };
            small = new GUIStyle(text) { fontSize = 14 };
            big = new GUIStyle(text) { fontSize = 64, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            title = new GUIStyle(text) { fontSize = 34, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            caption = new GUIStyle(text) { fontSize = 24, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            center = new GUIStyle(text) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            button = new GUIStyle(GUI.skin.button) { fontSize = 19 };
            shadowStyle = new GUIStyle(text);
            if (f != null) text.font = small.font = big.font = title.font = caption.font = center.font = button.font = shadowStyle.font = f;
            // Each language button is written in its own script, so it gets its own font.
            langKo = new GUIStyle(GUI.skin.button) { fontSize = 19, font = Loc.FontFor(GameLanguage.Korean) };
            langJa = new GUIStyle(GUI.skin.button) { fontSize = 19, font = Loc.FontFor(GameLanguage.Japanese) };
            logo = new GUIStyle(text) { fontSize = 84, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        }

        void Update()
        {
            if (match == null) return;
            if (match.Phase == MatchPhase.Result) UpdateEnding();
        }

        // ================================================================== endings (sound + short captions)

        void UpdateEnding()
        {
            float t = match.PhaseTime;
            int step = match.Victory
                ? (t < 1.8f ? 0 : t < 4f ? 1 : t < 5.6f ? 2 : t < 7.5f ? 3 : 4)
                : (t < 2.2f ? 0 : t < 4.6f ? 1 : t < 7f ? 2 : 3);
            if (step == endingStep) return;
            endingStep = step;
            if (match.Victory)
            {
                if (step == 0) SundaeAudio.Play(Sfx.Clink);
                if (step == 1) { SundaeAudio.Play(Sfx.Bite); SundaeAudio.Play(Sfx.Clink, 0.5f); FocusWell(); }
                if (step == 2) { StartRain(); SundaeAudio.Play(Sfx.Thunder, 0.35f); }
                if (step == 3) SundaeAudio.Play(Sfx.Sparkle, 0.6f);
            }
            else
            {
                if (step == 0) SundaeAudio.Play(Sfx.Thunder);
                if (step == 1) { SundaeAudio.Play(Sfx.Hiccup); StartRain(); Invoke(nameof(Hiccup), 0.9f); }
                if (step == 2) SundaeAudio.Play(Sfx.Hiccup, 0.6f);
            }
        }

        void Hiccup() => SundaeAudio.Play(Sfx.Hiccup);

        void StartRain()
        {
            if (SundaeFx.Instance != null) SundaeFx.Instance.Raining = true;
            if (rainLoop == null)
            {
                rainLoop = gameObject.AddComponent<AudioSource>();
                rainLoop.clip = SundaeAudio.Instance != null ? SundaeAudio.Instance.Clip(Sfx.Rain) : null;
                rainLoop.loop = true;
                rainLoop.spatialBlend = 0f;
                rainLoop.volume = 0.5f;
            }
            if (rainLoop.clip != null && !rainLoop.isPlaying) rainLoop.Play();
        }

        void FocusWell()
        {
            if (match.WellPoint == null || Camera.main == null) return;
            if (followCamera != null) followCamera.enabled = false;
            Transform cam = Camera.main.transform;
            Vector3 target = match.WellPoint.position;
            cam.position = target + new Vector3(4.5f, 4f, -5.5f);
            cam.rotation = Quaternion.LookRotation(target - cam.position, Vector3.up);
        }

        // ================================================================== drawing helpers

        void Box(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        void Label(Rect r, string s, GUIStyle st, Color? col = null)
        {
            Color c = col ?? Color.white;
            shadowStyle.fontSize = st.fontSize;
            shadowStyle.alignment = st.alignment;
            shadowStyle.wordWrap = st.wordWrap;
            shadowStyle.fontStyle = st.fontStyle;
            shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.75f * c.a);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, shadowStyle);
            Color old = st.normal.textColor;
            st.normal.textColor = c;
            GUI.Label(r, s, st);
            st.normal.textColor = old;
        }

        void Bar(Rect r, float v01, Color fill)
        {
            Box(r, new Color(0f, 0f, 0f, 0.45f));
            Box(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(v01), r.height - 4), fill);
        }

        void Crosshair(Color c)
        {
            float x = Screen.width * 0.5f, y = Screen.height * 0.5f;
            Box(new Rect(x - 9, y - 1, 18, 2), c);
            Box(new Rect(x - 1, y - 9, 2, 18), c);
        }

        /// <summary>Sun direction as an arrow relative to the view, plus compass name and elevation.</summary>
        void SunDial(Rect r)
        {
            SundaeClock clock = match.Clock;
            Box(r, Panel);
            float cx = r.x + r.height * 0.5f, cy = r.y + r.height * 0.5f;
            if (!clock.HasDirectSun)
            {
                Label(new Rect(r.x + 6, r.y, r.width, r.height), Loc.T("  밤 — 직사광선 없음", "  夜 — 直射日光なし"), text, new Color(0.75f, 0.8f, 1f));
                return;
            }
            float camYaw = Camera.main != null ? SunMath.AzimuthOf(Camera.main.transform.forward) : 0f;
            float rel = clock.Azimuth - camYaw;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(rel, new Vector2(cx, cy));
            Box(new Rect(cx - 2, cy - 15, 4, 16), SunCol);
            Box(new Rect(cx - 6, cy - 19, 12, 6), SunCol);
            GUI.matrix = m;
            Label(new Rect(r.x + r.height, r.y + 2, r.width - r.height, r.height), Loc.T($"해: {SunMath.CompassName(clock.Azimuth)}쪽 · 고도 {clock.Elevation:0}°", $"太陽: {SunMath.CompassName(clock.Azimuth)} · 高度 {clock.Elevation:0}°"), text, SunCol);
        }

        // ================================================================== OnGUI

        void OnGUI()
        {
            if (match == null) return;
            EnsureStyles();
            switch (match.Phase)
            {
                case MatchPhase.Title: DrawTitle(); return;
                case MatchPhase.Opening: DrawOpening(); break;
                case MatchPhase.Hide: DrawHide(); break;
                case MatchPhase.Countdown: DrawChase(); DrawCountdown(); break;
                case MatchPhase.Chase: DrawChase(); break;
                case MatchPhase.Result: DrawResult(); break;
            }
            if (GamePause.IsPaused && match.Phase != MatchPhase.Result) DrawPause();
        }

        GameLanguage styleLanguage;
        GUIStyle langKo, langJa, logo;

        void DrawTitle()
        {
            float t = match.PhaseTime;
            float a = Mathf.Clamp01(t / 0.8f);
            // Dim the sky band behind the logo; the town turns slowly behind it.
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.04f, 0.05f, 0.14f, 0.35f * a));
            Box(new Rect(0, Screen.height * 0.14f, Screen.width, Screen.height * 0.28f), new Color(0f, 0f, 0f, 0.35f * a));

            float bob = Mathf.Sin(t * 1.6f) * 4f;
            Rect logoRect = new Rect(0, Screen.height * 0.17f + bob, Screen.width, 110);
            Label(new Rect(logoRect.x + 4, logoRect.y + 5, logoRect.width, logoRect.height), SundaeGame.Title, logo, new Color(0.05f, 0.15f, 0.35f, 0.8f * a));
            Label(logoRect, SundaeGame.Title, logo, new Color(0.85f, 0.95f, 1f, a));
            Label(new Rect(0, Screen.height * 0.17f + 112, Screen.width, 30),
                Loc.T("그늘이면 벽도 천장도 길이 된다 · 해가 지기 전에 다섯 그릇을 지켜라",
                      "日陰なら壁も天井も道になる · 日が沈む前に五杯を守れ"), center, new Color(1f, 0.88f, 0.55f, a));

            float w = 300, h = 52, x = (Screen.width - w) * 0.5f, y = Screen.height * 0.52f;
            GUI.color = new Color(1, 1, 1, a);
            if (GUI.Button(new Rect(x, y, w, h), Loc.T("시작하기", "ゲームスタート"), button)) match.StartFromTitle();
            if (GUI.Button(new Rect(x, y + h + 14, w, h), Loc.T("게임 종료", "ゲーム終了"), button)) Quit();

            float ly = y + (h + 14) * 2 + 18;
            Label(new Rect(0, ly, Screen.width, 26), Loc.T("언어", "言語") + " / Language", center, new Color(1, 1, 1, 0.8f * a));
            float bw = 144;
            float bx = (Screen.width - bw * 2 - 12) * 0.5f;
            DrawLanguageButton(new Rect(bx, ly + 30, bw, 44), GameLanguage.Korean, langKo);
            DrawLanguageButton(new Rect(bx + bw + 12, ly + 30, bw, 44), GameLanguage.Japanese, langJa);
            GUI.color = Color.white;

            Label(new Rect(0, Screen.height - 34, Screen.width - 16, 24), Loc.T("마우스로 선택", "マウスで選択"), small, new Color(1, 1, 1, 0.5f));
        }

        void DrawLanguageButton(Rect r, GameLanguage lang, GUIStyle style)
        {
            bool on = Loc.Current == lang;
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = on ? new Color(0.45f, 0.75f, 1f) : new Color(0.6f, 0.6f, 0.65f);
            if (GUI.Button(r, (on ? "● " : "") + Loc.LanguageName(lang), style)) Loc.Set(lang);
            GUI.backgroundColor = prev;
        }

        void DrawOpening()
        {
            SundaeOpening o = match.Opening;
            float bar = Screen.height * 0.11f;
            Box(new Rect(0, 0, Screen.width, bar), Color.black);
            Box(new Rect(0, Screen.height - bar, Screen.width, bar), Color.black);
            if (o == null) return;
            if (o.Flash > 0f) Box(new Rect(0, 0, Screen.width, Screen.height), new Color(1f, 0.97f, 0.8f, o.Flash * 0.85f));
            string who = string.IsNullOrEmpty(o.Speaker) ? "" : $"<b><color=#{ColorUtility.ToHtmlStringRGB(o.SpeakerColor)}>{o.Speaker}</color></b>   ";
            Label(new Rect(Screen.width * 0.1f, Screen.height - bar - 70, Screen.width * 0.8f, 64), who + o.Caption, caption);
            if (o.TitleAlpha > 0f)
            {
                Box(new Rect(0, Screen.height * 0.3f, Screen.width, Screen.height * 0.24f), new Color(0f, 0f, 0f, 0.45f * o.TitleAlpha));
                Label(new Rect(0, Screen.height * 0.33f, Screen.width, 60), $"<size=52>{o.Title}</size>", title, new Color(0.85f, 0.95f, 1f, o.TitleAlpha));
                Label(new Rect(0, Screen.height * 0.33f + 76, Screen.width, 30), o.Subtitle, center, new Color(1f, 0.9f, 0.6f, o.TitleAlpha));
            }
            Label(new Rect(0, Screen.height - bar + 10, Screen.width - 20, 24), Loc.T($"컷 {o.Cut}/3   ·   Space / Enter / 클릭: 건너뛰기", $"カット {o.Cut}/3   ·   Space / Enter / クリック: スキップ"), small);
        }

        void DrawHide()
        {
            SundaeHideController h = match.HideController;
            SundaeClock clock = match.Clock;
            Box(new Rect(0, 0, Screen.width, 74), Panel);
            Label(new Rect(16, 6, 900, 30), Loc.T($"<b>준비 — 구름빙수 숨기기</b>   시작 시각 <b>{clock.ClockText}</b>  (시간 정지)   시드 {match.Seed}", $"<b>準備 — 雲かき氷を隠す</b>   開始時刻 <b>{clock.ClockText}</b>  (時間停止)   シード {match.Seed}"), text);
            SunDial(new Rect(16, 38, 320, 30));
            Label(new Rect(Screen.width - 330, 6, 314, 30), Loc.T($"놓은 그릇  <b>{match.Bowls.Count} / {match.Tuning.bowlCount}</b>", $"置いた器  <b>{match.Bowls.Count} / {match.Tuning.bowlCount}</b>"), text,
                match.CanStartChase ? new Color(0.6f, 1f, 0.7f) : Color.white);
            Label(new Rect(Screen.width - 330, 38, 314, 30), match.GraphReady ? Loc.T("봇 길 정보 준비 완료", "ボットの道情報 準備完了") : Loc.T($"봇 길 정보 {match.GraphStatus}", $"ボットの道情報 {match.GraphStatus}"), small, new Color(1f, 1f, 1f, 0.7f));

            Crosshair(h != null && h.PreviewValid ? new Color(0.5f, 1f, 0.8f) : new Color(1f, 0.5f, 0.45f));
            if (h != null)
            {
                string aim = h.AimedBowl != null ? Loc.T($"우클릭: {h.AimedBowl.Number}번 그릇 회수", $"右クリック: {h.AimedBowl.Number}番の器を回収") : h.PreviewValid ? Loc.T("좌클릭: 여기에 놓기 (그늘)", "左クリック: ここに置く (日陰)") : h.PreviewReason;
                Label(new Rect(0, Screen.height * 0.5f + 22, Screen.width, 28), aim, center,
                    h.AimedBowl != null ? IceCol : h.PreviewValid ? new Color(0.6f, 1f, 0.8f) : new Color(1f, 0.6f, 0.55f));
                if (Time.time - h.LastMessageTime < 3f) Label(new Rect(0, Screen.height * 0.32f, Screen.width, 30), h.LastMessage, center);
                if (h.ForecastOn) DrawForecast(h);
            }

            // Bowl list.
            float y = 90;
            foreach (CloudBowl b in match.Bowls)
            {
                Label(new Rect(Screen.width - 330, y, 320, 24), $"{b.Number}{Loc.T("번", "番")} · {SundaeZone.NameAt(b.Point.position)}{(b.Point.normal.y < -0.5f ? Loc.T(" (천장)", " (天井)") : Mathf.Abs(b.Point.normal.y) < 0.5f ? Loc.T(" (벽)", " (壁)") : "")}", small, IceCol);
                y += 22;
            }

            float hy = Screen.height - 58;
            Box(new Rect(0, hy - 6, Screen.width, 64), Panel);
            Label(new Rect(16, hy, Screen.width, 24), Loc.T("WASD 비행 · 마우스 시점 · Space/Ctrl 상승/하강 · Shift 빠르게 · 좌클릭 배치 · 우클릭 회수 · T 그늘 예보 · Enter 추격 시작 · Esc 일시정지", "WASD 飛行 · マウス 視点 · Space/Ctrl 上昇/下降 · Shift 速く · 左クリック 配置 · 右クリック 回収 · T 日陰予報 · Enter 追跡開始 · Esc 一時停止"), small);
            Label(new Rect(16, hy + 24, Screen.width, 24), Loc.T("벽·천장·기둥 뒤·아치 밑 어디든 그늘이면 놓을 수 있다. 해가 움직이면 그릇이 햇볕에 드러나 반짝인다.", "壁・天井・柱の裏・アーチの下、日陰ならどこでも置ける。太陽が動くと器が日なたに出てキラリと光る。"), small, new Color(1f, 1f, 1f, 0.75f));
        }

        void DrawForecast(SundaeHideController h)
        {
            Camera cam = Camera.main;
            Label(new Rect(0, 80, Screen.width, 26), Loc.T($"그늘 예보: 추격 시작 {match.Tuning.hideForecastSeconds:0}초 뒤 ({SunMath.Clock(h.ForecastMinute)})", $"日陰予報: 追跡開始から{match.Tuning.hideForecastSeconds:0}秒後 ({SunMath.Clock(h.ForecastMinute)})"), center, SunCol);
            if (cam == null) return;
            foreach (SundaeHideController.ForecastMark m in h.ForecastMarks)
            {
                Vector3 sp = cam.WorldToScreenPoint(m.position);
                if (sp.z <= 0f) continue;
                float x = sp.x, y = Screen.height - sp.y;
                Box(new Rect(x - 34, y - 30, 68, 40), m.shaded ? new Color(0.25f, 0.18f, 0.45f, 0.85f) : new Color(0.95f, 0.6f, 0.15f, 0.9f));
                Label(new Rect(x - 34, y - 30, 68, 20), m.shaded ? Loc.T("■ 그늘", "■ 日陰") : Loc.T("★ 햇볕", "★ 日なた"), center);
                Label(new Rect(x - 34, y - 12, 68, 20), m.label, small);
            }
        }

        void DrawCountdown()
        {
            float r = match.CountdownRemaining;
            Label(new Rect(0, Screen.height * 0.3f, Screen.width, 90), r > 0.05f ? Mathf.CeilToInt(r).ToString() : Loc.T("시작!", "スタート!"), big, IceCol);
            Label(new Rect(0, Screen.height * 0.3f + 90, Screen.width, 30), Loc.T("카운트다운이 끝나는 순간 해와 봇이 함께 움직인다", "カウントダウンが終わった瞬間、太陽とボットが一緒に動き出す"), center);
        }

        void DrawChase()
        {
            SundaeClock clock = match.Clock;
            SundaePlayer p = match.Player;
            SundaeLoadout l = match.Loadout;

            // ---- Top: time, sun, bots.
            Box(new Rect(0, 0, Screen.width, 74), Panel);
            string night = clock.IsNight ? Loc.T("  <color=#9fb4ff>밤</color>", "  <color=#9fb4ff>夜</color>") : "";
            Label(new Rect(16, 6, 420, 30), $"<b>{clock.ClockText}</b>{night}   ·   {(clock.Day > 0 ? Loc.T($"{clock.Day + 1}일째", $"{clock.Day + 1}日目") : Loc.T("첫날", "1日目"))}", text);
            SunDial(new Rect(16, 38, 320, 30));

            float bx = Screen.width * 0.5f - 230;
            Label(new Rect(bx, 4, 460, 26), Loc.T($"남은 봇 <b>{match.AliveBots}</b> / {match.Bots.Count}", $"残りボット <b>{match.AliveBots}</b> / {match.Bots.Count}"), center);
            for (int i = 0; i < match.Bots.Count; i++)
            {
                SundaeBot b = match.Bots[i];
                Rect r = new Rect(bx + i * 92, 32, 86, 36);
                Box(r, new Color(0f, 0f, 0f, 0.35f));
                Color fc = SundaeArt.FlavorColor(b.flavor);
                Label(new Rect(r.x + 4, r.y, r.width, 18), b.IsDead ? Loc.T($"<s>{b.DisplayName}</s> (숟가락)", $"<s>{b.DisplayName}</s> (スプーン)") : b.DisplayName, small, b.IsDead ? new Color(1, 1, 1, 0.4f) : fc);
                if (!b.IsDead) Bar(new Rect(r.x + 4, r.y + 20, r.width - 8, 12), b.Sundae01, b.Melt.Exposed ? SunCol : fc);
            }

            // ---- Right: the five bowls.
            float y = 84;
            Box(new Rect(Screen.width - 300, y - 4, 292, 30 + match.Bowls.Count * 26), Panel);
            Label(new Rect(Screen.width - 292, y, 280, 24), Loc.T($"구름빙수  {match.BowlsWithIce}/{match.Bowls.Count} 그릇 남음", $"雲かき氷  残り {match.BowlsWithIce}/{match.Bowls.Count} 杯"), small, IceCol);
            y += 26;
            foreach (CloudBowl b in match.Bowls)
            {
                Color c = b.IsEmpty ? new Color(1, 1, 1, 0.35f) : b.BeingEaten ? new Color(1f, 0.45f, 0.4f) : Color.white;
                Label(new Rect(Screen.width - 292, y, 40, 24), $"{b.Number}번", small, c);
                for (int s = 0; s < b.MaxSpoons; s++)
                    Box(new Rect(Screen.width - 250 + s * 13, y + 6, 10, 12), s < b.Spoons ? (b.BeingEaten ? new Color(1f, 0.5f, 0.45f) : IceCol) : new Color(1, 1, 1, 0.15f));
                string tag = b.IsEmpty ? Loc.T("빈 그릇", "空の器") : b.BeingEaten ? Loc.T("먹히는 중!", "食べられ中!") : b.Exposed ? Loc.T("★ 노출(반짝)", "★ 露出(キラリ)") : "";
                Label(new Rect(Screen.width - 140, y, 130, 24), tag, small, c);
                y += 26;
            }

            // ---- Center: announcements & warnings.
            if (!string.IsNullOrEmpty(match.Announcement))
                Label(new Rect(0, 86, Screen.width, 30), match.Announcement, center, new Color(1f, 0.55f, 0.5f));
            float wy = Screen.height * 0.62f;
            if (p.Downed)
            {
                Box(new Rect(0, 0, Screen.width, Screen.height), new Color(1f, 1f, 1f, 0.18f));
                Label(new Rect(0, Screen.height * 0.42f, Screen.width, 40), Loc.T($"녹아 버렸다… {Mathf.Max(0f, p.DownedRemaining):0.0}초 뒤 가까운 그늘에서 다시 뭉친다", $"溶けてしまった… {Mathf.Max(0f, p.DownedRemaining):0.0}秒後に近くの日陰でまた固まる"), caption);
            }
            else if (p.Melt.Exposed) Label(new Rect(0, wy, Screen.width, 30), Loc.T("★ 햇볕! 녹는 중 — 속도 15%, 그늘로!", "★ 日なた! 溶けている — 速度15%、日陰へ!"), center, SunCol);
            else if (match.FootWarning) Label(new Rect(0, wy, Screen.width, 30), Loc.T($"▲ {match.Tuning.footWarningSeconds:0}초 뒤 발밑에 햇볕이 든다", $"▲ {match.Tuning.footWarningSeconds:0}秒後に足もとに日が差す"), center, new Color(1f, 0.85f, 0.4f));
            if (clock.IsNight)
            {
                string msg = clock.MinutesToSunrise < match.Tuning.sunriseWarningMinutes
                    ? Loc.T($"곧 해가 뜬다! (일출까지 {clock.MinutesToSunrise:0}분) — 가려진 곳으로", $"もうすぐ日の出! (日の出まで{clock.MinutesToSunrise:0}分) — 隠れられる所へ")
                    : Loc.T("밤 — 직사광선이 없어 모든 면이 그늘. 저장한 빛과 라이터는 쓸 수 있다", "夜 — 直射日光がなく、すべての面が日陰。ためた光とライターは使える");
                Label(new Rect(0, wy + 30, Screen.width, 30), msg, center, new Color(0.75f, 0.82f, 1f));
            }
            if (l != null && l.NearbySupply != null && !p.Downed)
                Label(new Rect(0, wy + 60, Screen.width, 30), l.PickupPrompt(), center, new Color(0.6f, 1f, 0.9f));
            if (l != null && Time.time - l.LastMessageTime < 2.5f)
                Label(new Rect(0, wy + 90, Screen.width, 30), l.LastMessage, center);
            if (match.Warping)
            {
                bool fwd = match.WarpMinutesLeft > 0f;
                Box(new Rect(0, 0, Screen.width, Screen.height), new Color(1f, 0.85f, 0.4f, 0.08f));
                Label(new Rect(0, Screen.height * 0.2f, Screen.width, 40), Loc.T($"{(fwd ? "▶▶" : "◀◀")} 시곗바늘이 돈다 — {clock.ClockText}", $"{(fwd ? "▶▶" : "◀◀")} 針が回る — {clock.ClockText}"), caption, SunCol);
            }
            if (p.ParasolRemaining > 0f)
                Label(new Rect(0, wy - 30, Screen.width, 30), Loc.T($"양산 {p.ParasolRemaining:0.0}초 — 햇볕을 막는 중", $"日傘 {p.ParasolRemaining:0.0}秒 — 日差しを防いでいる"), center, new Color(1f, 0.7f, 0.85f));

            ItemKind? sel = l != null ? l.SelectedKind : null;
            if (sel.HasValue && (l.Aiming || sel.Value != ItemKind.Mirror)) Crosshair(sel.Value == ItemKind.Mirror && l.StoredLight ? SunCol : Color.white);

            // ---- Bottom: cold, bag.
            float by = Screen.height - 78;
            Box(new Rect(0, by - 8, Screen.width, 86), Panel);
            Label(new Rect(16, by, 200, 24), Loc.T($"냉기 {p.Melt.Value:0}/{p.Melt.Max:0}", $"冷気 {p.Melt.Value:0}/{p.Melt.Max:0}"), text, p.Melt.Exposed ? SunCol : IceCol);
            Bar(new Rect(16, by + 28, 260, 18), p.Melt.Value01, p.Melt.Exposed ? SunCol : IceCol);
            if (l != null && l.Bag != null)
            {
                float tx = 300, w = 200;
                for (int i = 0; i < l.Bag.Capacity; i++)
                {
                    Rect r = new Rect(tx + i * (w + 8), by, w, 62);
                    bool has = i < l.Bag.Count;
                    bool isSel = has && i == l.Bag.SelectedIndex;
                    Box(r, isSel ? new Color(0.45f, 0.35f, 0.8f, 0.75f) : new Color(0f, 0f, 0f, 0.35f));
                    Label(new Rect(r.x + 8, r.y + 4, r.width - 10, 22), $"<b>{i + 1}</b>", small);
                    if (!has) { Label(new Rect(r.x + 8, r.y + 28, r.width - 10, 30), Loc.T("빈 칸", "空き"), small, new Color(1, 1, 1, 0.35f)); continue; }
                    SundaeInventory.Slot s = l.Bag.Slots[i];
                    string info = s.kind == ItemKind.Mirror ? Loc.T($"빛 {(s.storedLight ? "●" : "○")} 내구 {s.uses}", $"光 {(s.storedLight ? "●" : "○")} 耐久 {s.uses}") : s.uses > 1 ? $"×{s.uses}" : "";
                    Box(new Rect(r.x + 26, r.y + 9, 12, 12), SundaeItems.Tint(s.kind));
                    Label(new Rect(r.x + 8, r.y + 28, r.width - 10, 30), $"{SundaeItems.Name(s.kind)}  {info}", small);
                }
                if (sel.HasValue)
                {
                    string tip = SundaeItems.Hint(sel.Value);
                    Color tc = Color.white;
                    if (sel.Value == ItemKind.Mirror && l.Aiming)
                    {
                        tip = l.StoredLight ? Loc.T("빛 저장됨 — 좌클릭 발사", "光をためた — 左クリックで発射") : l.TipBlocked ? Loc.T("거울 끝이 막혔다", "鏡の先がふさがれている") : l.TipLit ? Loc.T($"빛 모으는 중 {l.Charge01 * 100:0}%", $"光をためている {l.Charge01 * 100:0}%") : Loc.T("거울 끝을 햇빛에 내밀어라", "鏡の先を日光に出そう");
                        if (l.TipLit || l.StoredLight) tc = SunCol;
                    }
                    else if ((sel.Value == ItemKind.Awning || sel.Value == ItemKind.CloudJar) && !l.PreviewValid && !string.IsNullOrEmpty(l.PreviewReason))
                    { tip = l.PreviewReason; tc = new Color(1f, 0.65f, 0.6f); }
                    Label(new Rect(0, Screen.height * 0.5f + 20, Screen.width, 26), tip, center, tc);
                }
                else Label(new Rect(tx, by - 30, 700, 24), Loc.T("빈손 — 맵 곳곳에서 반짝이는 아이템을 [E]로 줍자", "手ぶら — マップのあちこちで光るアイテムを[E]で拾おう"), small, new Color(1, 1, 1, 0.7f));
            }
            Label(new Rect(Screen.width - 520, by + 4, 510, 70),
                Loc.T("WASD 이동 · 마우스 시점 · Shift 달리기 · E 줍기/바꾸기 · 1/2/3·Q 아이템 · 우클릭 조준 · 좌클릭 사용 · Esc", "WASD 移動 · マウス 視点 · Shift 走る · E 拾う/入れ替え · 1/2/3·Q アイテム · 右クリック 照準 · 左クリック 使う · Esc"), small, new Color(1, 1, 1, 0.7f));
        }

        void DrawPause()
        {
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));
            float w = 320, h = 46, x = (Screen.width - w) * 0.5f, y = Screen.height * 0.34f;
            Label(new Rect(0, y - 90, Screen.width, 60), $"{SundaeGame.Title} — {Loc.T("일시정지", "一時停止")}", title);
            Label(new Rect(0, y - 40, Screen.width, 30), Loc.T("시간 · 피해 · 숟가락 · 아이템 수명이 모두 멈췄다", "時間・ダメージ・スプーン・アイテムの寿命がすべて止まった"), center, new Color(1, 1, 1, 0.75f));
            if (GUI.Button(new Rect(x, y, w, h), Loc.T("계속하기", "続ける"), button)) GamePause.SetPaused(false);
            if (GUI.Button(new Rect(x, y + 58, w, h), Loc.T("같은 시각·배치로 재도전", "同じ時刻・配置で再挑戦"), button)) match.Restart(SundaeSession.LastPlacements.Count > 0);
            if (GUI.Button(new Rect(x, y + 116, w, h), Loc.T("새 시각으로 새 판", "新しい時刻で新しく遊ぶ"), button)) match.Restart(false);
            if (GUI.Button(new Rect(x, y + 174, w, h), Loc.T("타이틀로", "タイトルへ"), button)) match.ReturnToTitle();
            if (GUI.Button(new Rect(x, y + 232, w, h), Loc.T("게임 종료", "ゲーム終了"), button)) Quit();
        }

        void DrawResult()
        {
            float t = match.PhaseTime;
            Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.05f, 0.04f, 0.12f, Mathf.Clamp01(t / 2f) * 0.45f));
            string head = match.Victory ? Loc.T("승리 — 다섯 숟가락이 모두 돌아왔다", "勝利 — 5本のスプーンがすべて元に戻った") : Loc.T("패배 — 구름빙수 다섯 그릇이 비었다", "敗北 — 雲かき氷5杯が空になった");
            Label(new Rect(0, Screen.height * 0.16f, Screen.width, 50), head, title, match.Victory ? IceCol : new Color(1f, 0.6f, 0.55f));

            string[] lines = match.Victory
                ? new[]
                {
                    Loc.T("마지막 녀석이 딸그랑, 숟가락으로 돌아왔다.", "最後の一体がカランと、スプーンに戻った。"),
                    Loc.T("설이가 그 숟가락으로 남은 구름빙수를 한 입 떠서 우물에 툭 떨어뜨린다.", "ソルはそのスプーンで残りの雲かき氷をひと口すくい、井戸にぽとりと落とす。"),
                    Loc.T("빗소리가 쏟아진다…", "雨音が降りそそぐ…"),
                    Loc.T("우물 안에서 조그맣게 — “한 입 더.”", "井戸の中から小さく — 「もうひと口。」"),
                }
                : new[]
                {
                    Loc.T("마지막 그릇까지 싹 비운 녀석의 배 속에서 천둥이 친다.", "最後の器まで平らげたやつのおなかで、雷が鳴る。"),
                    Loc.T("딸꾹! 딸꾹할 때마다 콧구멍에서 비가 두 줄기씩 쏟아진다.", "ヒック! しゃっくりのたびに鼻の穴から雨が二筋ずつ降ってくる。"),
                    Loc.T("설이는 말없이 그 밑에 대야를 받친다.", "ソルは黙ってその下にたらいを置く。"),
                };
            float[] at = match.Victory ? new[] { 0f, 1.8f, 4f, 5.6f } : new[] { 0f, 2.2f, 4.6f };
            float ly = Screen.height * 0.3f;
            for (int i = 0; i < lines.Length; i++)
            {
                if (t < at[i]) break;
                float a = Mathf.Clamp01((t - at[i]) / 0.6f);
                Label(new Rect(Screen.width * 0.1f, ly + i * 40, Screen.width * 0.8f, 36), lines[i], caption, new Color(1, 1, 1, a));
            }

            float ready = match.Victory ? 7.5f : 7f;
            if (t < ready)
            {
                Label(new Rect(0, Screen.height - 40, Screen.width - 20, 24), "", small);
                if (t > 1f && GUI.Button(new Rect(Screen.width - 150, Screen.height - 56, 130, 40), Loc.T("건너뛰기", "スキップ"), button)) { /* jump ahead */ forcedReady = true; }
                if (!forcedReady) return;
            }

            int spoonsLeft = 0;
            foreach (CloudBowl b in match.Bowls) spoonsLeft += b.Spoons;
            float m = match.ResultTime;
            Label(new Rect(0, Screen.height * 0.56f, Screen.width, 30),
                Loc.T($"추격 {Mathf.FloorToInt(m / 60):00}:{Mathf.FloorToInt(m % 60):00}  ·  종료 시각 {match.Clock.ClockText}  ·  시작 {SunMath.Clock(match.StartMinute)}  ·  남은 구름빙수 {spoonsLeft}숟갈  ·  남은 봇 {match.AliveBots}  ·  시드 {match.Seed}", $"追跡 {Mathf.FloorToInt(m / 60):00}:{Mathf.FloorToInt(m % 60):00}  ·  終了時刻 {match.Clock.ClockText}  ·  開始 {SunMath.Clock(match.StartMinute)}  ·  残り雲かき氷 {spoonsLeft}さじ  ·  残りボット {match.AliveBots}  ·  シード {match.Seed}"),
                center);
            float w = 300, h = 48, x = (Screen.width - w * 2 - 20) * 0.5f, y = Screen.height * 0.66f;
            if (GUI.Button(new Rect(x, y, w, h), Loc.T("새 시각으로 다시 하기", "新しい時刻でもう一度"), button)) match.Restart(false);
            if (GUI.Button(new Rect(x + w + 20, y, w, h), Loc.T("같은 시각·배치로 재도전", "同じ時刻・配置で再挑戦"), button)) match.Restart(true);
            if (GUI.Button(new Rect(Screen.width * 0.5f - 170, y + 62, 160, 40), Loc.T("타이틀로", "タイトルへ"), button)) match.ReturnToTitle();
            if (GUI.Button(new Rect(Screen.width * 0.5f + 10, y + 62, 160, 40), Loc.T("게임 종료", "ゲーム終了"), button)) Quit();
        }

        bool forcedReady;

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
