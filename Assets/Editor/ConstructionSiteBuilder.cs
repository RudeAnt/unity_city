using UnityEngine;
using static BuildKit;

// Editor-инструмент, ПЗ 12–16: собирает стройплощадку внутри сцены города 02_City —
// огороженный участок на месте юго-западного квартала с въездом с дороги z = −40,
// бульдозер, экскаватор, башенный кран, самосвал, кучи песка, камни, кирпичи и грузы для крана.
// Игрок садится в технику клавишей E (MachineSeat → ConstructionManager).
// Здесь же стоит объект Cloud, который отправляет телеметрию техники в облако (цифровой двойник).
public static class ConstructionSiteBuilder
{
    // Центр площадки (центр забора) в координатах города и половины размеров забора.
    public static readonly Vector3 Origin = new Vector3(-89f, 0f, -79.5f);
    public const float HalfX = 41f;          // забор: x от −130 до −48
    public const float HalfZ = 31.5f;        // забор: z от −111 до −48

    // Ворота в северном заборе (локальная x центра и ширина проёма).
    public const float GateLocalX = 29f;
    public const float GateWidth = 9f;

    // Мировые границы площадки по забору.
    public static float MinX { get { return Origin.x - HalfX; } }
    public static float MaxX { get { return Origin.x + HalfX; } }
    public static float MinZ { get { return Origin.z - HalfZ; } }
    public static float MaxZ { get { return Origin.z + HalfZ; } }

    // Изменяемый рельеф (доп. задание): Terrain 60×60 м, центр в локальных координатах площадки.
    public static readonly Vector2 TerrainCenterLocal = new Vector2(-9f, 0.5f);
    public const float TerrainSize = 60f;
    public const float TerrainHeight = 8f;      // размер TerrainData по Y
    public const float TerrainDepth = 4f;       // запас вниз от нулевого уровня (копать можно до 3 м)
    public const int TerrainResolution = 257;   // 513 вчетверо дороже при SyncHeightmap, 257 даёт шаг 0.23 м
    public const string TerrainFolder = "Assets/Terrain";

    public static Rect TerrainRect
    {
        get
        {
            return new Rect(Origin.x + TerrainCenterLocal.x - TerrainSize * 0.5f,
                Origin.z + TerrainCenterLocal.y - TerrainSize * 0.5f, TerrainSize, TerrainSize);
        }
    }

    private static Material yellow, orange, dark, glass, steel, concrete, tire, red;
    private static Transform siteRoot;

    public static void Build(Transform parent)
    {
        GameObject root = new GameObject("ConstructionSite");
        root.transform.SetParent(parent, false);
        root.transform.position = Origin;
        siteRoot = root.transform;
        CreateMaterials();

        BuildSite();

        // --- Техника (задание 1) ---
        BulldozerController bulldozer = BuildBulldozer(new Vector3(-23f, 0f, -3.5f));
        ExcavatorController excavator = BuildExcavator(new Vector3(-5f, 0f, 0.5f));
        CraneController crane = BuildCrane(new Vector3(31f, 0f, -0.5f));
        DumpTruckController truck = BuildDumpTruck(new Vector3(1.3f, 0.15f, 1f));

        // --- Сыпучие грузы (задание 2) ---
        GranuleSpawner mainPile = BuildGranulePile("SandPile_Excavator", new Vector3(-5f, 0f, 8.5f), 200, 3.2f);
        GranuleSpawner smallPile = BuildGranulePile("SandPile_Bulldozer", new Vector3(-23f, 0f, 5f), 70, 2.2f);
        BuildStones(new Vector3(-23f, 0f, 8.5f));
        BuildBricks(new Vector3(-15f, 0f, -12.5f));
        BuildCraneCargo();

        // --- Камера техники и диспетчер: игрок садится в машину по E ---
        Camera camera = MakeCamera("MachineCamera", Vector3.zero, Vector3.zero, false);
        camera.transform.SetParent(siteRoot, false);
        camera.gameObject.AddComponent<AudioListener>();
        MachineCamera machineCamera = camera.gameObject.AddComponent<MachineCamera>();
        camera.gameObject.SetActive(false);   // включается, когда игрок садится в технику

        GameObject managerObject = Empty("ConstructionManager", siteRoot, Vector3.zero);
        ConstructionManager manager = managerObject.AddComponent<ConstructionManager>();
        manager.machines = new MachineBase[] { bulldozer, excavator, crane, truck };
        manager.machineCamera = machineCamera;

        AddTrackMarkers(manager.machines);
        for (int i = 0; i < manager.machines.Length; i++)
        {
            MachineBase machine = manager.machines[i];
            MachineSeat seat = machine.gameObject.AddComponent<MachineSeat>();
            seat.machine = machine;
            seat.manager = manager;
            seat.highlightRenderers = machine.GetComponentsInChildren<Renderer>();
            if (machine is TrackedMachine)
            {
                TrackedMachine tracked = (TrackedMachine)machine;
                tracked.areaCenter = new Vector2(Origin.x, Origin.z);
                tracked.areaHalfSize = new Vector2(HalfX - 2.5f, HalfZ - 2.5f);
            }
        }

        // --- Стенд «полупрозрачная машина» на тротуаре у забора (ПЗ 13–16). В manager.machines не входит:
        //     телеметрия стенда — отдельный заход; посадка по E работает через MachineSeat.manager. ---
        MechanismStandBuilder.Build(manager);

        // --- Цифровой двойник: сбор и отправка телеметрии (ПЗ 13–16) ---
        GameObject cloudObject = Empty("Cloud", siteRoot, Vector3.zero);
        TelemetryCollector collector = cloudObject.AddComponent<TelemetryCollector>();
        collector.machines = manager.machines;
        collector.granuleSpawners = new GranuleSpawner[] { mainPile, smallPile };
        collector.siteOrigin = siteRoot;
        CloudClient client = cloudObject.AddComponent<CloudClient>();
        client.collector = collector;
    }

    // Точка у ворот площадки (снаружи) — сюда удобно поставить точку появления игрока.
    public static Vector3 GateOutside
    {
        get { return Origin + new Vector3(GateLocalX, 0.05f, HalfZ + 1.2f); }
    }

    private static void CreateMaterials()
    {
        yellow = Mat("MachineYellow", C(240, 185, 30));
        orange = Mat("MachineOrange", C(235, 120, 30));
        red = Mat("MachineRed", C(200, 50, 40));
        dark = Mat("MachineDark", C(45, 45, 50));
        glass = Mat("MachineGlass", C(70, 100, 125));
        steel = Mat("MachineSteel", C(130, 135, 140));
        concrete = Mat("SiteConcrete", C(170, 170, 165));
        tire = Mat("Tire", C(25, 25, 25));
    }

    // Следы на грунте (колея): TrackMarker с геометрией ходовой из этого сборщика. Гусеничные — по два пятна
    // на борт (концы гусеницы), самосвал — точки касания четырёх WheelCollider, кран (неподвижный) — без следа.
    public static void AddTrackMarkers(MachineBase[] machines)
    {
        if (machines == null) return;
        foreach (MachineBase machine in machines)
        {
            if (machine == null || machine.GetComponent<TrackMarker>() != null) continue;
            if (machine is BulldozerController) Tracks(machine, 1.3f, 2.1f, 0.7f);
            else if (machine is ExcavatorController) Tracks(machine, 1.25f, 2.0f, 0.6f);
            else if (machine is DumpTruckController)
            {
                DumpTruckController truck = (DumpTruckController)machine;
                machine.gameObject.AddComponent<TrackMarker>().Configure(null,
                    new[] { truck.frontLeft, truck.frontRight, truck.rearLeft, truck.rearRight }, 0.4f);   // ширина шины 0.4
            }
        }
    }

    private static void Tracks(MachineBase machine, float halfTrack, float halfLength, float width)
    {
        Vector3[] contacts =
        {
            new Vector3(-halfTrack, 0f, halfLength), new Vector3(-halfTrack, 0f, -halfLength),
            new Vector3(halfTrack, 0f, halfLength), new Vector3(halfTrack, 0f, -halfLength),
        };
        machine.gameObject.AddComponent<TrackMarker>().Configure(contacts, null, width);
    }

    // Точечная правка готовой 02_City: добавить TrackMarker технике, поднять разрешение альфамапа под узкую
    // колею и пересобрать стенд механизма (там свой TrackMarker). Остальная сцена не пересобирается.
    [UnityEditor.MenuItem("Tools/Add Track Marks (02_City)")]
    public static void AddTrackMarksInCity()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath(CitySceneBuilder.SceneName),
            UnityEditor.SceneManagement.OpenSceneMode.Single);
        ConstructionManager manager = Object.FindObjectOfType<ConstructionManager>();
        if (manager == null)
        {
            Debug.LogError("ConstructionSiteBuilder: в 02_City нет ConstructionManager");
            return;
        }
        AddTrackMarkers(manager.machines);
        DeformableTerrain terrain = Object.FindObjectOfType<DeformableTerrain>();
        if (terrain != null)
        {
            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(terrain);
            so.FindProperty("alphamapResolution").intValue = 256;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        SaveScene(scene, CitySceneBuilder.SceneName);
        MechanismStandBuilder.RebuildInCity();
        Debug.Log("ConstructionSiteBuilder: следы техники добавлены в " + CitySceneBuilder.SceneName);
    }

    private static GameObject MachineRoot(string name, Vector3 localPosition)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(siteRoot, false);
        root.transform.localPosition = localPosition;
        return root;
    }

    // Точка, куда игрок выходит из машины (слева от кабины).
    private static void ExitPoint(MachineBase machine, Vector3 localPosition)
    {
        GameObject point = Empty("ExitPoint", machine.transform, localPosition);
        machine.exitPoint = point.transform;
    }

    // ---------- Площадка ----------

    private static void BuildSite()
    {
        GameObject site = Empty("Site", siteRoot, Vector3.zero);
        Transform t = site.transform;

        // Покрытие площадки — тонкие плиты без коллайдера поверх земли города (y = 0).
        Material soil = Mat("SiteSoil", C(150, 125, 95));
        Rect r = TerrainRect;
        float tx0 = r.xMin - Origin.x, tx1 = r.xMax - Origin.x, tz0 = r.yMin - Origin.z, tz1 = r.yMax - Origin.z;
        FloorStrip(t, "SiteFloor_W", -HalfX, tx0, -HalfZ, HalfZ, soil);
        FloorStrip(t, "SiteFloor_E", tx1, HalfX, -HalfZ, HalfZ, soil);
        FloorStrip(t, "SiteFloor_S", tx0, tx1, -HalfZ, tz0, soil);
        FloorStrip(t, "SiteFloor_N", tx0, tx1, tz1, HalfZ, soil);
        BuildTerrain();

        // Подъезд от дороги z = −40 к воротам (асфальт до края проезжей части).
        Material asphalt = Mat("Asphalt", C(55, 57, 62));
        float roadEdgeLocalZ = -46f - Origin.z;
        float driveLength = roadEdgeLocalZ - HalfZ + 0.4f;
        Box("Driveway", t, new Vector3(GateLocalX, 0.012f, HalfZ - 0.4f + driveLength * 0.5f),
            new Vector3(GateWidth, 0.02f, driveLength), asphalt, false);

        // Забор и каркас здания — слой Decor (песок с ним не сталкивается).
        GameObject decor = Empty("Decor", t, Vector3.zero);
        Transform d = decor.transform;
        Material fence = Mat("SiteFence", C(60, 110, 160));
        float sx = HalfX * 2f + 0.2f;
        float sz = HalfZ * 2f + 0.2f;
        Box("Fence_S", d, new Vector3(0f, 1f, -HalfZ), new Vector3(sx, 2f, 0.2f), fence);
        Box("Fence_E", d, new Vector3(HalfX, 1f, 0f), new Vector3(0.2f, 2f, sz), fence);
        Box("Fence_W", d, new Vector3(-HalfX, 1f, 0f), new Vector3(0.2f, 2f, sz), fence);

        // Северный забор с проёмом ворот.
        float gateMin = GateLocalX - GateWidth * 0.5f;
        float gateMax = GateLocalX + GateWidth * 0.5f;
        float westLength = gateMin + HalfX;
        float eastLength = HalfX - gateMax;
        Box("Fence_N_West", d, new Vector3(-HalfX + westLength * 0.5f, 1f, HalfZ), new Vector3(westLength + 0.1f, 2f, 0.2f), fence);
        Box("Fence_N_East", d, new Vector3(HalfX - eastLength * 0.5f, 1f, HalfZ), new Vector3(eastLength + 0.1f, 2f, 0.2f), fence);
        Material stripe = Mat("GateStripe", C(230, 200, 60));
        Box("GatePost_W", d, new Vector3(gateMin - 0.2f, 1.4f, HalfZ), new Vector3(0.4f, 2.8f, 0.4f), stripe);
        Box("GatePost_E", d, new Vector3(gateMax + 0.2f, 1.4f, HalfZ), new Vector3(0.4f, 2.8f, 0.4f), stripe);
        Box("GateSign", d, new Vector3(GateLocalX, 3.1f, HalfZ), new Vector3(GateWidth + 0.8f, 0.6f, 0.12f), stripe, false);

        // Недостроенное здание: колонны и перекрытия. Кран в (31; −0.5), вылет тележки 1.95–9.75 м,
        // с запасом ~18% рабочий радиус 2.3–8.0 м. Центр перекрытия — 7 м к югу от крана (внутри радиуса);
        // ближний край здания в 3 м от мачты, до забора (x = 41, z = −31.5) далеко, рельеф (x < 21) не задет.
        Vector3 frameCenter = new Vector3(31f, 0f, CraneBuildingZ);
        for (int floor = 0; floor < 2; floor++)
        {
            float y = floor * 3.6f;
            for (int ix = 0; ix < 3; ix++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Box("Column", d, frameCenter + new Vector3(-5f + ix * 5f, y + 1.7f, -3.5f + iz * 7f),
                        new Vector3(0.5f, 3.4f, 0.5f), concrete);
                }
            }
            Box("Slab", d, frameCenter + new Vector3(0f, y + 3.5f, 0f), new Vector3(12f, 0.3f, 8f), concrete);
        }

        // Жёлтая площадка с грузом для крана (отметка на земле) — 7 м к северу от крана, на ней лежат блоки.
        Box("UnloadZone", d, CraneCargoPad + new Vector3(0f, 0.015f, 0f), new Vector3(6f, 0.02f, 6f), Mat("UnloadZone", C(230, 200, 60)), false);

        SetLayer(decor, PhysicsLayers.Decor);
        MakeStatic(site);
    }

    private static void FloorStrip(Transform parent, string name, float xa, float xb, float za, float zb, Material material)
    {
        if (xb - xa < 0.01f || zb - za < 0.01f) return;
        Box(name, parent, new Vector3((xa + xb) * 0.5f, 0.006f, (za + zb) * 0.5f), new Vector3(xb - xa, 0.01f, zb - za), material, false);
    }

    // Terrain площадки: процедурная текстура, TerrainLayer и TerrainData создаются кодом и хранятся
    // в Assets/Terrain. Нулевой уровень = TerrainDepth над дном (нормированная высота 0.5).
    private static void BuildTerrain()
    {
        if (!UnityEditor.AssetDatabase.IsValidFolder(TerrainFolder)) UnityEditor.AssetDatabase.CreateFolder("Assets", "Terrain");

        Texture2D texture = LoadOrCreate(TerrainFolder + "/SiteSoil_Albedo.asset",
            () => new Texture2D(128, 128, TextureFormat.RGBA32, true));
        System.Random random = new System.Random(11);
        Color baseColor = C(150, 122, 90);
        Color[] pixels = new Color[128 * 128];
        for (int y = 0; y < 128; y++)
        {
            for (int x = 0; x < 128; x++)
            {
                // Периодический шум (синусы с целым числом периодов) — текстура бесшовная.
                float u = x / 128f * Mathf.PI * 2f, v = y / 128f * Mathf.PI * 2f;
                float n = 0.5f * Mathf.Sin(u * 3f + Mathf.Cos(v * 2f)) * Mathf.Cos(v * 3f)
                        + 0.25f * Mathf.Sin(u * 7f + v * 5f) + 0.25f * ((float)random.NextDouble() - 0.5f) * 2f;
                pixels[y * 128 + x] = baseColor * (0.85f + 0.12f * n);
            }
        }
        texture.SetPixels(pixels);
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Trilinear;
        texture.Apply(true);
        UnityEditor.EditorUtility.SetDirty(texture);

        TerrainLayer layer = LoadOrCreate(TerrainFolder + "/SiteSoil.terrainlayer", () => new TerrainLayer());
        layer.diffuseTexture = texture;
        layer.tileSize = new Vector2(4f, 4f);
        layer.smoothness = 0.05f;
        UnityEditor.EditorUtility.SetDirty(layer);

        TerrainData data = LoadOrCreate(TerrainFolder + "/SiteTerrainData.asset", () => new TerrainData());
        data.heightmapResolution = TerrainResolution;
        data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
        data.alphamapResolution = 16;
        data.baseMapResolution = 16;
        data.terrainLayers = new TerrainLayer[] { layer };
        float[,] heights = new float[TerrainResolution, TerrainResolution];
        float zero = TerrainDepth / TerrainHeight;
        for (int z = 0; z < TerrainResolution; z++)
            for (int x = 0; x < TerrainResolution; x++) heights[z, x] = zero;
        data.SetHeights(0, 0, heights);
        UnityEditor.EditorUtility.SetDirty(data);

        Shader shader = Shader.Find("Nature/Terrain/Standard");
        if (shader == null) shader = Shader.Find("Nature/Terrain/Diffuse");
        Material material = LoadOrCreate(TerrainFolder + "/SiteTerrain.mat", () => new Material(shader));
        material.shader = shader;
        UnityEditor.EditorUtility.SetDirty(material);
        UnityEditor.AssetDatabase.SaveAssets();

        GameObject go = Terrain.CreateTerrainGameObject(data);
        go.name = "SiteTerrain";
        go.transform.SetParent(siteRoot, true);
        Rect r = TerrainRect;
        go.transform.position = new Vector3(r.xMin, -TerrainDepth, r.yMin);
        Terrain terrain = go.GetComponent<Terrain>();
        terrain.materialTemplate = material;
        terrain.heightmapPixelError = 4f;
        terrain.basemapDistance = 300f;
        go.GetComponent<TerrainCollider>().sharedMaterial = PhysMat("GroundPhysics", 0.9f, 0f);
        go.AddComponent<DeformableTerrain>();
    }

    private static T LoadOrCreate<T>(string path, System.Func<T> create) where T : Object
    {
        T asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
        {
            asset = create();
            UnityEditor.AssetDatabase.CreateAsset(asset, path);
        }
        return asset;
    }

    // ---------- Бульдозер ----------

    private static BulldozerController BuildBulldozer(Vector3 position)
    {
        GameObject root = MachineRoot("Bulldozer", position);
        Transform t = root.transform;

        Box("TrackLeft", t, new Vector3(-1.3f, 0.45f, 0f), new Vector3(0.7f, 0.9f, 4.2f), dark);
        Box("TrackRight", t, new Vector3(1.3f, 0.45f, 0f), new Vector3(0.7f, 0.9f, 4.2f), dark);
        Box("Body", t, new Vector3(0f, 1.1f, 0f), new Vector3(1.9f, 1.0f, 3.2f), yellow);
        Box("Hood", t, new Vector3(0f, 1.85f, 0.75f), new Vector3(1.5f, 0.5f, 1.5f), yellow);
        Box("Cab", t, new Vector3(0f, 2.25f, -0.65f), new Vector3(1.5f, 1.3f, 1.3f), glass);
        Cyl("Exhaust", t, new Vector3(0.5f, 2.6f, 1.1f), 0.14f, 1.0f, dark, ColNone);

        // Отвал на отдельном пустом объекте: его высоту меняет BulldozerController.
        GameObject bladePivot = Empty("BladePivot", t, new Vector3(0f, 0.65f, 2.4f));
        Transform b = bladePivot.transform;
        Box("Blade", b, new Vector3(0f, 0f, 0.35f), new Vector3(3.6f, 1.2f, 0.18f), steel);
        Box("WingLeft", b, new Vector3(-1.8f, 0f, 0.65f), new Vector3(0.15f, 1.2f, 0.7f), steel);
        Box("WingRight", b, new Vector3(1.8f, 0f, 0.65f), new Vector3(0.15f, 1.2f, 0.7f), steel);
        Box("ArmLeft", b, new Vector3(-1.5f, -0.2f, -0.6f), new Vector3(0.15f, 0.2f, 1.8f), dark, false);
        Box("ArmRight", b, new Vector3(1.5f, -0.2f, -0.6f), new Vector3(0.15f, 0.2f, 1.8f), dark, false);

        GameObject cameraTarget = Empty("CameraTarget", t, new Vector3(0f, 1.5f, 0f));

        KinematicBody(root);
        BulldozerController controller = root.AddComponent<BulldozerController>();
        controller.machineId = "bulldozer-1";
        controller.displayName = "Бульдозер";
        controller.cameraTarget = cameraTarget.transform;
        controller.bladePivot = bladePivot.transform;
        ExitPoint(controller, new Vector3(-2.3f, 0f, -0.6f));

        SetLayer(root, PhysicsLayers.Machine);
        return controller;
    }

    // ---------- Экскаватор ----------

    private static ExcavatorController BuildExcavator(Vector3 position)
    {
        GameObject root = MachineRoot("Excavator", position);
        Transform t = root.transform;

        Box("TrackLeft", t, new Vector3(-1.25f, 0.35f, 0f), new Vector3(0.6f, 0.7f, 4.0f), dark);
        Box("TrackRight", t, new Vector3(1.25f, 0.35f, 0f), new Vector3(0.6f, 0.7f, 4.0f), dark);
        Box("Undercarriage", t, new Vector3(0f, 0.55f, 0f), new Vector3(1.9f, 0.35f, 2.6f), dark);

        // Башня: вращается вокруг вертикальной оси.
        GameObject turret = Empty("Turret", t, new Vector3(0f, 0.8f, 0f));
        Transform tt = turret.transform;
        Box("House", tt, new Vector3(0f, 0.55f, -0.4f), new Vector3(2.3f, 1.1f, 2.8f), orange);
        Box("Cab", tt, new Vector3(-0.65f, 1.65f, 0.2f), new Vector3(0.9f, 1.1f, 1.3f), glass);
        Box("Counterweight", tt, new Vector3(0f, 0.6f, -2.0f), new Vector3(2.3f, 0.8f, 0.6f), dark);

        // Стрела → рукоять → ковш: каждый шарнир — пустой объект в точке вращения,
        // балка — дочерний куб, вытянутый вдоль локальной оси Z.
        GameObject boom = Empty("BoomPivot", tt, new Vector3(0.35f, 1.0f, 0.9f));
        Box("BoomBeam", boom.transform, new Vector3(0f, 0f, 2.3f), new Vector3(0.35f, 0.4f, 4.6f), orange);

        GameObject stick = Empty("StickPivot", boom.transform, new Vector3(0f, 0f, 4.6f));
        Box("StickBeam", stick.transform, new Vector3(0f, 0f, 1.5f), new Vector3(0.28f, 0.32f, 3.0f), orange);

        // Ковш — коробка без одной стенки: отверстие направлено вдоль локальной оси -Y.
        GameObject bucket = Empty("BucketPivot", stick.transform, new Vector3(0f, 0f, 3.0f));
        Transform bk = bucket.transform;
        Box("BucketBack", bk, new Vector3(0f, 0f, 0.45f), new Vector3(1.1f, 0.06f, 0.96f), steel);
        Box("BucketEnd", bk, new Vector3(0f, -0.35f, 0.9f), new Vector3(1.1f, 0.76f, 0.06f), steel);
        Box("BucketTop", bk, new Vector3(0f, -0.35f, 0f), new Vector3(1.1f, 0.76f, 0.06f), steel);
        Box("BucketSideLeft", bk, new Vector3(-0.55f, -0.35f, 0.45f), new Vector3(0.06f, 0.76f, 0.96f), steel);
        Box("BucketSideRight", bk, new Vector3(0.55f, -0.35f, 0.45f), new Vector3(0.06f, 0.76f, 0.96f), steel);
        for (int i = 0; i < 4; i++)
        {
            Box("Tooth", bk, new Vector3(-0.39f + i * 0.26f, -0.8f, 0.9f), new Vector3(0.1f, 0.2f, 0.08f), dark, false);
        }

        CargoHolder holder = bucket.AddComponent<CargoHolder>();
        holder.zoneCenter = new Vector3(0f, -0.4f, 0.45f);
        holder.zoneSize = new Vector3(1.05f, 0.9f, 0.9f);
        holder.capacity = 40;

        GameObject cameraTarget = Empty("CameraTarget", t, new Vector3(0f, 2f, 2f));

        KinematicBody(root);
        ExcavatorController controller = root.AddComponent<ExcavatorController>();
        controller.machineId = "excavator-1";
        controller.displayName = "Экскаватор";
        controller.cameraTarget = cameraTarget.transform;
        controller.turret = turret.transform;
        controller.boom = boom.transform;
        controller.stick = stick.transform;
        controller.bucket = bucket.transform;
        controller.bucketCargo = holder;
        controller.maxSpeed = 2.2f;
        controller.turnSpeed = 35f;
        ExitPoint(controller, new Vector3(-2.2f, 0f, 0.6f));

        // Та же поза, что задаётся при запуске, — чтобы сцена в редакторе выглядела как в игре.
        boom.transform.localRotation = Quaternion.Euler(-controller.boomAngle, 0f, 0f);
        stick.transform.localRotation = Quaternion.Euler(controller.stickAngle, 0f, 0f);
        bucket.transform.localRotation = Quaternion.Euler(controller.bucketAngle, 0f, 0f);

        SetLayer(root, PhysicsLayers.Machine);
        return controller;
    }

    // ---------- Башенный кран ----------

    private static CraneController BuildCrane(Vector3 position)
    {
        GameObject root = MachineRoot("Crane", position);
        Transform t = root.transform;

        // Размеры уменьшены на 35% (×0.65) относительно первой версии — краном удобнее управлять.
        Box("Base", t, new Vector3(0f, 0.2f, 0f), new Vector3(2.6f, 0.4f, 2.6f), concrete);
        Box("Mast", t, new Vector3(0f, 6.25f, 0f), new Vector3(0.8f, 11.7f, 0.8f), yellow);

        // Поворотная часть на вершине мачты (высота 12.1 м).
        GameObject tower = Empty("TowerPivot", t, new Vector3(0f, 12.1f, 0f));
        Transform tw = tower.transform;
        Box("Cabin", tw, new Vector3(0f, 0.455f, 0f), new Vector3(0.975f, 0.91f, 0.975f), glass, false);
        Box("Jib", tw, new Vector3(0f, 0.78f, 5.2f), new Vector3(0.4f, 0.4f, 11.7f), yellow, false);          // z от −0.65 до 10.85
        Box("CounterJib", tw, new Vector3(0f, 0.78f, -2.6f), new Vector3(0.4f, 0.4f, 3.9f), yellow, false);
        Box("Counterweight", tw, new Vector3(0f, 0.39f, -3.9f), new Vector3(1.04f, 0.91f, 1.04f), concrete, false);

        // Тележка ездит под стрелой (низ стрелы — 0.58), под ней — трос и крюк.
        GameObject trolley = Empty("Trolley", tw, new Vector3(0f, 0.48f, 5.2f));
        Box("TrolleyBody", trolley.transform, Vector3.zero, new Vector3(0.6f, 0.16f, 0.6f), dark, false);
        GameObject cable = Cyl("Cable", trolley.transform, new Vector3(0f, -2.6f, 0f), 0.05f, 5.2f, dark, ColNone);

        GameObject hook = Empty("Hook", trolley.transform, new Vector3(0f, -5.2f, 0f));
        Box("HookBlock", hook.transform, Vector3.zero, new Vector3(0.35f, 0.28f, 0.35f), red);
        KinematicBody(hook);

        // Точка камеры — над крышей кабины, вращается вместе с башней (вид сверху на стрелу и площадку).
        GameObject cameraTarget = Empty("CameraTarget", tw, new Vector3(0f, 1.1f, 0.4f));

        CraneController controller = root.AddComponent<CraneController>();
        controller.machineId = "crane-1";
        controller.displayName = "Башенный кран";
        controller.cameraTarget = cameraTarget.transform;
        controller.tower = tower.transform;
        controller.trolley = trolley.transform;
        controller.hook = hook.transform;
        controller.cable = cable.transform;
        controller.trolleyMin = 1.95f;       // ×0.65 от 3 м: не заезжать в кабину
        controller.trolleyMax = 9.75f;       // ×0.65 от 15 м: конец стрелы — 10.85 м
        controller.cableMax = 20f;           // ниже земли всё равно не пустит groundY
        controller.trolleySpeed = 1.8f;
        controller.hookSpeed = 2.2f;
        controller.cableThickness = 0.05f;
        controller.trolleyPosition = 5.2f;
        controller.cableLength = 5.2f;
        ExitPoint(controller, new Vector3(-2.4f, 0f, 0f));

        SetLayer(root, PhysicsLayers.Machine);
        return controller;
    }

    // Цели крана в локальных координатах площадки (кран — в (31; −0.5)).
    private static readonly Vector3 CraneCargoPad = new Vector3(31f, 0f, 6.5f);   // 7.0 м от крана
    private const float CraneBuildingZ = -7.5f;                                    // 7.0 м от крана

    private static void BuildCraneCargo()
    {
        Transform parent = Empty("CraneCargo", siteRoot, Vector3.zero).transform;
        // Все блоки на жёлтой площадке (6×6 м): ряд из двух с третьим сверху и один отдельно ближе к крану.
        // Расстояния до крана 5.3–7.2 м — внутри рабочего радиуса 2.3–8.0 м.
        Vector3 p = CraneCargoPad;
        Vector3[] positions =
        {
            p + new Vector3(-1.1f, 0.45f, 0f),
            p + new Vector3(1.1f, 0.45f, 0f),
            p + new Vector3(0f, 1.3f, 0f),
            p + new Vector3(0f, 0.45f, -1.7f)
        };
        for (int i = 0; i < positions.Length; i++)
        {
            GameObject block = Box("ConcreteBlock_" + i, parent, positions[i], new Vector3(1.8f, 0.8f, 0.9f), concrete);
            Body(block, 300f, 0.1f, 0.5f);
            block.AddComponent<CraneCargo>().cargoName = "бетонный блок";
            SetLayer(block, PhysicsLayers.Debris);
        }
    }

    // ---------- Самосвал ----------

    private static DumpTruckController BuildDumpTruck(Vector3 position)
    {
        GameObject root = MachineRoot("DumpTruck", position);
        Transform t = root.transform;

        Box("Chassis", t, new Vector3(0f, 1.0f, 0f), new Vector3(1.9f, 0.4f, 6.6f), dark);
        Box("Cab", t, new Vector3(0f, 1.95f, 2.4f), new Vector3(2.3f, 1.5f, 1.7f), red);
        Box("Windshield", t, new Vector3(0f, 2.2f, 3.26f), new Vector3(2.0f, 0.7f, 0.04f), glass, false);

        // Кузов на шарнире у заднего края: поднимается поворотом вокруг оси X.
        GameObject bedPivot = Empty("BedPivot", t, new Vector3(0f, 1.3f, -3.1f));
        Transform b = bedPivot.transform;
        Box("BedFloor", b, new Vector3(0f, 0f, 2.1f), new Vector3(2.4f, 0.12f, 4.2f), steel);
        Box("BedSideLeft", b, new Vector3(-1.15f, 0.5f, 2.1f), new Vector3(0.1f, 0.9f, 4.2f), steel);
        Box("BedSideRight", b, new Vector3(1.15f, 0.5f, 2.1f), new Vector3(0.1f, 0.9f, 4.2f), steel);
        Box("BedFront", b, new Vector3(0f, 0.5f, 4.15f), new Vector3(2.4f, 0.9f, 0.1f), steel);
        GameObject tailgate = Box("Tailgate", b, new Vector3(0f, 0.5f, 0.05f), new Vector3(2.4f, 0.9f, 0.1f), steel);

        CargoHolder holder = bedPivot.AddComponent<CargoHolder>();
        holder.zoneCenter = new Vector3(0f, 0.7f, 2.1f);
        holder.zoneSize = new Vector3(2.2f, 1.4f, 4.1f);
        holder.capacity = 200;

        SetLayer(root, PhysicsLayers.Machine);

        // Колёса: WheelCollider на отдельных объектах (слой Wheel) + видимые цилиндры.
        Body(root, 4000f, 0.05f, 0.5f);
        Transform wheelsRoot = Empty("Wheels", t, Vector3.zero).transform;
        Transform visualsRoot = Empty("WheelVisuals", t, Vector3.zero).transform;

        WheelCollider frontLeft = Wheel(wheelsRoot, "FL", new Vector3(-1.2f, 0.7f, 2.2f));
        WheelCollider frontRight = Wheel(wheelsRoot, "FR", new Vector3(1.2f, 0.7f, 2.2f));
        WheelCollider rearLeft = Wheel(wheelsRoot, "RL", new Vector3(-1.2f, 0.7f, -2.0f));
        WheelCollider rearRight = Wheel(wheelsRoot, "RR", new Vector3(1.2f, 0.7f, -2.0f));

        GameObject cameraTarget = Empty("CameraTarget", t, new Vector3(0f, 1.8f, 0f));

        DumpTruckController controller = root.AddComponent<DumpTruckController>();
        controller.machineId = "truck-1";
        controller.displayName = "Самосвал";
        controller.cameraTarget = cameraTarget.transform;
        controller.frontLeft = frontLeft;
        controller.frontRight = frontRight;
        controller.rearLeft = rearLeft;
        controller.rearRight = rearRight;
        controller.frontLeftVisual = WheelVisual(visualsRoot, "FL", new Vector3(-1.2f, 0.55f, 2.2f));
        controller.frontRightVisual = WheelVisual(visualsRoot, "FR", new Vector3(1.2f, 0.55f, 2.2f));
        controller.rearLeftVisual = WheelVisual(visualsRoot, "RL", new Vector3(-1.2f, 0.55f, -2.0f));
        controller.rearRightVisual = WheelVisual(visualsRoot, "RR", new Vector3(1.2f, 0.55f, -2.0f));
        controller.bedPivot = bedPivot.transform;
        controller.tailgate = tailgate;
        controller.bedCargo = holder;
        ExitPoint(controller, new Vector3(-2.1f, 0f, 2.4f));

        return controller;
    }

    private static WheelCollider Wheel(Transform parent, string name, Vector3 localPosition)
    {
        GameObject go = Empty("WheelCollider_" + name, parent, localPosition);
        WheelCollider wheel = go.AddComponent<WheelCollider>();
        wheel.radius = 0.55f;
        wheel.mass = 40f;
        wheel.suspensionDistance = 0.3f;
        wheel.wheelDampingRate = 1f;
        wheel.forceAppPointDistance = 0.1f;

        JointSpring spring = wheel.suspensionSpring;
        spring.spring = 80000f;
        spring.damper = 6000f;
        spring.targetPosition = 0.5f;
        wheel.suspensionSpring = spring;

        WheelFrictionCurve sideways = wheel.sidewaysFriction;
        sideways.stiffness = 1.6f;
        wheel.sidewaysFriction = sideways;

        go.layer = PhysicsLayers.Get(PhysicsLayers.Wheel);
        return wheel;
    }

    // Видимое колесо: пустой объект получает позу от WheelCollider, цилиндр внутри повёрнут осью вдоль X.
    private static Transform WheelVisual(Transform parent, string name, Vector3 localPosition)
    {
        GameObject pivot = Empty("WheelVisual_" + name, parent, localPosition);
        GameObject wheelMesh = Cyl("Tire", pivot.transform, Vector3.zero, 1.1f, 0.4f, tire, ColNone);
        wheelMesh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        Box("Hub", pivot.transform, Vector3.zero, new Vector3(0.44f, 0.4f, 0.4f), steel, false);
        return pivot.transform;
    }

    // ---------- Сыпучие грузы ----------

    private static GranuleSpawner BuildGranulePile(string name, Vector3 position, int count, float areaSide)
    {
        GameObject go = Empty(name, siteRoot, position);
        GranuleSpawner spawner = go.AddComponent<GranuleSpawner>();
        spawner.granulePrefab = PrefabFactory.Granule;
        spawner.count = count;
        spawner.areaSize = new Vector3(areaSide, 3f, areaSide);
        spawner.rescueBelowY = -TerrainDepth - 2f;   // в ямах гранулы могут лежать ниже нуля
        return spawner;
    }

    private static void BuildStones(Vector3 center)
    {
        Transform parent = Empty("Stones", siteRoot, Vector3.zero).transform;
        Material stone = Mat("Stone", C(120, 118, 112));
        System.Random random = new System.Random(7);
        for (int i = 0; i < 10; i++)
        {
            float size = 0.35f + (float)random.NextDouble() * 0.3f;
            Vector3 offset = new Vector3((float)random.NextDouble() * 4f - 2f, 0.4f + (i % 3) * 0.5f, (float)random.NextDouble() * 3f - 1.5f);
            GameObject rock = Box("Stone_" + i, parent, center + offset,
                new Vector3(size, size * 0.75f, size * 0.9f), stone);
            rock.transform.rotation = Quaternion.Euler(random.Next(360), random.Next(360), random.Next(360));
            Body(rock, 8f, 0.2f, 1.5f);
            rock.AddComponent<LooseMaterial>().materialName = "камень";
            SetLayer(rock, PhysicsLayers.Debris);
        }
    }

    private static void BuildBricks(Vector3 center)
    {
        Transform parent = Empty("Bricks", siteRoot, Vector3.zero).transform;
        Material brick = Mat("Brick", C(175, 80, 55));
        Material pallet = Mat("Pallet", C(160, 125, 80));

        GameObject palletObject = Box("Pallet", parent, center + new Vector3(0f, 0.075f, 0f), new Vector3(1.8f, 0.15f, 1.3f), pallet);
        SetLayer(palletObject, PhysicsLayers.Decor);

        // Штабель 3 × 4 × 3 кирпича с небольшими зазорами, чтобы физика не «взрывалась» при старте.
        for (int layer = 0; layer < 3; layer++)
        {
            for (int ix = 0; ix < 3; ix++)
            {
                for (int iz = 0; iz < 4; iz++)
                {
                    Vector3 local = new Vector3(-0.505f + ix * 0.505f, 0.15f + 0.105f + layer * 0.205f, -0.3825f + iz * 0.255f);
                    GameObject one = Box("Brick", parent, center + local, new Vector3(0.5f, 0.2f, 0.25f), brick);
                    Body(one, 2.5f, 0.1f, 0.5f);
                    one.AddComponent<LooseMaterial>().materialName = "кирпич";
                    SetLayer(one, PhysicsLayers.Debris);
                }
            }
        }
    }
}
