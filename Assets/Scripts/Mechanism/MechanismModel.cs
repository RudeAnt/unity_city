using UnityEngine;

// ПЗ 13–16 (цифровой двойник): математическая модель «полупрозрачной машины» на стенде.
// Все связи детерминированные, без физики:
//  • педали газа, тормоза, сцепления и ручник плавно идут к нажатию (входы задаёт MechanismController);
//  • руль ±450° → вал-шестерня → зубчатая рейка x = −r·θ → поперечные тяги → поворотные кулаки; углы колёс
//    находятся из рулевой трапеции (тяга постоянной длины, решение в замкнутом виде), внутреннее колесо
//    поворачивается больше внешнего (геометрия Аккермана: рычаги кулаков смотрят на середину задней оси);
//  • двигатель: обороты → угол коленвала φ → поршни (кривошипно-шатунный механизм), распредвал φ/2 через цепь
//    ГРМ 2:1 → клапаны; дроссельная заслонка — от педали газа; вентилятор — на ремне от шкива коленвала;
//  • сцепление: c ∈ [0,1] от педали, передаваемый момент min(Mдв, c·Mпредел), пробуксовка — разница
//    оборотов маховика и входного вала;
//  • КПП: входной вал → постоянная пара → промежуточный вал → пары 1, 2, 3, 5 и задняя (через паразитную
//    шестерню, меняет направление), 4-я — прямая; передачу включает H-рычаг через вилки и муфты синхронизаторов;
//    включение без сцепления при разнице оборотов — «хруст», обороты двигателя подтягиваются к валу;
//  • карданный вал с двумя шарнирами → главная пара (коническая ведущая + коронная) → дифференциал:
//    (ωЛ + ωП) / 2 = ωкардана / iГП, разность — по углу поворота колёс (R = L / tg δ);
//  • тормоза на всех колёсах (педаль), ручник — задние; ход подвески задаётся извне (пока 0).
// Два режима силовой цепочки: кинематический (StepPowertrain — стенд и запасной режим K) и физический
// (StepPhysics из MechanismVehiclePhysics: обратная связь от WheelCollider — ωЛ, ωП берутся с настоящих колёс,
// двигатель с инерцией маховика и кривой момента, сцепление, КПП и главная пара дают момент на задние колёса,
// открытый или заблокированный дифференциал делит его между ними).
// Показ раскладывает MechanismVisuals / MechanismDrivelineVisuals / MechanismChassisVisuals — их Apply
// вызывает только Update этой модели (одна точка раздачи углов). Публичные поля — то, что пойдёт в облако.
public class MechanismModel : MonoBehaviour
{
    // Смещение рабочего цикла цилиндров 1–4 в градусах коленвала (цикл — 720°).
    // Порядок работы 1-3-4-2: вспышки через 180° — цил. 1 при φ = 360°, цил. 3 при 540°, цил. 4 при 720°, цил. 2 при 900°.
    public static readonly float[] CycleOffset = { 0f, 540f, 180f, 360f };
    public const int Cylinders = 4;
    public const int ForkCount = 3;   // штоки вилок: 1–2, 3–4, 5–R

    [Header("Двигатель")]
    [SerializeField] private float idleRpm = 800f;
    [SerializeField] private float maxRpm = 6000f;
    [SerializeField] private float rpmRiseRate = 3000f;     // об/мин в секунду при нажатом газе
    [SerializeField] private float rpmFallRate = 1500f;     // при отпущенном газе
    [SerializeField] private float maxTorque = 180f;        // момент двигателя при полном газе, Н·м
    [SerializeField] private AnimationCurve torqueCurve;    // доля maxTorque от оборотов (создаётся в коде, если пусто)
    [SerializeField] private float engineInertia = 0.2f;    // момент инерции коленвала с маховиком, кг·м²
    [SerializeField] private float frictionTorque = 14f;    // внутреннее трение двигателя, Н·м (торможение двигателем)
    [SerializeField] private float frictionPerOmega = 0.03f;   // и его рост с оборотами, Н·м на рад/с
    [SerializeField] private float idleThrottle = 0.35f;    // регулятор холостого хода: сколько «газа» добавляет ниже idle
    [SerializeField] private float idleTorque = 30f;        // на холостом ходу (машина «ползёт» на передаче)
    [SerializeField] private float crankRadius = 0.06f;     // r — радиус кривошипа, м
    [SerializeField] private float rodLength = 0.15f;       // l — длина шатуна, м
    [SerializeField] private float throttleClosedAngle = 6f;   // угол заслонки на холостом, °
    [SerializeField] private float throttleOpenAngle = 85f;    // при полном газе

    [Header("Привод ГРМ и навесного (передаточные отношения)")]
    [SerializeField] private float crankSprocketRadius = 0.025f;  // звёздочка коленвала; распредвала — вдвое больше (2:1)
    [SerializeField] private float crankPulleyRadius = 0.05f;     // шкив коленвала под ремень вентилятора
    [SerializeField] private float fanPulleyRadius = 0.04f;       // шкив вентилятора

    [Header("Клапаны (подъём по кулачку)")]
    [SerializeField] private float valveLift = 0.012f;      // наибольший подъём, м
    [SerializeField] private float intakeCenter = 100f;     // середина открытия впуска, ° цикла (0 — ВМТ начала впуска)
    [SerializeField] private float exhaustCenter = 620f;    // середина открытия выпуска
    [SerializeField] private float valveDuration = 230f;    // продолжительность открытия, ° коленвала
    [SerializeField] private float sparkWindow = 25f;       // сколько градусов после ВМТ сжатия горит «искра»

    [Header("Сцепление")]
    [SerializeField] private float clutchTorqueLimit = 300f;   // предел момента полностью включённого сцепления, Н·м
    [SerializeField] private float clutchBiteStart = 0.25f;    // педаль до этого хода — сцепление ещё включено полностью
    [SerializeField] private float clutchBiteEnd = 0.75f;      // после — выключено полностью
    [SerializeField] private float clutchRate = 5f;            // скорость выравнивания оборотов маховика и вала, 1/с
    [SerializeField] private float drivelineShare = 0.6f;      // доля выравнивания, которую берёт на себя вал (остальное — двигатель)
    [SerializeField] private float inputShaftDrag = 0.8f;      // замедление свободного входного вала на нейтрали, 1/с
    [SerializeField] private bool autoClutch = true;           // физика: на малых оборотах диск пробуксовывает (двигатель не глохнет)
    [SerializeField] private float launchRpm = 900f;          // на сколько об/мин выше холостых сцепление включается полностью
    [SerializeField] private float diffLockStiffness = 25f;    // блокировка дифференциала: Н·м на рад/с разницы колёс
    [SerializeField] private float diffLockReserve = 400f;     // и сверх половины момента оси не больше, Н·м

    [Header("Коробка передач")]
    [SerializeField] private float[] gearRatios = { 3.67f, 2.10f, 1.36f, 1.00f, 0.82f };
    [SerializeField] private float reverseRatio = 3.5f;        // задняя передача (знак «−» даёт паразитная шестерня)
    [SerializeField] private float countershaftRatio = 1.5f;   // постоянная пара: входной вал → промежуточный
    [SerializeField] private float reverseIdlerRatio = 1.04f;  // z паразитной / z шестерни задней передачи промвала
    [SerializeField] private int directGear = 4;               // прямая передача (муфта соединяет входной и вторичный валы)
    [SerializeField] private float leverSpeed = 6f;            // ход рычага КПП, единиц H-схемы в секунду
    [SerializeField] private float grindClutch = 0.35f;        // сцепление включено больше этого — без выжима
    [SerializeField] private float grindSlip = 25f;            // разница оборотов (рад/с), при которой синхронизатор «хрустит»
    [SerializeField] private float grindTime = 0.45f;          // сколько длится «хруст», с
    [SerializeField] private float grindSyncRate = 9000f;      // как быстро подтягиваются обороты двигателя, об/мин в секунду

    [Header("Главная передача, кардан, торможение")]
    [SerializeField] private float finalDrive = 3.9f;          // передаточное число главной пары
    [SerializeField] private float cardanJointAngle = 7.7f;    // излом в карданных шарнирах, ° (задаёт сборщик по геометрии)
    [SerializeField] private float coastDecay = 0.5f;          // замедление выбега, 1/с
    [SerializeField] private float brakeDecay = 0.35f;         // тормоз: вал кардана гаснет, 1/с
    [SerializeField] private float brakeStopRate = 60f;        // и ещё линейно, рад/с², — чтобы дойти точно до нуля

    [Header("Рулевое управление (рейка и трапеция)")]
    [SerializeField] private float maxWheelTurn = 450f;        // руль от центра до упора, ° (всего 900°)
    [SerializeField] private float steerRate = 900f;           // скорость вращения руля, °/с
    [SerializeField] private float steerReturnRate = 1200f;    // возврат к центру без нажатия, °/с
    [SerializeField] private float pinionRadius = 0.008f;      // r вала-шестерни: ход рейки x = r·θ
    [SerializeField] private float kingpinHalf = 0.56f;        // шкворни поворотных кулаков — на ±этом x, м
    [SerializeField] private float armLength = 0.15f;          // рычаг кулака, м
    [SerializeField] private float rackJointHalf = 0.30f;      // шарниры тяг на концах рейки — на ±этом x, м

    [Header("Дифференциал и шасси")]
    [SerializeField] private float track = 1.4f;            // B — колея, м
    [SerializeField] private float wheelbase = 2.7f;        // L — база, м
    [SerializeField] private float wheelRadius = 0.32f;     // R — радиус колеса, м
    [SerializeField] private int sideGearTeeth = 16;        // зубья полуосевой шестерни
    [SerializeField] private int spiderTeeth = 10;          // зубья сателлита

    [Header("Педали")]
    [SerializeField] private float pedalSpeed = 4f;         // ход педали от 0 до 1, 1/с
    [SerializeField] private float handbrakeSpeed = 3f;

    [Header("Показ")]
    [SerializeField] private float slowMotion = 0.1f;       // замедление показа углов (обороты и ω — настоящие)
    public bool useSlowMotion = true;
    [SerializeField] private MechanismVisuals engineVisuals;
    [SerializeField] private MechanismDrivelineVisuals drivelineVisuals;
    [SerializeField] private MechanismChassisVisuals chassisVisuals;

    [Header("Входы (задаёт MechanismController)")]
    public float throttleInput;   // 0 / 1 — нажата ли педаль газа
    public float brakeInput;
    public float clutchInput;
    public bool handbrake;        // ручник поднят
    public float steerInput;      // −1 (влево) .. +1 (вправо), с учётом ограничения на скорости
    public float steerAssist;     // добавка контрруля от помощника заноса (MechanismVehiclePhysics), −1..1
    public bool diffLocked;       // блокировка дифференциала (физика): оба задних колеса — с одной скоростью
    public bool physicsDriven;    // силовую цепочку ведёт StepPhysics (машина на колёсах WheelCollider)
    public int selectedGear;      // запрошенная рычагом передача: −1 — R, 0 — N, 1..5

    [Header("Педали и органы управления (0..1)")]
    public float throttle;        // положение педали газа
    public float brakePedal;
    public float clutchPedal;
    public float handbrakeLever;
    public bool brake;            // тормоз (педаль или ручник) задействован
    public float leverX;          // рычаг КПП: −1 — ряд 1/2, 0 — 3/4, +1 — 5/R
    public float leverY;          // +1 — вперёд (1, 3, 5), −1 — назад (2, 4, R)
    public float[] forkPosition = new float[ForkCount];   // ход штоков вилок (−1..1)

    [Header("Рулевое управление")]
    public float steeringWheelAngle;   // θ руля, ° (+ — вправо)
    public float steer;                // θ / θmax, −1..1
    public float rackPosition;         // смещение рейки, м (+ — вправо по машине)
    public float steerAngleLeft;       // угол поворота левого колеса, ° (+ — вправо)
    public float steerAngleRight;
    public float steerAngleMean;       // эквивалентный угол «велосипеда»: ctg δ = (ctg δЛ + ctg δП) / 2

    [Header("Состояние двигателя и трансмиссии")]
    public int gear;              // включённая передача: −1 — задний ход, 0 — нейтраль, 1..5
    public float rpm;             // обороты коленвала, об/мин
    public float throttleAngle;   // угол дроссельной заслонки, °
    public float crankAngle;      // φ, 0..720°
    public float camAngle;        // φ/2, 0..360°
    public float engineOmega;     // ω коленвала (и маховика), рад/с
    public float engineTorque;    // момент двигателя, Н·м
    public float clutchEngagement;   // c, 0 — выключено, 1 — включено
    public float clutchTorque;       // передаваемый момент min(Mдв, c·Mпредел), Н·м
    public float clutchSlipRpm;      // пробуксовка: nмаховика − nвходного вала, об/мин
    public bool grinding;            // синхронизатор «хрустит»
    public float inputShaftOmega;
    public float countershaftOmega;  // промежуточный вал (крутится в обратную сторону)
    public float outputShaftOmega;   // вторичный вал = ω карданного вала
    public float carrierOmega;       // ω корпуса дифференциала = ωкардана / iГП
    public float wheelOmegaLeft;
    public float wheelOmegaRight;
    public float frontWheelOmega;
    public float spiderOmega;        // ω сателлитов относительно корпуса
    public float wheelTorqueLeft;    // подводимый к колесу момент, Н·м (дифференциал делит поровну)
    public float wheelTorqueRight;
    public float axleTorque;         // момент на задней оси до дифференциала, Н·м
    private bool clutchLocked;       // физика: диск сцепления замкнут (маховик = входной вал)
    private float lastClutchSlip;    // проскальзывание диска на прошлом шаге, рад/с
    public float frontBrake;         // сила торможения 0..1: передние — педаль,
    public float rearBrake;          // задние — педаль или ручник
    public float[] suspensionTravel = new float[4];   // ход колёс ПЛ, ПП, ЗЛ, ЗП, м (+ — вверх; задаётся извне)
    public float[] pistonPosition = new float[Cylinders];   // x = r·cosθ + √(l² − r²·sin²θ), м от оси вала
    public float[] cycleAngle = new float[Cylinders];       // угол рабочего цикла каждого цилиндра, 0..720°
    public float[] intakeLift = new float[Cylinders];
    public float[] exhaustLift = new float[Cylinders];
    public bool[] sparking = new bool[Cylinders];

    [Header("Накопленные углы и ходы для показа, ° / м")]
    public float inputShaftAngle;
    public float countershaftAngle;
    public float outputShaftAngle;
    public float cardanTubeAngle;    // угол трубы между шарнирами: tg θ2 = tg θ1 / cos β
    public float carrierAngle;
    public float spiderAngle;
    public float wheelAngleLeft;
    public float wheelAngleRight;
    public float frontWheelAngle;
    public float fanAngle;
    public float idlerAngle;
    public float reverseGearAngle;
    public float timingChainTravel;  // путь цепи ГРМ, м (по модулю длины цепи)
    public float fanBeltTravel;      // путь ремня вентилятора
    public float[] gearOutputAngle = new float[5];

    [SerializeField] private float timingChainLength = 1f;   // длины контуров (задаёт сборщик по геометрии), м
    [SerializeField] private float fanBeltLength = 1f;
    private float grindTimer;

    public float CrankRadius { get { return crankRadius; } }
    public float RodLength { get { return rodLength; } }
    public float ValveLift { get { return valveLift; } }
    public int GearCount { get { return gearRatios.Length; } }
    public float FinalDrive { get { return finalDrive; } }
    public float MaxRpm { get { return maxRpm; } }
    public float IntakeCenter { get { return intakeCenter; } }
    public float ExhaustCenter { get { return exhaustCenter; } }
    public float CurrentRatio { get { return RatioOf(gear); } }
    public float Track { get { return track; } }
    public float Wheelbase { get { return wheelbase; } }
    public float WheelRadius { get { return wheelRadius; } }
    public float MaxSteerAngle { get { return Mathf.Max(Mathf.Abs(SolveWheel(1f, -pinionRadius * maxWheelTurn * Mathf.Deg2Rad)), 1f); } }
    public float MaxWheelTurn { get { return maxWheelTurn; } }
    public float ReverseRatio { get { return reverseRatio; } }
    public float CountershaftRatio { get { return countershaftRatio; } }
    public float ReverseIdlerRatio { get { return reverseIdlerRatio; } }
    public int DirectGear { get { return directGear; } }
    public float CrankSprocketRadius { get { return crankSprocketRadius; } }
    public float CrankPulleyRadius { get { return crankPulleyRadius; } }
    public float FanPulleyRadius { get { return fanPulleyRadius; } }
    public float PinionRadius { get { return pinionRadius; } }
    public float KingpinHalf { get { return kingpinHalf; } }
    public float ArmLength { get { return armLength; } }
    public float RackJointHalf { get { return rackJointHalf; } }
    public float SideGearTeeth { get { return sideGearTeeth; } }
    public float SpiderTeeth { get { return spiderTeeth; } }
    public float ThrottleClosedAngle { get { return throttleClosedAngle; } }
    // Рычаг кулака повёрнут внутрь на β: tg β = (шкворень от оси машины) / L — продолжение рычагов сходится
    // на середине задней оси (условие Аккермана для трапеции за осью).
    public float ArmAngle { get { return Mathf.Atan2(kingpinHalf, Mathf.Max(0.1f, wheelbase)) * Mathf.Rad2Deg; } }
    // Рейка стоит за осью на столько, чтобы в прямом положении тяги были параллельны рейке.
    public float RackOffset { get { return armLength * Mathf.Cos(ArmAngle * Mathf.Deg2Rad); } }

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

    // Длины цепи ГРМ и ремня (считает сборщик по геометрии звёздочек) и излом кардана.
    public void ConfigureLoops(float chainLength, float beltLength, float jointAngle)
    {
        timingChainLength = Mathf.Max(0.01f, chainLength);
        fanBeltLength = Mathf.Max(0.01f, beltLength);
        cardanJointAngle = jointAngle;
    }

    public void ConfigureVisuals(MechanismVisuals engine, MechanismDrivelineVisuals line, MechanismChassisVisuals chassis)
    {
        engineVisuals = engine;
        drivelineVisuals = line;
        chassisVisuals = chassis;
    }

    public float TimeScale { get { return useSlowMotion ? slowMotion : 1f; } }

    public float GetRatio(int index)
    {
        return index >= 0 && index < gearRatios.Length ? gearRatios[index] : 1f;
    }

    // Передаточное число КПП для передачи g (на задней — со знаком «−»).
    public float RatioOf(int g)
    {
        return g > 0 ? GetRatio(g - 1) : (g < 0 ? -reverseRatio : 0f);
    }

    // Положение рычага в H-схеме: столбец (−1, 0, +1) и ряд (+1 — вперёд). 1 3 5 / 2 4 R.
    public static void LeverTarget(int g, out float x, out float y)
    {
        switch (g)
        {
            case 1: x = -1f; y = 1f; break;
            case 2: x = -1f; y = -1f; break;
            case 3: x = 0f; y = 1f; break;
            case 4: x = 0f; y = -1f; break;
            case 5: x = 1f; y = 1f; break;
            case -1: x = 1f; y = -1f; break;
            default: x = 0f; y = 0f; break;
        }
    }

    // Какой муфтой (штоком вилки) включается передача: 0 — 1/2, 1 — 3/4, 2 — 5/R; −1 — нейтраль.
    public static int ForkOf(int g)
    {
        if (g == 1 || g == 2) return 0;
        if (g == 3 || g == 4) return 1;
        if (g == 5 || g == -1) return 2;
        return -1;
    }

    // Кривая момента по умолчанию (доля от maxTorque): холостой ход, пик на 4000 об/мин, отсечка у maxRpm.
    public static AnimationCurve DefaultTorqueCurve(float idle, float max)
    {
        AnimationCurve curve = new AnimationCurve(
            new Keyframe(0f, 0.35f), new Keyframe(idle, 0.6f), new Keyframe(2000f, 0.82f), new Keyframe(4000f, 1f),
            new Keyframe(5200f, 0.9f), new Keyframe(max, 0.72f), new Keyframe(max + 400f, 0f));
        for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
        return curve;
    }

    private void Awake()
    {
        if (torqueCurve == null || torqueCurve.length < 2) torqueCurve = DefaultTorqueCurve(idleRpm, maxRpm);
        rpm = idleRpm;
        engineOmega = rpm * 2f * Mathf.PI / 60f;
        if (gearOutputAngle == null || gearOutputAngle.Length != gearRatios.Length) gearOutputAngle = new float[gearRatios.Length];
        if (suspensionTravel == null || suspensionTravel.Length != 4) suspensionTravel = new float[4];
        if (forkPosition == null || forkPosition.Length != ForkCount) forkPosition = new float[ForkCount];
        Step(0f);
    }

    // Единственный Update механизма: шаг модели и раздача углов показу (входы уже выставил контроллер —
    // у него более ранний порядок выполнения).
    private void Update()
    {
        Step(Time.deltaTime);
        if (engineVisuals != null) engineVisuals.Apply();
        if (drivelineVisuals != null) drivelineVisuals.Apply();
        if (chassisVisuals != null) chassisVisuals.Apply();
    }

    public void ShiftUp() { selectedGear = Mathf.Min(selectedGear + 1, gearRatios.Length); }
    public void ShiftDown() { if (selectedGear > 0) selectedGear--; }
    public void SetNeutral() { selectedGear = 0; }
    public void SetReverse() { selectedGear = -1; }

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

    // Рулевая трапеция (вид сверху, плоскость XZ, начало — середина передней оси, +Z — вперёд).
    // Шкворень K = (side·xк, 0), рычаг d0 = a·(−side·sin β, −cos β), шарнир рейки J = (side·xр + xрейки, −a·cos β).
    // Тяга |J − A| = const, A = K + Rψ·d0 (Rψ — поворот Unity вокруг Y): (q·Rψ d0) = C cos ψ + S sin ψ = M cos(ψ − φ),
    // откуда ψ = φ ± arccos((|q|² + a² − Lт²) / 2M); берём корень, ближний к нулю. Возвращает угол колеса, °.
    public float SolveWheel(float side, float rack)
    {
        float beta = ArmAngle * Mathf.Deg2Rad;
        Vector2 d0 = new Vector2(-side * armLength * Mathf.Sin(beta), -armLength * Mathf.Cos(beta));
        Vector2 k = new Vector2(side * kingpinHalf, 0f);
        Vector2 j0 = new Vector2(side * rackJointHalf, d0.y);
        float tie = (k + d0 - j0).magnitude;
        Vector2 q = new Vector2(side * rackJointHalf + rack, d0.y) - k;
        float c = q.x * d0.x + q.y * d0.y;
        float s = q.x * d0.y - q.y * d0.x;
        float m = Mathf.Sqrt(c * c + s * s);
        if (m < 1e-6f) return 0f;
        float phi = Mathf.Atan2(s, c);
        float ac = Mathf.Acos(Mathf.Clamp((q.sqrMagnitude + armLength * armLength - tie * tie) / (2f * m), -1f, 1f));
        float a1 = Mathf.DeltaAngle(0f, (phi + ac) * Mathf.Rad2Deg);
        float a2 = Mathf.DeltaAngle(0f, (phi - ac) * Mathf.Rad2Deg);
        return Mathf.Abs(a1) < Mathf.Abs(a2) ? a1 : a2;
    }

    // Один шаг модели. dt — реальное время; углы для показа идут с замедлением TimeScale.
    public void Step(float dt)
    {
        StepControls(dt);
        StepSteering(dt);
        StepLever(dt);
        if (!physicsDriven) StepPowertrain(dt);   // в физике обороты и моменты считает StepPhysics (FixedUpdate)
        StepAngles(dt);
    }

    // Педали и ручник: положение плавно идёт к нажатию.
    private void StepControls(float dt)
    {
        throttle = Mathf.MoveTowards(throttle, Mathf.Clamp01(throttleInput), pedalSpeed * dt);
        brakePedal = Mathf.MoveTowards(brakePedal, Mathf.Clamp01(brakeInput), pedalSpeed * dt);
        clutchPedal = Mathf.MoveTowards(clutchPedal, Mathf.Clamp01(clutchInput), pedalSpeed * dt);
        handbrakeLever = Mathf.MoveTowards(handbrakeLever, handbrake ? 1f : 0f, handbrakeSpeed * dt);
        frontBrake = brakePedal;
        rearBrake = Mathf.Max(brakePedal, handbrakeLever);
        brake = rearBrake > 0.01f;
        throttleAngle = Mathf.Lerp(throttleClosedAngle, throttleOpenAngle, throttle);
        // Сцепление: до clutchBiteStart включено полностью, после clutchBiteEnd — выключено, между — плавно.
        clutchEngagement = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(clutchBiteStart, clutchBiteEnd, clutchPedal));
    }

    // Руль → рейка → трапеция → углы колёс → эквивалентный угол для дифференциала.
    private void StepSteering(float dt)
    {
        float target = Mathf.Clamp(steerInput + steerAssist, -1f, 1f) * maxWheelTurn;
        // К центру руль возвращается быстрее (самовозврат от стабилизации колёс), от центра — со скоростью рук.
        bool returning = Mathf.Abs(target) < Mathf.Abs(steeringWheelAngle) && target * steeringWheelAngle >= 0f;
        steeringWheelAngle = Mathf.MoveTowards(steeringWheelAngle, target, (returning ? steerReturnRate : steerRate) * dt);
        steer = steeringWheelAngle / maxWheelTurn;
        rackPosition = -pinionRadius * steeringWheelAngle * Mathf.Deg2Rad;   // руль вправо — рейка влево
        steerAngleLeft = SolveWheel(-1f, rackPosition);
        steerAngleRight = SolveWheel(1f, rackPosition);
        float tl = Mathf.Tan(steerAngleLeft * Mathf.Deg2Rad), tr = Mathf.Tan(steerAngleRight * Mathf.Deg2Rad);
        float mean = Mathf.Abs(tl + tr) > 1e-5f && tl * tr > 0f ? 2f * tl * tr / (tl + tr) : (tl + tr) * 0.5f;
        steerAngleMean = Mathf.Atan(mean) * Mathf.Rad2Deg;
    }

    // Рычаг КПП по H-схеме: сначала в нейтральный ряд, затем по столбцу, затем вперёд/назад до включения.
    // Передача включена, только когда рычаг дошёл до конца хода; шток вилки выбранного столбца идёт с рычагом.
    private void StepLever(float dt)
    {
        float tx, ty;
        LeverTarget(selectedGear, out tx, out ty);
        float step = leverSpeed * dt;
        if (Mathf.Abs(leverX - tx) > 0.0001f)
        {
            if (Mathf.Abs(leverY) > 0.0001f) leverY = Mathf.MoveTowards(leverY, 0f, step);
            else leverX = Mathf.MoveTowards(leverX, tx, step);
        }
        else
        {
            leverX = tx;
            leverY = Mathf.MoveTowards(leverY, ty, step);
        }
        for (int f = 0; f < ForkCount; f++)
        {
            forkPosition[f] = Mathf.Abs(leverX - (f - 1)) < 0.0001f ? leverY : 0f;
        }

        int engaged = selectedGear != 0 && Mathf.Abs(leverX - tx) < 0.0001f && Mathf.Abs(leverY - ty) < 0.0001f ? selectedGear : 0;
        if (engaged != gear)
        {
            if (engaged != 0)
            {
                // Синхронизатор: при выжатом сцеплении входной вал свободен и выравнивается молча;
                // при включённом и заметной разнице оборотов — «хруст», обороты двигателя тянутся к валу.
                float sync = outputShaftOmega * RatioOf(engaged);
                if (clutchEngagement > grindClutch && Mathf.Abs(engineOmega - sync) > grindSlip) grindTimer = grindTime;
            }
            gear = engaged;
        }
        if (grindTimer > 0f) grindTimer = Mathf.Max(0f, grindTimer - dt);
        grinding = grindTimer > 0f;
    }

    // Двигатель, сцепление, КПП, торможение, дифференциал.
    private void StepPowertrain(float dt)
    {
        float idle = idleRpm * 2f * Mathf.PI / 60f;
        float max = maxRpm * 2f * Mathf.PI / 60f;
        float rpmToOmega = 2f * Mathf.PI / 60f;

        // Двигатель «сам по себе»: обороты идут к цели, заданной газом (регулятор холостого держит idle).
        float target = idleRpm + throttle * (maxRpm - idleRpm);
        float rate = target > rpm ? rpmRiseRate : rpmFallRate;
        engineOmega = Mathf.MoveTowards(engineOmega, target * rpmToOmega, rate * rpmToOmega * dt);
        engineTorque = Mathf.Lerp(idleTorque, maxTorque, throttle);

        // Сцепление: передаваемый момент min(Mдв, c·Mпредел). Если предел меньше момента двигателя —
        // диск буксует, и обороты маховика и вала сходятся медленнее (пропорционально запасу сцепления).
        float capacity = clutchEngagement * clutchTorqueLimit;
        clutchTorque = Mathf.Min(engineTorque, capacity);
        float grip = clutchRate * Mathf.Min(1f, capacity / Mathf.Max(1f, engineTorque));
        // Тормоз сильнее двигателя: при нажатой педали тяга сцепления ослабевает (двигатель не глохнет).
        grip *= 1f - rearBrake;
        float ratio = CurrentRatio;

        if (grinding && gear != 0)
        {
            // «Хруст»: муфта притягивает вал к шестерне, обороты двигателя подтягиваются к синхронным.
            float sync = Mathf.Clamp(Mathf.Abs(outputShaftOmega * ratio), idle, max);
            engineOmega = Mathf.MoveTowards(engineOmega, sync, grindSyncRate * rpmToOmega * dt);
        }

        if (gear != 0)
        {
            // На передаче входной вал жёстко связан с вторичным: ωвх = ωвых · i.
            inputShaftOmega = outputShaftOmega * ratio;
            float slip = engineOmega - inputShaftOmega;
            float closed = slip * (1f - Mathf.Exp(-grip * dt));
            inputShaftOmega += closed * drivelineShare;
            engineOmega -= closed * (1f - drivelineShare);
            outputShaftOmega = inputShaftOmega / ratio;
            outputShaftOmega *= Mathf.Exp(-coastDecay * (1f - clutchEngagement) * dt);   // выбег с выжатым сцеплением
        }
        else
        {
            // Нейтраль: входной вал вращается сцеплением (лёгкий — почти весь выравнивается на нём), вторичный — выбег.
            float slip = engineOmega - inputShaftOmega;
            inputShaftOmega += slip * (1f - Mathf.Exp(-grip * dt)) * 0.95f;
            inputShaftOmega *= Mathf.Exp(-inputShaftDrag * (1f - clutchEngagement) * dt);
            outputShaftOmega *= Mathf.Exp(-coastDecay * dt);
        }

        // Тормоза: вал кардана гаснет экспоненциально и линейно до нуля.
        if (rearBrake > 0f)
        {
            float decayed = outputShaftOmega * Mathf.Exp(-brakeDecay * rearBrake * dt);
            outputShaftOmega = Mathf.MoveTowards(decayed, 0f, brakeStopRate * rearBrake * dt);
            if (gear != 0) inputShaftOmega = outputShaftOmega * ratio;
        }
        engineOmega = Mathf.Clamp(engineOmega, idle, max);
        rpm = engineOmega / rpmToOmega;
        clutchSlipRpm = (engineOmega - inputShaftOmega) / rpmToOmega;
        countershaftOmega = -inputShaftOmega / countershaftRatio;

        // Момент на колёсах: передаваемый сцеплением × i КПП × iГП, дифференциал делит его поровну.
        float wheelTorque = gear != 0 ? clutchTorque * ratio * finalDrive * (1f - rearBrake) : 0f;
        wheelTorqueLeft = wheelTorque * 0.5f;
        wheelTorqueRight = wheelTorque * 0.5f;

        // Дифференциал: (ωL + ωR) / 2 = ωкардана / iГП; разность — как требует поворот вокруг центра
        // на радиусе Rп = L / tg δ: ωЛ,П = ωср · (1 ± (B/2) / Rп), δ — эквивалентный угол трапеции.
        carrierOmega = outputShaftOmega / finalDrive;
        float split = 0.5f * track * Mathf.Tan(steerAngleMean * Mathf.Deg2Rad) / Mathf.Max(0.1f, wheelbase);
        wheelOmegaLeft = carrierOmega * (1f + split);
        wheelOmegaRight = carrierOmega * (1f - split);
        spiderOmega = (wheelOmegaRight - wheelOmegaLeft) * 0.5f * sideGearTeeth / spiderTeeth;
        frontWheelOmega = carrierOmega;   // передние колёса не ведущие — крутятся как при качении
    }

    // Физический шаг силовой цепочки (FixedUpdate MechanismVehiclePhysics). На входе — настоящие угловые
    // скорости колёс (WheelCollider.rpm), на выходе — моменты на задние колёса wheelTorqueLeft/Right.
    // Кардан и вторичный вал — от колёс: ωкардана = (ωЛ + ωП)/2 · iГП, входной вал = ωкардана · i.
    // Двигатель: I·dω/dt = Mдв(n, газ) − Mтрения − Mсц. Сцепление «замыкается» неявно: момент, который за шаг
    // свёл бы обороты маховика к входному валу, ограничивается пределом c·Mпредел — не хватает предела,
    // диск буксует. Момент на оси Mсц · i · iГП: открытый дифференциал делит пополам, заблокированный
    // добавляет перенос ΔM = k·(ωП − ωЛ) с быстрого колеса на медленное.
    public void StepPhysics(float dt, float omegaLeft, float omegaRight, float omegaFront)
    {
        if (dt <= 0f) return;
        if (torqueCurve == null || torqueCurve.length < 2) torqueCurve = DefaultTorqueCurve(idleRpm, maxRpm);
        float rpmToOmega = 2f * Mathf.PI / 60f;
        float idle = idleRpm * rpmToOmega, max = maxRpm * rpmToOmega;

        wheelOmegaLeft = omegaLeft;
        wheelOmegaRight = omegaRight;
        frontWheelOmega = omegaFront;
        carrierOmega = (omegaLeft + omegaRight) * 0.5f;
        outputShaftOmega = carrierOmega * finalDrive;
        spiderOmega = (omegaRight - omegaLeft) * 0.5f * sideGearTeeth / spiderTeeth;
        float ratio = CurrentRatio;

        // Двигатель: кривая момента × газ (регулятор холостого добавляет газ ниже idle), трение, отсечка.
        float n = engineOmega / rpmToOmega;
        float governor = Mathf.Clamp01((idleRpm * 1.05f - n) / (idleRpm * 0.25f)) * idleThrottle;
        float gas = n >= maxRpm ? 0f : Mathf.Max(throttle, governor);
        float drive = maxTorque * torqueCurve.Evaluate(n) * gas;
        float friction = frictionTorque + frictionPerOmega * engineOmega;
        float net = drive - friction;
        engineTorque = drive;

        // Автосцепление (как центробежное): диск зажимается по мере роста оборотов — на холостых не тянет
        // (машина не ползёт и не глохнет), к idle + launchRpm — полностью. Педаль сцепления — поверх.
        float auto = autoClutch ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(idleRpm * 1.1f, idleRpm + launchRpm, n)) : 1f;
        float capacity = clutchEngagement * auto * clutchTorqueLimit;
        float shaft = outputShaftOmega * ratio;   // входной вал КПП — от колёс

        float transmitted = 0f;
        if (gear != 0)
        {
            if (grinding)
            {
                float sync = Mathf.Clamp(Mathf.Abs(shaft), idle, max);
                engineOmega = Mathf.MoveTowards(engineOmega, sync, grindSyncRate * rpmToOmega * dt);
                clutchLocked = false;
            }
            // Диск замкнут: маховик вращается с валом, на вал идёт весь момент двигателя (Mдв − Mтр, в т.ч.
            // торможение двигателем); инерцию маховика при этом несут колёса. Размыкается, если момент больше
            // предела c·Mпредел. Буксует: на вал — ±предел (трение Кулона), маховик со своей инерцией
            // I·dω/dt = Mдв − Mтр − Mсц; как только обороты маховика и вала сойдутся за шаг — замыкается.
            if (clutchLocked && Mathf.Abs(net) <= capacity && capacity > 1f)
            {
                transmitted = net;
                engineOmega = shaft;
            }
            else
            {
                clutchLocked = false;
                float slip = engineOmega - shaft;
                float plate = capacity > 1f ? Mathf.Sign(slip) * capacity : 0f;   // трение диска
                float next = engineOmega + (net - plate) * dt / engineInertia;
                bool crossed = (next - shaft) * slip <= 0f || slip * lastClutchSlip < 0f;   // сошлись в шаге или вал «проскочил»
                lastClutchSlip = slip;
                if (capacity > 1f && crossed && Mathf.Abs(net) <= capacity)
                {
                    clutchLocked = true;
                    transmitted = net;
                    engineOmega = shaft;
                }
                else
                {
                    transmitted = plate;
                    engineOmega = next;
                }
            }
            inputShaftOmega = shaft;
        }
        else
        {
            clutchLocked = false;
            engineOmega += net * dt / engineInertia;
            float slip = engineOmega - inputShaftOmega;
            inputShaftOmega += slip * (1f - Mathf.Exp(-clutchRate * clutchEngagement * dt)) * 0.95f;
            inputShaftOmega *= Mathf.Exp(-inputShaftDrag * (1f - clutchEngagement) * dt);
        }
        engineOmega = Mathf.Clamp(engineOmega, idle * 0.6f, max * 1.03f);
        rpm = engineOmega / rpmToOmega;
        clutchTorque = Mathf.Abs(transmitted);
        clutchSlipRpm = (engineOmega - inputShaftOmega) / rpmToOmega;
        countershaftOmega = -inputShaftOmega / countershaftRatio;

        axleTorque = gear != 0 ? transmitted * ratio * finalDrive : 0f;
        float transfer = 0f;
        if (diffLocked)   // блокировка: момент с быстрого колеса на медленное, не больше «всего на одно колесо» + запас
        {
            float limit = Mathf.Abs(axleTorque) * 0.5f + diffLockReserve;
            transfer = Mathf.Clamp(diffLockStiffness * (omegaRight - omegaLeft), -limit, limit);
        }
        wheelTorqueLeft = axleTorque * 0.5f + transfer;
        wheelTorqueRight = axleTorque * 0.5f - transfer;
    }

    private void StepAngles(float dt)
    {
        float k = Mathf.Rad2Deg * dt * TimeScale;
        crankAngle = Mathf.Repeat(crankAngle + engineOmega * k, 720f);
        camAngle = crankAngle * 0.5f;   // звёздочка распредвала вдвое больше звёздочки коленвала
        float travel = engineOmega * dt * TimeScale;   // рад коленвала за шаг
        timingChainTravel = Mathf.Repeat(timingChainTravel + travel * crankSprocketRadius, timingChainLength);
        fanBeltTravel = Mathf.Repeat(fanBeltTravel + travel * crankPulleyRadius, fanBeltLength);
        fanAngle = Mathf.Repeat(fanAngle + engineOmega * crankPulleyRadius / fanPulleyRadius * k, 360f);

        inputShaftAngle = Mathf.Repeat(inputShaftAngle + inputShaftOmega * k, 360f);
        countershaftAngle = Mathf.Repeat(countershaftAngle + countershaftOmega * k, 360f);
        outputShaftAngle = Mathf.Repeat(outputShaftAngle + outputShaftOmega * k, 360f);
        // Свободные шестерни вторичного вала: ω = ωвх / iпары; включённая крутится с валом (то же самое).
        for (int i = 0; i < gearOutputAngle.Length; i++)
        {
            gearOutputAngle[i] = Mathf.Repeat(gearOutputAngle[i] + inputShaftOmega / GetRatio(i) * k, 360f);
        }
        // Задний ход: промвал → паразитная (обратно промвалу) → шестерня R (обратно входному валу).
        idlerAngle = Mathf.Repeat(idlerAngle - countershaftOmega / reverseIdlerRatio * k, 360f);
        reverseGearAngle = Mathf.Repeat(reverseGearAngle - inputShaftOmega / reverseRatio * k, 360f);

        // Карданный шарнир с изломом β: tg θ2 = tg θ1 / cos β; второй шарнир в фазе возвращает θ1 на шестерню.
        float t1 = outputShaftAngle * Mathf.Deg2Rad;
        cardanTubeAngle = Mathf.Repeat(Mathf.Atan2(Mathf.Sin(t1), Mathf.Cos(t1) * Mathf.Cos(cardanJointAngle * Mathf.Deg2Rad)) * Mathf.Rad2Deg, 360f);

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
