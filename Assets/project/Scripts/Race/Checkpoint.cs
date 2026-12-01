using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Respawn point. Racers that fall off the course return to the last checkpoint they touched.</summary>
    [RequireComponent(typeof(Collider))]
    public class Checkpoint : MonoBehaviour
    {
        public int index;

        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            Racer racer = other.GetComponentInParent<Racer>();
            if (racer != null) racer.ReachCheckpoint(this);
        }
    }
}
