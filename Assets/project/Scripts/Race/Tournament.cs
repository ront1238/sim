using System;
using System.Collections.Generic;

namespace ObstacleRace
{
    /// <summary>
    /// Episode of several rounds on the same course (static, survives scene reloads):
    /// QUALIFIER (top 5 go through) -> SEMI-FINAL (top 3) -> GRAND FINAL (winner takes the crown).
    /// Racers that fall into the water or do not qualify are out of the episode.
    /// Pure state machine: no UnityEngine dependency (reset from <see cref="TournamentReset"/> when play starts).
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
        public static string RoundName => RoundNames[Math.Min(Math.Max(RoundIndex, 0), RoundNames.Length - 1)];

        /// <summary>Elapsed real time since the episode started; caller passes Time.realtimeSinceStartup.</summary>
        public static float EpisodeTime(float realtimeSinceStartup)
        {
            return EpisodeStartRealtime < 0f ? 0f : realtimeSinceStartup - EpisodeStartRealtime;
        }

        public static void Reset()
        {
            RoundIndex = 0;
            Alive = null;
            EpisodeStartRealtime = -1f;
        }

        /// <summary>Starts the episode clock once; caller passes Time.realtimeSinceStartup.</summary>
        public static void MarkEpisodeStart(float realtimeSinceStartup)
        {
            if (EpisodeStartRealtime < 0f) EpisodeStartRealtime = realtimeSinceStartup;
        }

        public static bool IsAlive(string displayName) => Alive == null || Alive.Contains(displayName);

        /// <summary>How many finishers qualify in the current round (see <see cref="RaceFlowRules.QualifyTarget"/>).</summary>
        public static int QualifyTarget(int racerCount)
        {
            int index = Math.Min(Math.Max(RoundIndex, 0), QualifyPerRound.Length - 1);
            return RaceFlowRules.QualifyTarget(IsFinal, QualifyPerRound[index], racerCount);
        }

        public static void Advance(IEnumerable<string> qualified)
        {
            Alive = new HashSet<string>(qualified, StringComparer.OrdinalIgnoreCase);
            RoundIndex = Math.Min(RoundIndex + 1, RoundCount - 1);
        }
    }
}
