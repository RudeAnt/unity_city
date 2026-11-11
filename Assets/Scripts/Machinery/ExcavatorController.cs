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

    private float captureTimer;

    public override string MachineType { get { return "excavator"; } }
    public override float ToolValue { get { return boomAngle; } }
    public override string ToolLabel { get { return "стрела, °"; } }
    public override int LoadCount { get { return bucketCargo != null ? bucketCargo.HeldCount : 0; } }

    public override string ControlsHelp
    {
        get
        {
            return "W/S — вперёд/назад,  A/D — поворот\n" +
                   "Z/X — поворот башни влево/вправо\n" +
                   "R/F — стрела вверх/вниз\n" +
                   "T/G — рукоять от себя/к себе\n" +
                   "Y/H — ковш зачерпнуть/высыпать";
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

        UpdateBucketCargo(dt);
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
        else if (upness < releaseUpness && bucketCargo.HeldCount > 0)
        {
            bucketCargo.ReleaseAll(Vector3.zero);
        }
    }
}
