using System.Collections.Generic;
using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>
    /// Survives scene reloads: how the next match should start. A restart always reloads the scene, so no
    /// bot, event, sun or camera of the previous match can linger.
    /// </summary>
    public static class SundaeSession
    {
        public struct Placement
        {
            public Vector3 position;
            public Vector3 normal;
        }

        /// <summary>Next match: seed to use (null = random).</summary>
        public static int? PendingSeed;
        /// <summary>Next match: retry with the same start time and bowl placement (skips hiding).</summary>
        public static bool RetrySame;
        public static int LastSeed;
        public static int LastStartMinute;
        public static readonly List<Placement> LastPlacements = new List<Placement>();
        public static bool OpeningSeen;
        /// <summary>시작하기 was pressed on the title screen (retries and new matches skip the title).</summary>
        public static bool TitleDone;
        public static int MatchesPlayed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            PendingSeed = null;
            RetrySame = false;
            LastSeed = 0;
            LastStartMinute = 0;
            LastPlacements.Clear();
            OpeningSeen = false;
            TitleDone = false;
            MatchesPlayed = 0;
        }
    }
}
