using UnityEngine;

// ПЗ 12–16: экскаватор. Цепочка шарниров: башня → стрела → рукоять → ковш,
// каждый шарнир — пустой объект, который поворачивается на свой угол в заданных пределах.
// Ход: W/S/A/D. Башня: Z/X (E занята: вход/выход из машины). Стрела: R/F. Рукоять: T/G. Ковш: Y/H.
// Когда ковш повёрнут отверстием вверх, гранулы внутри него «фиксируются» (CargoHolder),
// когда отверстие смотрит вниз — высыпаются. Это надёжнее честной физики сыпучего груза.
// Копание Terrain (доп. задание): скорость растёт с погружением кромки, вынутый грунт виден в ковше
// (купол растёт с soilVolume), при копании и высыпании летят пыль и комья (ParticleSystem создаются в коде).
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
    [SerializeField] private float digRadius = 1.3f;        // радиус пятна копания, м (колоколообразный спад к краю)
    [SerializeField] private float digMaxDepth = 3f;        // глубже нулевого уровня не копаем, м
    [SerializeField] private float digSpeed = 1.6f;         // понижение в центре пятна при полном погружении, м/с
    [SerializeField] private float digFullImmersion = 0.45f; // погружение кромки, при котором скорость полная, м
    [SerializeField] private float digMinFactor = 0.15f;    // доля скорости при едва касающейся кромке
    [SerializeField] private float extractFactor = 1f;      // коэффициент вынимаемого объёма (разрыхление)
    [SerializeField] private float bucketVolume = 1.0f;     // вместимость ковша, м³
    [SerializeField] private float volumePerUnit = 0.02f;   // м³ на единицу груза в счётчике
    [SerializeField] private float dumpRadius = 1.5f;       // пятно подсыпки при высыпании на землю
    [SerializeField] private float dumpRate = 1.5f;         // скорость высыпания, м³/с (куча растёт постепенно)
    [SerializeField] private float dumpSmoothing = 0.25f;   // сглаживание кучи за шаг высыпания (0..1)

    [Header("Отдача: частицы и грунт в ковше")]
    [SerializeField] private Color soilColor = new Color(0.36f, 0.26f, 0.18f);
    [SerializeField] private Color dustColor = new Color(0.62f, 0.52f, 0.40f, 0.55f);
    [SerializeField] private float dustPerCubicMeter = 220f;   // частиц пыли на м³ вынутого/высыпанного грунта
    [SerializeField] private float clumpsPerCubicMeter = 90f;  // комьев на м³
    [SerializeField] private int maxParticlesPerStep = 6;      // не больше столько частиц каждого вида за шаг физики
    [SerializeField] private Vector2 soilFootprint = new Vector2(0.98f, 0.84f); // основание грунта = внутренние габариты ковша X × Z, м
    [SerializeField] private float soilMaxHeight = 0.8f;      // высота горки при полном ковше: кромка 0.7 м + 0.1 м
    [SerializeField] private float soilMinHeight = 0.06f;     // тонкий слой при почти пустом ковше

    private float captureTimer;
    private float soilVolume;      // грунт в ковше, м³
    private bool bucketInGround;
    private bool digging;
    private float dustDebt;        // дробные «долги» частиц между шагами
    private float clumpDebt;
    private float shownFill;       // плавно догоняет soilVolume / bucketVolume

    private ParticleSystem dust;
    private ParticleSystem clumps;
    private Transform soilMound;
    private Renderer soilMoundRenderer;
    private Material dustMaterial;
    private Material soilMaterial;
    private Texture2D dustTexture;
    private Mesh soilMesh;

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
        CreateFeedback();
    }

    private void OnDestroy()
    {
        if (dustMaterial != null) Destroy(dustMaterial);
        if (soilMaterial != null) Destroy(soilMaterial);
        if (dustTexture != null) Destroy(dustTexture);
        if (soilMesh != null) Destroy(soilMesh);
    }

    private void Update()
    {
        // Грунт в ковше: основание всегда во всё дно, высота горки плавно следует за заполнением; пустой ковш — скрыт.
        if (soilMound == null) return;
        float fill = bucketVolume > 0f ? Mathf.Clamp01(soilVolume / bucketVolume) : 0f;
        shownFill = Mathf.MoveTowards(shownFill, fill, Time.deltaTime * 2.5f);
        bool visible = shownFill > 0.01f;
        if (soilMoundRenderer.enabled != visible) soilMoundRenderer.enabled = visible;
        if (!visible) return;
        float height = Mathf.Lerp(soilMinHeight, soilMaxHeight, shownFill);
        soilMound.localScale = new Vector3(soilFootprint.x, height, soilFootprint.y);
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
        float immersion = terrain.GetHeight(tip) - tip.y;
        bucketInGround = immersion > 0.05f;
        bool scooping = bucketInput > 0f || stickInput > 0f;
        float free = bucketVolume - soilVolume;
        if (!bucketInGround || !scooping || free <= 0.001f) return;

        // Чем глубже кромка, тем быстрее идёт грунт: едва касаясь — digMinFactor, при digFullImmersion — полная скорость.
        float factor = Mathf.Lerp(digMinFactor, 1f, Mathf.Clamp01(immersion / digFullImmersion));
        float floor = Mathf.Max(tip.y, terrain.ZeroLevel - digMaxDepth);
        float removed = terrain.Dig(tip, digRadius, digSpeed * factor * dt, floor);
        float taken = Mathf.Min(removed * extractFactor, free);
        soilVolume += taken;
        digging = removed > 0f;
        if (digging)
        {
            Vector3 surfacePoint = new Vector3(tip.x, terrain.GetHeight(tip) + 0.1f, tip.z);
            Vector3 throwDir = (Vector3.up * 1.5f - turret.forward * 0.6f).normalized;
            EmitSoil(surfacePoint, throwDir, taken, 0.6f);
        }
    }

    // Ковш перевёрнут над землёй — грунт постепенно (dumpRate) высыпается и насыпает плавную кучу под ковшом.
    // Если ковш над кузовом самосвала — грунт идёт в кузов (до его вместимости), остаток — на землю сбоку от кузова.
    private void DumpSoil(float dt)
    {
        DeformableTerrain terrain = DeformableTerrain.Instance;
        if (soilVolume <= 0f) return;
        Vector3 point = bucket.TransformPoint(bucketCargo != null ? bucketCargo.zoneCenter : Vector3.zero);
        Vector3 mouth = bucket.TransformPoint(new Vector3(0f, -0.76f, 0.45f));
        float portion = Mathf.Min(soilVolume, dumpRate * dt);

        DumpTruckController truck = DumpTruckController.FindBedBelow(mouth);
        if (truck != null)
        {
            float accepted = truck.AddSoil(portion);
            soilVolume -= accepted;
            float rest = portion - accepted;
            if (rest > 0f && terrain != null)
            {
                Vector3 beside = truck.PointBesideBed(mouth, dumpRadius);
                float laidBeside = terrain.Deposit(beside, dumpRadius, rest);
                soilVolume -= laidBeside;
            }
            EmitSoil(mouth, Vector3.down, portion, 0.35f);
            if (soilVolume < 0.001f) soilVolume = 0f;
            return;
        }

        if (terrain == null) return;
        float laid = terrain.Deposit(point, dumpRadius, portion);
        if (laid > 0f)
        {
            terrain.Smooth(point, dumpRadius * 1.3f, dumpSmoothing);
            soilVolume -= laid;
            EmitSoil(mouth, Vector3.down, laid, 0.35f);
        }
        if (soilVolume < 0.001f) soilVolume = 0f;
    }

    // ---------- Частицы ----------

    private void CreateFeedback()
    {
        // Мягкое круглое пятно для пыли — текстура создаётся в коде.
        const int n = 32;
        dustTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
        dustTexture.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                dustTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        dustTexture.Apply();

        Shader spriteShader = Shader.Find("Sprites/Default");   // всегда в сборке, альфа-смешивание и цвет вершин
        Shader litShader = Shader.Find("Standard");
        if (spriteShader != null)
        {
            dustMaterial = new Material(spriteShader);
            dustMaterial.mainTexture = dustTexture;
        }
        if (litShader != null)
        {
            soilMaterial = new Material(litShader);
            soilMaterial.color = soilColor;
            soilMaterial.SetFloat("_Glossiness", 0.15f);
        }

        dust = CreateParticles("SoilDust", dustMaterial, null, 200);
        if (dust != null)
        {
            ParticleSystem.MainModule main = dust.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startColor = dustColor;
            main.gravityModifier = -0.02f;   // пыль слегка всплывает
            ParticleSystem.SizeOverLifetimeModule sizeOverLife = dust.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            ParticleSystem.ColorOverLifetimeModule colorOverLife = dust.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = fade;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = dust.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2f;
        }

        Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        clumps = CreateParticles("SoilClumps", soilMaterial, cube, 120);
        if (clumps != null)
        {
            ParticleSystem.MainModule main = clumps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.18f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1f;
            ParticleSystem.CollisionModule collision = clumps.collision;   // комья падают на землю, а не сквозь неё
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.bounce = 0.15f;
            collision.dampen = 0.6f;
            collision.lifetimeLoss = 0.2f;
        }

        // Грунт в ковше: сплюснутая сфера без коллайдера (не мешает CargoHolder и физике ковша).
        if (bucket != null)
        {
            GameObject mound = new GameObject("SoilInBucket");
            mound.transform.SetParent(bucket, false);
            // Основание — на внутренней поверхности BucketBack (y = −0.03), центр дна по Z = 0.45.
            // Поворот 180° вокруг X: «верх» меша (+Y) смотрит в открытую сторону ковша (локальная −Y);
            // по Z меш симметричен, поэтому разворот по Z не важен.
            mound.transform.localPosition = new Vector3(0f, -0.03f, 0.45f);
            mound.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
            soilMesh = BuildSoilMesh();
            mound.AddComponent<MeshFilter>().sharedMesh = soilMesh;
            MeshRenderer meshRenderer = mound.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = soilMaterial;
            meshRenderer.enabled = false;
            soilMound = mound.transform;
            soilMoundRenderer = meshRenderer;
        }
    }

    // Используется и для грунта в кузове самосвала. Низкополигональная горка грунта: основание 1×1 в плоскости y = 0 (x, z от −0.5 до 0.5), высота ≤ 1.
    // Верх — сетка с куполом и детерминированным шумом, по периметру — бортики до основания, снизу — плоское дно.
    // Плоское затенение: у каждого треугольника свои вершины.
    public static Mesh BuildSoilMesh()
    {
        const int n = 7;   // клеток по стороне
        float[,] h = new float[n + 1, n + 1];
        System.Random random = new System.Random(17);
        for (int z = 0; z <= n; z++)
        {
            for (int x = 0; x <= n; x++)
            {
                float u = x / (float)n * 2f - 1f, v = z / (float)n * 2f - 1f;
                float dome = (1f - u * u) * (1f - v * v);
                float noise = ((float)random.NextDouble() - 0.5f) * 2f;
                h[z, x] = Mathf.Clamp(0.3f + 0.6f * dome + 0.1f * noise, 0.05f, 1f);   // у стенок грунт тоже лежит
            }
        }

        System.Collections.Generic.List<Vector3> verts = new System.Collections.Generic.List<Vector3>();
        System.Collections.Generic.List<int> tris = new System.Collections.Generic.List<int>();
        System.Func<int, int, Vector3> top = (x, z) => new Vector3(x / (float)n - 0.5f, h[z, x], z / (float)n - 0.5f);
        System.Action<Vector3, Vector3, Vector3> tri = (a, b, c) =>
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        };
        System.Action<Vector3, Vector3, Vector3, Vector3> quad = (a, b, c, d) => { tri(a, b, c); tri(a, c, d); };   // обход по часовой, если смотреть снаружи

        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                Vector3 a = top(x, z), b = top(x, z + 1), c = top(x + 1, z + 1), d = top(x + 1, z);
                if (((x + z) & 1) == 0) quad(a, b, c, d);
                else { tri(a, b, d); tri(b, c, d); }   // чередуем диагонали — неровнее на вид
            }
        }
        for (int i = 0; i < n; i++)
        {
            Vector3 a, b;
            a = top(i, 0); b = top(i + 1, 0);           // бортик z = −0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
            a = top(i + 1, n); b = top(i, n);           // бортик z = +0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
            a = top(0, i + 1); b = top(0, i);           // бортик x = −0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
            a = top(n, i); b = top(n, i + 1);           // бортик x = +0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
        }
        quad(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f));   // дно

        Mesh mesh = new Mesh();
        mesh.name = "SoilInBucket (runtime)";
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private ParticleSystem CreateParticles(string name, Material material, Mesh mesh, int maxParticles)
    {
        if (material == null) return null;
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // частицы не едут вместе с машиной
        main.maxParticles = maxParticles;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;                                     // испускаем вручную через Emit
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystemRenderer psRenderer = go.GetComponent<ParticleSystemRenderer>();
        psRenderer.sharedMaterial = material;
        if (mesh != null)
        {
            psRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            psRenderer.mesh = mesh;
        }
        ps.Play();
        return ps;
    }

    // Испускает пыль и комья пропорционально объёму грунта; spread — разброс скорости, м/с на единицу.
    private void EmitSoil(Vector3 position, Vector3 direction, float volume, float spread)
    {
        dustDebt = Mathf.Min(dustDebt + volume * dustPerCubicMeter, maxParticlesPerStep);
        clumpDebt = Mathf.Min(clumpDebt + volume * clumpsPerCubicMeter, maxParticlesPerStep);
        Emit(dust, ref dustDebt, position, direction * 0.8f, spread * 1.5f, 0.35f);
        Emit(clumps, ref clumpDebt, position, direction * 2.2f, spread * 2f, 0.25f);
    }

    private static void Emit(ParticleSystem ps, ref float debt, Vector3 position, Vector3 velocity, float spread, float jitter)
    {
        if (ps == null) { debt = 0f; return; }
        int count = Mathf.FloorToInt(debt);
        if (count <= 0) return;
        debt -= count;
        ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = position + Random.insideUnitSphere * jitter;
            p.velocity = velocity + Random.insideUnitSphere * spread;
            ps.Emit(p, 1);
        }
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
            DumpSoil(dt);
        }
    }
}
