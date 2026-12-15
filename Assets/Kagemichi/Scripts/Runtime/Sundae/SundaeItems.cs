using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>Every pick-up in 바싹골. Nobody starts with anything: all of these spawn around the map.</summary>
    public enum ItemKind
    {
        Mirror = 1,    // 손거울: stores a shot of sunlight, reflects it at a bot
        Lighter = 2,   // 투척 라이터: heat burst on impact
        Awning = 3,    // 접이식 차양: 8 s of real shade on a wall
        Watch = 4,     // 회중시계: turns the sun ±1 hour (the real clock, for everyone)
        Parasol = 5,   // 양산: personal shade for a few seconds
        IcePack = 6,   // 얼음팩: restores cold
        CloudJar = 7,  // 먹구름 병: a real cloud whose shadow lands where you aim
        Bell = 8,      // 숟가락 종: thrown lure, nearby bots go to check the sound
    }

    /// <summary>Names, hints, starting uses, spawn weights and models of the items.</summary>
    public static class SundaeItems
    {
        public static readonly ItemKind[] All =
            { ItemKind.Mirror, ItemKind.Lighter, ItemKind.Awning, ItemKind.Watch, ItemKind.Parasol, ItemKind.IcePack, ItemKind.CloudJar, ItemKind.Bell };

        public static string Name(ItemKind k) => k switch
        {
            ItemKind.Mirror => Loc.T("손거울", "手鏡"),
            ItemKind.Lighter => Loc.T("투척 라이터", "投げライター"),
            ItemKind.Awning => Loc.T("접이식 차양", "折りたたみ日よけ"),
            ItemKind.Watch => Loc.T("회중시계", "懐中時計"),
            ItemKind.Parasol => Loc.T("양산", "日傘"),
            ItemKind.IcePack => Loc.T("얼음팩", "保冷剤"),
            ItemKind.CloudJar => Loc.T("먹구름 병", "雨雲のびん"),
            ItemKind.Bell => Loc.T("숟가락 종", "スプーンの鈴"),
            _ => "?",
        };

        /// <summary>One-line use hint shown while the item is selected.</summary>
        public static string Hint(ItemKind k) => k switch
        {
            ItemKind.Mirror => Loc.T("우클릭: 거울 끝을 햇빛에 0.5초 → 빛 저장 · 좌클릭: 반사", "右クリック: 鏡の先を日光に0.5秒 → 光をためる · 左クリック: 反射"),
            ItemKind.Lighter => Loc.T("좌클릭: 던지기 (2.5m 열기 폭발, 천장 봇도 맞음)", "左クリック: 投げる (半径2.5mの熱の爆発、天井のボットにも当たる)"),
            ItemKind.Awning => Loc.T("벽을 조준 · 좌클릭: 차양 설치 (초록 윤곽 = 생길 그림자)", "壁を狙う · 左クリック: 日よけを設置 (緑の輪郭 = できる影)"),
            ItemKind.Watch => Loc.T("좌클릭: 해를 1시간 앞으로 · 우클릭: 1시간 뒤로 (모두의 시간)", "左クリック: 太陽を1時間進める · 右クリック: 1時間戻す (みんなの時間)"),
            ItemKind.Parasol => Loc.T("좌클릭: 양산 펴기 (잠깐 햇볕을 막아 준다)", "左クリック: 日傘を開く (しばらく日差しを防ぐ)"),
            ItemKind.IcePack => Loc.T("좌클릭: 냉기 회복", "左クリック: 冷気を回復"),
            ItemKind.CloudJar => Loc.T("땅을 조준 · 좌클릭: 먹구름 띄우기 (원 = 생길 그림자)", "地面を狙う · 左クリック: 雨雲を浮かべる (円 = できる影)"),
            ItemKind.Bell => Loc.T("좌클릭: 던지기 — 소리 난 곳으로 봇들이 확인하러 간다", "左クリック: 投げる — 音のした所へボットが確かめに行く"),
            _ => "",
        };

        public static int StartUses(ItemKind k, SundaeTuning t) => k switch
        {
            ItemKind.Mirror => t.mirrorDurability,
            ItemKind.Lighter => t.lighterPerPickup,
            _ => 1,
        };

        public static float Weight(ItemKind k, SundaeTuning t) => k switch
        {
            ItemKind.Mirror => t.weightMirror,
            ItemKind.Lighter => t.weightLighter,
            ItemKind.Awning => t.weightAwning,
            ItemKind.Watch => t.weightWatch,
            ItemKind.Parasol => t.weightParasol,
            ItemKind.IcePack => t.weightIcePack,
            ItemKind.CloudJar => t.weightCloudJar,
            ItemKind.Bell => t.weightBell,
            _ => 0f,
        };

        /// <summary>Weighted random kind (spawn weights in the tuning).</summary>
        public static ItemKind PickRandom(System.Random rng, SundaeTuning t)
        {
            float total = 0f;
            foreach (ItemKind k in All) total += Mathf.Max(0f, Weight(k, t));
            if (total <= 0f) return ItemKind.Mirror;
            float r = (float)rng.NextDouble() * total;
            foreach (ItemKind k in All)
            {
                r -= Mathf.Max(0f, Weight(k, t));
                if (r <= 0f) return k;
            }
            return All[All.Length - 1];
        }

        public static Color Tint(ItemKind k) => k switch
        {
            ItemKind.Mirror => new Color(0.75f, 0.95f, 1f),
            ItemKind.Lighter => new Color(1f, 0.5f, 0.3f),
            ItemKind.Awning => new Color(0.3f, 0.9f, 0.85f),
            ItemKind.Watch => new Color(1f, 0.85f, 0.35f),
            ItemKind.Parasol => new Color(1f, 0.6f, 0.8f),
            ItemKind.IcePack => new Color(0.6f, 0.85f, 1f),
            ItemKind.CloudJar => new Color(0.6f, 0.62f, 0.8f),
            ItemKind.Bell => new Color(1f, 0.95f, 0.6f),
            _ => Color.white,
        };

        /// <summary>Model used both in the hand and on a spawn point.</summary>
        public static Transform Build(ItemKind k, Transform parent)
        {
            switch (k)
            {
                case ItemKind.Mirror: return SundaeArt.BuildMirror(parent);
                case ItemKind.Lighter: return SundaeArt.BuildLighter(parent);
                case ItemKind.Awning: return SundaeArt.BuildAwningRoll(parent);
                case ItemKind.Watch: return BuildWatch(parent);
                case ItemKind.Parasol: return BuildParasol(parent, false);
                case ItemKind.IcePack: return BuildIcePack(parent);
                case ItemKind.CloudJar: return BuildCloudJar(parent);
                default: return BuildBell(parent);
            }
        }

        static Material Tinted(ItemKind k, string key) => SundaePalette.Get(null, "item_" + key, Tint(k));

        public static Transform BuildWatch(Transform parent)
        {
            var root = new GameObject("Watch").transform;
            root.SetParent(parent, false);
            SundaeArt.Part(PrimitiveType.Cylinder, "Case", root, new Vector3(0, 0.16f, 0), new Vector3(0.24f, 0.03f, 0.24f), SundaeArt.LighterCap, Quaternion.Euler(90, 0, 0));
            SundaeArt.Part(PrimitiveType.Cylinder, "Face", root, new Vector3(0, 0.16f, -0.02f), new Vector3(0.2f, 0.01f, 0.2f), SundaeArt.CloudIce, Quaternion.Euler(90, 0, 0));
            SundaeArt.Part(PrimitiveType.Cube, "HandH", root, new Vector3(0, 0.19f, -0.03f), new Vector3(0.015f, 0.07f, 0.01f), SundaeArt.Bean);
            SundaeArt.Part(PrimitiveType.Cube, "HandM", root, new Vector3(0.03f, 0.16f, -0.03f), new Vector3(0.08f, 0.012f, 0.01f), SundaeArt.Bean);
            SundaeArt.Part(PrimitiveType.Cylinder, "Crown", root, new Vector3(0, 0.3f, 0), new Vector3(0.05f, 0.025f, 0.05f), SundaeArt.LighterCap);
            SundaeArt.Part(PrimitiveType.Sphere, "Ring", root, new Vector3(0, 0.34f, 0), new Vector3(0.07f, 0.07f, 0.02f), SundaeArt.LighterCap);
            return root;
        }

        /// <summary>Parasol; open = the big canopy shown over the player's head while it is up.</summary>
        public static Transform BuildParasol(Transform parent, bool open)
        {
            var root = new GameObject(open ? "ParasolOpen" : "Parasol").transform;
            root.SetParent(parent, false);
            Material cloth = Tinted(ItemKind.Parasol, "parasol");
            if (open)
            {
                SundaeArt.Part(PrimitiveType.Cylinder, "Shaft", root, new Vector3(0, 1.1f, 0), new Vector3(0.04f, 1.1f, 0.04f), SundaeArt.Bag);
                SundaeArt.Part(PrimitiveType.Sphere, "Canopy", root, new Vector3(0, 2.25f, 0), new Vector3(1.9f, 0.45f, 1.9f), cloth);
                SundaeArt.Part(PrimitiveType.Sphere, "Tip", root, new Vector3(0, 2.5f, 0), new Vector3(0.1f, 0.1f, 0.1f), SundaeArt.LighterCap);
            }
            else
            {
                SundaeArt.Part(PrimitiveType.Cylinder, "Shaft", root, new Vector3(0, 0.25f, 0), new Vector3(0.03f, 0.25f, 0.03f), SundaeArt.Bag);
                SundaeArt.Part(PrimitiveType.Cylinder, "Folded", root, new Vector3(0, 0.3f, 0), new Vector3(0.1f, 0.18f, 0.1f), cloth);
                SundaeArt.Part(PrimitiveType.Sphere, "Hook", root, new Vector3(0, 0.02f, 0.03f), new Vector3(0.06f, 0.06f, 0.06f), SundaeArt.Bag);
            }
            return root;
        }

        public static Transform BuildIcePack(Transform parent)
        {
            var root = new GameObject("IcePack").transform;
            root.SetParent(parent, false);
            SundaeArt.Part(PrimitiveType.Cube, "Pack", root, new Vector3(0, 0.12f, 0), new Vector3(0.3f, 0.1f, 0.22f), Tinted(ItemKind.IcePack, "icepack"));
            SundaeArt.Part(PrimitiveType.Cube, "Cube1", root, new Vector3(-0.06f, 0.2f, 0), new Vector3(0.08f, 0.08f, 0.08f), SundaeArt.CloudIce, Quaternion.Euler(10, 30, 0));
            SundaeArt.Part(PrimitiveType.Cube, "Cube2", root, new Vector3(0.07f, 0.21f, 0.03f), new Vector3(0.07f, 0.07f, 0.07f), SundaeArt.CloudIce, Quaternion.Euler(0, 15, 20));
            return root;
        }

        public static Transform BuildCloudJar(Transform parent)
        {
            var root = new GameObject("CloudJar").transform;
            root.SetParent(parent, false);
            SundaeArt.Part(PrimitiveType.Cylinder, "Jar", root, new Vector3(0, 0.15f, 0), new Vector3(0.2f, 0.15f, 0.2f), SundaeArt.Mirror);
            SundaeArt.Part(PrimitiveType.Sphere, "Cloud", root, new Vector3(0, 0.15f, 0), new Vector3(0.15f, 0.12f, 0.15f), Tinted(ItemKind.CloudJar, "cloudjar"));
            SundaeArt.Part(PrimitiveType.Cylinder, "Cork", root, new Vector3(0, 0.32f, 0), new Vector3(0.13f, 0.03f, 0.13f), SundaeArt.Bag);
            return root;
        }

        public static Transform BuildBell(Transform parent)
        {
            var root = new GameObject("SpoonBell").transform;
            root.SetParent(parent, false);
            SundaeArt.Part(PrimitiveType.Sphere, "Bell", root, new Vector3(0, 0.14f, 0), new Vector3(0.2f, 0.22f, 0.2f), SundaeArt.LighterCap);
            SundaeArt.Part(PrimitiveType.Sphere, "Clapper", root, new Vector3(0, 0.03f, 0), new Vector3(0.06f, 0.06f, 0.06f), SundaeArt.Bean);
            Transform s = SundaeArt.BuildSpoon(root, 0.35f);
            s.localPosition = new Vector3(0, 0.26f, 0);
            return root;
        }
    }

    /// <summary>
    /// The player's bag: a few slots, each one kind with its remaining uses (a mirror's uses are its
    /// durability; it also remembers whether it holds a shot of light). Plain C# so it can be unit-tested.
    /// </summary>
    public sealed class SundaeInventory
    {
        public struct Slot
        {
            public ItemKind kind;
            public int uses;
            public bool storedLight; // mirror only
            public bool Empty => uses <= 0;
        }

        public enum AddResult { Added, Stacked, Full }

        readonly List<Slot> slots = new List<Slot>();
        public int Capacity { get; }
        public int SelectedIndex { get; private set; }
        public IReadOnlyList<Slot> Slots => slots;
        public int Count => slots.Count;
        public bool IsFull => slots.Count >= Capacity;
        public bool HasSelection => SelectedIndex >= 0 && SelectedIndex < slots.Count;
        public Slot Selected => HasSelection ? slots[SelectedIndex] : default;

        public SundaeInventory(int capacity) { Capacity = Mathf.Max(1, capacity); }

        public void Clear() { slots.Clear(); SelectedIndex = 0; }

        public int IndexOf(ItemKind k) => slots.FindIndex(s => s.kind == k);

        /// <summary>Same kind stacks onto its slot (a new mirror refreshes durability and light); otherwise a new slot.</summary>
        public AddResult Add(ItemKind kind, int uses, bool storedLight)
        {
            int i = IndexOf(kind);
            if (i >= 0)
            {
                Slot s = slots[i];
                if (kind == ItemKind.Mirror) { s.uses = Mathf.Max(s.uses, uses); s.storedLight |= storedLight; }
                else s.uses += uses;
                slots[i] = s;
                SelectedIndex = i;
                return AddResult.Stacked;
            }
            if (IsFull) return AddResult.Full;
            slots.Add(new Slot { kind = kind, uses = uses, storedLight = storedLight });
            SelectedIndex = slots.Count - 1;
            return AddResult.Added;
        }

        /// <summary>Full bag: the selected slot is replaced; returns what was in it (to leave on the shelf).</summary>
        public Slot SwapSelected(ItemKind kind, int uses, bool storedLight)
        {
            Slot old = Selected;
            if (!HasSelection) { Add(kind, uses, storedLight); return old; }
            slots[SelectedIndex] = new Slot { kind = kind, uses = uses, storedLight = storedLight };
            return old;
        }

        public void Select(int index) { if (index >= 0 && index < slots.Count) SelectedIndex = index; }

        public void Cycle() { if (slots.Count > 0) SelectedIndex = (SelectedIndex + 1) % slots.Count; }

        public void SetSelected(Slot s) { if (HasSelection) slots[SelectedIndex] = s; }

        /// <summary>Uses one charge of the selected item; an empty slot disappears.</summary>
        public void ConsumeSelected(int amount = 1)
        {
            if (!HasSelection) return;
            Slot s = slots[SelectedIndex];
            s.uses -= amount;
            if (s.uses <= 0)
            {
                slots.RemoveAt(SelectedIndex);
                if (SelectedIndex >= slots.Count) SelectedIndex = Mathf.Max(0, slots.Count - 1);
            }
            else slots[SelectedIndex] = s;
        }
    }
}
