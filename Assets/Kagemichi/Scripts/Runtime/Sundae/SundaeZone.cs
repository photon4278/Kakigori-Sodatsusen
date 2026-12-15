using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    public enum ZoneId
    {
        Plaza = 0,
        WestMarket = 1,
        NorthAqueduct = 2,
        EastColonnade = 3,
        SouthCistern = 4,
        OuterCloister = 5,
    }

    /// <summary>
    /// A named area of 바싹골 (box volume, no collider). Used for announcements ("3번 그릇 · 북쪽 수로교"),
    /// bot search preferences and search coverage. The smallest zone containing a point wins.
    /// </summary>
    [ExecuteAlways]
    public class SundaeZone : MonoBehaviour
    {
        public ZoneId id;
        public string displayName = "구역";
        [Tooltip("World-space box of the zone.")]
        public Bounds bounds = new Bounds(Vector3.zero, Vector3.one * 10f);

        static readonly List<SundaeZone> all = new List<SundaeZone>();
        public static IReadOnlyList<SundaeZone> All => all;

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();

        /// <summary>Zone id at a point, or -1.</summary>
        public static int IdAt(Vector3 p)
        {
            SundaeZone z = At(p);
            return z != null ? (int)z.id : -1;
        }

        public static SundaeZone At(Vector3 p)
        {
            SundaeZone best = null;
            float bestVolume = float.MaxValue;
            foreach (SundaeZone z in all)
            {
                if (z == null || !z.bounds.Contains(p)) continue;
                Vector3 s = z.bounds.size;
                float v = s.x * s.y * s.z;
                if (v < bestVolume) { bestVolume = v; best = z; }
            }
            return best;
        }

        public static string NameAt(Vector3 p)
        {
            SundaeZone z = At(p);
            return z != null ? z.LocalName : Loc.T("바싹골", "バサッコル");
        }

        public static string NameOf(int id)
        {
            foreach (SundaeZone z in all) if (z != null && (int)z.id == id) return z.LocalName;
            return Loc.T("바싹골", "バサッコル");
        }

        /// <summary>Name in the current language (the scene stores the Korean name).</summary>
        public string LocalName => !Loc.Ja ? displayName : id switch
        {
            ZoneId.Plaza => "中央日時計広場",
            ZoneId.WestMarket => "西のテント市場",
            ZoneId.NorthAqueduct => "北の水道橋",
            ZoneId.EastColonnade => "東の列柱回廊",
            ZoneId.SouthCistern => "南の地下貯水槽",
            ZoneId.OuterCloister => "外周の回廊",
            _ => displayName,
        };

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 0.8f, 0.4f);
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
