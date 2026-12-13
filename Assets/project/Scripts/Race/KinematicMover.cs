using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Base class for scripted moving obstacles and platforms. Moves a kinematic Rigidbody in FixedUpdate
    /// (so physics contacts are correct) and can report the velocity of any point on the object
    /// (used for knockback direction and for carrying racers on moving platforms).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(Rigidbody))]
    public abstract class KinematicMover : MonoBehaviour
    {
        [Tooltip("Time offset in seconds. Use it to desynchronise identical obstacles.")]
        public float phase;
        [Tooltip("Playback speed multiplier.")]
        public float speed = 1f;

        Rigidbody body;
        Vector3 basePosition;
        Quaternion baseRotation;
        Matrix4x4 previousPose;
        Matrix4x4 currentPose;
        Vector3 stepStart;
        float stepStartTime;
        internal Vector3 StepVelocity { get; private set; }

        // Current collider queries use the start pose until the next physics simulation.
        // Future poses use the same clock and phase as MovePosition (not render time).
        internal Vector3 PositionAtStepStart(float secondsAhead)
        {
            if (secondsAhead <= 0f) return stepStart;
            Evaluate(stepStartTime + secondsAhead * speed, out Vector3 pos, out _);
            return pos;
        }

        protected Vector3 BasePosition => basePosition;
        protected Quaternion BaseRotation => baseRotation;

        protected virtual void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            basePosition = transform.position;
            baseRotation = transform.rotation;

            Evaluate(CurrentTime(), out Vector3 pos, out Quaternion rot);
            body.position = pos;
            body.rotation = rot;
            stepStart = pos;
            stepStartTime = CurrentTime();
            currentPose = Matrix4x4.TRS(pos, rot, transform.lossyScale);
            previousPose = currentPose;
        }

        float CurrentTime() => Time.fixedTime * speed + phase;

        protected abstract void Evaluate(float time, out Vector3 position, out Quaternion rotation);

        void FixedUpdate()
        {
            Evaluate(CurrentTime(), out Vector3 pos, out Quaternion rot);
            stepStart = body.position;
            stepStartTime = CurrentTime() - Time.fixedDeltaTime * speed;
            StepVelocity = (pos - stepStart) / Time.fixedDeltaTime;
            body.MovePosition(pos);
            body.MoveRotation(rot);
            previousPose = currentPose;
            currentPose = Matrix4x4.TRS(pos, rot, transform.lossyScale);
        }

        /// <summary>World-space velocity of a point rigidly attached to this object.</summary>
        public Vector3 GetPointVelocity(Vector3 worldPoint)
        {
            Vector3 local = currentPose.inverse.MultiplyPoint3x4(worldPoint);
            Vector3 before = previousPose.MultiplyPoint3x4(local);
            return (worldPoint - before) / Mathf.Max(Time.fixedDeltaTime, 0.0001f);
        }
    }
}
