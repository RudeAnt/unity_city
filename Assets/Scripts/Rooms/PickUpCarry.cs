using UnityEngine;

// ПЗ 8–9: перенос мелких предметов. Взять — E (через PlayerInteractor), положить — E, бросить — ЛКМ.
// Предмет остаётся физическим телом: каждый шаг физики ему задаётся скорость в сторону точки перед камерой.
// Так он не дрожит и не проходит сквозь стены (в отличие от прямой установки позиции).
public class PickUpCarry : MonoBehaviour
{
    public Transform holdPoint;                 // точка перед камерой, где висит предмет
    public CharacterController playerController; // чтобы предмет не толкал самого игрока

    [Header("Удержание")]
    public float followStrength = 18f;   // чем больше, тем жёстче предмет следует за точкой
    public float maxFollowSpeed = 14f;
    public float maxHoldError = 2.2f;    // если предмет застрял дальше этого — отпускаем
    public float maxCarryMass = 12f;

    [Header("Бросок")]
    public float throwSpeed = 8f;

    private Rigidbody held;
    private Collider[] heldColliders;
    private bool savedUseGravity;
    private float savedAngularDrag;
    private RigidbodyInterpolation savedInterpolation;

    public bool IsHolding { get { return held != null; } }
    public Rigidbody Held { get { return held; } }

    public bool CanCarry(Rigidbody body)
    {
        return body != null && !body.isKinematic && body.mass <= maxCarryMass;
    }

    public void PickUp(Rigidbody body)
    {
        if (IsHolding || !CanCarry(body) || holdPoint == null) return;

        held = body;
        savedUseGravity = held.useGravity;
        savedAngularDrag = held.angularDrag;
        savedInterpolation = held.interpolation;

        held.useGravity = false;
        held.angularDrag = 8f;
        held.interpolation = RigidbodyInterpolation.Interpolate;

        heldColliders = held.GetComponentsInChildren<Collider>();
        SetIgnorePlayer(true);
    }

    public void Drop()
    {
        if (!IsHolding) return;
        held.useGravity = savedUseGravity;
        held.angularDrag = savedAngularDrag;
        held.interpolation = savedInterpolation;
        SetIgnorePlayer(false);
        held = null;
        heldColliders = null;
    }

    public void Throw()
    {
        if (!IsHolding) return;
        Rigidbody body = held;
        Vector3 direction = holdPoint.forward;
        Drop();
        body.velocity = direction * throwSpeed;
    }

    private void Update()
    {
        if (IsHolding && Input.GetMouseButtonDown(0) && Cursor.lockState == CursorLockMode.Locked)
        {
            Throw();
        }
    }

    private void FixedUpdate()
    {
        // Предмет мог быть удалён или выключен, пока мы его держали.
        if (heldColliders != null && (held == null || !held.gameObject.activeInHierarchy))
        {
            held = null;
            heldColliders = null;
            return;
        }
        if (held == null) return;

        Vector3 toTarget = holdPoint.position - held.worldCenterOfMass;
        if (toTarget.magnitude > maxHoldError)
        {
            Drop();
            return;
        }

        Vector3 velocity = toTarget * followStrength;
        held.velocity = Vector3.ClampMagnitude(velocity, maxFollowSpeed);
    }

    private void SetIgnorePlayer(bool ignore)
    {
        if (playerController == null || heldColliders == null) return;
        for (int i = 0; i < heldColliders.Length; i++)
        {
            if (heldColliders[i] != null) Physics.IgnoreCollision(heldColliders[i], playerController, ignore);
        }
    }

    private void OnDisable()
    {
        Drop();
    }
}
