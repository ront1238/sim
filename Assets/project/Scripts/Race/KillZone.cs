using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Trigger volume (water): a racer that falls in is ELIMINATED (no respawn).</summary>
    [RequireComponent(typeof(Collider))]
    public class KillZone : MonoBehaviour
    {
        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            Racer racer = other.GetComponentInParent<Racer>();
            if (racer != null) racer.Eliminate();
        }
    }
}
