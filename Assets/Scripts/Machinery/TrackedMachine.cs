using UnityEngine;

// ПЗ 12–16: гусеничная техника (бульдозер, экскаватор). Гусеницы имитируются:
// корпус — кинематический Rigidbody, который двигается через MovePosition/MoveRotation.
// Так машина не опрокидывается и не дрожит, но при этом честно толкает физические тела.
[RequireComponent(typeof(Rigidbody))]
public abstract class TrackedMachine : MachineBase
{
    [Header("Гусеничный ход")]
    public float maxSpeed = 3f;            // м/с
    public float acceleration = 4f;
    public float turnSpeed = 45f;          // градусов в секунду
    public float turnAcceleration = 150f;
    public Vector2 areaCenter = Vector2.zero;            // центр площадки (мировые x, z)
    public Vector2 areaHalfSize = new Vector2(45f, 45f);  // машина не выезжает за пределы площадки

    protected Rigidbody body;
    protected float currentSpeed;
    protected float currentTurn;

    public float CurrentSpeed { get { return currentSpeed; } }

    protected virtual void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    // Вызывается из FixedUpdate наследника. forwardInput и turnInput в диапазоне -1..1.
    protected void DriveTracks(float forwardInput, float turnInput)
    {
        float dt = Time.fixedDeltaTime;
        currentSpeed = Mathf.MoveTowards(currentSpeed, forwardInput * maxSpeed, acceleration * dt);
        currentTurn = Mathf.MoveTowards(currentTurn, turnInput * turnSpeed, turnAcceleration * dt);

        if (Mathf.Abs(currentSpeed) < 0.0001f && Mathf.Abs(currentTurn) < 0.0001f) return;

        Quaternion rotation = body.rotation * Quaternion.Euler(0f, currentTurn * dt, 0f);
        Vector3 position = body.position + rotation * Vector3.forward * (currentSpeed * dt);
        position.x = Mathf.Clamp(position.x, areaCenter.x - areaHalfSize.x, areaCenter.x + areaHalfSize.x);
        position.z = Mathf.Clamp(position.z, areaCenter.y - areaHalfSize.y, areaCenter.y + areaHalfSize.y);

        body.MoveRotation(rotation);
        body.MovePosition(position);
    }
}
