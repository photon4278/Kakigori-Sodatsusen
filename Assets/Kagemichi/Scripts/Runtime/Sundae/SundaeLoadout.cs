using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// The player's bag and item use. Nobody starts with anything: items are picked up from spawn points
    /// around the map (E). 1–3 select a slot, Q cycles. Items: 손거울 (stores a shot of sunlight, reflects it),
    /// 투척 라이터 (heat burst), 접이식 차양 (8 s of real shade), 회중시계 (turns the sun ±1 h for everyone),
    /// 양산 (personal shade), 얼음팩 (cold), 먹구름 병 (a real cloud and its shadow), 숟가락 종 (thrown lure).
    /// Ticked by the match in its fixed order (after the player moved, before bots eat), so a hit in the
    /// same step as a bite cancels that bite.
    /// </summary>
    public class SundaeLoadout : MonoBehaviour
    {
        public SundaeInventory Bag { get; private set; }
        public ItemKind? SelectedKind => Bag != null && Bag.HasSelection ? Bag.Selected.kind : (ItemKind?)null;
        public bool Has(ItemKind k) => Bag != null && Bag.IndexOf(k) >= 0;

        // Mirror state of the selected mirror slot.
        public bool StoredLight => SelectedKind == ItemKind.Mirror && Bag.Selected.storedLight;
        public int MirrorDurability => SelectedKind == ItemKind.Mirror ? Bag.Selected.uses : 0;
        public float Charge01 => Mathf.Clamp01(chargeTimer / SundaeTuning.Active.mirrorChargeSeconds);
        public bool TipLit { get; private set; }
        public bool TipBlocked { get; private set; }

        public bool Aiming { get; private set; }
        public bool PreviewValid { get; private set; }
        public string PreviewReason { get; private set; } = "";
        public SupplyPoint NearbySupply { get; private set; }
        public string LastMessage { get; private set; } = "";
        public float LastMessageTime { get; private set; } = -99f;
        public int MirrorHits { get; private set; }
        public int LighterHits { get; private set; }
        public int ItemsUsed { get; private set; }

        float chargeTimer;
        SundaeMatch match;
        SundaePlayer player;
        Transform hand;
        Transform heldModel;
        ItemKind heldKind;
        LineRenderer beam, outline;
        float beamTimer;
        GameObject previewPanel;
        Vector3 previewCenter, previewScale, previewTarget;
        Quaternion previewRotation;
        readonly List<Projectile> projectiles = new List<Projectile>();
        readonly Vector3[] corners = new Vector3[4];
        const int RingPoints = 28;

        sealed class Projectile
        {
            public ItemKind kind;
            public Transform visual;
            public Vector3 position, velocity;
            public float life;
        }

        public void Setup(SundaeMatch m, SundaePlayer p)
        {
            match = m;
            player = p;
            hand = p.Hand;
            if (Bag == null) Bag = new SundaeInventory(SundaeTuning.Active.inventorySlots);
            if (beam == null)
            {
                beam = CreateLine("MirrorBeam", SundaeArt.Beam, 0.09f);
                outline = CreateLine("ShadowPreview", SundaeArt.PreviewOk, 0.06f);
                outline.loop = true;
                previewPanel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                previewPanel.name = "AwningPreview";
                Destroy(previewPanel.GetComponent<Collider>());
                var r = previewPanel.GetComponent<Renderer>();
                r.sharedMaterial = SundaeArt.PreviewOk;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                previewPanel.SetActive(false);
            }
        }

        LineRenderer CreateLine(string name, Material mat, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.widthMultiplier = width;
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            return lr;
        }

        /// <summary>New match: empty hands.</summary>
        public void ResetLoadout()
        {
            Bag = new SundaeInventory(SundaeTuning.Active.inventorySlots);
            chargeTimer = 0f;
            MirrorHits = LighterHits = ItemsUsed = 0;
            foreach (Projectile p in projectiles) if (p.visual != null) Destroy(p.visual.gameObject);
            projectiles.Clear();
            UpdateHeldModel();
        }

        void Message(string text)
        {
            LastMessage = text;
            LastMessageTime = Time.time;
        }

        void Deny(string text)
        {
            Message(text);
            SundaeAudio.Play(Sfx.Denied);
        }

        /// <summary>Adds an item (pickups, dev tools). Returns false if the bag is full and it is a new kind.</summary>
        public bool Give(ItemKind kind, int uses = -1, bool light = true)
        {
            if (Bag == null) Bag = new SundaeInventory(SundaeTuning.Active.inventorySlots);
            if (uses <= 0) uses = SundaeItems.StartUses(kind, SundaeTuning.Active);
            SundaeInventory.AddResult r = Bag.Add(kind, uses, light);
            if (r == SundaeInventory.AddResult.Full) return false;
            Message(r == SundaeInventory.AddResult.Stacked ? Loc.T($"{SundaeItems.Name(kind)} 추가", $"{SundaeItems.Name(kind)} 追加") : Loc.T($"{SundaeItems.Name(kind)} 획득 — {SundaeItems.Hint(kind)}", $"{SundaeItems.Name(kind)} 入手 — {SundaeItems.Hint(kind)}"));
            return true;
        }

        void PickUp(SupplyPoint s)
        {
            ItemKind k = s.kind;
            int uses = s.Uses;
            bool light = s.StoredLight;
            if (Bag.IndexOf(k) < 0 && Bag.IsFull)
            {
                // Swap: the selected item goes onto the spot.
                if (!s.Take()) return;
                SundaeInventory.Slot old = Bag.SwapSelected(k, uses, light);
                s.PutBack(old.kind, old.uses, old.storedLight);
                Message(Loc.T($"{SundaeItems.Name(old.kind)} 내려놓고 {SundaeItems.Name(k)} 획득", $"{SundaeItems.Name(old.kind)}を置いて{SundaeItems.Name(k)}を入手"));
                chargeTimer = 0f;
                return;
            }
            if (s.Take()) Give(k, uses, light);
        }

        // ------------------------------------------------------------------ per step

        public void Tick(float dt, bool controls, SundaeInput extra, bool interactPressed)
        {
            SundaeTuning t = SundaeTuning.Active;
            bool alive = !player.Downed;
            if (controls && extra != null)
            {
                if (extra.ToolPressed > 0) { Bag.Select(extra.ToolPressed - 1); chargeTimer = 0f; }
                if (extra.CyclePressed) { Bag.Cycle(); chargeTimer = 0f; }
            }
            Aiming = controls && extra != null && extra.SecondaryHeld && alive;

            UpdateNearbySupply();
            if (controls && interactPressed && NearbySupply != null && alive) PickUp(NearbySupply);

            Ray aim = AimRay();
            bool hasAim = Physics.Raycast(aim, out RaycastHit aimHit, 80f, match.Shadows.WalkerSettings.surfaceMask, QueryTriggerInteraction.Ignore);
            Vector3 aimPoint = hasAim ? aimHit.point : aim.origin + aim.direction * 80f;
            Vector3 eye = player.Eye;
            Vector3 aimDir = (aimPoint - eye).normalized;
            ItemKind? sel = SelectedKind;

            // --- Mirror: only the tip pokes into the light; the body may stay in shade.
            Vector3 tip = eye + aimDir * 0.8f;
            TipBlocked = Physics.Linecast(eye, tip, match.Shadows.ShadowSettings.casterMask, QueryTriggerInteraction.Ignore);
            TipLit = !TipBlocked && match.Shadows.IsFreePointLit(tip);
            if (sel == ItemKind.Mirror && Aiming && !StoredLight && TipLit)
            {
                chargeTimer += dt;
                if (chargeTimer >= t.mirrorChargeSeconds)
                {
                    SundaeInventory.Slot s = Bag.Selected;
                    s.storedLight = true;
                    Bag.SetSelected(s);
                    chargeTimer = 0f;
                    SundaeAudio.Play(Sfx.Charge, 0.7f);
                    Message(Loc.T("거울에 햇빛 한 발 저장", "鏡に日光を一発ためた"));
                }
            }
            else if (!(Aiming && TipLit)) chargeTimer = 0f;

            if (controls && extra != null && alive && sel.HasValue)
            {
                if (extra.PrimaryPressed) Use(sel.Value, tip, eye, aimDir, aimPoint, hasAim, aimHit, false);
                else if (extra.SecondaryPressed && sel.Value == ItemKind.Watch) Use(sel.Value, tip, eye, aimDir, aimPoint, hasAim, aimHit, true);
            }
            else if (controls && extra != null && extra.PrimaryPressed && alive && !sel.HasValue)
                Deny(Loc.T("빈손이다 — 맵 곳곳의 반짝이는 아이템을 E로 줍자", "手ぶらだ — マップのあちこちで光るアイテムをEで拾おう"));

            UpdatePreview(controls && alive ? SelectedKind : null, hasAim, aimHit);
            TickProjectiles(dt);
            UpdateHeldModel();

            if (beamTimer > 0f)
            {
                beamTimer -= dt;
                if (beamTimer <= 0f) beam.enabled = false;
            }
        }

        void Use(ItemKind k, Vector3 tip, Vector3 eye, Vector3 aimDir, Vector3 aimPoint, bool hasAim, RaycastHit aimHit, bool secondary)
        {
            SundaeTuning t = SundaeTuning.Active;
            switch (k)
            {
                case ItemKind.Mirror: FireMirror(tip, aimPoint); break;
                case ItemKind.Lighter:
                case ItemKind.Bell:
                    Throw(k, eye, aimDir);
                    Consumed();
                    break;
                case ItemKind.Awning:
                    if (!hasAim || !PreviewValid) { Deny(Loc.T($"차양 설치 불가: {PreviewReason}", $"日よけを設置できない: {PreviewReason}")); return; }
                    match.DeployAwning(previewCenter, previewRotation, previewScale);
                    Message(Loc.T($"차양 설치 ({t.awningSeconds:0}초)", $"日よけを設置 ({t.awningSeconds:0}秒)"));
                    Consumed();
                    break;
                case ItemKind.CloudJar:
                    if (!PreviewValid) { Deny(Loc.T($"먹구름 불가: {PreviewReason}", $"雨雲を出せない: {PreviewReason}")); return; }
                    match.DeployCloud(previewCenter, previewTarget);
                    Message(Loc.T($"먹구름! {t.cloudSeconds:0}초 동안 그림자가 생긴다", $"雨雲! {t.cloudSeconds:0}秒間、影ができる"));
                    Consumed();
                    break;
                case ItemKind.Watch:
                {
                    float minutes = secondary ? -t.watchMinutes : t.watchMinutes;
                    if (!match.TryWarpTime(minutes, out string why)) { Deny(why); return; }
                    Message(secondary ? Loc.T($"시곗바늘을 거꾸로! 해가 {t.watchMinutes / 60f:0.#}시간 전으로", $"針を逆回し! 太陽が{t.watchMinutes / 60f:0.#}時間前へ") : Loc.T($"시곗바늘을 앞으로! 해가 {t.watchMinutes / 60f:0.#}시간 뒤로", $"針を進めた! 太陽が{t.watchMinutes / 60f:0.#}時間先へ"));
                    SundaeAudio.Play(Sfx.Whoosh);
                    Consumed();
                    break;
                }
                case ItemKind.Parasol:
                    player.OpenParasol(t.parasolSeconds);
                    Message(Loc.T($"양산을 폈다 — {t.parasolSeconds:0}초 동안 햇볕을 막는다", $"日傘を開いた — {t.parasolSeconds:0}秒間、日差しを防ぐ"));
                    SundaeAudio.Play(Sfx.Whoosh, 0.6f);
                    Consumed();
                    break;
                case ItemKind.IcePack:
                    if (player.Melt.Value >= player.Melt.Max - 0.5f) { Deny(Loc.T("냉기가 가득하다", "冷気は満タンだ")); return; }
                    player.Melt.Heal(t.icePackAmount);
                    Message(Loc.T($"얼음팩! 냉기 +{t.icePackAmount:0}", $"保冷剤! 冷気 +{t.icePackAmount:0}"));
                    SundaeAudio.Play(Sfx.Sparkle);
                    if (SundaeFx.Instance != null) SundaeFx.Instance.Burst(player.Center, new Color(0.7f, 0.9f, 1f), 24, 1.2f, 0.08f, 0.6f);
                    Consumed();
                    break;
            }
        }

        void Consumed()
        {
            ItemsUsed++;
            Bag.ConsumeSelected();
            chargeTimer = 0f;
        }

        public Ray AimRay()
        {
            Camera cam = Camera.main;
            if (cam == null) return new Ray(player.Eye, player.Facing);
            Ray r = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            // Start the ray at the player's depth so walls between camera and player are not picked.
            float along = Vector3.Dot(player.Eye - r.origin, r.direction);
            if (along > 0f) r.origin += r.direction * along;
            return r;
        }

        void UpdateNearbySupply()
        {
            NearbySupply = null;
            float best = SundaeTuning.Active.pickupRange;
            foreach (SupplyPoint s in SupplyPoint.All)
            {
                if (s == null || !s.Available) continue;
                float d = Mathf.Min(Vector3.Distance(s.transform.position, player.Position), Vector3.Distance(s.transform.position, player.Center));
                if (d < best) { best = d; NearbySupply = s; }
            }
        }

        /// <summary>What E would do at the nearby spot (for the HUD).</summary>
        public string PickupPrompt()
        {
            if (NearbySupply == null) return "";
            string name = SundaeItems.Name(NearbySupply.kind);
            if (Bag.IndexOf(NearbySupply.kind) < 0 && Bag.IsFull && Bag.HasSelection)
                return Loc.T($"[E] {SundaeItems.Name(Bag.Selected.kind)} ↔ {name} 바꾸기 (가방 {Bag.Capacity}칸 가득)", $"[E] {SundaeItems.Name(Bag.Selected.kind)} ↔ {name} 入れ替え (かばん{Bag.Capacity}枠が満杯)");
            return Loc.T($"[E] {name} 줍기", $"[E] {name}を拾う");
        }

        // ------------------------------------------------------------------ mirror

        void FireMirror(Vector3 tip, Vector3 aimPoint)
        {
            SundaeTuning t = SundaeTuning.Active;
            if (!StoredLight) { Deny(Loc.T("저장한 빛이 없다 — 우클릭으로 거울 끝을 햇빛에 내밀기", "光がたまっていない — 右クリックで鏡の先を日光に出そう")); return; }
            if (TipBlocked) { Deny(Loc.T("거울 끝이 구조물에 막혔다", "鏡の先が建物にふさがれている")); return; }

            Vector3 dir = (aimPoint - tip).normalized;
            SundaeBot target = null;
            Vector3 hitPoint = aimPoint;
            float bestDist = float.MaxValue;
            int mask = match.Shadows.ShadowSettings.casterMask;
            foreach (SundaeBot b in match.Bots)
            {
                if (b == null || b.IsDead) continue;
                foreach (Vector3 c in new[] { b.HeadCenter, b.Center })
                {
                    Vector3 to = c - tip;
                    float d = to.magnitude;
                    if (d > t.mirrorRange || d >= bestDist) continue;
                    float along = Vector3.Dot(to, dir);
                    float miss = (to - dir * along).magnitude;
                    bool onRay = along > 0f && miss < 0.5f;
                    if (!onRay && Vector3.Angle(dir, to) > t.mirrorAimAssistDegrees) continue;
                    if (Physics.Linecast(tip, c, mask, QueryTriggerInteraction.Ignore)) continue; // no hitting through walls
                    bestDist = d;
                    target = b;
                    hitPoint = c;
                }
            }

            SundaeInventory.Slot s = Bag.Selected;
            s.storedLight = false;
            Bag.SetSelected(s);
            beam.enabled = true;
            beam.positionCount = 2;
            beam.SetPosition(0, tip);
            beam.SetPosition(1, target != null ? hitPoint : aimPoint);
            beamTimer = 0.2f;
            SundaeAudio.PlayAt(Sfx.Zap, tip);
            if (target != null)
            {
                target.TakeHit(t.mirrorDamage, player.Position);
                MirrorHits++;
                Message(Loc.T($"{target.DisplayName} 명중! 머리빙수 -{t.mirrorDamage:0}", $"{target.DisplayName}に命中! 頭のかき氷 -{t.mirrorDamage:0}"));
            }
            else Message(Loc.T("빗나갔다", "外れた"));
            ItemsUsed++;
            Bag.ConsumeSelected(); // one durability
            if (!Has(ItemKind.Mirror)) Message(Loc.T("거울이 깨졌다 — 새 거울을 찾아라", "鏡が割れた — 新しい鏡を探そう"));
        }

        // ------------------------------------------------------------------ thrown items

        void Throw(ItemKind k, Vector3 eye, Vector3 aimDir)
        {
            Transform v = SundaeItems.Build(k, null);
            v.localScale = Vector3.one * 1.4f;
            projectiles.Add(new Projectile
            {
                kind = k,
                visual = v,
                position = eye + aimDir * 0.5f,
                velocity = aimDir * SundaeTuning.Active.lighterThrowSpeed + Vector3.up * 2f,
                life = 4f,
            });
            SundaeAudio.PlayAt(Sfx.Whoosh, eye);
        }

        void TickProjectiles(float dt)
        {
            int mask = match.Shadows.WalkerSettings.surfaceMask;
            for (int i = projectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = projectiles[i];
                p.life -= dt;
                Vector3 vel = p.velocity + Physics.gravity * dt;
                Vector3 step = (p.velocity + vel) * 0.5f * dt;
                p.velocity = vel;
                bool land = false;
                Vector3 at = p.position + step, normal = -step.normalized;
                if (step.sqrMagnitude > 1e-8f && Physics.Raycast(p.position, step.normalized, out RaycastHit hit, step.magnitude, mask, QueryTriggerInteraction.Ignore))
                {
                    land = true; at = hit.point; normal = hit.normal;
                }
                if (p.kind == ItemKind.Lighter)
                    foreach (SundaeBot b in match.Bots) // direct contact with a bot
                    {
                        if (b == null || b.IsDead) continue;
                        if (DistanceToSegment(b.Center, p.position, p.position + step) < 0.6f || DistanceToSegment(b.HeadCenter, p.position, p.position + step) < 0.5f)
                        {
                            land = true; at = b.Center; normal = -step.normalized; break;
                        }
                    }
                if (p.life <= 0f) land = true;
                p.position = land ? at : p.position + step;
                if (p.visual != null) { p.visual.position = p.position; p.visual.Rotate(400f * dt, 300f * dt, 0f); }
                if (!land) continue;
                if (p.kind == ItemKind.Lighter) Explode(at, normal);
                else
                {
                    int heard = match.RingBell(at + normal * 0.15f);
                    Message(heard > 0 ? Loc.T($"딸랑! 봇 {heard}명이 소리 난 곳으로 간다", $"チリン! ボット{heard}体が音のした所へ向かう") : Loc.T("딸랑… 아무도 못 들었다", "チリン… 誰も聞いていない"));
                }
                if (p.visual != null) Destroy(p.visual.gameObject);
                projectiles.RemoveAt(i);
            }
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>Heat burst: every living bot within the radius that is not shielded by a structure.</summary>
        public void Explode(Vector3 at, Vector3 normal)
        {
            SundaeTuning t = SundaeTuning.Active;
            Vector3 origin = at + normal * 0.2f;
            int mask = match.Shadows.ShadowSettings.casterMask;
            int hits = 0;
            foreach (SundaeBot b in match.Bots)
            {
                if (b == null || b.IsDead) continue;
                bool hit = false;
                foreach (Vector3 c in new[] { b.Center, b.HeadCenter, b.Position + b.Up * 0.2f })
                {
                    if ((c - origin).sqrMagnitude > t.lighterRadius * t.lighterRadius) continue;
                    if (Physics.Linecast(origin, c, mask, QueryTriggerInteraction.Ignore)) continue;
                    hit = true;
                    break;
                }
                if (!hit) continue;
                b.TakeHit(t.lighterDamage, at);
                hits++;
            }
            LighterHits += hits;
            SundaeAudio.PlayAt(Sfx.Boom, at);
            if (SundaeFx.Instance != null)
            {
                SundaeFx.Instance.Burst(origin, new Color(1f, 0.55f, 0.15f), 60, t.lighterRadius * 2.2f, 0.18f, 0.5f);
                SundaeFx.Instance.Burst(origin, new Color(1f, 0.9f, 0.4f), 30, t.lighterRadius * 1.2f, 0.12f, 0.35f);
            }
            var flash = new GameObject("LighterFlash");
            flash.transform.position = origin;
            var light = flash.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = t.lighterRadius * 3f;
            light.intensity = 6f;
            light.color = new Color(1f, 0.6f, 0.25f);
            Destroy(flash, 0.25f);
            Message(hits > 0 ? Loc.T($"열기 폭발! {hits}명 명중", $"熱の爆発! {hits}体に命中") : Loc.T("열기가 아무도 닿지 않았다", "熱は誰にも届かなかった"));
        }

        // ------------------------------------------------------------------ previews (awning / cloud)

        void UpdatePreview(ItemKind? kind, bool hasAim, RaycastHit hit)
        {
            PreviewValid = false;
            PreviewReason = "";
            if (kind == ItemKind.Awning) { UpdateAwningPreview(hasAim, hit); return; }
            previewPanel.SetActive(false);
            if (kind == ItemKind.CloudJar) { UpdateCloudPreview(hasAim, hit); return; }
            outline.enabled = false;
        }

        void UpdateAwningPreview(bool hasAim, RaycastHit hit)
        {
            SundaeTuning t = SundaeTuning.Active;
            if (!hasAim || hit.distance > 9f) PreviewReason = Loc.T("가까운 벽을 조준", "近くの壁を狙おう");
            else if (!SundaeAwning.ComputePose(hit.point, hit.normal, t.awningSize, out previewCenter, out previewRotation, out previewScale))
                PreviewReason = Loc.T("벽에만 붙일 수 있다", "壁にしか付けられない");
            else
            {
                Vector3 nh = previewRotation * Vector3.forward;
                Vector3 half = new Vector3(previewScale.x * 0.48f, 0.04f, (previewScale.z - 0.2f) * 0.5f);
                if (Physics.CheckBox(previewCenter + nh * 0.1f, half, previewRotation, match.Shadows.WalkerSettings.surfaceMask, QueryTriggerInteraction.Ignore))
                    PreviewReason = Loc.T("펼칠 공간이 없다", "広げる場所がない");
                else PreviewValid = true;
            }

            bool pose = hasAim && hit.distance <= 9f && PreviewReason != Loc.T("벽에만 붙일 수 있다", "壁にしか付けられない") && PreviewReason != Loc.T("가까운 벽을 조준", "近くの壁を狙おう");
            previewPanel.SetActive(pose);
            if (pose)
            {
                previewPanel.transform.SetPositionAndRotation(previewCenter, previewRotation);
                previewPanel.transform.localScale = previewScale;
                previewPanel.GetComponent<Renderer>().sharedMaterial = PreviewValid ? SundaeArt.PreviewOk : SundaeArt.PreviewBad;
            }

            // Where will its shadow fall? Project the panel's corners along the real sun direction.
            outline.enabled = false;
            if (!pose || !match.Clock.HasDirectSun) return;
            Vector3 toSun = match.Clock.DirectionToSun;
            Vector3 right = previewRotation * Vector3.right * (previewScale.x * 0.5f);
            Vector3 fwd = previewRotation * Vector3.forward * (previewScale.z * 0.5f);
            Vector3 down = previewRotation * Vector3.down * 0.06f;
            Vector3[] c = { previewCenter - right - fwd + down, previewCenter + right - fwd + down, previewCenter + right + fwd + down, previewCenter - right + fwd + down };
            for (int i = 0; i < 4; i++)
            {
                if (!Physics.Raycast(c[i], -toSun, out RaycastHit h, 80f, match.Shadows.WalkerSettings.surfaceMask, QueryTriggerInteraction.Ignore)) return;
                corners[i] = h.point + h.normal * 0.05f;
            }
            outline.enabled = true;
            outline.positionCount = 4;
            outline.sharedMaterial = PreviewValid ? SundaeArt.PreviewOk : SundaeArt.PreviewBad;
            for (int i = 0; i < 4; i++) outline.SetPosition(i, corners[i]);
        }

        void UpdateCloudPreview(bool hasAim, RaycastHit hit)
        {
            SundaeTuning t = SundaeTuning.Active;
            outline.enabled = false;
            if (!match.Clock.HasDirectSun) { PreviewReason = Loc.T("밤엔 모든 곳이 그늘이다", "夜はどこも日陰だ"); return; }
            if (!hasAim || hit.distance > t.cloudRange) { PreviewReason = Loc.T("그림자를 드리울 곳을 조준", "影を落とす場所を狙おう"); return; }
            Vector3 toSun = match.Clock.DirectionToSun;
            if (!SundaeCloud.ComputeCenter(hit.point, toSun, t.cloudHeight, out previewCenter)) { PreviewReason = Loc.T("해가 너무 낮다", "太陽が低すぎる"); return; }
            PreviewValid = true;
            previewTarget = hit.point;
            // Outline of the shadow it will cast where we aim: the disc's rim projected along the sun.
            outline.positionCount = RingPoints;
            outline.sharedMaterial = SundaeArt.PreviewOk;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints;
                Vector3 rim = previewCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * t.cloudRadius;
                Vector3 p = Physics.Raycast(rim, -toSun, out RaycastHit h, 120f, match.Shadows.WalkerSettings.surfaceMask, QueryTriggerInteraction.Ignore)
                    ? h.point + h.normal * 0.05f
                    : rim - toSun * ((rim.y - hit.point.y) / Mathf.Max(0.05f, toSun.y));
                outline.SetPosition(i, p);
            }
            outline.enabled = true;
        }

        // ------------------------------------------------------------------ held model

        void UpdateHeldModel()
        {
            ItemKind? sel = player != null && !player.Downed ? SelectedKind : null;
            if (hand == null) return;
            if (!sel.HasValue)
            {
                if (heldModel != null) heldModel.gameObject.SetActive(false);
                return;
            }
            if (heldModel == null || heldKind != sel.Value)
            {
                if (heldModel != null) Destroy(heldModel.gameObject);
                heldModel = SundaeItems.Build(sel.Value, hand);
                heldKind = sel.Value;
            }
            heldModel.gameObject.SetActive(!(sel.Value == ItemKind.Parasol && player.ParasolRemaining > 0f));
            if (sel.Value == ItemKind.Mirror)
            {
                heldModel.localPosition = Aiming ? new Vector3(0f, 0.45f, 0.35f) : Vector3.zero;
                if (Aiming) heldModel.rotation = Quaternion.LookRotation(-AimRay().direction, player.Up);
                else heldModel.localRotation = Quaternion.identity;
            }
        }

        public void HidePreviews()
        {
            if (previewPanel != null) previewPanel.SetActive(false);
            if (outline != null) outline.enabled = false;
            if (beam != null) beam.enabled = false;
        }
    }
}
