using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Marks an obstacle that knocks racers down on contact. Put it on the moving root
    /// (together with a KinematicMover); all child colliders count as part of the hazard.
    /// </summary>
    public class Hazard : MonoBehaviour
    {
        [Tooltip("Horizontal knockback speed (m/s).")]
        public float knockbackForce = 8f;
        [Tooltip("Upward knockback speed (m/s).")]
        public float upwardForce = 4f;
        [Tooltip("Minimum speed of the obstacle towards the racer needed to knock him down. 0 = any contact.")]
        public float minImpactSpeed = 0.5f;

        KinematicMover mover;

        void Awake()
        {
            mover = GetComponentInParent<KinematicMover>();
        }

        public Vector3 GetPointVelocity(Vector3 worldPoint)
        {
            return mover != null ? mover.GetPointVelocity(worldPoint) : Vector3.zero;
        }
    }
}
