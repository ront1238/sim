using System;

namespace ObstacleRace
{
    /// <summary>
    /// Pure race / tournament flow rules. Kept free of UnityEngine so Tools/ObstacleRace.Checks can link and test them.
    /// </summary>
    public static class RaceFlowRules
    {
        /// <summary>A following round is played only in tournament mode, before the final, and with at least two qualified racers.</summary>
        public static bool HasNextRound(bool tournamentMode, bool isFinalRound, int qualifiedCount)
        {
            return tournamentMode && !isFinalRound && qualifiedCount >= 2;
        }

        /// <summary>The episode champion is declared only after the final round has actually been decided.</summary>
        public static bool HasChampion(bool showResults, bool isFinalRound, bool hasNextRound, int finishCount)
        {
            return showResults && isFinalRound && !hasNextRound && finishCount > 0;
        }

        /// <summary>Guards the results-screen "continue" against a second call while the next scene is loading.</summary>
        public static bool CanContinue(bool showResults, bool loading)
        {
            return showResults && !loading;
        }

        /// <summary>Guards restart against a second call while the scene is loading.</summary>
        public static bool CanRestart(bool loading)
        {
            return !loading;
        }

        /// <summary>
        /// Number of finishers that qualify in the current round.
        /// The final always qualifies the winner. Earlier rounds keep the configured target,
        /// never eliminate the last racer and, with at least two racers, always let at least two through
        /// (otherwise a two-racer semi-final could never produce a final).
        /// </summary>
        public static int QualifyTarget(bool isFinalRound, int configuredTarget, int racerCount)
        {
            if (isFinalRound) return 1;
            if (racerCount <= 0) return 1;
            int maximum = racerCount > 2 ? racerCount - 1 : racerCount;
            int minimum = Math.Min(2, maximum);
            return Math.Min(Math.Max(configuredTarget, minimum), maximum);
        }
    }
}
