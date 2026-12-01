
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class AutoRunner : MonoBehaviour
{
    [SerializeField] private float speed = 5f;

    private Rigidbody rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    private void FixedUpdate()
    {
        Vector3 movement = Vector3.forward * speed * Time.fixedDeltaTime;
        rb.MovePosition(rb.position + movement);
    }
}
