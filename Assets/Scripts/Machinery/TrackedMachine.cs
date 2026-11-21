using UnityEngine;

// ПЗ 12–16: гусеничная техника (бульдозер, экскаватор). Гусеницы имитируются:
// корпус — кинематический Rigidbody, который двигается через MovePosition/MoveRotation.
// Так машина не опрокидывается и не дрожит, но при этом честно толкает физические тела.
// Рельеф (доп. задание): высота корпуса берётся из DeformableTerrain.SampleGround в четырёх точках
// под гусеницами (перед, зад, лево, право), корпус наклоняется по этой плоскости. Высота и наклон
// плавно догоняют цель, наклон ограничен — машина едет по холмам и ямам без рывков.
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

    [Header("Езда по рельефу")]
    [SerializeField] private bool followGround = true;
    [SerializeField] private float trackHalfLength = 1.8f;   // точки опроса высоты: ±вдоль корпуса, м
    [SerializeField] private float trackHalfWidth = 1.25f;   // ±поперёк, м
    [SerializeField] private float groundSharpness = 8f;     // как быстро корпус догоняет высоту и наклон, 1/с
    [SerializeField] private float maxTiltDegrees = 25f;     // круче не наклоняемся

    protected Rigidbody body;
    protected float currentSpeed;
    protected float currentTurn;
    private float yaw;           // курс, градусы (наклон хранится отдельно, чтобы не копился)
    private float baseY;         // высота земли вне Terrain (как поставил сборщик сцены)
    private Vector3 groundUp = Vector3.up;

    public float CurrentSpeed { get { return currentSpeed; } }

    protected virtual void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        yaw = transform.eulerAngles.y;
        baseY = transform.position.y;
    }

    // Вызывается из FixedUpdate наследника. forwardInput и turnInput в диапазоне -1..1.
    protected void DriveTracks(float forwardInput, float turnInput)
    {
        float dt = Time.fixedDeltaTime;
        currentSpeed = Mathf.MoveTowards(currentSpeed, forwardInput * maxSpeed, acceleration * dt);
        currentTurn = Mathf.MoveTowards(currentTurn, turnInput * turnSpeed, turnAcceleration * dt);

        bool moving = Mathf.Abs(currentSpeed) >= 0.0001f || Mathf.Abs(currentTurn) >= 0.0001f;

        Vector3 position = body.position;
        if (moving)
        {
            yaw += currentTurn * dt;
            Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            position += heading * (currentSpeed * dt);
            position.x = Mathf.Clamp(position.x, areaCenter.x - areaHalfSize.x, areaCenter.x + areaHalfSize.x);
            position.z = Mathf.Clamp(position.z, areaCenter.y - areaHalfSize.y, areaCenter.y + areaHalfSize.y);
        }

        Quaternion yawRotation = Quaternion.Euler(0f, yaw, 0f);
        bool groundChanged = false;
        if (followGround) groundChanged = FollowGround(ref position, yawRotation, dt);
        if (!moving && !groundChanged) return;   // лишние MoveRotation/MovePosition заставляют физику пересчитывать коллайдеры

        body.MoveRotation(Quaternion.FromToRotation(Vector3.up, groundUp) * yawRotation);
        body.MovePosition(position);
    }

    // Высота и нормаль по четырём точкам под гусеницами. Возвращает true, если корпус заметно сдвинулся.
    private bool FollowGround(ref Vector3 position, Quaternion yawRotation, float dt)
    {
        Vector3 forward = yawRotation * Vector3.forward;
        Vector3 right = yawRotation * Vector3.right;
        Vector3 flat = new Vector3(position.x, 0f, position.z);
        float front = DeformableTerrain.SampleGround(flat + forward * trackHalfLength, baseY);
        float back = DeformableTerrain.SampleGround(flat - forward * trackHalfLength, baseY);
        float left = DeformableTerrain.SampleGround(flat - right * trackHalfWidth, baseY);
        float rightH = DeformableTerrain.SampleGround(flat + right * trackHalfWidth, baseY);

        // Плоскость через средние высоты: вдоль корпуса и поперёк.
        Vector3 along = forward * (2f * trackHalfLength) + Vector3.up * (front - back);
        Vector3 across = right * (2f * trackHalfWidth) + Vector3.up * (rightH - left);
        Vector3 targetUp = Vector3.Cross(along, across).normalized;
        if (targetUp.y < 0f) targetUp = -targetUp;
        float tilt = Vector3.Angle(Vector3.up, targetUp);
        if (tilt > maxTiltDegrees) targetUp = Vector3.Slerp(Vector3.up, targetUp, maxTiltDegrees / tilt);
        float targetY = (front + back + left + rightH) * 0.25f;

        float k = 1f - Mathf.Exp(-groundSharpness * dt);
        float newY = Mathf.Lerp(position.y, targetY, k);
        Vector3 newUp = Vector3.Slerp(groundUp, targetUp, k).normalized;
        bool changed = Mathf.Abs(newY - position.y) > 0.0005f || Vector3.Angle(newUp, groundUp) > 0.02f;
        position.y = newY;
        groundUp = newUp;
        return changed;
    }
}
