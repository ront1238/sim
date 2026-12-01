using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Trigger volume (lava, water) that sends a racer back to his last checkpoint.</summary>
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
            if (racer != null) racer.Respawn();
        }
    }
}
