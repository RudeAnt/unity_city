using UnityEngine;

// ПЗ 13–16 (цифровой двойник): математическая модель «полупрозрачной машины» на стенде.
// Все связи детерминированные, без физики: обороты → угол коленвала φ → поршни (кривошипно-шатунный
// механизм), распредвал φ/2 → клапаны; коробка (5 передач + нейтраль) → карданный вал → главная передача →
// дифференциал → левое и правое колёса. Входы (газ, тормоз, руль, передача) задаёт MechanismController,
// визуализацию делает MechanismVisuals, езду по ωЛ/ωП — MechanismDrive. Руль задаёт только соотношение
// скоростей колёс в дифференциале (по кинематике поворота: радиус R = L / tg δ), отдельной «формулы поворота» нет. Публичные поля-значения — то, что потом можно отправлять в облако.
public class MechanismModel : MonoBehaviour
{
    // Смещение рабочего цикла цилиндров 1–4 в градусах коленвала (цикл — 720°).
    // Порядок работы 1-3-4-2: вспышки через 180° — цил. 1 при φ = 360°, цил. 3 при 540°, цил. 4 при 720°, цил. 2 при 900°.
    public static readonly float[] CycleOffset = { 0f, 540f, 180f, 360f };
    public const int Cylinders = 4;

    [Header("Двигатель")]
    [SerializeField] private float idleRpm = 800f;
    [SerializeField] private float maxRpm = 6000f;
    [SerializeField] private float rpmRiseRate = 2500f;     // об/мин в секунду при нажатом газе
    [SerializeField] private float rpmFallRate = 1500f;     // при отпущенном газе
    [SerializeField] private float brakeFallRate = 4000f;   // при тормозе (S)
    [SerializeField] private float crankRadius = 0.06f;     // r — радиус кривошипа, м
    [SerializeField] private float rodLength = 0.15f;       // l — длина шатуна, м

    [Header("Клапаны (подъём по кулачку)")]
    [SerializeField] private float valveLift = 0.012f;      // наибольший подъём, м
    [SerializeField] private float intakeCenter = 100f;     // середина открытия впуска, ° цикла (0 — ВМТ начала впуска)
    [SerializeField] private float exhaustCenter = 620f;    // середина открытия выпуска
    [SerializeField] private float valveDuration = 230f;    // продолжительность открытия, ° коленвала
    [SerializeField] private float sparkWindow = 25f;       // сколько градусов после ВМТ сжатия горит «искра»

    [Header("Коробка передач и главная передача")]
    [SerializeField] private float[] gearRatios = { 3.67f, 2.10f, 1.36f, 1.00f, 0.82f };
    [SerializeField] private float reverseRatio = 3.5f;     // задняя передача (знак «−» даёт сама модель)
    [SerializeField] private float finalDrive = 3.9f;       // передаточное число главной передачи
    [SerializeField] private float clutchRate = 4f;         // как быстро выходной вал догоняет обороты двигателя, 1/с
    [SerializeField] private float coastDecay = 0.5f;       // замедление вращения на нейтрали, 1/с
    [SerializeField] private float brakeDecay = 0.35f;      // тормоз (S): сцепление выжато, вал кардана гаснет, 1/с
    [SerializeField] private float brakeStopRate = 60f;     // и ещё линейно, рад/с², — чтобы дойти точно до нуля

    [Header("Дифференциал и рулевая геометрия")]
    [SerializeField] private float track = 1.4f;            // B — колея, м
    [SerializeField] private float wheelbase = 2.7f;        // L — база, м
    [SerializeField] private float wheelRadius = 0.32f;     // R — радиус колеса, м
    [SerializeField] private float maxSteerAngle = 25f;     // δ при полном руле, °
    [SerializeField] private int sideGearTeeth = 16;        // зубья полуосевой шестерни
    [SerializeField] private int spiderTeeth = 10;          // зубья сателлита

    [Header("Показ")]
    [SerializeField] private float slowMotion = 0.1f;       // замедление показа углов (обороты и ω — настоящие)
    public bool useSlowMotion = true;

    [Header("Входы (задаёт MechanismController)")]
    public float throttle;        // 0..1
    public bool brake;
    public float steer;           // −1 (влево) .. +1 (вправо)

    [Header("Состояние (для экрана и облака)")]
    public int gear;              // −1 — задний ход, 0 — нейтраль, 1..5
    public float rpm;             // обороты коленвала, об/мин
    public float crankAngle;      // φ, 0..720°
    public float camAngle;        // φ/2, 0..360°
    public float engineOmega;     // ω коленвала, рад/с
    public float inputShaftOmega;
    public float outputShaftOmega;   // = ω карданного вала
    public float carrierOmega;       // ω корпуса дифференциала = ωкардана / iГП
    public float wheelOmegaLeft;
    public float wheelOmegaRight;
    public float frontWheelOmega;
    public float spiderOmega;        // ω сателлитов относительно корпуса
    public float[] pistonPosition = new float[Cylinders];   // x = r·cosθ + √(l² − r²·sin²θ), м от оси вала
    public float[] cycleAngle = new float[Cylinders];       // угол рабочего цикла каждого цилиндра, 0..720°
    public float[] intakeLift = new float[Cylinders];
    public float[] exhaustLift = new float[Cylinders];
    public bool[] sparking = new bool[Cylinders];

    [Header("Накопленные углы для показа, °")]
    public float inputShaftAngle;
    public float outputShaftAngle;
    public float carrierAngle;
    public float spiderAngle;
    public float wheelAngleLeft;
    public float wheelAngleRight;
    public float frontWheelAngle;
    public float[] gearOutputAngle = new float[5];

    public float CrankRadius { get { return crankRadius; } }
    public float RodLength { get { return rodLength; } }
    public float ValveLift { get { return valveLift; } }
    public int GearCount { get { return gearRatios.Length; } }
    public float FinalDrive { get { return finalDrive; } }
    public float IntakeCenter { get { return intakeCenter; } }
    public float ExhaustCenter { get { return exhaustCenter; } }
    public float CurrentRatio { get { return gear > 0 ? gearRatios[gear - 1] : (gear < 0 ? -reverseRatio : 0f); } }
    public float Track { get { return track; } }
    public float Wheelbase { get { return wheelbase; } }
    public float WheelRadius { get { return wheelRadius; } }
    public float MaxSteerAngle { get { return maxSteerAngle; } }

    // Наибольшая ω колёс: максимальные обороты на высшей передаче (по ней MechanismDrive масштабирует скорость).
    public float TopWheelOmega
    {
        get
        {
            float minRatio = float.MaxValue;
            for (int i = 0; i < gearRatios.Length; i++) minRatio = Mathf.Min(minRatio, gearRatios[i]);
            return maxRpm * 2f * Mathf.PI / 60f / minRatio / finalDrive;
        }
    }

    // Геометрия шасси задаётся сборщиком стенда (колея, база, радиус колеса).
    public void ConfigureChassis(float trackWidth, float wheelBase, float radius)
    {
        track = trackWidth;
        wheelbase = wheelBase;
        wheelRadius = radius;
    }
    public float TimeScale { get { return useSlowMotion ? slowMotion : 1f; } }

    public float GetRatio(int index)
    {
        return index >= 0 && index < gearRatios.Length ? gearRatios[index] : 1f;
    }

    private void Awake()
    {
        rpm = idleRpm;
        if (gearOutputAngle == null || gearOutputAngle.Length != gearRatios.Length) gearOutputAngle = new float[gearRatios.Length];
        Step(0f);
    }

    public void ShiftUp() { gear = Mathf.Min(gear + 1, gearRatios.Length); }
    public void ShiftDown() { if (gear > 0) gear--; }
    public void SetNeutral() { gear = 0; }
    public void SetReverse() { gear = -1; }

    // Машина упёрлась в препятствие: вал кардана и колёса останавливаются (дальше сцепление снова разгоняет).
    public void StopWheels()
    {
        outputShaftOmega = 0f;
        if (gear != 0) inputShaftOmega = 0f;
    }

    // Кривошипно-шатунный механизм: расстояние от оси коленвала до поршневого пальца при угле кривошипа θ.
    public float PistonX(float thetaDegrees)
    {
        float t = thetaDegrees * Mathf.Deg2Rad;
        float s = Mathf.Sin(t);
        return crankRadius * Mathf.Cos(t) + Mathf.Sqrt(rodLength * rodLength - crankRadius * crankRadius * s * s);
    }

    // Подъём клапана: «колокол» cos² шириной valveDuration вокруг center (углы цикла 0..720).
    private float Lift(float cycle, float center)
    {
        float d = Mathf.Repeat(cycle - center + 360f, 720f) - 360f;
        float half = valveDuration * 0.5f;
        if (Mathf.Abs(d) >= half) return 0f;
        float c = Mathf.Cos(Mathf.PI * 0.5f * d / half);
        return valveLift * c * c;
    }

    // Один шаг модели. dt — реальное время; углы для показа идут с замедлением TimeScale.
    public void Step(float dt)
    {
        // Двигатель: обороты плавно идут к цели, заданной газом.
        float target = brake ? idleRpm : idleRpm + Mathf.Clamp01(throttle) * (maxRpm - idleRpm);
        float rate = target > rpm ? rpmRiseRate : (brake ? brakeFallRate : rpmFallRate);
        rpm = Mathf.MoveTowards(rpm, target, rate * dt);
        engineOmega = rpm * 2f * Mathf.PI / 60f;

        // Коробка: на передаче выходной вал через «сцепление» догоняет ωдв / i; первичный вал = ωвых · i
        // (на задней передаче i < 0 — вал кардана крутится назад). На нейтрали первичный вал крутится
        // с двигателем, выходной — по инерции замедляется. Тормоз: сцепление выжато, вал плавно гаснет до нуля.
        float ratio = CurrentRatio;
        if (gear != 0 && !brake)
        {
            float sync = engineOmega / ratio;
            outputShaftOmega = Mathf.Lerp(outputShaftOmega, sync, 1f - Mathf.Exp(-clutchRate * dt));
            inputShaftOmega = outputShaftOmega * ratio;
        }
        else
        {
            float decayed = outputShaftOmega * Mathf.Exp(-(brake ? brakeDecay : coastDecay) * dt);
            outputShaftOmega = Mathf.MoveTowards(decayed, 0f, (brake ? brakeStopRate : 0f) * dt);
            inputShaftOmega = gear != 0 ? outputShaftOmega * ratio : engineOmega;
        }

        // Дифференциал: (ωL + ωR) / 2 = ωкардана / iГП; руль перераспределяет скорость между колёсами
        // так, как требует поворот вокруг центра на радиусе Rп = L / tg δ: ωЛ,П = ωср · (1 ± (B/2) / Rп).
        carrierOmega = outputShaftOmega / finalDrive;
        float delta = Mathf.Clamp(steer, -1f, 1f) * maxSteerAngle * Mathf.Deg2Rad;
        float split = 0.5f * track * Mathf.Tan(delta) / Mathf.Max(0.1f, wheelbase);
        wheelOmegaLeft = carrierOmega * (1f + split);
        wheelOmegaRight = carrierOmega * (1f - split);
        spiderOmega = (wheelOmegaRight - wheelOmegaLeft) * 0.5f * sideGearTeeth / spiderTeeth;
        frontWheelOmega = carrierOmega;   // передние колёса не ведущие — крутятся как при качении

        // Углы для показа.
        float k = Mathf.Rad2Deg * dt * TimeScale;
        crankAngle = Mathf.Repeat(crankAngle + engineOmega * k, 720f);
        camAngle = crankAngle * 0.5f;
        inputShaftAngle = Mathf.Repeat(inputShaftAngle + inputShaftOmega * k, 360f);
        outputShaftAngle = Mathf.Repeat(outputShaftAngle + outputShaftOmega * k, 360f);
        for (int i = 0; i < gearOutputAngle.Length; i++)
        {
            gearOutputAngle[i] = Mathf.Repeat(gearOutputAngle[i] + inputShaftOmega / GetRatio(i) * k, 360f);
        }
        carrierAngle = Mathf.Repeat(carrierAngle + carrierOmega * k, 360f);
        spiderAngle = Mathf.Repeat(spiderAngle + spiderOmega * k, 360f);
        wheelAngleLeft = Mathf.Repeat(wheelAngleLeft + wheelOmegaLeft * k, 360f);
        wheelAngleRight = Mathf.Repeat(wheelAngleRight + wheelOmegaRight * k, 360f);
        frontWheelAngle = Mathf.Repeat(frontWheelAngle + frontWheelOmega * k, 360f);

        // Цилиндры: угол цикла, положение поршня, клапаны, искра.
        for (int i = 0; i < Cylinders; i++)
        {
            float cycle = Mathf.Repeat(crankAngle - CycleOffset[i], 720f);
            cycleAngle[i] = cycle;
            pistonPosition[i] = PistonX(cycle);
            intakeLift[i] = Lift(cycle, intakeCenter);
            exhaustLift[i] = Lift(cycle, exhaustCenter);
            sparking[i] = cycle >= 360f && cycle < 360f + sparkWindow;
        }
    }
}
