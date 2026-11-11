using UnityEngine;

// ПЗ 12–16: самосвал — единственная машина на настоящей физике колёс (WheelCollider).
// W/S — газ/задний ход, A/D — руль, Space — тормоз, R/F — поднять/опустить кузов.
// Задние колёса ведущие, передние поворотные. Пока самосвал едет, груз в кузове фиксируется
// (CargoHolder), при подъёме кузова — освобождается и высыпается через открытый задний борт.
[RequireComponent(typeof(Rigidbody))]
public class DumpTruckController : MachineBase
{
    [Header("Колёса")]
    public WheelCollider frontLeft;
    public WheelCollider frontRight;
    public WheelCollider rearLeft;
    public WheelCollider rearRight;
    public Transform frontLeftVisual;
    public Transform frontRightVisual;
    public Transform rearLeftVisual;
    public Transform rearRightVisual;

    [Header("Двигатель и тормоза")]
    public float motorTorque = 2200f;
    public float brakeTorque = 6000f;
    public float idleBrakeTorque = 1500f;
    public float maxSpeedKmh = 22f;
    public float maxSteerAngle = 28f;
    public float steerSpeed = 60f;
    public Vector3 centerOfMass = new Vector3(0f, 0.7f, 0f);

    [Header("Кузов")]
    public Transform bedPivot;
    public float bedMaxAngle = 52f;
    public float bedSpeed = 18f;
    public GameObject tailgate;
    public float tailgateOpenAngle = 6f;

    [Header("Груз")]
    public CargoHolder bedCargo;
    public float holdAboveSpeed = 0.6f;
    public float releaseBelowSpeed = 0.25f;
    public float countInterval = 0.5f;

    private Rigidbody body;
    private float steerAngle;
    private float bedAngle;
    private bool holdingCargo;
    private bool tailgateClosed = true;
    private float countTimer;
    private int cachedLoad;

    public override string MachineType { get { return "truck"; } }
    public override float ToolValue { get { return bedAngle; } }
    public override string ToolLabel { get { return "кузов, °"; } }
    public override int LoadCount { get { return cachedLoad; } }

    public override string ControlsHelp
    {
        get
        {
            return "W/S — газ/задний ход\n" +
                   "A/D — руль\n" +
                   "Space — тормоз\n" +
                   "R/F — кузов поднять/опустить";
        }
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.centerOfMass = centerOfMass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    private void Start()
    {
        // Больше подшагов подвески — меньше дрожания на малой скорости.
        if (frontLeft != null) frontLeft.ConfigureVehicleSubsteps(5f, 12, 15);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        Drive(dt);
        UpdateBed(dt);
        UpdateCargo(dt);
    }

    private void Drive(float dt)
    {
        if (frontLeft == null || frontRight == null || rearLeft == null || rearRight == null) return;

        float throttle = KeyAxis(KeyCode.W, KeyCode.S);
        float steerInput = KeyAxis(KeyCode.D, KeyCode.A);
        bool handbrake = !isControlled || Input.GetKey(KeyCode.Space);

        float forwardSpeed = Vector3.Dot(body.velocity, transform.forward);
        float speedKmh = Mathf.Abs(forwardSpeed) * 3.6f;

        float motor = 0f;
        float brake = 0f;
        if (handbrake) brake = brakeTorque;
        else if (Mathf.Abs(throttle) < 0.01f) brake = idleBrakeTorque;          // отпустили газ — плавно встаём
        else if (throttle * forwardSpeed < -0.5f) brake = brakeTorque;           // жмём против хода — сначала тормозим
        else if (speedKmh < maxSpeedKmh) motor = throttle * motorTorque;

        rearLeft.motorTorque = motor;
        rearRight.motorTorque = motor;
        frontLeft.brakeTorque = brake;
        frontRight.brakeTorque = brake;
        rearLeft.brakeTorque = brake;
        rearRight.brakeTorque = brake;

        steerAngle = Mathf.MoveTowards(steerAngle, steerInput * maxSteerAngle, steerSpeed * dt);
        frontLeft.steerAngle = steerAngle;
        frontRight.steerAngle = steerAngle;
    }

    private void UpdateBed(float dt)
    {
        if (bedPivot == null) return;
        float bedInput = KeyAxis(KeyCode.R, KeyCode.F);
        if (bedInput != 0f)
        {
            bedAngle = Mathf.Clamp(bedAngle + bedInput * bedSpeed * dt, 0f, bedMaxAngle);
            bedPivot.localRotation = Quaternion.Euler(-bedAngle, 0f, 0f);
        }

        bool shouldBeClosed = bedAngle < tailgateOpenAngle;
        if (tailgate != null && shouldBeClosed != tailgateClosed)
        {
            tailgateClosed = shouldBeClosed;
            tailgate.SetActive(shouldBeClosed);
        }
    }

    private void UpdateCargo(float dt)
    {
        if (bedCargo == null) return;

        float speed = body.velocity.magnitude;
        bool tipped = bedAngle >= tailgateOpenAngle;

        if (!holdingCargo && speed > holdAboveSpeed && !tipped)
        {
            bedCargo.CaptureInside();
            holdingCargo = true;
        }
        else if (holdingCargo && (tipped || speed < releaseBelowSpeed))
        {
            bedCargo.ReleaseAll(body.velocity);
            holdingCargo = false;
        }

        countTimer -= dt;
        if (countTimer <= 0f)
        {
            countTimer = countInterval;
            cachedLoad = bedCargo.HeldCount + bedCargo.CountInside();
        }
    }

    private void Update()
    {
        UpdateWheelVisual(frontLeft, frontLeftVisual);
        UpdateWheelVisual(frontRight, frontRightVisual);
        UpdateWheelVisual(rearLeft, rearLeftVisual);
        UpdateWheelVisual(rearRight, rearRightVisual);
    }

    private static void UpdateWheelVisual(WheelCollider wheel, Transform visual)
    {
        if (wheel == null || visual == null) return;
        Vector3 position;
        Quaternion rotation;
        wheel.GetWorldPose(out position, out rotation);
        visual.SetPositionAndRotation(position, rotation);
    }
}
