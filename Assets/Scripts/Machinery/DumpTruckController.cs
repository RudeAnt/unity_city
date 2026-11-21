using UnityEngine;

// ПЗ 12–16: самосвал — единственная машина на настоящей физике колёс (WheelCollider).
// W/S — газ/задний ход, A/D — руль, Space — тормоз, R/F — поднять/опустить кузов.
// Задние колёса ведущие, передние поворотные. Пока самосвал едет, груз в кузове фиксируется
// (CargoHolder), при подъёме кузова — освобождается и высыпается через открытый задний борт.
// Грунт от экскаватора (доп. задание, Terrain): объём soilVolume, виден горкой в кузове;
// при поднятом кузове высыпается на землю за самосвалом (DeformableTerrain.Deposit).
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

    [Header("Грунт в кузове (доп. задание, Terrain)")]
    [SerializeField] private float soilCapacity = 6f;            // вместимость кузова по грунту, м³
    [SerializeField] private Vector3 bedInnerMin = new Vector3(-1.08f, 0.06f, 0.12f);  // внутренность кузова в координатах BedPivot
    [SerializeField] private Vector3 bedInnerMax = new Vector3(1.08f, 0.95f, 4.08f);   // y max — верх бортов
    [SerializeField] private float soilMaxHeight = 0.95f;        // горка при полном кузове: борт 0.89 м + ~0.06 м
    [SerializeField] private float soilMinHeight = 0.08f;
    [SerializeField] private float unloadRate = 2.5f;            // м³/с при полностью поднятом кузове
    [SerializeField] private float unloadBehind = 1.6f;          // куча — на столько метров за задним бортом
    [SerializeField] private float unloadRadius = 1.6f;
    [SerializeField] private float volumePerUnit = 0.02f;        // м³ на единицу груза в счётчике
    [SerializeField] private Color soilColor = new Color(0.36f, 0.26f, 0.18f);

    private static readonly System.Collections.Generic.List<DumpTruckController> all = new System.Collections.Generic.List<DumpTruckController>();

    private Rigidbody body;
    private float soilVolume;
    private float shownFill;
    private Transform soilMound;
    private Renderer soilMoundRenderer;
    private Mesh soilMesh;
    private Material soilMaterial;
    private float steerAngle;
    private float bedAngle;
    private bool holdingCargo;
    private bool tailgateClosed = true;
    private float countTimer;
    private int cachedLoad;

    public override string MachineType { get { return "truck"; } }
    public override float ToolValue { get { return bedAngle; } }
    public override string ToolLabel { get { return "кузов, °"; } }
    public override int LoadCount { get { return cachedLoad + Mathf.RoundToInt(soilVolume / volumePerUnit); } }
    public float SoilVolume { get { return soilVolume; } }
    public override string StatusText
    {
        get { return "грунт в кузове: " + soilVolume.ToString("0.0") + " / " + soilCapacity.ToString("0") + " м³"; }
    }

    private void OnEnable() { all.Add(this); }
    private void OnDisable() { all.Remove(this); }

    // Самосвал, над кузовом которого (в пределах бортов по X/Z, выше дна) находится точка, или null.
    public static DumpTruckController FindBedBelow(Vector3 world)
    {
        for (int i = 0; i < all.Count; i++)
        {
            DumpTruckController truck = all[i];
            if (truck.bedPivot == null) continue;
            Vector3 local = truck.bedPivot.InverseTransformPoint(world);
            if (local.x >= truck.bedInnerMin.x && local.x <= truck.bedInnerMax.x &&
                local.z >= truck.bedInnerMin.z && local.z <= truck.bedInnerMax.z &&
                local.y >= truck.bedInnerMin.y && local.y <= truck.bedInnerMax.y + 4f)
                return truck;
        }
        return null;
    }

    // Принимает грунт в кузов; возвращает, сколько поместилось.
    public float AddSoil(float volume)
    {
        float accepted = Mathf.Clamp(soilCapacity - soilVolume, 0f, volume);
        soilVolume += accepted;
        return accepted;
    }

    // Точка на земле сбоку от кузова (со стороны точки from), чтобы пятно радиуса radius не попало под кузов.
    public Vector3 PointBesideBed(Vector3 from, float radius)
    {
        Vector3 center = bedPivot.TransformPoint((bedInnerMin + bedInnerMax) * 0.5f);
        Vector3 side = Vector3.ProjectOnPlane(bedPivot.right, Vector3.up).normalized;
        float sign = Vector3.Dot(from - center, side) >= 0f ? 1f : -1f;
        float halfWidth = (bedInnerMax.x - bedInnerMin.x) * 0.5f + 0.3f;   // + борт и колёса
        Vector3 p = center + side * sign * (halfWidth + radius + 0.3f);
        p.y = 0f;
        return p;
    }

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
        CreateSoilMound();
    }

    private void OnDestroy()
    {
        if (soilMesh != null) Destroy(soilMesh);
        if (soilMaterial != null) Destroy(soilMaterial);
    }

    // Горка грунта в кузове: тот же меш, что в ковше экскаватора, без коллайдера; основание — на дне кузова.
    private void CreateSoilMound()
    {
        if (bedPivot == null) return;
        GameObject mound = new GameObject("SoilInBed");
        mound.transform.SetParent(bedPivot, false);
        Vector3 c = (bedInnerMin + bedInnerMax) * 0.5f;
        mound.transform.localPosition = new Vector3(c.x, bedInnerMin.y, c.z);
        soilMesh = ExcavatorController.BuildSoilMesh();
        mound.AddComponent<MeshFilter>().sharedMesh = soilMesh;
        MeshRenderer meshRenderer = mound.AddComponent<MeshRenderer>();
        Shader shader = Shader.Find("Standard");
        if (shader != null)
        {
            soilMaterial = new Material(shader);
            soilMaterial.color = soilColor;
            soilMaterial.SetFloat("_Glossiness", 0.15f);
            meshRenderer.sharedMaterial = soilMaterial;
        }
        meshRenderer.enabled = false;
        soilMound = mound.transform;
        soilMoundRenderer = meshRenderer;
    }

    // Поднятый кузов: грунт высыпается за задним бортом, тем быстрее, чем круче кузов.
    private void UnloadSoil(float dt)
    {
        if (soilVolume <= 0f || bedPivot == null || bedAngle < tailgateOpenAngle) return;
        DeformableTerrain terrain = DeformableTerrain.Instance;
        if (terrain == null) return;   // вне Terrain грунт остаётся в кузове, а не исчезает
        float tilt = Mathf.InverseLerp(tailgateOpenAngle, bedMaxAngle, bedAngle);
        float portion = Mathf.Min(soilVolume, unloadRate * Mathf.Max(0.15f, tilt) * dt);
        Vector3 back = -Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 point = bedPivot.position + back * unloadBehind;
        soilVolume -= terrain.Deposit(point, unloadRadius, portion);
        if (soilVolume < 0.001f) soilVolume = 0f;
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
        UnloadSoil(dt);
    }

    private void Drive(float dt)
    {
        if (frontLeft == null || frontRight == null || rearLeft == null || rearRight == null) return;

        float throttle = KeyAxis(KeyCode.W, KeyCode.S);
        float steerInput = KeyAxis(KeyCode.D, KeyCode.A);
        bool handbrake = !isControlled || KeyHeld(KeyCode.Space);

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
        if (soilMound != null)
        {
            float fill = soilCapacity > 0f ? Mathf.Clamp01(soilVolume / soilCapacity) : 0f;
            shownFill = Mathf.MoveTowards(shownFill, fill, Time.deltaTime * 1.5f);
            bool visible = shownFill > 0.005f;
            if (soilMoundRenderer.enabled != visible) soilMoundRenderer.enabled = visible;
            if (visible)
            {
                Vector3 inner = bedInnerMax - bedInnerMin;
                soilMound.localScale = new Vector3(inner.x, Mathf.Lerp(soilMinHeight, soilMaxHeight, shownFill), inner.z);
            }
        }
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
