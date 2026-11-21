using UnityEngine;

// ПЗ 13–16 (цифровой двойник): показ двигателя по модели MechanismModel — только расстановка Transform
// по уже посчитанным значениям (никакой физики, своего Update нет: Apply вызывает MechanismModel.Update).
// Коленвал (с противовесами, маховиком, звёздочкой и шкивом) и распредвал вращаются вокруг локальной Z
// двигателя, поршни и шатуны (с крышками) ставятся по формуле кривошипно-шатунного механизма, клапаны
// опускаются на подъём кулачка; цепь ГРМ и ремень вентилятора бегут на путь, посчитанный моделью;
// дроссельная заслонка открывается педалью газа; нажимной диск сцепления отходит по педали сцепления.
public class MechanismVisuals : MonoBehaviour
{
    [SerializeField] private MechanismModel model;

    [Header("Двигатель (в координатах engineRoot, ось вала — Z, ВМТ — +Y)")]
    [SerializeField] private Transform crankshaft;
    [SerializeField] private Transform camshaft;
    [SerializeField] private Transform[] pistons = new Transform[4];
    [SerializeField] private Transform[] rods = new Transform[4];       // pivot — на шатунной шейке, шатун вдоль +Y
    [SerializeField] private Transform[] intakeValves = new Transform[4];
    [SerializeField] private Transform[] exhaustValves = new Transform[4];
    [SerializeField] private Renderer[] sparks = new Renderer[4];
    [SerializeField] private float[] cylinderZ = new float[4];
    [SerializeField] private float pistonPinOffset = 0.03f;   // центр поршня выше пальца

    [Header("Привод ГРМ, навесное, впуск")]
    [SerializeField] private LoopBeltVisual timingChain;
    [SerializeField] private LoopBeltVisual fanBelt;
    [SerializeField] private Transform fan;                   // ось — локальная Z
    [SerializeField] private Transform throttlePlate;         // поворот вокруг локальной X на угол заслонки

    [Header("Сцепление")]
    [SerializeField] private Transform pressurePlate;         // дочерний коленвала, отходит назад (−Z)
    [SerializeField] private Transform clutchDisc;            // дочерний входного вала
    [SerializeField] private Transform releaseBearing;        // не вращается, идёт вперёд (+Z)
    [SerializeField] private float releaseTravel = 0.01f;     // ход нажимного диска при выключении, м

    private Vector3[] intakeClosed;
    private Vector3[] exhaustClosed;
    private Vector3 plateBase, discBase, bearingBase;

    private void Awake()
    {
        intakeClosed = Positions(intakeValves);
        exhaustClosed = Positions(exhaustValves);
        if (pressurePlate != null) plateBase = pressurePlate.localPosition;
        if (clutchDisc != null) discBase = clutchDisc.localPosition;
        if (releaseBearing != null) bearingBase = releaseBearing.localPosition;
    }

    private static Vector3[] Positions(Transform[] set)
    {
        Vector3[] result = new Vector3[set != null ? set.Length : 0];
        for (int i = 0; i < result.Length; i++) result[i] = set[i] != null ? set[i].localPosition : Vector3.zero;
        return result;
    }

    public void Apply()
    {
        if (model == null) return;
        // Поворот Euler(0, 0, −α) переводит угол «от +Y к +X» с β на β + α, поэтому шейка цилиндра i
        // (поставлена сборщиком под углом −смещение цикла) оказывается под углом цикла θ.
        if (crankshaft != null) crankshaft.localRotation = Quaternion.Euler(0f, 0f, -model.crankAngle);
        if (camshaft != null) camshaft.localRotation = Quaternion.Euler(0f, 0f, -model.camAngle);

        float r = model.CrankRadius;
        for (int i = 0; i < MechanismModel.Cylinders; i++)
        {
            float theta = model.cycleAngle[i] * Mathf.Deg2Rad;
            float z = cylinderZ[i];
            Vector3 pin = new Vector3(r * Mathf.Sin(theta), r * Mathf.Cos(theta), z);   // шатунная шейка
            Vector3 wrist = new Vector3(0f, model.pistonPosition[i], z);              // поршневой палец
            if (pistons[i] != null) pistons[i].localPosition = wrist + Vector3.up * pistonPinOffset;
            if (rods[i] != null)
            {
                rods[i].localPosition = pin;
                rods[i].localRotation = Quaternion.FromToRotation(Vector3.up, wrist - pin);
            }
            if (intakeValves[i] != null) intakeValves[i].localPosition = intakeClosed[i] + Vector3.down * model.intakeLift[i];
            if (exhaustValves[i] != null) exhaustValves[i].localPosition = exhaustClosed[i] + Vector3.down * model.exhaustLift[i];
            if (sparks[i] != null && sparks[i].enabled != model.sparking[i]) sparks[i].enabled = model.sparking[i];
        }

        // Цепь и ремень: звёздочка вращается по часовой (Euler с −φ), контур в LoopBeltVisual — против, отсюда «−».
        if (timingChain != null) timingChain.SetTravel(-model.timingChainTravel);
        if (fanBelt != null) fanBelt.SetTravel(-model.fanBeltTravel);
        if (fan != null) fan.localRotation = Quaternion.Euler(0f, 0f, -model.fanAngle);
        if (throttlePlate != null) throttlePlate.localRotation = Quaternion.Euler(model.throttleAngle, 0f, 0f);

        // Сцепление: выжато (c → 0) — нажимной диск отходит назад, ведомый диск освобождается, выжимной
        // подшипник идёт вперёд.
        float released = 1f - model.clutchEngagement;
        if (pressurePlate != null) pressurePlate.localPosition = plateBase + Vector3.back * releaseTravel * released;
        if (clutchDisc != null) clutchDisc.localPosition = discBase + Vector3.back * releaseTravel * 0.4f * released;
        if (releaseBearing != null) releaseBearing.localPosition = bearingBase + Vector3.forward * releaseTravel * released;
    }
}
