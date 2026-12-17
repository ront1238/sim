using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Clears the static tournament between play sessions (also when domain reload is disabled).</summary>
    static class TournamentReset
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLoad() => Tournament.Reset();
    }
}
