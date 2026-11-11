using UnityEngine;

// ПЗ 12–16: экскаватор. Цепочка шарниров: башня → стрела → рукоять → ковш,
// каждый шарнир — пустой объект, который поворачивается на свой угол в заданных пределах.
// Ход: W/S/A/D. Башня: Z/X (E занята: вход/выход из машины). Стрела: R/F. Рукоять: T/G. Ковш: Y/H.
// Когда ковш повёрнут отверстием вверх, гранулы внутри него «фиксируются» (CargoHolder),
// когда отверстие смотрит вниз — высыпаются. Это надёжнее честной физики сыпучего груза.
public class ExcavatorController : TrackedMachine
{
    [Header("Шарниры")]
    public Transform turret;
    public Transform boom;
    public Transform stick;
    public Transform bucket;
    public CargoHolder bucketCargo;

    [Header("Скорости, °/с")]
    public float swingSpeed = 40f;
    public float boomSpeed = 25f;
    public float stickSpeed = 35f;
    public float bucketSpeed = 60f;

    [Header("Пределы углов, °")]
    public float boomMin = -20f;
    public float boomMax = 65f;
    public float stickMin = 20f;
    public float stickMax = 140f;
    public float bucketMin = -40f;
    public float bucketMax = 150f;

    [Header("Начальная поза, °")]
    public float swingAngle = 0f;
    public float boomAngle = 30f;     // подъём стрелы над горизонтом
    public float stickAngle = 95f;    // сгиб рукояти относительно стрелы
    public float bucketAngle = 20f;   // поворот ковша относительно рукояти

    [Header("Захват груза ковшом")]
    public float captureUpness = 0.5f;   // отверстие ковша смотрит вверх сильнее этого — держим груз
    public float releaseUpness = 0.1f;   // слабее этого — высыпаем
    public float captureInterval = 0.15f;

    [Header("Копание рельефа (доп. задание, Terrain)")]
    [SerializeField] private Vector3 toothLocal = new Vector3(0f, -0.85f, 0.9f); // кромка ковша в координатах ковша
    [SerializeField] private float digRadius = 0.7f;        // радиус пятна копания, м
    [SerializeField] private float digMaxDepth = 3f;        // глубже нулевого уровня не копаем, м
    [SerializeField] private float digSpeed = 0.9f;         // скорость копания: понижение в центре пятна, м/с
    [SerializeField] private float extractFactor = 1f;      // коэффициент вынимаемого объёма (разрыхление)
    [SerializeField] private float bucketVolume = 0.8f;     // вместимость ковша, м³
    [SerializeField] private float volumePerUnit = 0.02f;   // м³ на единицу груза в счётчике
    [SerializeField] private float dumpRadius = 0.9f;       // пятно подсыпки при высыпании на землю

    private float captureTimer;
    private float soilVolume;      // грунт в ковше, м³
    private bool bucketInGround;
    private bool digging;

    public float SoilVolume { get { return soilVolume; } }
    public bool IsBucketInGround { get { return bucketInGround; } }
    public bool IsDigging { get { return digging; } }
    public Vector3 ToothPosition { get { return bucket != null ? bucket.TransformPoint(toothLocal) : transform.position; } }
    public override string StatusText
    {
        get
        {
            string text = "грунт в ковше: " + soilVolume.ToString("0.00") + " / " + bucketVolume.ToString("0.0") + " м³";
            if (digging) text += "\nкопает";
            else if (bucketInGround) text += "\nковш в грунте: Y/G — копать";
            return text;
        }
    }

    public override string MachineType { get { return "excavator"; } }
    public override float ToolValue { get { return boomAngle; } }
    public override string ToolLabel { get { return "стрела, °"; } }
    public override int LoadCount { get { return (bucketCargo != null ? bucketCargo.HeldCount : 0) + Mathf.RoundToInt(soilVolume / volumePerUnit); } }

    public override string ControlsHelp
    {
        get
        {
            return "W/S — вперёд/назад,  A/D — поворот\n" +
                   "Z/X — поворот башни влево/вправо\n" +
                   "R/F — стрела вверх/вниз\n" +
                   "T/G — рукоять от себя/к себе\n" +
                   "Y/H — ковш зачерпнуть/высыпать (в грунте Y/G — копать)";
        }
    }

    protected override void Awake()
    {
        base.Awake();
        ApplyPose();
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        DriveTracks(KeyAxis(KeyCode.W, KeyCode.S), KeyAxis(KeyCode.D, KeyCode.A));

        float swingInput = KeyAxis(KeyCode.X, KeyCode.Z);
        float boomInput = KeyAxis(KeyCode.R, KeyCode.F);
        float stickInput = KeyAxis(KeyCode.G, KeyCode.T);
        float bucketInput = KeyAxis(KeyCode.Y, KeyCode.H);

        // Шарниры трогаем, только когда что-то нажато: лишние изменения Transform заставляют
        // физику заново пересчитывать коллайдеры стрелы и ковша.
        if (swingInput != 0f || boomInput != 0f || stickInput != 0f || bucketInput != 0f)
        {
            swingAngle += swingInput * swingSpeed * dt;
            boomAngle = Mathf.Clamp(boomAngle + boomInput * boomSpeed * dt, boomMin, boomMax);
            stickAngle = Mathf.Clamp(stickAngle + stickInput * stickSpeed * dt, stickMin, stickMax);
            bucketAngle = Mathf.Clamp(bucketAngle + bucketInput * bucketSpeed * dt, bucketMin, bucketMax);
            ApplyPose();
        }

        UpdateDigging(dt, bucketInput, stickInput);
        UpdateBucketCargo(dt);
    }

    // Пока кромка ковша в грунте и ковш/рукоять загребают (Y или G), рельеф под ковшом понижается,
    // вынутый объём переходит в ковш. Глубже digMaxDepth и вне Terrain не копаем.
    private void UpdateDigging(float dt, float bucketInput, float stickInput)
    {
        digging = false;
        bucketInGround = false;
        DeformableTerrain terrain = DeformableTerrain.Instance;
        if (terrain == null || bucket == null) return;

        Vector3 tip = ToothPosition;
        if (!terrain.Contains(tip, 0f)) return;
        bucketInGround = tip.y < terrain.GetHeight(tip) - 0.05f;
        bool scooping = bucketInput > 0f || stickInput > 0f;
        float free = bucketVolume - soilVolume;
        if (!bucketInGround || !scooping || free <= 0.001f) return;

        float floor = Mathf.Max(tip.y, terrain.ZeroLevel - digMaxDepth);
        float removed = terrain.Dig(tip, digRadius, digSpeed * dt, floor);
        soilVolume += Mathf.Min(removed * extractFactor, free);
        digging = removed > 0f;
    }

    // Ковш перевёрнут над землёй — грунт высыпается и подсыпает рельеф под ковшом.
    private void DumpSoil()
    {
        DeformableTerrain terrain = DeformableTerrain.Instance;
        if (terrain == null || soilVolume <= 0f) return;
        Vector3 point = bucket.TransformPoint(bucketCargo != null ? bucketCargo.zoneCenter : Vector3.zero);
        soilVolume -= terrain.Deposit(point, dumpRadius, soilVolume);
        if (soilVolume < 0.001f) soilVolume = 0f;
    }

    private void ApplyPose()
    {
        // Положительный поворот вокруг оси X в Unity наклоняет «вперёд-вниз», поэтому подъём стрелы — с минусом.
        if (turret != null) turret.localRotation = Quaternion.Euler(0f, swingAngle, 0f);
        if (boom != null) boom.localRotation = Quaternion.Euler(-boomAngle, 0f, 0f);
        if (stick != null) stick.localRotation = Quaternion.Euler(stickAngle, 0f, 0f);
        if (bucket != null) bucket.localRotation = Quaternion.Euler(bucketAngle, 0f, 0f);
    }

    private void UpdateBucketCargo(float dt)
    {
        if (bucket == null || bucketCargo == null) return;

        // Отверстие ковша направлено вдоль его локальной оси -Y.
        float upness = Vector3.Dot(-bucket.up, Vector3.up);

        if (upness > captureUpness)
        {
            captureTimer -= dt;
            if (captureTimer <= 0f)
            {
                captureTimer = captureInterval;
                bucketCargo.CaptureInside();
            }
        }
        else if (upness < releaseUpness && !bucketInGround)
        {
            if (bucketCargo.HeldCount > 0) bucketCargo.ReleaseAll(Vector3.zero);
            DumpSoil();
        }
    }
}
