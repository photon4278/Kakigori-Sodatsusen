using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// An item spawn spot (shelf, stall, storage under a ceiling, rooftop, alley...). Each match it rolls a
    /// random item (spawn weights in the tuning) and rolls again every time it respawns; press E nearby to
    /// pick it up. With a full bag, E swaps the selected item onto the spot instead.
    /// Respawn time is game time (pause stops it). No collider: pickups never shade anything.
    /// </summary>
    public class SupplyPoint : MonoBehaviour
    {
        [Tooltip("Item shown before the first roll (and always, if Randomize is off).")]
        public ItemKind kind = ItemKind.Mirror;
        [Tooltip("Roll a random item each match and on every respawn.")]
        public bool randomize = true;
        [Tooltip("Label for the dev view / prompt.")]
        public string label = "보급품";

        Transform model;
        ItemKind modelKind;
        float respawnTimer;
        float spin;
        int storedUses = -1;      // a swapped-in item keeps its remaining uses
        bool storedLight = true;  // a fresh mirror comes with one shot of light

        static readonly List<SupplyPoint> all = new List<SupplyPoint>();
        public static IReadOnlyList<SupplyPoint> All => all;
        /// <summary>Random source for rolls (set by the match so a seed replays the same items).</summary>
        public static System.Random Rng { get; set; } = new System.Random(1);

        public bool Available => respawnTimer <= 0f;
        public float RespawnRemaining => respawnTimer;
        public int Uses => storedUses > 0 ? storedUses : SundaeItems.StartUses(kind, SundaeTuning.Active);
        public bool StoredLight => storedLight;

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { all.Clear(); Rng = new System.Random(1); }

        void Start() => RebuildModel();

        void RebuildModel()
        {
            if (model != null && modelKind == kind) return;
            if (model != null) Destroy(model.gameObject);
            model = SundaeItems.Build(kind, transform);
            model.localScale = Vector3.one * 1.6f;
            modelKind = kind;
            model.gameObject.SetActive(Available);
        }

        void Roll()
        {
            if (randomize) kind = SundaeItems.PickRandom(Rng, SundaeTuning.Active);
            storedUses = -1;
            storedLight = true;
            RebuildModel();
        }

        /// <summary>Takes the item if available. Returns true on success.</summary>
        public bool Take()
        {
            if (!Available) return false;
            respawnTimer = SundaeTuning.Active.supplyRespawnSeconds;
            if (model != null) model.gameObject.SetActive(false);
            SundaeAudio.PlayAt(Sfx.Pickup, transform.position);
            return true;
        }

        /// <summary>Leaves an item here right away (bag full → swap). It stays until someone takes it.</summary>
        public void PutBack(ItemKind k, int uses, bool light)
        {
            kind = k;
            storedUses = uses;
            storedLight = light;
            respawnTimer = 0f;
            RebuildModel();
            if (model != null) model.gameObject.SetActive(true);
        }

        public void Tick(float dt)
        {
            if (respawnTimer > 0f)
            {
                respawnTimer -= dt;
                if (respawnTimer <= 0f)
                {
                    respawnTimer = 0f;
                    Roll();
                    if (model != null) model.gameObject.SetActive(true);
                    if (SundaeFx.Instance != null) SundaeFx.Instance.Burst(transform.position, SundaeItems.Tint(kind), 10, 1f, 0.08f, 0.6f);
                }
            }
            if (model != null && model.gameObject.activeSelf)
            {
                spin += dt * 70f;
                model.localRotation = Quaternion.Euler(0f, spin, 0f);
                model.localPosition = Vector3.up * (0.15f + Mathf.Sin(spin * 0.05f) * 0.05f);
            }
        }

        /// <summary>Resets for a new match (rolls a new item).</summary>
        public void ResetSupply()
        {
            respawnTimer = 0f;
            Roll();
            if (model != null) model.gameObject.SetActive(true);
        }
    }
}
