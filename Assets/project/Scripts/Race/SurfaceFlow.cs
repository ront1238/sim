using UnityEngine;

namespace ObstacleRace
{
    /// <summary>Conveyor belt: a static surface that carries racers standing on it (Racer reads <see cref="velocity"/>).
    /// The belt texture scrolls so the direction is readable on camera.</summary>
    public class SurfaceFlow : MonoBehaviour
    {
        public Vector3 velocity = new Vector3(0f, 0f, 2f);
        public float textureScale = 1f;
        Material material;
        float offset;

        void Start()
        {
            Renderer r = GetComponent<Renderer>();
            if (r != null) material = r.material;
        }

        void Update()
        {
            if (material == null) return;
            offset += velocity.z * textureScale * Time.deltaTime;
            material.mainTextureOffset = new Vector2(0f, -offset);
        }
    }
}
