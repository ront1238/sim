using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Trigger volume (water): a racer that falls in is ELIMINATED (no respawn).</summary>
    [RequireComponent(typeof(Collider))]
    public class KillZone : MonoBehaviour
    {
        [Tooltip("World-space height of the water mesh, not the trigger roof.")]
        public float surfaceY = -3.2f;
        public Material splashMaterial;

        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            Racer racer = other.GetComponentInParent<Racer>();
            if (racer != null) racer.EnterWater(surfaceY, splashMaterial);
        }
    }
}
