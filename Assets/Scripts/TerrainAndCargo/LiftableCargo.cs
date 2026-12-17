using UnityEngine;

// Груз для башенного крана (плиты, балки, блоки). Пока висит на крюке — кинематический и дочерний к нему,
// после отпускания падает по физике.
[RequireComponent(typeof(Rigidbody))]
public class LiftableCargo : MonoBehaviour
{
    public string cargoName = "груз";

    private Rigidbody body;
    private bool hooked;

    public bool IsHooked { get { return hooked; } }

    public Bounds WorldBounds
    {
        get
        {
            Collider c = GetComponentInChildren<Collider>();
            return c != null ? c.bounds : new Bounds(transform.position, Vector3.zero);
        }
    }

    public float BottomY { get { return WorldBounds.min.y; } }

    private void Awake() { body = GetComponent<Rigidbody>(); }

    public void AttachToHook(Transform hook, Vector3 snapOffset)
    {
        if (hooked) return;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        transform.position += snapOffset;
        transform.SetParent(hook, true);
        hooked = true;
    }

    public void ReleaseFromHook(Vector3 velocity)
    {
        if (!hooked) return;
        transform.SetParent(null, true);
        body.isKinematic = false;
        body.velocity = velocity;
        body.WakeUp();
        hooked = false;
    }
}
