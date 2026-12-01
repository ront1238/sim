using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Swinging pendulum. The transform origin is the pivot point.</summary>
    public class Pendulum : KinematicMover
    {
        public Vector3 axis = Vector3.forward;
        [Range(0f, 89f)] public float amplitude = 55f;
        [Min(0.1f)] public float period = 3f;

        protected override void Evaluate(float time, out Vector3 position, out Quaternion rotation)
        {
            position = BasePosition;
            float angle = amplitude * Mathf.Sin(time * Mathf.PI * 2f / period);
            rotation = BaseRotation * Quaternion.AngleAxis(angle, axis.normalized);
        }
    }
}
