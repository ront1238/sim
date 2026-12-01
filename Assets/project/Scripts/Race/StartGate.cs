using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Barrier in front of the start grid. Sinks into the floor when the race starts.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class StartGate : MonoBehaviour
    {
        public float dropDistance = 1.6f;
        public float duration = 0.45f;

        Rigidbody body;
        Vector3 closedPosition;
        bool opening;
        float progress;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            closedPosition = transform.position;
        }

        public void Open()
        {
            opening = true;
        }

        void FixedUpdate()
        {
            if (!opening || progress >= 1f) return;
            progress = Mathf.Min(1f, progress + Time.fixedDeltaTime / Mathf.Max(0.01f, duration));
            float eased = progress * progress * (3f - 2f * progress);
            body.MovePosition(closedPosition + Vector3.down * dropDistance * eased);
        }
    }
}
