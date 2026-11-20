using UnityEngine;

// ПЗ 12–16, доп. задание: изменяемый рельеф стройплощадки на Unity Terrain.
// При старте сцены делает рабочую копию TerrainData (Instantiate) и подставляет её в Terrain и TerrainCollider:
// исходный ассет никогда не меняется, поэтому после выхода из Play рельеф снова исходный.
// Техника вызывает Dig / Deposit / CutAbove / Smooth — меняется карта высот в памяти (heights),
// в TerrainData уходит только изменённое окно (SetHeightsDelayLOD), а SyncHeightmap (LOD и коллайдер)
// вызывается раз в несколько кадров. Края (frozenBorder отсчётов) не меняются — рельеф стыкуется с землёй
// города; копать можно не глубже maxDigDepth ниже нулевого уровня; крутизна откосов ограничена (maxSlopeDegrees).
// Окраска: в рабочую копию добавляется второй TerrainLayer (тёмный влажный грунт, текстура создаётся в коде),
// его вес в альфамапе растёт с глубиной ямы; свежая куча подкрашивается слабее. Альфамап обновляется
// только в изменённом окне и только вместе с SyncHeightmap.
[RequireComponent(typeof(Terrain))]
public class DeformableTerrain : MonoBehaviour
{
    public static DeformableTerrain Instance { get; private set; }

    [Header("Ограничения")]
    [SerializeField] private float maxDigDepth = 3f;         // м ниже нулевого уровня
    [SerializeField] private float maxFillHeight = 3f;       // м выше нулевого уровня
    [SerializeField] private int frozenBorder = 4;           // отсчёты по краю, которые не меняются
    [SerializeField] private float maxSlopeDegrees = 38f;    // самый крутой откос ямы или кучи
    [SerializeField] private int relaxIterations = 4;        // проходов «осыпания» откосов за кадр
    [SerializeField] private int relaxMargin = 6;            // на сколько отсчётов вокруг правки осыпается грунт

    [Header("Синхронизация с TerrainData")]
    [SerializeField] private int syncEveryFrames = 4;        // SyncHeightmap не чаще, чем раз в столько кадров

    [Header("Окраска по глубине (второй слой)")]
    [SerializeField] private bool paintByDepth = true;
    [SerializeField] private int alphamapResolution = 128;   // 60 м / 128 ≈ 0.47 м на тексель
    [SerializeField] private float wetFullDepth = 0.6f;      // на этой глубине ниже нулевого уровня — полностью тёмный грунт
    [SerializeField] private float pileTint = 0.45f;         // доля тёмного слоя на свежей куче
    [SerializeField] private float pileTintHeight = 0.4f;    // высота кучи, на которой подкраска максимальна
    [SerializeField] private Color wetSoilColor = new Color(0.33f, 0.24f, 0.17f);

    private Terrain terrain;
    private TerrainCollider terrainCollider;
    private TerrainData originalData;
    private TerrainData workData;

    private float[,] heights;            // [z, x], нормированные 0..1 — копия карты высот в памяти
    private int resolution;
    private Vector3 origin;
    private Vector3 size;
    private float cellX;
    private float cellZ;
    private float zeroLevel;             // мировая высота нулевого уровня (исходная поверхность)
    private float minNorm;
    private float maxNorm;
    private float maxStepNorm;           // наибольшая разница высот соседних отсчётов

    private bool dirty;
    private int dirtyMinX, dirtyMinZ, dirtyMaxX, dirtyMaxZ;
    private int relaxFramesLeft;
    private bool needsSync;
    private int framesSinceSync;
    private int syncCount;

    private TerrainLayer wetLayer;
    private Texture2D wetTexture;
    private int alphaRes;
    private bool alphaDirty;
    private int alphaMinX, alphaMinZ, alphaMaxX, alphaMaxZ;   // окно в отсчётах карты высот

    public TerrainData OriginalData { get { return originalData; } }
    public TerrainData WorkData { get { return workData; } }
    public float ZeroLevel { get { return zeroLevel; } }
    public float MinHeight { get { return origin.y + minNorm * size.y; } }
    public float MaxHeight { get { return origin.y + maxNorm * size.y; } }
    public float MaxDigDepth { get { return maxDigDepth; } }
    public int SyncCount { get { return syncCount; } }
    public float CellArea { get { return cellX * cellZ; } }

    private void Awake()
    {
        Instance = this;
        terrain = GetComponent<Terrain>();
        terrainCollider = GetComponent<TerrainCollider>();
        originalData = terrain.terrainData;
        if (originalData == null)
        {
            Debug.LogError("DeformableTerrain: у Terrain нет TerrainData.");
            enabled = false;
            return;
        }

        // Рабочая копия: все правки — только в ней, ассет на диске не трогаем.
        workData = Instantiate(originalData);
        workData.name = originalData.name + " (рабочая копия)";
        terrain.terrainData = workData;
        if (terrainCollider != null) terrainCollider.terrainData = workData;

        resolution = workData.heightmapResolution;
        size = workData.size;
        origin = transform.position;
        cellX = size.x / (resolution - 1);
        cellZ = size.z / (resolution - 1);
        heights = workData.GetHeights(0, 0, resolution, resolution);

        zeroLevel = origin.y + heights[0, 0] * size.y;
        minNorm = Mathf.Clamp01((zeroLevel - maxDigDepth - origin.y) / size.y);
        maxNorm = Mathf.Clamp01((zeroLevel + maxFillHeight - origin.y) / size.y);
        maxStepNorm = Mathf.Tan(maxSlopeDegrees * Mathf.Deg2Rad) * Mathf.Min(cellX, cellZ) / size.y;

        SetupWetLayer();
    }

    // Второй слой «влажный грунт» — только в рабочей копии, на диск ничего не пишется.
    private void SetupWetLayer()
    {
        TerrainLayer[] layers = workData.terrainLayers;
        if (!paintByDepth || layers == null || layers.Length == 0 || layers[0] == null) return;

        const int n = 64;
        wetTexture = new Texture2D(n, n, TextureFormat.RGBA32, true);
        wetTexture.name = "WetSoil (runtime)";
        Color[] pixels = new Color[n * n];
        System.Random random = new System.Random(5);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n * Mathf.PI * 2f, v = y / (float)n * Mathf.PI * 2f;
                float noise = 0.5f * Mathf.Sin(u * 4f + Mathf.Cos(v * 3f)) * Mathf.Cos(v * 2f)
                            + 0.5f * ((float)random.NextDouble() - 0.5f) * 2f;
                Color c = wetSoilColor * (0.85f + 0.15f * noise);
                c.a = 1f;
                pixels[y * n + x] = c;
            }
        }
        wetTexture.SetPixels(pixels);
        wetTexture.wrapMode = TextureWrapMode.Repeat;
        wetTexture.Apply(true);

        wetLayer = new TerrainLayer();
        wetLayer.name = "WetSoil (runtime)";
        wetLayer.diffuseTexture = wetTexture;
        wetLayer.tileSize = layers[0].tileSize;
        wetLayer.smoothness = 0.35f;   // влажный грунт слегка блестит

        workData.terrainLayers = new TerrainLayer[] { layers[0], wetLayer };
        workData.alphamapResolution = Mathf.Clamp(alphamapResolution, 16, 512);
        alphaRes = workData.alphamapResolution;
        float[,,] alphas = new float[alphaRes, alphaRes, 2];
        for (int z = 0; z < alphaRes; z++)
            for (int x = 0; x < alphaRes; x++) alphas[z, x, 0] = 1f;
        workData.SetAlphamaps(0, 0, alphas);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        // Возвращаем Terrain исходный ассет и удаляем копию из памяти.
        if (terrain != null && originalData != null) terrain.terrainData = originalData;
        if (terrainCollider != null && originalData != null) terrainCollider.terrainData = originalData;
        if (workData != null) Destroy(workData);
        if (wetLayer != null) Destroy(wetLayer);
        if (wetTexture != null) Destroy(wetTexture);
    }

    // Ближайшая высота земли: рельеф площадки, если точка над ним, иначе fallback (земля города).
    public static float SampleGround(Vector3 world, float fallback)
    {
        DeformableTerrain t = Instance;
        if (t != null && t.heights != null && t.Contains(world, 0f)) return t.GetHeight(world);
        return fallback;
    }

    // ---------- Запросы ----------

    public bool Contains(Vector3 world, float margin)
    {
        return world.x >= origin.x + margin && world.x <= origin.x + size.x - margin &&
               world.z >= origin.z + margin && world.z <= origin.z + size.z - margin;
    }

    // Можно ли менять рельеф в точке (не край и не за границей Terrain).
    public bool IsEditable(Vector3 world)
    {
        return Contains(world, (frozenBorder + 1) * Mathf.Max(cellX, cellZ));
    }

    // Высота поверхности в мировых координатах (билинейная интерполяция по копии карты высот).
    public float GetHeight(Vector3 world)
    {
        float fx = Mathf.Clamp((world.x - origin.x) / cellX, 0f, resolution - 1.001f);
        float fz = Mathf.Clamp((world.z - origin.z) / cellZ, 0f, resolution - 1.001f);
        int x = (int)fx;
        int z = (int)fz;
        float tx = fx - x;
        float tz = fz - z;
        float h0 = Mathf.Lerp(heights[z, x], heights[z, x + 1], tx);
        float h1 = Mathf.Lerp(heights[z + 1, x], heights[z + 1, x + 1], tx);
        return origin.y + Mathf.Lerp(h0, h1, tz) * size.y;
    }

    // ---------- Правки рельефа ----------

    // Копает пятно радиуса radius: опускает грунт не больше чем на maxLower (в центре).
    // Дно — чаша: в центре floorY, к краю пятна плавно поднимается до текущей поверхности (без ступенек).
    // Возвращает вынутый объём, м³.
    public float Dig(Vector3 center, float radius, float maxLower, float floorY)
    {
        if (!CanEdit(center)) return 0f;
        float floor = Mathf.Max(minNorm, (floorY - origin.y) / size.y);
        float surface = (GetHeight(center) - origin.y) / size.y;
        float bowl = Mathf.Max(0f, surface - floor);   // глубина чаши в центре, нормированная
        float lower = maxLower / size.y;
        int x0, z0, x1, z1;
        Window(center, radius, out x0, out z0, out x1, out z1);

        float removed = 0f;
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float w = Weight(center, x, z, radius);
                if (w <= 0f) continue;
                float h = heights[z, x];
                float cellFloor = Mathf.Max(minNorm, floor + (1f - w) * bowl);
                if (h <= cellFloor) continue;
                float target = Mathf.Max(cellFloor, h - lower * w);
                removed += h - target;
                heights[z, x] = target;
            }
        }
        if (removed > 0f) MarkDirty(x0, z0, x1, z1);
        return removed * size.y * CellArea;
    }

    // Подсыпает volume м³ грунта пятном радиуса radius (выше всего в центре). Возвращает, сколько легло.
    public float Deposit(Vector3 center, float radius, float volume)
    {
        if (volume <= 0f || !CanEdit(center)) return 0f;
        int x0, z0, x1, z1;
        Window(center, radius, out x0, out z0, out x1, out z1);

        float weightSum = 0f;
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++) weightSum += Weight(center, x, z, radius);
        }
        if (weightSum <= 0f) return 0f;

        float perWeight = volume / (CellArea * size.y * weightSum);   // нормированная высота на единицу веса
        float added = 0f;
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float w = Weight(center, x, z, radius);
                if (w <= 0f) continue;
                float h = heights[z, x];
                float target = Mathf.Min(maxNorm, h + perWeight * w);
                if (target <= h) continue;
                added += target - h;
                heights[z, x] = target;
            }
        }
        if (added > 0f) MarkDirty(x0, z0, x1, z1);
        return added * size.y * CellArea;
    }

    // Срезает всё, что выше cutY, в пятне радиуса radius (отвал бульдозера). Возвращает срезанный объём, м³.
    public float CutAbove(Vector3 center, float radius, float cutY)
    {
        if (!CanEdit(center)) return 0f;
        float cut = Mathf.Max(minNorm, (cutY - origin.y) / size.y);
        int x0, z0, x1, z1;
        Window(center, radius, out x0, out z0, out x1, out z1);

        float removed = 0f;
        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (Weight(center, x, z, radius) <= 0f) continue;
                float h = heights[z, x];
                if (h <= cut) continue;
                removed += h - cut;
                heights[z, x] = cut;
            }
        }
        if (removed > 0f) MarkDirty(x0, z0, x1, z1);
        return removed * size.y * CellArea;
    }

    // Сглаживает рельеф в пятне: каждый отсчёт тянется к среднему соседей (strength 0..1 за вызов).
    public void Smooth(Vector3 center, float radius, float strength)
    {
        if (strength <= 0f || !CanEdit(center)) return;
        strength = Mathf.Clamp01(strength);
        int x0, z0, x1, z1;
        Window(center, radius, out x0, out z0, out x1, out z1);

        int w = x1 - x0 + 1;
        int d = z1 - z0 + 1;
        float[,] copy = new float[d, w];
        for (int z = 0; z < d; z++)
        {
            for (int x = 0; x < w; x++) copy[z, x] = heights[z0 + z, x0 + x];
        }
        bool changed = false;
        for (int z = 1; z < d - 1; z++)
        {
            for (int x = 1; x < w - 1; x++)
            {
                float k = Weight(center, x0 + x, z0 + z, radius) * strength;
                if (k <= 0f) continue;
                float average = (copy[z, x - 1] + copy[z, x + 1] + copy[z - 1, x] + copy[z + 1, x]) * 0.25f;
                float target = Mathf.Clamp(copy[z, x] + (average - copy[z, x]) * k, minNorm, maxNorm);
                if (Mathf.Abs(target - copy[z, x]) > 1e-7f)
                {
                    heights[z0 + z, x0 + x] = target;
                    changed = true;
                }
            }
        }
        if (changed) MarkDirty(x0, z0, x1, z1);
    }

    // ---------- Внутреннее ----------

    private bool CanEdit(Vector3 center)
    {
        return heights != null && IsEditable(center);
    }

    // Прямоугольник отсчётов вокруг точки, без замороженного края.
    private void Window(Vector3 center, float radius, out int x0, out int z0, out int x1, out int z1)
    {
        float fx = (center.x - origin.x) / cellX;
        float fz = (center.z - origin.z) / cellZ;
        int rx = Mathf.CeilToInt(radius / cellX);
        int rz = Mathf.CeilToInt(radius / cellZ);
        int lo = frozenBorder;
        int hi = resolution - 1 - frozenBorder;
        x0 = Mathf.Clamp(Mathf.FloorToInt(fx) - rx, lo, hi);
        x1 = Mathf.Clamp(Mathf.CeilToInt(fx) + rx, lo, hi);
        z0 = Mathf.Clamp(Mathf.FloorToInt(fz) - rz, lo, hi);
        z1 = Mathf.Clamp(Mathf.CeilToInt(fz) + rz, lo, hi);
    }

    // Вес отсчёта в пятне: колокол — 1 в центре, 0 на краю, производная 0 и там, и там (smoothstep по расстоянию).
    private float Weight(Vector3 center, int x, int z, float radius)
    {
        float dx = origin.x + x * cellX - center.x;
        float dz = origin.z + z * cellZ - center.z;
        float t = (dx * dx + dz * dz) / (radius * radius);
        if (t >= 1f) return 0f;
        float d = Mathf.Sqrt(t);
        return 1f - d * d * (3f - 2f * d);
    }

    private void MarkDirty(int x0, int z0, int x1, int z1)
    {
        if (!dirty)
        {
            dirtyMinX = x0; dirtyMinZ = z0; dirtyMaxX = x1; dirtyMaxZ = z1;
            dirty = true;
        }
        else
        {
            dirtyMinX = Mathf.Min(dirtyMinX, x0);
            dirtyMinZ = Mathf.Min(dirtyMinZ, z0);
            dirtyMaxX = Mathf.Max(dirtyMaxX, x1);
            dirtyMaxZ = Mathf.Max(dirtyMaxZ, z1);
        }
        relaxFramesLeft = 8;   // ещё несколько кадров даём откосам осыпаться
    }

    // Осыпание: если соседние отсчёты отличаются сильнее maxStepNorm, грунт пересыпается сверху вниз
    // (объём сохраняется). Замороженный край не участвует. Возвращает, было ли что-то пересыпано.
    private bool Relax(int x0, int z0, int x1, int z1)
    {
        bool any = false;
        for (int iteration = 0; iteration < relaxIterations; iteration++)
        {
            bool moved = false;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (x < x1) moved |= RelaxPair(z, x, z, x + 1);
                    if (z < z1) moved |= RelaxPair(z, x, z + 1, x);
                }
            }
            if (!moved) break;
            any = true;
        }
        return any;
    }

    private bool RelaxPair(int za, int xa, int zb, int xb)
    {
        float diff = heights[za, xa] - heights[zb, xb];
        float excess = Mathf.Abs(diff) - maxStepNorm;
        if (excess <= 1e-6f) return false;
        float transfer = excess * 0.5f * Mathf.Sign(diff);
        heights[za, xa] -= transfer;
        heights[zb, xb] += transfer;
        return true;
    }

    private void LateUpdate()
    {
        if (heights == null) return;

        if (dirty)
        {
            int lo = frozenBorder;
            int hi = resolution - 1 - frozenBorder;
            int x0 = Mathf.Clamp(dirtyMinX - relaxMargin, lo, hi);
            int z0 = Mathf.Clamp(dirtyMinZ - relaxMargin, lo, hi);
            int x1 = Mathf.Clamp(dirtyMaxX + relaxMargin, lo, hi);
            int z1 = Mathf.Clamp(dirtyMaxZ + relaxMargin, lo, hi);

            bool stillMoving = Relax(x0, z0, x1, z1);
            Upload(x0, z0, x1, z1);
            MarkAlphaDirty(x0, z0, x1, z1);

            relaxFramesLeft--;
            if (!stillMoving || relaxFramesLeft <= 0) dirty = false;   // иначе — ещё кадр осыпания того же окна
        }

        framesSinceSync++;
        if (needsSync && framesSinceSync >= syncEveryFrames)
        {
            workData.SyncHeightmap();   // LOD и TerrainCollider по накопленным правкам
            if (alphaDirty) PaintAlpha();
            needsSync = false;
            framesSinceSync = 0;
            syncCount++;
        }
    }

    private void MarkAlphaDirty(int x0, int z0, int x1, int z1)
    {
        if (wetLayer == null) return;
        if (!alphaDirty)
        {
            alphaMinX = x0; alphaMinZ = z0; alphaMaxX = x1; alphaMaxZ = z1;
            alphaDirty = true;
            return;
        }
        alphaMinX = Mathf.Min(alphaMinX, x0);
        alphaMinZ = Mathf.Min(alphaMinZ, z0);
        alphaMaxX = Mathf.Max(alphaMaxX, x1);
        alphaMaxZ = Mathf.Max(alphaMaxZ, z1);
    }

    // Пересчитывает вес тёмного слоя в изменённом окне: глубже нулевого уровня — темнее; куча — слабая подкраска.
    private void PaintAlpha()
    {
        alphaDirty = false;
        float toAlphaX = alphaRes / size.x;
        float toAlphaZ = alphaRes / size.z;
        int ax0 = Mathf.Clamp(Mathf.FloorToInt(alphaMinX * cellX * toAlphaX) - 1, 0, alphaRes - 1);
        int az0 = Mathf.Clamp(Mathf.FloorToInt(alphaMinZ * cellZ * toAlphaZ) - 1, 0, alphaRes - 1);
        int ax1 = Mathf.Clamp(Mathf.CeilToInt(alphaMaxX * cellX * toAlphaX) + 1, 0, alphaRes - 1);
        int az1 = Mathf.Clamp(Mathf.CeilToInt(alphaMaxZ * cellZ * toAlphaZ) + 1, 0, alphaRes - 1);
        int w = ax1 - ax0 + 1;
        int d = az1 - az0 + 1;
        if (w <= 0 || d <= 0) return;

        float[,,] block = new float[d, w, 2];
        for (int z = 0; z < d; z++)
        {
            for (int x = 0; x < w; x++)
            {
                Vector3 p = new Vector3(origin.x + (ax0 + x + 0.5f) / toAlphaX, 0f, origin.z + (az0 + z + 0.5f) / toAlphaZ);
                float dh = GetHeight(p) - zeroLevel;
                float wet = dh < 0f
                    ? Mathf.SmoothStep(0f, 1f, -dh / wetFullDepth)
                    : pileTint * Mathf.SmoothStep(0f, 1f, dh / pileTintHeight);
                block[z, x, 0] = 1f - wet;
                block[z, x, 1] = wet;
            }
        }
        workData.SetAlphamaps(ax0, az0, block);
    }

    // Отдаёт в TerrainData только изменённое окно.
    private void Upload(int x0, int z0, int x1, int z1)
    {
        int w = x1 - x0 + 1;
        int d = z1 - z0 + 1;
        if (w <= 0 || d <= 0) return;
        float[,] block = new float[d, w];
        for (int z = 0; z < d; z++)
        {
            for (int x = 0; x < w; x++) block[z, x] = heights[z0 + z, x0 + x];
        }
        workData.SetHeightsDelayLOD(x0, z0, block);
        needsSync = true;
    }
}
