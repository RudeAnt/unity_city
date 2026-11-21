using UnityEngine;

// ПЗ 13–16 (цифровой двойник): показ модели MechanismModel на стенде — только расстановка Transform
// по уже посчитанным значениям (никакой физики). Коленвал и распредвал вращаются вокруг локальной Z двигателя,
// поршни и шатуны ставятся по формуле кривошипно-шатунного механизма, клапаны опускаются на подъём кулачка;
// в коробке крутятся валы и все пары шестерён (постоянное зацепление), включённая пара подсвечена;
// карданный вал, корпус дифференциала с сателлитами, полуоси и колёса крутятся со своими ω,
// передние колёса поворачиваются на угол руля δ.
public class MechanismVisuals : MonoBehaviour
{
    [SerializeField] private MechanismModel model;

    [Header("Двигатель (в координатах engineRoot, ось вала — Z, ВМТ — +Y)")]
    [SerializeField] private Transform crankshaft;
    [SerializeField] private Transform camshaft;
    [SerializeField] private Transform[] pistons = new Transform[4];
    [SerializeField] private Transform[] rods = new Transform[4];
    [SerializeField] private Transform[] intakeValves = new Transform[4];
    [SerializeField] private Transform[] exhaustValves = new Transform[4];
    [SerializeField] private Renderer[] sparks = new Renderer[4];
    [SerializeField] private float[] cylinderZ = new float[4];
    [SerializeField] private float pistonPinOffset = 0.03f;   // центр поршня выше пальца
    [SerializeField] private float rodThickness = 0.025f;

    [Header("Коробка передач")]
    [SerializeField] private Transform inputShaft;
    [SerializeField] private Transform outputShaft;
    [SerializeField] private Transform[] outputGears = new Transform[5];
    [SerializeField] private Renderer[] inputGearRenderers = new Renderer[5];
    [SerializeField] private Renderer[] outputGearRenderers = new Renderer[5];
    [SerializeField] private Material activeGearMaterial;
    [SerializeField] private Material idleGearMaterial;

    [Header("Трансмиссия")]
    [SerializeField] private Transform cardan;          // ось вращения — локальная Z (базовый поворот задан сборщиком)
    [SerializeField] private Transform carrier;         // корпус дифференциала, ось — X
    [SerializeField] private Transform[] spiders = new Transform[4];   // ось каждого — его локальная Y
    [SerializeField] private Transform halfShaftLeft;
    [SerializeField] private Transform halfShaftRight;
    [SerializeField] private Transform frontLeftSteer;
    [SerializeField] private Transform frontRightSteer;
    [SerializeField] private Transform frontLeftSpin;
    [SerializeField] private Transform frontRightSpin;   // угол поворота колёс — MechanismModel.MaxSteerAngle

    private Vector3[] intakeClosed;
    private Vector3[] exhaustClosed;
    private Quaternion cardanBase;
    private Quaternion[] spiderBase;
    private int shownGear = -1;

    public void Configure(MechanismModel m, Transform crank, Transform cam, Transform[] pistonSet, Transform[] rodSet,
        Transform[] intake, Transform[] exhaust, Renderer[] sparkSet, float[] zs)
    {
        model = m; crankshaft = crank; camshaft = cam; pistons = pistonSet; rods = rodSet;
        intakeValves = intake; exhaustValves = exhaust; sparks = sparkSet; cylinderZ = zs;
    }

    public void ConfigureGearbox(Transform input, Transform output, Transform[] outGears, Renderer[] inRenderers,
        Renderer[] outRenderers, Material active, Material idle)
    {
        inputShaft = input; outputShaft = output; outputGears = outGears;
        inputGearRenderers = inRenderers; outputGearRenderers = outRenderers;
        activeGearMaterial = active; idleGearMaterial = idle;
    }

    public void ConfigureDriveline(Transform cardanPivot, Transform carrierPivot, Transform[] spiderPivots,
        Transform left, Transform right, Transform flSteer, Transform frSteer, Transform flSpin, Transform frSpin)
    {
        cardan = cardanPivot; carrier = carrierPivot; spiders = spiderPivots;
        halfShaftLeft = left; halfShaftRight = right;
        frontLeftSteer = flSteer; frontRightSteer = frSteer; frontLeftSpin = flSpin; frontRightSpin = frSpin;
    }

    private void Awake()
    {
        intakeClosed = Positions(intakeValves);
        exhaustClosed = Positions(exhaustValves);
        if (cardan != null) cardanBase = cardan.localRotation;
        spiderBase = new Quaternion[spiders != null ? spiders.Length : 0];
        for (int i = 0; i < spiderBase.Length; i++) spiderBase[i] = spiders[i] != null ? spiders[i].localRotation : Quaternion.identity;
    }

    private static Vector3[] Positions(Transform[] set)
    {
        Vector3[] result = new Vector3[set != null ? set.Length : 0];
        for (int i = 0; i < result.Length; i++) result[i] = set[i] != null ? set[i].localPosition : Vector3.zero;
        return result;
    }

    private void LateUpdate()
    {
        if (model == null) return;
        UpdateEngine();
        UpdateGearbox();
        UpdateDriveline();
    }

    private void UpdateEngine()
    {
        // Поворот Euler(0, 0, −α) переводит угол «от +Y к +X» с β на β + α, поэтому шейка цилиндра i
        // (поставлена сборщиком под углом −смещение цикла) оказывается под углом цикла θ.
        if (crankshaft != null) crankshaft.localRotation = Quaternion.Euler(0f, 0f, -model.crankAngle);
        if (camshaft != null) camshaft.localRotation = Quaternion.Euler(0f, 0f, -model.camAngle);

        float r = model.CrankRadius;
        for (int i = 0; i < MechanismModel.Cylinders; i++)
        {
            float theta = model.cycleAngle[i] * Mathf.Deg2Rad;
            float z = cylinderZ[i];
            Vector3 pin = new Vector3(r * Mathf.Sin(theta), r * Mathf.Cos(theta), z);   // шейка коленвала
            Vector3 wrist = new Vector3(0f, model.pistonPosition[i], z);              // поршневой палец
            if (pistons[i] != null) pistons[i].localPosition = wrist + Vector3.up * pistonPinOffset;
            if (rods[i] != null)
            {
                Vector3 dir = wrist - pin;
                rods[i].localPosition = (wrist + pin) * 0.5f;
                rods[i].localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                rods[i].localScale = new Vector3(rodThickness, dir.magnitude, rodThickness);
            }
            if (intakeValves[i] != null) intakeValves[i].localPosition = intakeClosed[i] + Vector3.down * model.intakeLift[i];
            if (exhaustValves[i] != null) exhaustValves[i].localPosition = exhaustClosed[i] + Vector3.down * model.exhaustLift[i];
            if (sparks[i] != null && sparks[i].enabled != model.sparking[i]) sparks[i].enabled = model.sparking[i];
        }
    }

    private void UpdateGearbox()
    {
        // Первичный вал со всеми ведущими шестернями — вокруг Z; ведомые шестерни крутятся в обратную сторону
        // (внешнее зацепление) с ωперв / iпары; включённая пара сцеплена с выходным валом.
        if (inputShaft != null) inputShaft.localRotation = Quaternion.Euler(0f, 0f, -model.inputShaftAngle);
        if (outputShaft != null) outputShaft.localRotation = Quaternion.Euler(0f, 0f, model.outputShaftAngle);
        for (int i = 0; i < outputGears.Length; i++)
        {
            if (outputGears[i] == null) continue;
            float angle = model.gear == i + 1 ? model.outputShaftAngle : model.gearOutputAngle[i];
            outputGears[i].localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        if (shownGear == model.gear) return;
        shownGear = model.gear;
        for (int i = 0; i < outputGears.Length; i++)
        {
            Material m = model.gear == i + 1 ? activeGearMaterial : idleGearMaterial;
            if (m == null) continue;
            if (i < inputGearRenderers.Length && inputGearRenderers[i] != null) inputGearRenderers[i].sharedMaterial = m;
            if (i < outputGearRenderers.Length && outputGearRenderers[i] != null) outputGearRenderers[i].sharedMaterial = m;
        }
    }

    private void UpdateDriveline()
    {
        if (cardan != null) cardan.localRotation = cardanBase * Quaternion.Euler(0f, 0f, model.outputShaftAngle);
        if (carrier != null) carrier.localRotation = Quaternion.Euler(model.carrierAngle, 0f, 0f);
        for (int i = 0; i < spiderBase.Length; i++)
        {
            if (spiders[i] != null) spiders[i].localRotation = spiderBase[i] * Quaternion.Euler(0f, model.spiderAngle, 0f);
        }
        if (halfShaftLeft != null) halfShaftLeft.localRotation = Quaternion.Euler(model.wheelAngleLeft, 0f, 0f);
        if (halfShaftRight != null) halfShaftRight.localRotation = Quaternion.Euler(model.wheelAngleRight, 0f, 0f);

        Quaternion steer = Quaternion.Euler(0f, model.steer * model.MaxSteerAngle, 0f);
        if (frontLeftSteer != null) frontLeftSteer.localRotation = steer;
        if (frontRightSteer != null) frontRightSteer.localRotation = steer;
        Quaternion spin = Quaternion.Euler(model.frontWheelAngle, 0f, 0f);
        if (frontLeftSpin != null) frontLeftSpin.localRotation = spin;
        if (frontRightSpin != null) frontRightSpin.localRotation = spin;
    }
}
