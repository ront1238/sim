using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Continuous rotation (rotating hammers, sweepers).</summary>
    public class Rotator : KinematicMover
    {
        public Vector3 axis = Vector3.up;
        public float degreesPerSecond = 90f;

        protected override void Evaluate(float time, out Vector3 position, out Quaternion rotation)
        {
            position = BasePosition;
            float angle = Mathf.Repeat(degreesPerSecond * time, 360f);
            rotation = BaseRotation * Quaternion.AngleAxis(angle, axis.normalized);
        }
    }
}
