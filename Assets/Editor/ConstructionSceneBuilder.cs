using UnityEngine;
using UnityEngine.SceneManagement;
using static BuildKit;

// Editor-инструмент, ПЗ 12–16: собирает сцену 04_Construction — стройплощадку с бульдозером,
// экскаватором, башенным краном и самосвалом, кучами песка, камнями, кирпичами и грузами для крана.
// Здесь же стоит объект Cloud, который отправляет телеметрию техники в облако (цифровой двойник).
public static class ConstructionSceneBuilder
{
    public const string SceneName = "04_Construction";

    private static Material yellow, orange, dark, glass, steel, concrete, tire, red;

    public static void Build()
    {
        Scene scene = NewScene();
        CreateMaterials();
        OutdoorLighting();
        Sun(new Vector3(52f, 40f, 0f), 1.1f, new Color(1f, 0.96f, 0.9f));

        BuildSite();

        // --- Техника (задание 1) ---
        BulldozerController bulldozer = BuildBulldozer(new Vector3(-12f, 0f, -4f));
        ExcavatorController excavator = BuildExcavator(new Vector3(0f, 0f, 0f));
        CraneController crane = BuildCrane(new Vector3(16f, 0f, 14f));
        DumpTruckController truck = BuildDumpTruck(new Vector3(6.3f, 0.15f, 0.5f));

        // --- Сыпучие грузы (задание 2) ---
        GranuleSpawner mainPile = BuildGranulePile("SandPile_Excavator", new Vector3(0f, 0f, 8f), 200, 3.2f);
        GranuleSpawner smallPile = BuildGranulePile("SandPile_Bulldozer", new Vector3(-12f, 0f, 4.5f), 70, 2.2f);
        BuildStones(new Vector3(-12f, 0f, 8f));
        BuildBricks(new Vector3(-4f, 0f, -10f));
        BuildCraneCargo();

        // --- Камера и диспетчер ---
        Camera camera = MakeCamera("Main Camera", new Vector3(-12f, 12f, -16f), new Vector3(30f, 35f, 0f), true);
        MachineCamera machineCamera = camera.gameObject.AddComponent<MachineCamera>();

        GameObject managerObject = new GameObject("ConstructionManager");
        ConstructionManager manager = managerObject.AddComponent<ConstructionManager>();
        manager.machines = new MachineBase[] { bulldozer, excavator, crane, truck };
        manager.machineCamera = machineCamera;
        manager.startIndex = 1;

        // --- Цифровой двойник: сбор и отправка телеметрии (ПЗ 13–16) ---
        GameObject cloudObject = new GameObject("Cloud");
        TelemetryCollector collector = cloudObject.AddComponent<TelemetryCollector>();
        collector.machines = manager.machines;
        collector.granuleSpawners = new GranuleSpawner[] { mainPile, smallPile };
        CloudClient client = cloudObject.AddComponent<CloudClient>();
        client.collector = collector;

        Hint("ПЗ 12–16: стройплощадка",
            "1–4 — выбрать технику (подсказки по клавишам — слева вверху)\n" +
            "ПКМ + мышь — вращать камеру,  колесо — приблизить\n" +
            "Экскаватор: выдвинуть рукоять (T) и опустить стрелу в кучу (F),\n" +
            "подтянуть рукоять (G), зачерпнуть (Y), поднять стрелу (R),\n" +
            "повернуть башню к самосвалу (E), высыпать (H, затем T)\n" +
            "C — включить/выключить отправку телеметрии в облако");

        SaveScene(scene, SceneName);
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

    // ---------- Площадка ----------

    private static void BuildSite()
    {
        GameObject site = new GameObject("Site");
        Transform t = site.transform;
        Material soil = Mat("SiteSoil", C(150, 125, 95));
        PhysicMaterial groundPhysics = PhysMat("GroundPhysics", 0.9f, 0f);

        // Толстая плита земли: сквозь неё не проваливаются даже быстрые гранулы.
        GameObject ground = Box("Ground", t, new Vector3(0f, -1.5f, 0f), new Vector3(140f, 3f, 140f), soil);
        ground.GetComponent<Collider>().sharedMaterial = groundPhysics;

        // Забор и каркас здания — слой Decor (песок с ним не сталкивается).
        GameObject decor = Empty("Decor", t, Vector3.zero);
        Transform d = decor.transform;
        Material fence = Mat("SiteFence", C(60, 110, 160));
        Box("Fence_N", d, new Vector3(0f, 1f, 48f), new Vector3(96.4f, 2f, 0.2f), fence);
        Box("Fence_S", d, new Vector3(0f, 1f, -48f), new Vector3(96.4f, 2f, 0.2f), fence);
        Box("Fence_E", d, new Vector3(48f, 1f, 0f), new Vector3(0.2f, 2f, 96.4f), fence);
        Box("Fence_W", d, new Vector3(-48f, 1f, 0f), new Vector3(0.2f, 2f, 96.4f), fence);

        // Недостроенное здание: колонны и перекрытия.
        Vector3 frameCenter = new Vector3(30f, 0f, -18f);
        for (int floor = 0; floor < 2; floor++)
        {
            float y = floor * 3.6f;
            for (int ix = 0; ix < 3; ix++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Box("Column", d, frameCenter + new Vector3(-6f + ix * 6f, y + 1.7f, -4f + iz * 8f),
                        new Vector3(0.5f, 3.4f, 0.5f), concrete);
                }
            }
            Box("Slab", d, frameCenter + new Vector3(0f, y + 3.5f, 0f), new Vector3(14f, 0.3f, 10f), concrete);
        }

        // Площадка разгрузки для крана (просто отметка на земле).
        Box("UnloadZone", d, new Vector3(26f, 0.01f, 8f), new Vector3(6f, 0.02f, 6f), Mat("UnloadZone", C(230, 200, 60)), false);

        SetLayer(decor, PhysicsLayers.Decor);
        MakeStatic(site);
    }

    // ---------- Бульдозер ----------

    private static BulldozerController BuildBulldozer(Vector3 position)
    {
        GameObject root = new GameObject("Bulldozer");
        root.transform.position = position;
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

        SetLayer(root, PhysicsLayers.Machine);
        return controller;
    }

    // ---------- Экскаватор ----------

    private static ExcavatorController BuildExcavator(Vector3 position)
    {
        GameObject root = new GameObject("Excavator");
        root.transform.position = position;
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
        GameObject root = new GameObject("Crane");
        root.transform.position = position;
        Transform t = root.transform;

        Box("Base", t, new Vector3(0f, 0.3f, 0f), new Vector3(4f, 0.6f, 4f), concrete);
        Box("Mast", t, new Vector3(0f, 9.6f, 0f), new Vector3(1.2f, 18f, 1.2f), yellow);

        // Поворотная часть на вершине мачты.
        GameObject tower = Empty("TowerPivot", t, new Vector3(0f, 18.6f, 0f));
        Transform tw = tower.transform;
        Box("Cabin", tw, new Vector3(0f, 0.7f, 0f), new Vector3(1.5f, 1.4f, 1.5f), glass, false);
        Box("Jib", tw, new Vector3(0f, 1.2f, 8f), new Vector3(0.6f, 0.6f, 18f), yellow, false);
        Box("CounterJib", tw, new Vector3(0f, 1.2f, -4f), new Vector3(0.6f, 0.6f, 6f), yellow, false);
        Box("Counterweight", tw, new Vector3(0f, 0.6f, -6f), new Vector3(1.6f, 1.4f, 1.6f), concrete, false);

        // Тележка ездит под стрелой, под ней — трос и крюк.
        GameObject trolley = Empty("Trolley", tw, new Vector3(0f, 0.8f, 8f));
        Box("TrolleyBody", trolley.transform, Vector3.zero, new Vector3(0.9f, 0.25f, 0.9f), dark, false);
        GameObject cable = Cyl("Cable", trolley.transform, new Vector3(0f, -4f, 0f), 0.07f, 8f, dark, ColNone);

        GameObject hook = Empty("Hook", trolley.transform, new Vector3(0f, -8f, 0f));
        Box("HookBlock", hook.transform, Vector3.zero, new Vector3(0.5f, 0.4f, 0.5f), red);
        KinematicBody(hook);

        GameObject cameraTarget = Empty("CameraTarget", t, new Vector3(0f, 8f, 0f));

        CraneController controller = root.AddComponent<CraneController>();
        controller.machineId = "crane-1";
        controller.displayName = "Башенный кран";
        controller.cameraTarget = cameraTarget.transform;
        controller.tower = tower.transform;
        controller.trolley = trolley.transform;
        controller.hook = hook.transform;
        controller.cable = cable.transform;
        controller.trolleyPosition = 8f;
        controller.cableLength = 8f;

        SetLayer(root, PhysicsLayers.Machine);
        return controller;
    }

    private static void BuildCraneCargo()
    {
        Transform parent = new GameObject("CraneCargo").transform;
        Vector3[] positions =
        {
            new Vector3(16f, 0.45f, 23f),
            new Vector3(18.2f, 0.45f, 23f),
            new Vector3(17.1f, 1.3f, 23f),
            new Vector3(23f, 0.45f, 17f)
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
        GameObject root = new GameObject("DumpTruck");
        root.transform.position = position;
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
        GameObject go = new GameObject(name);
        go.transform.position = position;
        GranuleSpawner spawner = go.AddComponent<GranuleSpawner>();
        spawner.granulePrefab = PrefabFactory.Granule;
        spawner.count = count;
        spawner.areaSize = new Vector3(areaSide, 3f, areaSide);
        return spawner;
    }

    private static void BuildStones(Vector3 center)
    {
        Transform parent = new GameObject("Stones").transform;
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
        Transform parent = new GameObject("Bricks").transform;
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
