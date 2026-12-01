using System.Collections.Generic;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Episode of several rounds on the same course (static, survives scene reloads):
    /// QUALIFIER (top 5 go through) -> SEMI-FINAL (top 3) -> GRAND FINAL (winner takes the crown).
    /// Racers that fall into the water or do not qualify are out of the episode.
    /// </summary>
    public static class Tournament
    {
        public static readonly int[] QualifyPerRound = { 5, 3, 1 };
        public static readonly string[] RoundNames = { "QUALIFIER", "SEMI-FINAL", "GRAND FINAL" };

        public static int RoundIndex { get; private set; }
        /// <summary>Display names of racers still in the episode; null = everybody (first round).</summary>
        public static HashSet<string> Alive { get; private set; }
        public static float EpisodeStartRealtime { get; private set; } = -1f;

        public static int RoundCount => QualifyPerRound.Length;
        public static int RoundNumber => RoundIndex + 1;
        public static bool IsFinal => RoundIndex >= RoundCount - 1;
        public static string RoundName => RoundNames[Mathf.Clamp(RoundIndex, 0, RoundNames.Length - 1)];
        public static float EpisodeTime => EpisodeStartRealtime < 0f ? 0f : Time.realtimeSinceStartup - EpisodeStartRealtime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Reset();

        public static void Reset()
        {
            RoundIndex = 0;
            Alive = null;
            EpisodeStartRealtime = -1f;
        }

        public static void MarkEpisodeStart()
        {
            if (EpisodeStartRealtime < 0f) EpisodeStartRealtime = Time.realtimeSinceStartup;
        }

        public static bool IsAlive(string displayName) => Alive == null || Alive.Contains(displayName);

        /// <summary>How many finishers qualify in the current round (always leaves at least one racer out).</summary>
        public static int QualifyTarget(int racerCount)
        {
            if (IsFinal) return 1;
            int target = QualifyPerRound[Mathf.Clamp(RoundIndex, 0, QualifyPerRound.Length - 1)];
            return Mathf.Clamp(target, 1, Mathf.Max(1, racerCount - 1));
        }

        public static void Advance(IEnumerable<string> qualified)
        {
            Alive = new HashSet<string>(qualified);
            RoundIndex = Mathf.Min(RoundIndex + 1, RoundCount - 1);
        }
    }
}
