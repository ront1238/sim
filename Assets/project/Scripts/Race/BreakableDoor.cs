using System.Collections;
using UnityEngine;

namespace ObstacleRace
{
    /// <summary>
    /// Door of a door wall. A breakable door slams down when a racer runs into it and opens the way;
    /// a locked door bounces the racer back (Hazard with no minimum impact) and is then marked as
    /// a Blocker, so the following racers avoid it. Which doors break is chosen by <see cref="DoorWall"/>.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class BreakableDoor : MonoBehaviour
    {
        public bool breakable;
        public Color revealedColor = new Color(0.9f, 0.2f, 0.2f);
        public float knockback = 4.5f;
        public float upward = 2.5f;
        bool broken;
        bool revealed;

        void Start()
        {
            if (!breakable && GetComponent<Hazard>() == null)
            {
                Hazard h = gameObject.AddComponent<Hazard>();
                h.knockbackForce = knockback;
                h.upwardForce = upward;
                h.minImpactSpeed = 0f;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            Racer racer = collision.rigidbody != null ? collision.rigidbody.GetComponent<Racer>() : null;
            if (racer == null) return;
            if (breakable)
            {
                if (!broken) StartCoroutine(Fall());
            }
            else if (!revealed)
            {
                revealed = true;
                gameObject.AddComponent<Blocker>();
                Renderer r = GetComponent<Renderer>();
                if (r != null) r.material.color = revealedColor;
            }
        }

        IEnumerator Fall()
        {
            broken = true;
            GetComponent<Collider>().enabled = false;
            Vector3 size = transform.lossyScale;
            Vector3 pivot = transform.position + new Vector3(0f, -size.y * 0.5f, size.z * 0.5f);
            float angle = 0f;
            while (angle < 88f)
            {
                float step = Mathf.Min(88f - angle, (120f + angle * 8f) * Time.deltaTime);
                transform.RotateAround(pivot, Vector3.right, step);
                angle += step;
                yield return null;
            }
        }
    }
}
