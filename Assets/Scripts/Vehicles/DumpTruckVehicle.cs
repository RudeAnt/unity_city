using System.Collections.Generic;
using UnityEngine;

// Самосвал (SM_Veh_Truck_01 + кузов SM_Veh_Truck_01_DumpTray_01) на шести WheelCollider.
// W/S — газ/назад, A/D — руль, Space — тормоз, R/F — поднять/опустить кузов.
// Кузов качается на заднем шарнире, задний борт открывается сам. Грунт от экскаватора копится числом
// (soilVolume) и виден горкой в кузове; при поднятом кузове сыплется на землю за самосвалом (PourSoil).
// Песок, камни и кирпичи в кузове держит BulkCargoZone, пока машина едет, и высыпает при подъёме кузова.
[RequireComponent(typeof(Rigidbody))]
public class DumpTruckVehicle : ConstructionVehicle
{
    [Header("Колёса: передние рулевые, остальные ведущие")]
    public WheelCollider[] wheels;           // fl, fr, ml, mr, rl, rr
    public Transform[] wheelVisuals;         // в том же порядке
    public Transform steeringWheel;

    [Header("Двигатель")]
    public float motorTorque = 2400f;
    public float brakeTorque = 7000f;
    public float idleBrake = 1800f;
    public float maxSpeedKmh = 24f;
    public float maxSteer = 28f;
    public Vector3 centerOfMass = new Vector3(0f, 0.75f, -0.3f);

    [Header("Кузов")]
    public Transform bed;                    // SM_Veh_Truck_01_DumpTray_01 (шарнир сзади)
    public Transform tailgate;               // задний борт, шарнир сверху
    public float bedMaxAngle = 50f;
    public float bedSpeed = 16f;
    public float tailgateOpenAt = 6f;
    public BulkCargoZone bedCargo;
    public Vector3 bedInnerMin = new Vector3(-1.38f, 0.42f, -0.30f);
    public Vector3 bedInnerMax = new Vector3(1.38f, 1.75f, 5.10f);

    [Header("Грунт")]
    [SerializeField] private float soilCapacity = 6f;
    [SerializeField] private float unloadRate = 2.5f;
    [SerializeField] private float unloadBehind = 2.2f;
    [SerializeField] private float unloadRadius = 1.7f;
    [SerializeField] private float volumePerUnit = 0.02f;

    private static readonly List<DumpTruckVehicle> all = new List<DumpTruckVehicle>();

    private Rigidbody body;
    private SoilParticleEmitter particles;
    private float steerAngle, bedAngle, soilVolume, shownFill;
    private bool holdingCargo;
    private float countTimer;
    private int cachedLoad;
    private Transform soilMound;
    private Renderer soilMoundRenderer;
    private Mesh soilMesh;
    private Quaternion tailgateClosed;
    private Quaternion steeringBase;

    public float SoilVolume { get { return soilVolume; } }
    public float BedAngle { get { return bedAngle; } }
    public override string ControlsSummary
    {
        get { return "W/S — газ/назад, A/D — руль, Space — тормоз\nR/F — кузов вверх/вниз"; }
    }
    public override string StatusLine
    {
        get
        {
            return "грунт в кузове: " + soilVolume.ToString("0.0") + " / " + soilCapacity.ToString("0") + " м³\nкузов: " + bedAngle.ToString("0") + "°, груза: " + (cachedLoad + Mathf.RoundToInt(soilVolume / volumePerUnit));
        }
    }

    private void OnEnable() { all.Add(this); }
    private void OnDisable() { all.Remove(this); }

    // Самосвал, кузов которого находится под точкой (для выгрузки ковша), или null.
    public static DumpTruckVehicle FindTrayUnder(Vector3 world)
    {
        for (int i = 0; i < all.Count; i++)
        {
            DumpTruckVehicle t = all[i];
            if (t.bed == null) continue;
            Vector3 l = t.bed.InverseTransformPoint(world);
            if (l.x >= t.bedInnerMin.x && l.x <= t.bedInnerMax.x && l.z >= t.bedInnerMin.z && l.z <= t.bedInnerMax.z &&
                l.y >= t.bedInnerMin.y && l.y <= t.bedInnerMax.y + 5f) return t;
        }
        return null;
    }

    // Принимает грунт; возвращает, сколько поместилось.
    public float ReceiveSoil(float volume)
    {
        float accepted = Mathf.Clamp(soilCapacity - soilVolume, 0f, volume);
        soilVolume += accepted;
        return accepted;
    }

    // Точка на земле сбоку от кузова — сюда падает лишний грунт.
    public Vector3 PointBesideTray(Vector3 from, float radius)
    {
        Vector3 center = bed.TransformPoint((bedInnerMin + bedInnerMax) * 0.5f);
        Vector3 side = Vector3.ProjectOnPlane(bed.right, Vector3.up).normalized;
        float sign = Vector3.Dot(from - center, side) >= 0f ? 1f : -1f;
        Vector3 p = center + side * sign * ((bedInnerMax.x - bedInnerMin.x) * 0.5f + radius + 1.2f);
        p.y = SiteTerrainSurface.SampleGround(p, 0f);
        return p;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.centerOfMass = centerOfMass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        particles = gameObject.AddComponent<SoilParticleEmitter>();
        if (tailgate != null) tailgateClosed = tailgate.localRotation;
        if (steeringWheel != null) steeringBase = steeringWheel.localRotation;
        CreateSoilMound();
    }

    private void OnDestroy()
    {
        if (soilMesh != null) Destroy(soilMesh);
    }

    private void CreateSoilMound()
    {
        if (bed == null) return;
        GameObject mound = new GameObject("SoilInBed");
        mound.transform.SetParent(bed, false);
        Vector3 c = (bedInnerMin + bedInnerMax) * 0.5f;
        mound.transform.localPosition = new Vector3(c.x, bedInnerMin.y, c.z);
        soilMesh = SoilParticleEmitter.BuildMoundMesh();
        mound.AddComponent<MeshFilter>().sharedMesh = soilMesh;
        MeshRenderer r = mound.AddComponent<MeshRenderer>();
        r.sharedMaterial = particles.SoilMaterial;
        r.enabled = false;
        soilMound = mound.transform;
        soilMoundRenderer = r;
    }

    private void Start()
    {
        if (wheels != null && wheels.Length > 0 && wheels[0] != null) wheels[0].ConfigureVehicleSubsteps(5f, 12, 15);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        Drive(dt);
        TiltBed(dt);
        HandleCargo(dt);
        UnloadSoil(dt);
    }

    private void Drive(float dt)
    {
        if (wheels == null || wheels.Length < 6) return;
        float throttle = ReadAxis(KeyCode.W, KeyCode.S);
        float steerInput = ReadAxis(KeyCode.D, KeyCode.A);
        bool handbrake = !isDriverInside || IsKeyHeld(KeyCode.Space);
        float forwardSpeed = Vector3.Dot(body.velocity, transform.forward);
        float kmh = Mathf.Abs(forwardSpeed) * 3.6f;

        float motor = 0f, brake = 0f;
        if (handbrake) brake = brakeTorque;
        else if (Mathf.Abs(throttle) < 0.01f) brake = idleBrake;
        else if (throttle * forwardSpeed < -0.5f) brake = brakeTorque;
        else if (kmh < maxSpeedKmh) motor = throttle * motorTorque;

        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null) continue;
            wheels[i].brakeTorque = brake;
            wheels[i].motorTorque = i >= 2 ? motor : 0f;
        }
        steerAngle = Mathf.MoveTowards(steerAngle, steerInput * maxSteer, 60f * dt);
        wheels[0].steerAngle = steerAngle;
        wheels[1].steerAngle = steerAngle;
    }

    private void TiltBed(float dt)
    {
        if (bed == null) return;
        float input = ReadAxis(KeyCode.R, KeyCode.F);
        if (input != 0f)
        {
            bedAngle = Mathf.Clamp(bedAngle + input * bedSpeed * dt, 0f, bedMaxAngle);
            bed.localRotation = Quaternion.Euler(-bedAngle, 0f, 0f);
        }
        if (tailgate != null)
        {
            float open = bedAngle < tailgateOpenAt ? 0f : Mathf.Min((bedAngle - tailgateOpenAt) * 1.4f, 60f);
            tailgate.localRotation = tailgateClosed * Quaternion.Euler(open, 0f, 0f);
        }
    }

    private void HandleCargo(float dt)
    {
        if (bedCargo == null) return;
        bool tipped = bedAngle >= tailgateOpenAt;
        float speed = body.velocity.magnitude;
        if (!holdingCargo && speed > 0.6f && !tipped)
        {
            bedCargo.LockItemsInside();
            holdingCargo = true;
        }
        else if (holdingCargo && (tipped || speed < 0.25f))
        {
            bedCargo.ReleaseItems(body.velocity);
            holdingCargo = false;
        }
        countTimer -= dt;
        if (countTimer <= 0f)
        {
            countTimer = 0.5f;
            cachedLoad = bedCargo.LockedCount + bedCargo.CountLoose();
        }
    }

    private void UnloadSoil(float dt)
    {
        if (soilVolume <= 0f || bed == null || bedAngle < tailgateOpenAt) return;
        SiteTerrainSurface terrain = SiteTerrainSurface.Instance;
        if (terrain == null) return;
        float tilt = Mathf.InverseLerp(tailgateOpenAt, bedMaxAngle, bedAngle);
        float portion = Mathf.Min(soilVolume, unloadRate * Mathf.Max(0.15f, tilt) * dt);
        Vector3 back = -Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 point = bed.position + back * unloadBehind;
        float laid = terrain.PourSoil(point, unloadRadius, portion);
        soilVolume -= laid;
        if (laid > 0f) particles.Burst(point + Vector3.up * 1.2f, Vector3.down, laid, 0.4f);
        if (soilVolume < 0.001f) soilVolume = 0f;
    }

    private void SetSoilVisible(bool visible)
    {
        if (soilMoundRenderer != null && soilMoundRenderer.enabled != visible) soilMoundRenderer.enabled = visible;
    }

    private void Update()
    {
        if (soilMound != null)
        {
            float fill = soilCapacity > 0f ? Mathf.Clamp01(soilVolume / soilCapacity) : 0f;
            shownFill = Mathf.MoveTowards(shownFill, fill, Time.deltaTime * 1.5f);
            bool visible = shownFill > 0.01f;
            SetSoilVisible(visible);
            if (visible)
            {
                Vector3 inner = bedInnerMax - bedInnerMin;
                soilMound.localScale = new Vector3(inner.x, Mathf.Lerp(0.06f, inner.y, shownFill), inner.z);
            }
        }
        if (wheels != null)
        {
            for (int i = 0; i < wheels.Length && i < wheelVisuals.Length; i++)
            {
                if (wheels[i] == null || wheelVisuals[i] == null) continue;
                Vector3 pos; Quaternion rot;
                wheels[i].GetWorldPose(out pos, out rot);
                wheelVisuals[i].SetPositionAndRotation(pos, rot);
            }
        }
        if (steeringWheel != null) steeringWheel.localRotation = steeringBase * Quaternion.Euler(0f, 0f, -steerAngle * 6f);
    }
}
