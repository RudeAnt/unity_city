using UnityEngine;

// Экскаватор (SM_Veh_Excavator_01). W/S, A/D — гусеницы; Z/X — башня; R/F — стрела; T/G — рукоять; Y/H — ковш.
// Углы шарниров — смещения от позы модели «как в префабе» (0° = поза покоя из пака).
// Копание: пока кромка ковша под поверхностью и игрок загребает (Y — ковш на себя, G — рукоять на себя),
// SiteTerrainSurface.Excavate понижает рельеф, а вынутый объём копится в ковше (виден горкой грунта).
// Если ковш перевёрнут отверстием вниз — грунт высыпается: в кузов самосвала под ковшом, иначе на землю кучей.
// Песок, камни и кирпичи ковш держит через BulkCargoZone, пока смотрит отверстием вверх.
public class ExcavatorVehicle : TrackedChassis
{
    [Header("Шарниры")]
    public Transform turret;
    public Transform boom;
    public Transform stick;
    public Transform bucket;
    public BulkCargoZone bucketCargo;

    [Header("Углы (смещения от позы покоя), °")]
    public float swingAngle;
    public float boomOffset;
    public float stickOffset;
    public float bucketOffset;
    public float boomMin = -36f, boomMax = 28f;
    public float stickMin = -65f, stickMax = 45f;
    public float bucketMin = -135f, bucketMax = 25f;

    [Header("Скорости, °/с")]
    public float swingSpeed = 35f;
    public float boomSpeed = 22f;
    public float stickSpeed = 30f;
    public float bucketSpeed = 55f;

    [Header("Геометрия ковша (в координатах Bucket)")]
    public Vector3 toothLocal = new Vector3(0f, -0.45f, -2.05f);
    public Vector3 bellyLocal = new Vector3(0f, -1.15f, -0.85f);
    public Vector3 mouthLocal = new Vector3(0f, 0.96f, -0.28f);   // направление, в котором смотрит отверстие
    public Vector3 moundCenterLocal = new Vector3(0f, -0.65f, -0.95f);       // центр горки грунта в ковше
    public Vector3 moundSize = new Vector3(1.25f, 0.55f, 1.35f);   // основание x, высота y, глубина z

    [Header("Захват груза")]
    public float captureUpness = 0.45f;
    public float releaseUpness = 0.1f;

    [Header("Копание и высыпание")]
    [SerializeField] private float digRadius = 1.3f;
    [SerializeField] private float digSpeed = 1.6f;
    [SerializeField] private float digFullImmersion = 0.45f;
    [SerializeField] private float digMinFactor = 0.15f;
    [SerializeField] private float digMaxDepth = 3f;
    [SerializeField] private float bucketVolume = 1.2f;
    [SerializeField] private float dumpRadius = 1.5f;
    [SerializeField] private float dumpRate = 1.5f;
    [SerializeField] private float dumpSmoothing = 0.25f;
    [SerializeField] private float volumePerUnit = 0.02f;

    private float soilVolume, shownFill, captureTimer;
    private bool bucketInGround, digging;
    private Transform mound;
    private Renderer moundRenderer;
    private Mesh moundMesh;
    private SoilParticleEmitter particles;

    public float SoilVolume { get { return soilVolume; } }
    public bool IsDigging { get { return digging; } }
    public bool IsBucketInGround { get { return bucketInGround; } }
    public Vector3 ToothPosition { get { return bucket != null ? bucket.TransformPoint(toothLocal) : transform.position; } }
    public Vector3 DigContactPosition
    {
        get
        {
            if (bucket == null) return transform.position;
            Vector3 tooth = bucket.TransformPoint(toothLocal);
            Vector3 belly = bucket.TransformPoint(bellyLocal);
            return belly.y < tooth.y ? belly : tooth;
        }
    }
    public float MouthUpness { get { return bucket != null ? Vector3.Dot(bucket.TransformDirection(mouthLocal).normalized, Vector3.up) : 0f; } }
    public bool MoundVisible { get { return moundRenderer != null && moundRenderer.enabled; } }

    public override string ControlsSummary
    {
        get
        {
            return "W/S, A/D — ход\nZ/X — башня влево/вправо\nR/F — стрела вверх/вниз\nT/G — рукоять от себя/к себе\nY/H — ковш зачерпнуть/высыпать\n(копать: опустить ковш в землю и Y или G)";
        }
    }

    public override string StatusLine
    {
        get
        {
            string text = "грунт в ковше: " + soilVolume.ToString("0.00") + " / " + bucketVolume.ToString("0.0") + " м³";
            if (digging) text += "\nкопает";
            else if (bucketInGround) text += "\nковш в земле: Y/G — копать";
            int held = (bucketCargo != null ? bucketCargo.LockedCount : 0);
            if (held > 0) text += "\nв ковше предметов: " + held;
            return text;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        particles = gameObject.AddComponent<SoilParticleEmitter>();
        ApplyPose();
        CreateMound();
    }

    private void OnDestroy()
    {
        if (moundMesh != null) Destroy(moundMesh);
    }

    private void CreateMound()
    {
        if (bucket == null) return;
        GameObject go = new GameObject("SoilInBucket");
        go.transform.SetParent(bucket, false);
        go.transform.localPosition = moundCenterLocal;
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, mouthLocal);
        moundMesh = SoilParticleEmitter.BuildMoundMesh();
        go.AddComponent<MeshFilter>().sharedMesh = moundMesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = particles.SoilMaterial;
        r.enabled = false;
        mound = go.transform;
        moundRenderer = r;
    }

    private void Update()
    {
        if (mound == null) return;
        float fill = bucketVolume > 0f ? Mathf.Clamp01(soilVolume / bucketVolume) : 0f;
        shownFill = Mathf.MoveTowards(shownFill, fill, Time.deltaTime * 2.5f);
        bool visible = shownFill > 0.01f;
        if (moundRenderer.enabled != visible) moundRenderer.enabled = visible;
        if (visible) mound.localScale = new Vector3(moundSize.x, Mathf.Lerp(0.06f, moundSize.y, shownFill), moundSize.z);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        DriveTracks(ReadAxis(KeyCode.W, KeyCode.S), ReadAxis(KeyCode.D, KeyCode.A));

        float swing = ReadAxis(KeyCode.X, KeyCode.Z);
        float boomIn = ReadAxis(KeyCode.R, KeyCode.F);
        float stickIn = ReadAxis(KeyCode.G, KeyCode.T);
        float bucketIn = ReadAxis(KeyCode.Y, KeyCode.H);
        if (swing != 0f || boomIn != 0f || stickIn != 0f || bucketIn != 0f)
        {
            swingAngle += swing * swingSpeed * dt;
            boomOffset = Mathf.Clamp(boomOffset + boomIn * boomSpeed * dt, boomMin, boomMax);
            stickOffset = Mathf.Clamp(stickOffset + stickIn * stickSpeed * dt, stickMin, stickMax);
            bucketOffset = Mathf.Clamp(bucketOffset + bucketIn * bucketSpeed * dt, bucketMin, bucketMax);
            ApplyPose();
        }
        UpdateDigging(dt, bucketIn, stickIn);
        UpdateBucketCargo(dt);
    }

    private void ApplyPose()
    {
        if (turret != null) turret.localRotation = Quaternion.Euler(0f, swingAngle, 0f);
        if (boom != null) boom.localRotation = Quaternion.Euler(-boomOffset, 0f, 0f);
        if (stick != null) stick.localRotation = Quaternion.Euler(stickOffset, 0f, 0f);
        if (bucket != null) bucket.localRotation = Quaternion.Euler(bucketOffset, 0f, 0f);
    }

    // Кромка в грунте + загребание → рельеф понижается, объём переходит в ковш.
    private void UpdateDigging(float dt, float bucketIn, float stickIn)
    {
        digging = false;
        bucketInGround = false;
        SiteTerrainSurface terrain = SiteTerrainSurface.Instance;
        if (terrain == null || bucket == null) return;
        Vector3 tip = DigContactPosition;
        if (!terrain.Contains(tip, 0f)) return;

        float immersion = terrain.GetHeight(tip) - tip.y;
        bucketInGround = immersion > 0.05f;
        float free = bucketVolume - soilVolume;
        if (!bucketInGround || (bucketIn <= 0f && stickIn <= 0f) || free <= 0.001f) return;

        float factor = Mathf.Lerp(digMinFactor, 1f, Mathf.Clamp01(immersion / digFullImmersion));
        float floor = Mathf.Max(tip.y, terrain.ZeroLevel - digMaxDepth);
        float removed = terrain.Excavate(tip, digRadius, digSpeed * factor * dt, floor);
        float taken = Mathf.Min(removed, free);
        soilVolume += taken;
        digging = removed > 0f;
        if (digging)
        {
            Vector3 surface = new Vector3(tip.x, terrain.GetHeight(tip) + 0.1f, tip.z);
            particles.Burst(surface, Vector3.up * 1.5f - turret.forward * 0.6f, taken, 0.6f);
        }
    }

    // Ковш отверстием вниз над землёй: сыплем груз и грунт.
    private void DumpSoil(float dt)
    {
        if (soilVolume <= 0f) return;
        SiteTerrainSurface terrain = SiteTerrainSurface.Instance;
        Vector3 mouth = ToothPosition;
        Vector3 bucketCenter = bucket != null ? bucket.TransformPoint(moundCenterLocal) : mouth;
        float portion = Mathf.Min(soilVolume, dumpRate * dt);

        DumpTruckVehicle truck = DumpTruckVehicle.FindTrayUnder(bucketCenter) ?? DumpTruckVehicle.FindTrayUnder(mouth);
        if (truck != null)
        {
            float accepted = truck.ReceiveSoil(portion);
            soilVolume -= accepted;
            float rest = portion - accepted;
            if (rest > 0f && terrain != null) soilVolume -= terrain.PourSoil(truck.PointBesideTray(mouth, dumpRadius), dumpRadius, rest);
            particles.Burst(mouth, Vector3.down, portion, 0.35f);
        }
        else if (terrain != null)
        {
            float laid = terrain.PourSoil(bucketCenter, dumpRadius, portion);
            if (laid > 0f)
            {
                terrain.SmoothArea(bucketCenter, dumpRadius * 1.3f, dumpSmoothing);
                soilVolume -= laid;
                particles.Burst(mouth, Vector3.down, laid, 0.35f);
            }
        }
        if (soilVolume < 0.001f) soilVolume = 0f;
    }

    private void UpdateBucketCargo(float dt)
    {
        if (bucket == null || bucketCargo == null) return;
        float upness = MouthUpness;
        if (upness > captureUpness)
        {
            captureTimer -= dt;
            if (captureTimer <= 0f) { captureTimer = 0.15f; bucketCargo.LockItemsInside(); }
        }
        else if (upness < releaseUpness && !bucketInGround)
        {
            if (bucketCargo.LockedCount > 0) bucketCargo.ReleaseItems(Vector3.zero);
            DumpSoil(dt);
        }
    }
}
