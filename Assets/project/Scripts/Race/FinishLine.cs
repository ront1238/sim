using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Finish trigger. RaceManager also has a position-based fallback, so a finish is never missed.</summary>
    [RequireComponent(typeof(Collider))]
    public class FinishLine : MonoBehaviour
    {
        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            Racer racer = other.GetComponentInParent<Racer>();
            if (racer != null && RaceManager.Instance != null) RaceManager.Instance.NotifyFinish(racer);
        }
    }
}
