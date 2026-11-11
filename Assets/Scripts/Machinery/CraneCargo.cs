using UnityEngine;

// ПЗ 12–16: груз для башенного крана (бетонный блок, поддон). Крюк цепляет ближайший такой объект:
// на время переноса груз становится кинематическим и дочерним к крюку, при отцепке снова падает по физике.
[RequireComponent(typeof(Rigidbody))]
public class CraneCargo : MonoBehaviour
{
    public string cargoName = "груз";

    private Rigidbody body;
    private bool attached;

    public bool IsAttached { get { return attached; } }

    // Нижняя точка груза в мировых координатах (чтобы кран не опускал его под землю).
    public float BottomY
    {
        get
        {
            Collider col = GetComponentInChildren<Collider>();
            return col != null ? col.bounds.min.y : transform.position.y;
        }
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    public void AttachTo(Transform hook)
    {
        if (attached) return;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.isKinematic = true;
        transform.SetParent(hook, true);
        attached = true;
    }

    public void Detach(Vector3 velocity)
    {
        if (!attached) return;
        transform.SetParent(null, true);
        body.isKinematic = false;
        body.velocity = velocity;
        body.WakeUp();
        attached = false;
    }
}
