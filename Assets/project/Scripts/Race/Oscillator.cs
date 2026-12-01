using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Moves back and forth along an offset (moving platforms, pushers, decorative bobbing).
    /// Symmetric: base - offset .. base + offset. Not symmetric: base .. base + offset.
    /// Sharpness &gt; 1 makes the motion hold longer at the ends (piston-like).
    /// </summary>
    public class Oscillator : KinematicMover
    {
        public Vector3 offset = new Vector3(0f, 1f, 0f);
        [Min(0.1f)] public float period = 3f;
        public bool symmetric = true;
        [Min(1f)] public float sharpness = 1f;

        protected override void Evaluate(float time, out Vector3 position, out Quaternion rotation)
        {
            float s = Mathf.Sin(time * Mathf.PI * 2f / period);
            float shaped = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 1f / sharpness);
            float k = symmetric ? shaped : (shaped + 1f) * 0.5f;
            position = BasePosition + offset * k;
            rotation = BaseRotation;
        }
    }
}
