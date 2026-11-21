using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BuildKit;

// Editor-инструмент, ПЗ 13–16 (цифровой двойник): стенд «полупрозрачная машина» в 02_City —
// на тротуаре у восточного забора стройплощадки (вне забора). Стенд (подъёмник: дорожки и домкраты) неподвижен,
// машина — его дочерний объект «Car» с кинематическим Rigidbody: на стенде стоит на домкратах, с передачей
// съезжает и едет (MechanismDrive, MechanismStandMount). Всё из примитивов и сгенерированных мешей
// (шестерни GearVisual, обод руля и пружины ProceduralPartMesh, цепь и ремень LoopBeltVisual).
// Координаты машины — локальные: начало — на земле под серединой, машина смотрит вдоль +Z, двигатель продольно
// спереди (ГРМ, вентилятор и радиатор — впереди, оба коллектора — справа), за ним сцепление и КПП с
// промежуточным валом, карданный вал к заднему мосту; рулевая рейка — за передней осью, руль и педали — слева.
// Жёсткие группы мелких деталей помечены MechanismMeshMerge (в игре — один меш на материал).
// После сборки в лог пишутся габариты внутренних деталей относительно кузова (запас ≥ 0.05 м) и число рендереров.
// Вызывается из ConstructionSiteBuilder; Tools → Rebuild Mechanism Stand пересобирает только стенд в 02_City.
public static class MechanismStandBuilder
{
    // Тротуар между забором (x = −48) и дорогой (x = −46), высота плиты 0.15.
    public static readonly Vector3 StandPosition = new Vector3(-46.95f, 0.15f, -60f);
    private const string RootName = "MechanismStand";

    private const float RunwayTop = 0.08f;      // верх дорожек подъёмника (на них стоят колёса, когда машина опущена)
    private const float RunwayX = 0.68f;        // ось дорожки (колея 1.4, шина 0.2)
    private const float RunwayWidth = 0.28f;    // наружный край 0.82 — не шире кузова (±0.845)
    private const float StandLift = 0.15f;      // на сколько домкраты поднимают колёса над плитой
    private const float WheelRadius = 0.32f;
    private const float WheelY = WheelRadius;   // ось колёс над землёй (в координатах машины)
    private const float TrackHalf = 0.7f;       // половина колеи
    private const float FrontAxleZ = 1.45f;
    private const float RearAxleZ = -1.25f;
    private const float JackTop = 0.28f;        // верх домкрата — низ балки моста, в координатах машины
    private const float CrankY = 0.405f;        // ось коленвала, входного и вторичного валов
    private const float RodLength = 0.15f;      // = MechanismModel.rodLength по умолчанию
    private const float CrankRadius = 0.06f;    // = MechanismModel.crankRadius
    private const float BodyMargin = 0.05f;     // требуемый запас внутренних деталей до кузова
    private const int RendererBudget = 600;     // лимит рендереров машины в игре (после объединения)

    // Кузов (в координатах машины): по ним же проверяются габариты.
    private const float HoodY = 0.93f;          // центр капота и крышки багажника (толщина 0.03)
    private const float FloorTop = 0.13f;       // верх рамы (лонжеронов) — нижняя граница для внутренних деталей
    private const float FrameRailX = 0.37f;     // лонжероны рамы: внутри колёс даже при полном повороте руля
    private const float SideInnerX = 0.815f;    // внутренняя грань боковин
    private const float FrontInnerZ = 1.935f;
    private const float RearInnerZ = -1.735f;

    private static readonly float[] CylinderZ = { 0.55f, 0.75f, 0.95f, 1.15f };

    // ---------- Компоновка двигателя (y — от оси коленвала) ----------
    // Блок −0.10…0.29, головка 0.29…0.38, клапанная крышка 0.38…0.45; поршень в ВМТ: палец на r + l = 0.21,
    // верх поршня 0.28. Распредвал под крышкой, его звёздочка (r 0.05) и цепь — впереди блока в крышке ГРМ.
    private const float HeadBottom = 0.29f, HeadTop = 0.38f, CoverTop = 0.45f;
    private const float CamY = 0.40f, ValveY = 0.33f, ValveStem = 0.07f;
    private const float PlugX = 0.055f, SparkY = 0.30f;
    private const float ChainZ = 1.31f, BeltZ = 1.375f, FanY = 0.22f, FanZ = 1.62f;

    // ---------- Компоновка КПП (в координатах машины) ----------
    // Входной и вторичный валы соосны коленвалу, промежуточный — ниже на GearCenters. Порядок по Z (спереди):
    // постоянная пара, муфта 3–4, 3-я, 2-я, муфта 1–2, 1-я, задняя (с паразитной), муфта 5–R, 5-я.
    private const float GearCenters = 0.10f;
    private const float GearWidth = 0.028f;
    private const float GearboxModule = 0.006f;
    private const float ConstZ = 0.15f, ReverseZ = -0.19f;
    private static readonly float[] GearZ = { -0.12f, -0.02f, 0.05f, ConstZ, -0.28f };   // 1…5 (4-я — прямая)
    private static readonly float[] SyncZ = { -0.07f, 0.10f, -0.23f };                    // муфты 1–2, 3–4, 5–R
    private static readonly float[] ForkRailX = { -0.04f, 0f, 0.04f };
    private const float ForkRailY = 0.50f;
    private const float LeverPivotY = 0.535f, LeverZ = -0.05f;
    private const float RingRadius = 0.11f;     // коронная шестерня главной пары

    // ---------- Рулевое управление и салон ----------
    private static readonly Vector3 WheelCenter = new Vector3(-0.40f, 0.69f, 0.30f);     // центр руля
    private static readonly Vector3 ColumnJoint = new Vector3(-0.40f, 0.59f, 0.55f);     // шарнир колонки
    private const float PinionX = -0.22f, RackY = 0.25f, PinionTopY = 0.43f;
    private const float PedalPivotY = 0.52f, PedalZ = 0.62f;
    private const float SpringLength = 0.30f;

    private static Material bodyMat, housingMat, glass, crankMat, pistonMat, rodMat, valveMat, gearIdle, gearActive,
        gearGrind, shaftMat, diffMat, spiderMat, tireMat, rimMat, standMat, steelMat, sparkMat, plugMat, liftMat, frameMat,
        intakeMat, exhaustMat, hoseMat, radiatorMat, frictionMat, caliperMat, discMat, discHot, springMat, chainMat;

    // Вращающиеся узлы и их ось (в своих координатах) — для заметания при проверке габаритов.
    private static readonly Dictionary<Transform, Vector3> sweeps = new Dictionary<Transform, Vector3>();

    // Пересобрать только стенд в 02_City (остальная сцена не трогается). Для batch: -executeMethod MechanismStandBuilder.RebuildInCity
    [MenuItem("Tools/Rebuild Mechanism Stand (02_City)")]
    public static void RebuildInCity()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath(CitySceneBuilder.SceneName), OpenSceneMode.Single);
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == RootName) Object.DestroyImmediate(go);
        }
        ConstructionManager manager = Object.FindObjectOfType<ConstructionManager>();
        if (manager == null)
        {
            Debug.LogError("MechanismStandBuilder: в 02_City нет ConstructionManager");
            return;
        }
        Build(manager);
        SaveScene(scene, CitySceneBuilder.SceneName);
        AssetDatabase.SaveAssets();
        Debug.Log("MechanismStandBuilder: стенд пересобран в " + CitySceneBuilder.SceneName);
    }

    public static void Build(ConstructionManager manager)
    {
        CreateMaterials();
        sweeps.Clear();

        GameObject root = new GameObject(RootName);
        root.transform.position = StandPosition;
        Transform t = root.transform;

        // Стенд-подъёмник: две дорожки под колёсами (с коллайдером — на них стоит машина и игрок), поперечины,
        // упоры колёс и ступеньки-заезды на концах, четыре домкрата под мостами (pivot — на земле, масштаб по Y =
        // высота: MechanismStandMount опускает их, когда машина съезжает). Между дорожками — земля, не «ковёр».
        BuildLift(t);
        float jackHeight = RunwayTop + StandLift + JackTop;   // от земли до балки моста поднятой машины
        List<Transform> jacks = new List<Transform>();
        float[] jackZ = { FrontAxleZ, RearAxleZ };
        foreach (float z in jackZ)
        {
            foreach (float x in new[] { -0.48f, 0.48f })   // между лонжеронами рамы и дорожками
            {
                Box("JackBase", t, new Vector3(x, 0.015f, z), new Vector3(0.11f, 0.03f, 0.16f), liftMat, false);
                Transform jack = Empty("Jack", t, new Vector3(x, 0f, z)).transform;
                Box("Post", jack, new Vector3(0f, 0.5f, 0f), new Vector3(0.1f, 1f, 0.1f), steelMat, false);
                jack.localScale = new Vector3(1f, jackHeight, 1f);
                jacks.Add(jack);
            }
        }
        Transform anchor = Empty("CarAnchor", t, new Vector3(0f, RunwayTop + StandLift, 0f)).transform;

        // Машина: всё, что едет, — внутри Car.
        GameObject car = Empty("Car", t, anchor.localPosition);
        Transform c = car.transform;
        // Коллайдер кузова: игрок не проходит сквозь машину и может навести на неё прицел; его же
        // MechanismDrive не считает препятствием. Составной: центральный Box с низом на BodyColliderBottom
        // (клиренс выше бордюра и хода подвески) и скосы спереди и сзади — упёршись в бордюр, кузов поднимается.
        BuildBodyColliders(c);
        Rigidbody rb = KinematicBody(car);
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        MechanismModel model = car.AddComponent<MechanismModel>();
        model.ConfigureChassis(TrackHalf * 2f, FrontAxleZ - RearAxleZ, WheelRadius);
        MechanismVisuals engineVisuals = car.AddComponent<MechanismVisuals>();
        MechanismDrivelineVisuals lineVisuals = car.AddComponent<MechanismDrivelineVisuals>();
        MechanismChassisVisuals chassisVisuals = car.AddComponent<MechanismChassisVisuals>();
        model.ConfigureVisuals(engineVisuals, lineVisuals, chassisVisuals);
        Wire(engineVisuals, "model", model);
        Wire(lineVisuals, "model", model);
        Wire(chassisVisuals, "model", model);

        float chainLength, beltLength, jointAngle;
        Transform engine = BuildEngine(c, model, engineVisuals, out chainLength, out beltLength);
        Transform cooling = BuildCooling(c);
        Transform gearbox = BuildGearbox(c, model, lineVisuals, engineVisuals);
        Transform driveline = BuildDriveline(c, model, lineVisuals, chassisVisuals, out jointAngle);
        Transform steering = BuildSteering(c, model, chassisVisuals);
        Transform cabin = BuildCabin(c, chassisVisuals);
        Transform suspension = BuildSuspension(c, chassisVisuals);
        Transform chassis = BuildChassis(c, model);
        Renderer[] panels = BuildBody(c);
        model.ConfigureLoops(chainLength, beltLength, jointAngle);
        Wire(chassisVisuals, "discMaterial", discMat);
        Wire(chassisVisuals, "discHotMaterial", discHot);

        BodyTransparency transparency = car.AddComponent<BodyTransparency>();
        transparency.SetRenderers(panels);

        // Физическое вождение: четыре WheelCollider в центрах колёс (ПЛ, ПП, ЗЛ, ЗП), слой Wheel (как у самосвала).
        Vector3[] wheelCenters =
        {
            new Vector3(-TrackHalf, WheelY, FrontAxleZ), new Vector3(TrackHalf, WheelY, FrontAxleZ),
            new Vector3(-TrackHalf, WheelY, RearAxleZ), new Vector3(TrackHalf, WheelY, RearAxleZ),
        };
        string[] wheelNames = { "WheelCollider_FL", "WheelCollider_FR", "WheelCollider_RL", "WheelCollider_RR" };
        WheelCollider[] wheelColliders = new WheelCollider[4];
        Transform wheelRoot = Empty("PhysicsWheels", c, Vector3.zero).transform;
        for (int i = 0; i < 4; i++)
        {
            GameObject w = Empty(wheelNames[i], wheelRoot, wheelCenters[i]);
            wheelColliders[i] = w.AddComponent<WheelCollider>();
            wheelColliders[i].radius = WheelRadius;
        }
        MechanismVehiclePhysics vehicle = car.AddComponent<MechanismVehiclePhysics>();
        vehicle.Configure(model, wheelColliders, wheelCenters);

        MechanismDrive drive = car.AddComponent<MechanismDrive>();
        drive.Configure(model, vehicle);
        MechanismStandMount mount = car.AddComponent<MechanismStandMount>();
        mount.Configure(drive, anchor, jacks.ToArray(), StandLift, jackHeight);

        MechanismController controller = car.AddComponent<MechanismController>();
        controller.machineId = "mechanism-1";
        controller.displayName = "Полупрозрачная машина";
        controller.cameraTarget = Empty("CameraTarget", c, new Vector3(0f, 0.8f, 0f)).transform;
        controller.exitPoint = Empty("ExitPoint", c, new Vector3(0f, 0f, 2.6f)).transform;   // на стенде — на тротуар, не на дорогу
        controller.Configure(model, transparency, drive, mount);

        MachineSeat seat = car.AddComponent<MachineSeat>();
        seat.machine = controller;
        seat.manager = manager;
        List<Renderer> tires = new List<Renderer>();
        foreach (Renderer r in car.GetComponentsInChildren<Renderer>())
        {
            if (r.name == "Tire") tires.Add(r);
        }
        seat.highlightRenderers = tires.ToArray();
        SetLayer(car, PhysicsLayers.Machine);
        SetLayer(wheelRoot.gameObject, PhysicsLayers.Wheel);

        // Колея на Terrain площадки (если машина заехала туда): четыре колеса, шина 0.2 м. В физике — по
        // WheelHit колёс (шире и темнее при проскальзывании), в кинематике — по точкам под колёсами.
        TrackMarker marker = car.AddComponent<TrackMarker>();
        marker.Configure(new[]
        {
            new Vector3(-TrackHalf, 0f, FrontAxleZ), new Vector3(TrackHalf, 0f, FrontAxleZ),
            new Vector3(-TrackHalf, 0f, RearAxleZ), new Vector3(TrackHalf, 0f, RearAxleZ),
        }, wheelColliders, 0.2f);
        car.AddComponent<MechanismWheelEffects>().Configure(vehicle, marker);

        CheckBounds(c, new[] { engine, cooling, gearbox, driveline, steering, cabin, suspension }, chassis);
        ReportRenderers(c);
    }

    private static void CreateMaterials()
    {
        bodyMat = Mat("MechBody", C(120, 180, 230));
        // Прозрачный режим задаётся и в ассете, чтобы вариант шейдера с _ALPHABLEND_ON попал в сборку;
        // во время игры его переключает BodyTransparency (клавиша T).
        BodyTransparency.ApplyMode(bodyMat, true, 0.25f);
        housingMat = Mat("MechHousing", C(200, 210, 220));
        BodyTransparency.ApplyMode(housingMat, true, 0.12f);
        UnityEditor.EditorUtility.SetDirty(bodyMat);
        UnityEditor.EditorUtility.SetDirty(housingMat);
        glass = Glass("MechGlass", new Color(0.7f, 0.85f, 1f, 0.15f));

        crankMat = Mat("MechCrank", C(255, 140, 20));          // коленвал — оранжевый
        pistonMat = Mat("MechPiston", C(230, 40, 40));         // поршни — красные
        rodMat = Mat("MechRod", C(250, 120, 120));
        valveMat = Mat("MechValve", C(250, 220, 40));          // распредвал и клапаны — жёлтые
        gearIdle = Mat("MechGearIdle", C(40, 90, 200));        // коробка — синяя
        gearActive = Glow("MechGearActive", C(60, 230, 255), new Color(0.1f, 0.6f, 0.8f));
        gearGrind = Glow("MechGearGrind", C(255, 60, 40), new Color(1.6f, 0.2f, 0.1f));   // «хруст» синхронизатора
        shaftMat = Mat("MechShaft", C(40, 190, 80));           // валы и кардан — зелёные
        diffMat = Mat("MechDiff", C(190, 60, 200));            // дифференциал — фиолетовый
        spiderMat = Mat("MechSpider", C(255, 150, 230));
        tireMat = Mat("MechTire", C(30, 30, 32));
        rimMat = Mat("MechRim", C(210, 210, 215));
        standMat = Mat("MechStand", C(70, 75, 80));
        steelMat = Mat("MechSteel", C(150, 150, 155));
        sparkMat = Glow("MechSpark", C(255, 255, 160), new Color(2f, 2f, 0.6f));
        plugMat = Mat("MechPlug", C(240, 240, 235));          // изолятор свечи — белый
        liftMat = Mat("MechLift", C(235, 185, 30));           // упоры подъёмника и вилки КПП — жёлтые
        frameMat = Mat("MechFrame", C(55, 58, 64));           // рама машины — тёмная сталь
        intakeMat = Mat("MechIntake", C(175, 185, 200));      // впуск — светлый алюминий
        exhaustMat = Mat("MechExhaust", C(150, 85, 55));      // выпуск — окалина
        hoseMat = Mat("MechHose", C(20, 20, 22));
        radiatorMat = Mat("MechRadiator", C(90, 110, 125));
        frictionMat = Mat("MechFriction", C(120, 80, 45));    // накладки сцепления
        caliperMat = Mat("MechCaliper", C(200, 35, 35));
        discMat = Mat("MechBrakeDisc", C(175, 175, 180));
        discHot = Glow("MechBrakeDiscHot", C(255, 120, 40), new Color(1.4f, 0.45f, 0.05f));   // диск при торможении
        springMat = Mat("MechSpring", C(60, 200, 220));
        chainMat = Mat("MechChain", C(90, 90, 96));
    }

    // ---------- Кузовной коллайдер (физическое вождение, бордюры) ----------

    private const float BodyColliderBottom = 0.32f;   // низ кузовного коллайдера над землёй в покое, м
    private const float BodyColliderTop = 1.40f;
    private const float BodyFront = 1.96f, BodyRear = -1.76f, BodyHalfWidth = 0.845f;
    private const float BumperDepth = 0.31f;          // длина скоса по машине, м
    private const float BumperAngle = 30f;            // уклон нижнего края спереди и сзади к горизонтали, °
    private const float WedgeThickness = 0.2f;

    private static void BuildBodyColliders(Transform car)
    {
        PhysicMaterial material = BodyPhysicMaterial();
        Transform root = Empty("BodyColliders", car, Vector3.zero).transform;
        float width = BodyHalfWidth * 2f;
        float mainFront = BodyFront - BumperDepth, mainRear = BodyRear + BumperDepth;
        float rise = BumperDepth * Mathf.Tan(BumperAngle * Mathf.Deg2Rad);   // на сколько скос поднимает край
        float edgeBottom = BodyColliderBottom + rise;

        BodyBox(root, "Main", new Vector3(0f, (BodyColliderBottom + BodyColliderTop) * 0.5f, (mainFront + mainRear) * 0.5f),
                new Vector3(width, BodyColliderTop - BodyColliderBottom, mainFront - mainRear), Quaternion.identity, material);
        BodyBox(root, "FrontUpper", new Vector3(0f, (edgeBottom + BodyColliderTop) * 0.5f, (BodyFront + mainFront) * 0.5f),
                new Vector3(width, BodyColliderTop - edgeBottom, BumperDepth), Quaternion.identity, material);
        BodyBox(root, "RearUpper", new Vector3(0f, (edgeBottom + BodyColliderTop) * 0.5f, (BodyRear + mainRear) * 0.5f),
                new Vector3(width, BodyColliderTop - edgeBottom, BumperDepth), Quaternion.identity, material);
        // Клин: нижняя грань — от низа центрального Box до поднятого края, тело — внутрь кузова.
        float slope = BumperDepth / Mathf.Cos(BumperAngle * Mathf.Deg2Rad);
        Wedge(root, "FrontWedge", new Vector3(0f, (BodyColliderBottom + edgeBottom) * 0.5f, (BodyFront + mainFront) * 0.5f),
              Quaternion.Euler(-BumperAngle, 0f, 0f), width, slope, material);
        Wedge(root, "RearWedge", new Vector3(0f, (BodyColliderBottom + edgeBottom) * 0.5f, (BodyRear + mainRear) * 0.5f),
              Quaternion.Euler(BumperAngle, 0f, 0f), width, slope, material);
    }

    private static void Wedge(Transform root, string name, Vector3 bottomMid, Quaternion rotation, float width, float slope, PhysicMaterial material)
    {
        Vector3 center = bottomMid + rotation * Vector3.up * (WedgeThickness * 0.5f);
        BodyBox(root, name, center, new Vector3(width, WedgeThickness, slope), rotation, material);
    }

    private static void BodyBox(Transform root, string name, Vector3 center, Vector3 size, Quaternion rotation, PhysicMaterial material)
    {
        GameObject go = Empty("BodyCollider_" + name, root, center);
        go.transform.localRotation = rotation;
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.size = size;
        box.sharedMaterial = material;
    }

    // Материал кузова: без отскока (bounciness 0, Minimum — отскок не наследуется от бордюра), трение
    // поменьше и Minimum — кузов съезжает по скосу на бордюр и по стене, а не цепляется.
    private static PhysicMaterial BodyPhysicMaterial()
    {
        const string path = "Assets/Materials/MechBodyPhysics.physicMaterial";
        PhysicMaterial material = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(path);
        if (material == null)
        {
            material = new PhysicMaterial("MechBodyPhysics");
            AssetDatabase.CreateAsset(material, path);
        }
        material.bounciness = 0f;
        material.bounceCombine = PhysicMaterialCombine.Minimum;
        material.dynamicFriction = 0.35f;
        material.staticFriction = 0.35f;
        material.frictionCombine = PhysicMaterialCombine.Minimum;
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- Связывание полей показа (SerializedObject: поля приватные, [SerializeField]) ----------

    private static void Wire(Object target, string field, Object value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogError("MechanismStandBuilder: нет поля " + field + " у " + target.GetType().Name); return; }
        p.objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void WireArray(Object target, string field, Object[] values)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null || !p.isArray) { Debug.LogError("MechanismStandBuilder: нет массива " + field + " у " + target.GetType().Name); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void WireFloats(Object target, string field, float[] values)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null || !p.isArray) { Debug.LogError("MechanismStandBuilder: нет массива " + field + " у " + target.GetType().Name); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).floatValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void WireFloat(Object target, string field, float value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogError("MechanismStandBuilder: нет поля " + field + " у " + target.GetType().Name); return; }
        p.floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------- Общие построители ----------

    // Жёсткая группа: в игре все её рендереры объединятся в один меш на материал.
    private static Transform Group(string name, Transform parent, Vector3 position)
    {
        GameObject go = Empty(name, parent, position);
        go.AddComponent<MechanismMeshMerge>();
        return go.transform;
    }

    // Вращающийся узел (ось — в его координатах): для заметания при проверке габаритов.
    private static Transform Spinning(Transform t, Vector3 axis)
    {
        sweeps[t] = axis;
        return t;
    }

    // Цилиндр с осью Z (вал, шейка, маховик) или Y (alongY).
    private static GameObject Axis(string name, Transform parent, Vector3 position, float diameter, float length,
        Material material, bool alongY = false)
    {
        GameObject go = Cyl(name, parent, position, diameter, length, material, ColNone);
        if (!alongY) go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        return go;
    }

    // Цилиндр с осью X (полуось, балка, тормозной диск).
    private static GameObject AxisX(string name, Transform parent, Vector3 position, float diameter, float length, Material material)
    {
        GameObject go = Cyl(name, parent, position, diameter, length, material, ColNone);
        go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        return go;
    }

    // Цилиндр от точки a до точки b (патрубки, шланги, тяги).
    private static GameObject Segment(string name, Transform parent, Vector3 a, Vector3 b, float diameter, Material material)
    {
        GameObject go = Cyl(name, parent, (a + b) * 0.5f, diameter, (b - a).magnitude, material, ColNone);
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
        return go;
    }

    // Шестерня с осью Z (дочерний объект повёрнут: ось меша Y → Z).
    private static Renderer Gear(string name, Transform parent, Vector3 position, float radius, Material material)
    {
        return GearAlong(name, parent, position, Quaternion.Euler(90f, 0f, 0f), radius, GearWidth, material, GearboxModule);
    }

    private static Renderer GearAlong(string name, Transform parent, Vector3 position, Quaternion rotation, float radius,
        float width, Material material, float module = 0.01f, float cone = 1f)
    {
        GameObject go = Empty(name, parent, position);
        go.transform.localRotation = rotation;
        go.AddComponent<MeshFilter>();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        int teeth = Mathf.Max(6, Mathf.RoundToInt(2f * radius / module));
        go.AddComponent<GearVisual>().Configure(teeth, radius, Mathf.Min(0.008f, radius * 0.3f), width, cone);
        return renderer;
    }

    private static GameObject MeshPart(string name, Transform parent, Vector3 position, Material material)
    {
        GameObject go = Empty(name, parent, position);
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    // ---------- Двигатель ----------

    private static Transform BuildEngine(Transform t, MechanismModel model, MechanismVisuals visuals,
        out float chainLength, out float beltLength)
    {
        Transform engine = Empty("Engine", t, new Vector3(0f, CrankY, 0f)).transform;
        float r = CrankRadius;

        // Неподвижное: блок, головка, крышки, поддон, свечи, коллекторы, корпус дросселя, помпа.
        Transform fixedPart = Group("EngineStatic", engine, Vector3.zero);
        Box("Block", fixedPart, new Vector3(0f, (HeadBottom - 0.10f) * 0.5f, 0.85f), new Vector3(0.3f, HeadBottom + 0.10f, 0.86f), housingMat, false);
        Box("CylinderHead", fixedPart, new Vector3(0f, (HeadBottom + HeadTop) * 0.5f, 0.85f), new Vector3(0.3f, HeadTop - HeadBottom, 0.86f), housingMat, false);
        Box("ValveCover", fixedPart, new Vector3(0f, (HeadTop + CoverTop) * 0.5f, 0.85f), new Vector3(0.26f, CoverTop - HeadTop, 0.8f), housingMat, false);
        Box("OilPan", fixedPart, new Vector3(0f, -0.145f, 0.85f), new Vector3(0.26f, 0.09f, 0.7f), housingMat, false);
        Box("TimingCover", fixedPart, new Vector3(0f, 0.2085f, ChainZ), new Vector3(0.17f, 0.497f, 0.06f), housingMat, false);
        Axis("WaterPump", fixedPart, new Vector3(0f, FanY, 1.35f), 0.07f, 0.02f, housingMat);
        for (int i = 0; i < 4; i++)
        {
            // Свеча: металлический корпус в головке (электрод — у камеры сгорания), белый изолятор под крышкой.
            Cyl("PlugBody_" + (i + 1), fixedPart, new Vector3(PlugX, SparkY + 0.025f, CylinderZ[i]), 0.022f, 0.05f, steelMat, ColNone);
            Cyl("PlugInsulator_" + (i + 1), fixedPart, new Vector3(PlugX, SparkY + 0.075f, CylinderZ[i]), 0.014f, 0.05f, plugMat, ColNone);
        }
        // Впуск (справа, выше): ресивер, четыре патрубка к головке, корпус дросселя и воздушный фильтр спереди.
        Box("IntakePlenum", fixedPart, new Vector3(0.30f, 0.36f, 0.85f), new Vector3(0.07f, 0.07f, 0.72f), intakeMat, false);
        Axis("ThrottleBody", fixedPart, new Vector3(0.30f, 0.36f, 1.24f), 0.06f, 0.06f, housingMat);
        Axis("AirFilter", fixedPart, new Vector3(0.30f, 0.36f, 1.31f), 0.10f, 0.06f, frameMat);
        // Выпуск (справа, ниже): четыре трубы к коллектору, приёмная труба вниз и назад, глушитель под салоном.
        for (int i = 0; i < 4; i++)
        {
            Box("IntakeRunner_" + (i + 1), fixedPart, new Vector3(0.2075f, 0.355f, CylinderZ[i]), new Vector3(0.115f, 0.04f, 0.04f), intakeMat, false);
            Segment("ExhaustHeader_" + (i + 1), fixedPart, new Vector3(0.15f, 0.31f, CylinderZ[i]),
                new Vector3(0.25f, 0.12f, Mathf.Lerp(CylinderZ[i], 0.78f, 0.4f)), 0.035f, exhaustMat);
        }
        Segment("ExhaustCollector", fixedPart, new Vector3(0.25f, 0.12f, 1.05f), new Vector3(0.25f, 0.12f, 0.50f), 0.05f, exhaustMat);
        Segment("Downpipe", fixedPart, new Vector3(0.25f, 0.12f, 0.50f), new Vector3(0.25f, -0.19f, 0.25f), 0.045f, exhaustMat);
        Segment("ExhaustPipe", fixedPart, new Vector3(0.25f, -0.19f, 0.25f), new Vector3(0.25f, -0.19f, -0.65f), 0.045f, exhaustMat);
        Box("Muffler", fixedPart, new Vector3(0.25f, -0.17f, -0.80f), new Vector3(0.12f, 0.09f, 0.32f), exhaustMat, false);

        // Коленвал: коренные шейки, носок, маховик с венцом, на каждый цилиндр — шатунная шейка под углом
        // −смещение цикла, две щеки и два противовеса напротив шейки; спереди звёздочка ГРМ и шкив ремня.
        Transform crank = Spinning(Empty("Crankshaft", engine, Vector3.zero).transform, Vector3.forward);
        Transform crankBody = Group("CrankBody", crank, Vector3.zero);
        Axis("MainJournal", crankBody, new Vector3(0f, 0f, 0.83f), 0.05f, 0.86f, crankMat);
        Axis("Snout", crankBody, new Vector3(0f, 0f, 1.325f), 0.03f, 0.13f, crankMat);
        GearAlong("Flywheel", crankBody, new Vector3(0f, 0f, 0.36f), Quaternion.Euler(90f, 0f, 0f), 0.15f, 0.03f, crankMat, 0.012f);
        Box("FlywheelMark", crankBody, new Vector3(0f, 0.135f, 0.342f), new Vector3(0.03f, 0.025f, 0.006f), rimMat, false);
        GearAlong("CrankSprocket", crankBody, new Vector3(0f, 0f, ChainZ), Quaternion.Euler(90f, 0f, 0f), model.CrankSprocketRadius, 0.014f, chainMat, 0.006f);
        Axis("CrankPulley", crankBody, new Vector3(0f, 0f, BeltZ), 2f * model.CrankPulleyRadius, 0.02f, steelMat);
        for (int i = 0; i < 4; i++)
        {
            float beta = -MechanismModel.CycleOffset[i] * Mathf.Deg2Rad;
            Vector3 pin = new Vector3(r * Mathf.Sin(beta), r * Mathf.Cos(beta), CylinderZ[i]);
            Vector3 radial = new Vector3(pin.x, pin.y, 0f).normalized;
            Quaternion along = Quaternion.Euler(0f, 0f, -beta * Mathf.Rad2Deg);
            Axis("CrankPin_" + (i + 1), crankBody, pin, 0.04f, 0.05f, crankMat);
            foreach (float s in new[] { -1f, 1f })
            {
                float wz = CylinderZ[i] + s * 0.034f;
                Box("CrankWeb_" + (i + 1), crankBody, new Vector3(pin.x * 0.5f, pin.y * 0.5f, wz), new Vector3(0.05f, r + 0.05f, 0.016f), crankMat, false)
                    .transform.localRotation = along;
                Box("Counterweight_" + (i + 1), crankBody, -radial * 0.035f + Vector3.forward * wz, new Vector3(0.10f, 0.045f, 0.016f), crankMat, false)
                    .transform.localRotation = along;
            }
        }
        // Нажимной диск сцепления вращается с маховиком, а по педали отходит назад (MechanismVisuals).
        Transform plate = Group("PressurePlate", crank, new Vector3(0f, 0f, 0.326f));
        Axis("Plate", plate, Vector3.zero, 0.25f, 0.013f, steelMat);
        Axis("Diaphragm", plate, new Vector3(0f, 0f, -0.01f), 0.20f, 0.005f, springMat);

        // Поршни (поставлены в ВМТ — самое высокое положение) с кольцами, шатуны с крышками и болтами
        // (pivot — на шатунной шейке; MechanismVisuals поворачивает их к пальцу), свечи с искрой, клапаны.
        float pistonTdc = r + RodLength + 0.03f;   // центр поршня в ВМТ (палец + pistonPinOffset)
        Transform[] pistons = new Transform[4], rods = new Transform[4], intake = new Transform[4], exhaust = new Transform[4];
        Renderer[] sparks = new Renderer[4];
        for (int i = 0; i < 4; i++)
        {
            float z = CylinderZ[i];
            Transform piston = Group("Piston_" + (i + 1), engine, new Vector3(0f, pistonTdc, z));
            Axis("Body", piston, Vector3.zero, 0.13f, 0.08f, pistonMat, true);
            Axis("Ring1", piston, new Vector3(0f, 0.026f, 0f), 0.133f, 0.006f, frameMat, true);
            Axis("Ring2", piston, new Vector3(0f, 0.012f, 0f), 0.133f, 0.006f, frameMat, true);
            pistons[i] = piston;

            Transform rod = Group("Rod_" + (i + 1), engine, new Vector3(0f, r, z));
            Box("Shank", rod, new Vector3(0f, RodLength * 0.5f, 0f), new Vector3(0.022f, RodLength - 0.05f, 0.016f), rodMat, false);
            Axis("BigEnd", rod, Vector3.zero, 0.06f, 0.024f, rodMat);
            Box("Cap", rod, new Vector3(0f, -0.028f, 0f), new Vector3(0.075f, 0.022f, 0.024f), steelMat, false);
            Cyl("BoltL", rod, new Vector3(-0.028f, -0.02f, 0f), 0.008f, 0.05f, steelMat, ColNone);
            Cyl("BoltR", rod, new Vector3(0.028f, -0.02f, 0f), 0.008f, 0.05f, steelMat, ColNone);
            Axis("SmallEnd", rod, new Vector3(0f, RodLength, 0f), 0.034f, 0.022f, rodMat);
            rods[i] = rod;

            GameObject spark = Sph("Spark_" + (i + 1), engine, new Vector3(PlugX, SparkY, z), 0.035f, sparkMat, false);
            sparks[i] = spark.GetComponent<Renderer>();
            sparks[i].enabled = false;
            intake[i] = Valve("IntakeValve_" + (i + 1), engine, new Vector3(0f, ValveY, z - 0.04f));
            exhaust[i] = Valve("ExhaustValve_" + (i + 1), engine, new Vector3(0f, ValveY, z + 0.04f));
        }

        // Распредвал (φ/2): кулачки направлены так, что при середине открытия клапана смотрят вниз (на клапан);
        // спереди — звёздочка вдвое больше звёздочки коленвала (передаточное 2:1).
        Transform cam = Spinning(Group("Camshaft", engine, new Vector3(0f, CamY, 0f)), Vector3.forward);
        Axis("CamShaft", cam, new Vector3(0f, 0f, 0.88f), 0.03f, 0.86f, valveMat);
        for (int i = 0; i < 4; i++)
        {
            Lobe(cam, "IntakeLobe_" + (i + 1), CylinderZ[i] - 0.04f, LobeAngle(i, model.IntakeCenter));
            Lobe(cam, "ExhaustLobe_" + (i + 1), CylinderZ[i] + 0.04f, LobeAngle(i, model.ExhaustCenter));
        }
        float camSprocket = 2f * model.CrankSprocketRadius;
        GearAlong("CamSprocket", cam, new Vector3(0f, 0f, ChainZ), Quaternion.Euler(90f, 0f, 0f), camSprocket, 0.014f, chainMat, 0.006f);

        // Цепь ГРМ (звёздочка коленвала → звёздочка распредвала) и ремень (шкив коленвала → шкив вентилятора):
        // один меш на контур, шаг звеньев ≈ 12 мм.
        Vector2 crankAxis = Vector2.zero, camAxis = new Vector2(0f, CamY), fanAxis = new Vector2(0f, FanY);
        chainLength = LoopBeltVisual.LoopLength(crankAxis, model.CrankSprocketRadius, camAxis, camSprocket);
        LoopBeltVisual chain = MeshPart("TimingChain", engine, new Vector3(0f, 0f, ChainZ), chainMat).AddComponent<LoopBeltVisual>();
        chain.Configure(crankAxis, model.CrankSprocketRadius, camAxis, camSprocket, Mathf.RoundToInt(chainLength / 0.012f), 0.75f, 0.006f, 0.012f);
        beltLength = LoopBeltVisual.LoopLength(crankAxis, model.CrankPulleyRadius, fanAxis, model.FanPulleyRadius);
        LoopBeltVisual belt = MeshPart("FanBelt", engine, new Vector3(0f, 0f, BeltZ), hoseMat).AddComponent<LoopBeltVisual>();
        belt.Configure(crankAxis, model.CrankPulleyRadius, fanAxis, model.FanPulleyRadius, Mathf.RoundToInt(beltLength / 0.012f), 0.92f, 0.007f, 0.016f);

        // Вентилятор на валу помпы: шкив, вал, ступица и четыре лопасти с наклоном.
        Transform fan = Spinning(Group("Fan", engine, new Vector3(0f, FanY, 0f)), Vector3.forward);
        Axis("FanPulley", fan, new Vector3(0f, 0f, BeltZ), 2f * model.FanPulleyRadius, 0.02f, steelMat);
        Axis("FanShaft", fan, new Vector3(0f, 0f, (BeltZ + FanZ) * 0.5f), 0.02f, FanZ - BeltZ, steelMat);
        Axis("FanHub", fan, new Vector3(0f, 0f, FanZ), 0.06f, 0.03f, frameMat);
        for (int k = 0; k < 4; k++)
        {
            float a = k * 90f + 45f;
            Vector3 dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0f);
            Box("Blade", fan, dir * 0.095f + Vector3.forward * FanZ, new Vector3(0.13f, 0.05f, 0.006f), liftMat, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, a) * Quaternion.Euler(25f, 0f, 0f);
        }

        // Дроссельная заслонка: диск в корпусе дросселя, поворот вокруг X на угол от педали газа.
        Transform throttle = Empty("ThrottlePlate", engine, new Vector3(0.30f, 0.36f, 1.24f)).transform;
        Axis("Plate", throttle, Vector3.zero, 0.054f, 0.004f, steelMat);
        throttle.localRotation = Quaternion.Euler(model.ThrottleClosedAngle, 0f, 0f);

        Wire(visuals, "crankshaft", crank);
        Wire(visuals, "camshaft", cam);
        WireArray(visuals, "pistons", pistons);
        WireArray(visuals, "rods", rods);
        WireArray(visuals, "intakeValves", intake);
        WireArray(visuals, "exhaustValves", exhaust);
        WireArray(visuals, "sparks", sparks);
        WireFloats(visuals, "cylinderZ", (float[])CylinderZ.Clone());
        Wire(visuals, "timingChain", chain);
        Wire(visuals, "fanBelt", belt);
        Wire(visuals, "fan", fan);
        Wire(visuals, "throttlePlate", throttle);
        Wire(visuals, "pressurePlate", plate);
        return engine;
    }

    // Угол кулачка на распредвале: он смотрит вниз (180° от +Y), когда угол цикла цилиндра = center.
    private static float LobeAngle(int cylinder, float center)
    {
        float crankAtCenter = center + MechanismModel.CycleOffset[cylinder];   // φ, при котором cycle = center
        return 180f - crankAtCenter * 0.5f;
    }

    private static void Lobe(Transform cam, string name, float z, float angleDeg)
    {
        float a = angleDeg * Mathf.Deg2Rad;
        GameObject lobe = Box(name, cam, new Vector3(0.013f * Mathf.Sin(a), 0.013f * Mathf.Cos(a), z),
            new Vector3(0.03f, 0.05f, 0.02f), valveMat, false);
        lobe.transform.localRotation = Quaternion.Euler(0f, 0f, -angleDeg);
    }

    private static Transform Valve(string name, Transform engine, Vector3 position)
    {
        Transform valve = Group(name, engine, position);
        Cyl("Stem", valve, Vector3.zero, 0.012f, ValveStem, valveMat, ColNone);
        Cyl("Head", valve, new Vector3(0f, -ValveStem * 0.5f, 0f), 0.035f, 0.008f, valveMat, ColNone);
        return valve;
    }

    // ---------- Охлаждение (впереди двигателя, координаты машины) ----------

    private static Transform BuildCooling(Transform t)
    {
        Transform cool = Group("Cooling", t, Vector3.zero);
        Box("RadiatorCore", cool, new Vector3(0f, 0.56f, 1.80f), new Vector3(0.56f, 0.42f, 0.04f), radiatorMat, false);
        for (int k = 0; k < 14; k++)
        {
            Box("Fin", cool, new Vector3(-0.26f + k * 0.04f, 0.56f, 1.775f), new Vector3(0.006f, 0.40f, 0.012f), steelMat, false);
        }
        Box("TopTank", cool, new Vector3(0f, 0.795f, 1.80f), new Vector3(0.58f, 0.05f, 0.06f), frameMat, false);
        Box("BottomTank", cool, new Vector3(0f, 0.325f, 1.80f), new Vector3(0.58f, 0.05f, 0.06f), frameMat, false);
        // Верхний шланг — от крышки ГРМ (термостат) к верхнему бачку, нижний — от нижнего бачка к помпе.
        Segment("UpperHose", cool, new Vector3(-0.18f, 0.795f, 1.77f), new Vector3(0f, CrankY + 0.36f, 1.345f), 0.035f, hoseMat);
        Segment("LowerHose", cool, new Vector3(0.18f, 0.325f, 1.77f), new Vector3(0.035f, CrankY + FanY - 0.025f, 1.35f), 0.035f, hoseMat);
        return cool;
    }

    // ---------- Сцепление и коробка передач ----------

    private static Transform BuildGearbox(Transform t, MechanismModel model, MechanismDrivelineVisuals visuals, MechanismVisuals engineVisuals)
    {
        Transform box = Empty("Gearbox", t, Vector3.zero).transform;
        float i0 = model.CountershaftRatio;
        float rIn = GearCenters / (1f + i0), rCs = GearCenters - rIn;   // постоянная пара
        float csY = CrankY - GearCenters;

        // Задняя передача: шестерни промвала и вторичного вала не касаются, между ними — паразитная
        // (её центр — пересечение окружностей |I − C| = rC + rП, |I − O| = rO + rП, справа).
        float revPair = model.ReverseRatio / i0;
        float rRevCs = 0.8f * GearCenters / (1f + revPair), rRevOut = 0.8f * GearCenters - rRevCs;
        float rIdler = rRevCs * model.ReverseIdlerRatio;
        float dC = rRevCs + rIdler, dO = rRevOut + rIdler;
        float along = (dC * dC - dO * dO + GearCenters * GearCenters) / (2f * GearCenters);
        Vector3 idlerPos = new Vector3(Mathf.Sqrt(Mathf.Max(0f, dC * dC - along * along)), csY + along, ReverseZ);

        // Неподвижное: картер (полупрозрачный), картер сцепления, направляющая выжимного подшипника, ось паразитной.
        Transform fixedPart = Group("GearboxStatic", box, Vector3.zero);
        Box("Housing", fixedPart, new Vector3(0f, 0.37f, -0.07f), new Vector3(0.24f, 0.31f, 0.54f), housingMat, false);
        Axis("BellHousing", fixedPart, new Vector3(0f, CrankY, 0.32f), 0.38f, 0.16f, housingMat);
        Axis("BearingGuide", fixedPart, new Vector3(0f, CrankY, 0.235f), 0.045f, 0.07f, steelMat);
        Axis("IdlerAxle", fixedPart, idlerPos, 0.012f, 0.06f, steelMat);

        // Входной вал: ведомый диск сцепления (накладки, ступица, пружины гасителя) и ведущая шестерня постоянной пары.
        Transform input = Spinning(Empty("InputShaft", box, new Vector3(0f, CrankY, 0f)).transform, Vector3.forward);
        Axis("Shaft", input, new Vector3(0f, 0f, 0.2675f), 0.03f, 0.265f, shaftMat);
        Renderer inputGear = Gear("InputGear", input, new Vector3(0f, 0f, ConstZ), rIn, gearIdle);
        Transform disc = Group("ClutchDisc", input, new Vector3(0f, 0f, 0.34f));
        Axis("Lining", disc, Vector3.zero, 0.22f, 0.008f, frictionMat);
        Axis("Hub", disc, Vector3.zero, 0.06f, 0.022f, steelMat);
        for (int k = 0; k < 4; k++)
        {
            float a = k * 90f;
            Box("DamperSpring", disc, new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * 0.045f, Mathf.Sin(a * Mathf.Deg2Rad) * 0.045f, -0.006f),
                new Vector3(0.018f, 0.01f, 0.008f), springMat, false).transform.localRotation = Quaternion.Euler(0f, 0f, a + 90f);
        }
        Transform bearing = Empty("ReleaseBearing", box, new Vector3(0f, CrankY, 0.28f)).transform;
        Axis("Ring", bearing, Vector3.zero, 0.07f, 0.018f, steelMat);

        // Промежуточный вал: шестерни — одно целое с валом (каждая отдельно — для подсветки).
        Transform cs = Spinning(Empty("Countershaft", box, new Vector3(0f, csY, 0f)).transform, Vector3.forward);
        Axis("Shaft", cs, new Vector3(0f, 0f, -0.065f), 0.03f, 0.49f, shaftMat);
        Renderer csDrive = Gear("DriveGear", cs, new Vector3(0f, 0f, ConstZ), rCs, gearIdle);
        Renderer[] csGears = new Renderer[5], freeRenderers = new Renderer[5];
        Transform[] freeGears = new Transform[5];
        for (int k = 1; k <= 5; k++)
        {
            if (k == model.DirectGear) continue;   // прямая: муфта соединяет входной вал с вторичным
            float pair = model.GetRatio(k - 1) / i0;   // i = i0 · rO / rC
            float rC = GearCenters / (1f + pair), rO = GearCenters - rC;
            csGears[k - 1] = Gear("Gear_" + k, cs, new Vector3(0f, 0f, GearZ[k - 1]), rC, gearIdle);
            freeGears[k - 1] = Spinning(Empty("FreeGear_" + k, box, new Vector3(0f, CrankY, GearZ[k - 1])).transform, Vector3.forward);
            freeRenderers[k - 1] = Gear("Gear", freeGears[k - 1], Vector3.zero, rO, gearIdle);
        }
        Renderer csReverse = Gear("ReverseGear", cs, new Vector3(0f, 0f, ReverseZ), rRevCs, gearIdle);
        Transform idler = Spinning(Empty("Idler", box, idlerPos).transform, Vector3.forward);
        Renderer idlerRenderer = Gear("Gear", idler, Vector3.zero, rIdler, gearIdle);
        Transform reverse = Spinning(Empty("ReverseGear", box, new Vector3(0f, CrankY, ReverseZ)).transform, Vector3.forward);
        Renderer reverseRenderer = Gear("Gear", reverse, Vector3.zero, rRevOut, gearIdle);

        // Вторичный вал: ступицы синхронизаторов, фланец и вилка кардана; муфты (сдвигаются вилками) — отдельно.
        Transform output = Spinning(Empty("OutputShaft", box, new Vector3(0f, CrankY, 0f)).transform, Vector3.forward);
        Transform outputBody = Group("OutputBody", output, Vector3.zero);
        Axis("Shaft", outputBody, new Vector3(0f, 0f, -0.12f), 0.032f, 0.50f, shaftMat);
        Axis("Flange", outputBody, new Vector3(0f, 0f, -0.372f), 0.06f, 0.01f, steelMat);
        Box("Yoke", outputBody, new Vector3(0f, 0f, -0.385f), new Vector3(0.06f, 0.016f, 0.02f), steelMat, false);
        Transform[] sleeves = new Transform[3], rails = new Transform[3];
        Renderer[] sleeveRenderers = new Renderer[3];
        string[] forkNames = { "12", "34", "5R" };
        for (int f = 0; f < 3; f++)
        {
            Axis("SyncHub_" + forkNames[f], outputBody, new Vector3(0f, 0f, SyncZ[f]), 0.07f, 0.016f, steelMat);
            sleeves[f] = Empty("Sleeve_" + forkNames[f], output, new Vector3(0f, 0f, SyncZ[f])).transform;
            sleeveRenderers[f] = GearAlong("Ring", sleeves[f], Vector3.zero, Quaternion.Euler(90f, 0f, 0f), 0.042f, 0.022f, gearIdle, 0.006f);

            // Шток с вилкой: шейка от штока, перемычка и две лапки в канавку муфты.
            Transform rail = Group("ForkRail_" + forkNames[f], box, new Vector3(ForkRailX[f], ForkRailY, 0f));
            Axis("Rail", rail, new Vector3(0f, 0f, -0.065f), 0.012f, 0.47f, steelMat);
            float x0 = -ForkRailX[f];
            Box("Neck", rail, new Vector3(0f, -0.016f, SyncZ[f]), new Vector3(0.012f, 0.032f, 0.008f), liftMat, false);
            Box("Bar", rail, new Vector3(x0, -0.034f, SyncZ[f]), new Vector3(0.11f, 0.006f, 0.008f), liftMat, false);
            Box("ProngL", rail, new Vector3(x0 - 0.05f, -0.062f, SyncZ[f]), new Vector3(0.006f, 0.056f, 0.008f), liftMat, false);
            Box("ProngR", rail, new Vector3(x0 + 0.05f, -0.062f, SyncZ[f]), new Vector3(0.006f, 0.056f, 0.008f), liftMat, false);
            rails[f] = rail;
        }

        Wire(visuals, "inputShaft", input);
        Wire(visuals, "countershaft", cs);
        Wire(visuals, "outputShaft", output);
        WireArray(visuals, "freeGears", freeGears);
        Wire(visuals, "idler", idler);
        Wire(visuals, "reverseGear", reverse);
        WireArray(visuals, "sleeves", sleeves);
        WireArray(visuals, "forkRails", rails);
        WireArray(visuals, "sleeveRenderers", sleeveRenderers);
        Wire(visuals, "inputGearRenderer", inputGear);
        Wire(visuals, "countershaftDriveRenderer", csDrive);
        WireArray(visuals, "countershaftGearRenderers", csGears);
        WireArray(visuals, "freeGearRenderers", freeRenderers);
        Wire(visuals, "countershaftReverseRenderer", csReverse);
        Wire(visuals, "idlerRenderer", idlerRenderer);
        Wire(visuals, "reverseGearRenderer", reverseRenderer);
        Wire(visuals, "activeGearMaterial", gearActive);
        Wire(visuals, "idleGearMaterial", gearIdle);
        Wire(visuals, "grindMaterial", gearGrind);
        Wire(engineVisuals, "clutchDisc", disc);
        Wire(engineVisuals, "releaseBearing", bearing);
        return box;
    }

    // ---------- Кардан, главная пара, дифференциал, задние колёса ----------

    private static Transform BuildDriveline(Transform t, MechanismModel model, MechanismDrivelineVisuals visuals,
        MechanismChassisVisuals chassisVisuals, out float jointAngle)
    {
        Transform line = Empty("Driveline", t, Vector3.zero).transform;

        // Кардан: передний шарнир у вилки вторичного вала, задний — у фланца хвостовика; излом β в обоих
        // одинаков (вторичный вал и хвостовик параллельны), поэтому неравномерность первого шарнира гасит второй.
        Vector3 j1 = new Vector3(0f, CrankY, -0.40f), j2 = new Vector3(0f, WheelY, RearAxleZ + 0.23f);
        Vector3 dir = j2 - j1;
        float length = dir.magnitude;
        jointAngle = Vector3.Angle(Vector3.back, dir);
        Transform cardan = Spinning(Group("Cardan", line, j1), Vector3.forward);
        cardan.localRotation = Quaternion.LookRotation(dir, Vector3.up);   // ось вращения — локальная Z
        Axis("Tube", cardan, new Vector3(0f, 0f, length * 0.5f), 0.05f, length - 0.16f, shaftMat);
        Axis("SlipYoke", cardan, new Vector3(0f, 0f, 0.07f), 0.06f, 0.06f, steelMat);
        foreach (float z in new[] { 0f, length })
        {
            Box("CrossA", cardan, new Vector3(0f, 0f, z), new Vector3(0.06f, 0.014f, 0.014f), steelMat, false);
            Box("CrossB", cardan, new Vector3(0f, 0f, z), new Vector3(0.014f, 0.06f, 0.014f), steelMat, false);
            Box("Yoke", cardan, new Vector3(0f, 0f, z < 0.01f ? 0.025f : z - 0.025f), new Vector3(0.014f, 0.06f, 0.02f), steelMat, false);
        }
        Box("TubeMark", cardan, new Vector3(0.027f, 0f, length * 0.5f), new Vector3(0.008f, 0.008f, 0.2f), rimMat, false);

        // Хвостовик с ведущей конической шестернёй (узкий торец — к центру моста).
        float pinionRadius = RingRadius / model.FinalDrive;
        Transform pinion = Spinning(Group("PinionShaft", line, j2), Vector3.forward);
        Box("Yoke", pinion, new Vector3(0f, 0f, -0.015f), new Vector3(0.06f, 0.016f, 0.02f), steelMat, false);
        Axis("Flange", pinion, new Vector3(0f, 0f, -0.03f), 0.06f, 0.01f, steelMat);
        Axis("Shaft", pinion, new Vector3(0f, 0f, -0.07f), 0.025f, 0.07f, shaftMat);
        GearAlong("Pinion", pinion, new Vector3(0f, 0f, RearAxleZ + RingRadius - j2.z), Quaternion.Euler(-90f, 0f, 0f),
            pinionRadius, 0.03f, diffMat, 0.006f, 0.7f);

        // Корпус дифференциала (ось X): коронная шестерня справа от оси хвостовика, рамка, ось сателлитов.
        Transform carrier = Spinning(Empty("DiffCarrier", line, new Vector3(0f, WheelY, RearAxleZ)).transform, Vector3.right);
        Transform carrierBody = Group("CarrierBody", carrier, Vector3.zero);
        GearAlong("RingGear", carrierBody, new Vector3(0.035f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), RingRadius, 0.02f, diffMat, 0.008f, 0.85f);
        for (int k = 0; k < 4; k++)
        {
            float a = (45f + k * 90f) * Mathf.Deg2Rad;
            Box("CageBar", carrierBody, new Vector3(-0.01f, 0.062f * Mathf.Sin(a), 0.062f * Mathf.Cos(a)), new Vector3(0.09f, 0.014f, 0.014f), diffMat, false);
        }
        AxisX("CageFlange", carrierBody, new Vector3(-0.055f, 0f, 0f), 0.13f, 0.008f, diffMat);
        Cyl("CrossPin", carrierBody, Vector3.zero, 0.014f, 0.11f, steelMat, ColNone);

        // Два сателлита на оси (свои оси — наружу, узкий торец — к центру) и полуосевые шестерни.
        float sideRadius = 0.035f;
        float spiderRadius = sideRadius * model.SpiderTeeth / model.SideGearTeeth;
        Vector3[] spiderDirs = { Vector3.up, Vector3.down };
        Transform[] spiders = new Transform[2];
        for (int k = 0; k < 2; k++)
        {
            Transform pivot = Empty("Spider_" + (k + 1), carrier, spiderDirs[k] * 0.042f).transform;
            pivot.localRotation = Quaternion.FromToRotation(Vector3.up, spiderDirs[k]);
            GearAlong("Gear", pivot, Vector3.zero, Quaternion.Euler(180f, 0f, 0f), spiderRadius, 0.016f, spiderMat, 0.005f, 0.7f);
            Box("Mark", pivot, new Vector3(0.016f, 0.004f, 0f), new Vector3(0.01f, 0.006f, 0.006f), rimMat, false);
            spiders[k] = pivot;
        }

        Renderer discLeft, discRight;
        Transform left = HalfShaft(line, "HalfShaftLeft", -1f, sideRadius, out discLeft);
        Transform right = HalfShaft(line, "HalfShaftRight", 1f, sideRadius, out discRight);
        Transform innerL, outerL, innerR, outerR;
        Caliper(line, new Vector3(-0.56f, WheelY, RearAxleZ), 45f, out innerL, out outerL);
        Caliper(line, new Vector3(0.56f, WheelY, RearAxleZ), 45f, out innerR, out outerR);

        Wire(visuals, "cardanTube", cardan);
        Wire(visuals, "pinionShaft", pinion);
        Wire(visuals, "carrier", carrier);
        WireArray(visuals, "spiders", spiders);
        Wire(visuals, "halfShaftLeft", left);
        Wire(visuals, "halfShaftRight", right);
        rearDiscs = new Renderer[] { discLeft, discRight };
        rearPads = new Transform[] { innerL, outerL, innerR, outerR };
        return line;
    }

    // Задние диски и колодки (их соберёт BuildSteering вместе с передними в один список для показа).
    private static Renderer[] rearDiscs;
    private static Transform[] rearPads;

    private static Transform HalfShaft(Transform line, string name, float side, float sideRadius, out Renderer disc)
    {
        // Полуосевая шестерня, полуось, тормозной диск и колесо крутятся как одно целое вокруг X.
        Transform pivot = Spinning(Empty(name, line, new Vector3(0f, WheelY, RearAxleZ)).transform, Vector3.right);
        GearAlong("SideGear", pivot, new Vector3(side * 0.05f, 0f, 0f), Quaternion.Euler(0f, 0f, side < 0f ? -90f : 90f),
            sideRadius, 0.016f, spiderMat, 0.005f, 0.7f);
        AxisX("Shaft", pivot, new Vector3(side * 0.34f, 0f, 0f), 0.035f, 0.56f, shaftMat);
        Box("ShaftMark", pivot, new Vector3(side * 0.34f, 0.02f, 0f), new Vector3(0.2f, 0.01f, 0.01f), rimMat, false);
        disc = AxisX("BrakeDisc", pivot, new Vector3(side * 0.56f, 0f, 0f), 0.24f, 0.014f, discMat).GetComponent<Renderer>();
        Wheel(pivot, new Vector3(side * TrackHalf, 0f, 0f));
        return pivot;
    }

    // Суппорт: скоба над краем диска (две щёки и перемычка) и две колодки, которые сходятся к диску вдоль X.
    // angle — где на диске стоит суппорт (от «вперёд» к «вверх», °), center — центр диска.
    private static void Caliper(Transform parent, Vector3 center, float angle, out Transform inner, out Transform outer)
    {
        Vector3 radial = new Vector3(0f, Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));
        Transform pivot = Empty("Caliper", parent, center + radial * 0.10f).transform;
        pivot.localRotation = Quaternion.FromToRotation(Vector3.up, radial);
        Transform body = Group("Body", pivot, Vector3.zero);
        Box("CheekIn", body, new Vector3(-0.029f, 0f, 0f), new Vector3(0.01f, 0.05f, 0.06f), caliperMat, false);
        Box("CheekOut", body, new Vector3(0.029f, 0f, 0f), new Vector3(0.01f, 0.05f, 0.06f), caliperMat, false);
        Box("Bridge", body, new Vector3(0f, 0.032f, 0f), new Vector3(0.068f, 0.014f, 0.06f), caliperMat, false);
        inner = Box("PadA", pivot, new Vector3(-0.019f, -0.005f, 0f), new Vector3(0.008f, 0.04f, 0.05f), frameMat, false).transform;
        outer = Box("PadB", pivot, new Vector3(0.019f, -0.005f, 0f), new Vector3(0.008f, 0.04f, 0.05f), frameMat, false).transform;
    }

    // Колесо: шина (цилиндр с осью X) и две крестовины-спицы — чтобы было видно вращение.
    private static void Wheel(Transform parent, Vector3 position)
    {
        Transform wheel = Empty("Wheel", parent, position).transform;
        GameObject tire = Cyl("Tire", wheel, Vector3.zero, WheelRadius * 2f, 0.2f, tireMat, ColNone);
        tire.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        for (int k = 0; k < 2; k++)
        {
            GameObject spoke = Box("Spoke", wheel, Vector3.zero, new Vector3(0.21f, 0.06f, WheelRadius * 1.5f), rimMat, false);
            spoke.transform.localRotation = Quaternion.Euler(k * 90f, 0f, 0f);
        }
    }

    // ---------- Рулевое управление и передние колёса ----------

    // Руль (обод, спицы, метка) → верхний вал колонки → карданный шарнир → промежуточный вал → шарнир →
    // вал-шестерня (вертикальный, перед рейкой) → зубчатая рейка в картере за передней осью → поперечные тяги →
    // рычаги поворотных кулаков (повёрнуты на угол Аккермана). Геометрию трапеции берём из модели.
    private static Transform BuildSteering(Transform t, MechanismModel model, MechanismChassisVisuals visuals)
    {
        Transform steer = Empty("Steering", t, Vector3.zero).transform;
        float rackZ = FrontAxleZ - model.RackOffset;
        float pinionZ = rackZ + 0.02f;   // перед рейкой: руль вправо — рейка влево
        float rj = model.RackJointHalf;
        Vector3 pinionTop = new Vector3(PinionX, PinionTopY, pinionZ);

        Transform fixedPart = Group("SteeringStatic", steer, Vector3.zero);
        AxisX("RackHousing", fixedPart, new Vector3(0f, RackY, rackZ), 0.04f, 0.50f, housingMat);
        Cyl("PinionBoss", fixedPart, new Vector3(PinionX, RackY + 0.04f, pinionZ), 0.035f, 0.06f, housingMat, ColNone);

        // Руль: ось колонки — от водителя вперёд-вниз (локальная Z), обод — тор в плоскости XY.
        Vector3 columnDir = (ColumnJoint - WheelCenter).normalized;
        Quaternion columnRot = Quaternion.LookRotation(columnDir, Vector3.up);
        Transform wheel = Spinning(Group("SteeringWheel", steer, WheelCenter), Vector3.forward);
        wheel.localRotation = columnRot;
        GameObject rim = MeshPart("Rim", wheel, Vector3.zero, tireMat);
        rim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        rim.AddComponent<ProceduralPartMesh>().ConfigureTorus(0.16f, 0.013f, 20, 6);
        foreach (float a in new[] { 0f, 180f, 270f })
        {
            Vector3 d = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0f);
            Box("Spoke", wheel, d * 0.08f + Vector3.forward * 0.01f, new Vector3(0.16f, 0.022f, 0.01f), steelMat, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, a);
        }
        Axis("Hub", wheel, new Vector3(0f, 0f, 0.015f), 0.07f, 0.03f, frameMat);
        Box("TopMark", wheel, new Vector3(0f, 0.16f, 0f), new Vector3(0.025f, 0.02f, 0.02f), liftMat, false);

        Transform upper = Spinning(Group("ColumnUpper", steer, WheelCenter), Vector3.forward);
        upper.localRotation = columnRot;
        float upperLength = (ColumnJoint - WheelCenter).magnitude;
        Axis("Shaft", upper, new Vector3(0f, 0f, upperLength * 0.5f), 0.025f, upperLength, steelMat);
        Box("JointA", upper, new Vector3(0f, 0f, upperLength), new Vector3(0.045f, 0.01f, 0.01f), steelMat, false);

        Transform lower = Spinning(Group("ColumnLower", steer, ColumnJoint), Vector3.forward);
        lower.localRotation = Quaternion.LookRotation(pinionTop - ColumnJoint, Vector3.up);
        float lowerLength = (pinionTop - ColumnJoint).magnitude;
        Axis("Shaft", lower, new Vector3(0f, 0f, lowerLength * 0.5f), 0.02f, lowerLength, steelMat);
        Box("JointB", lower, Vector3.zero, new Vector3(0.01f, 0.045f, 0.01f), steelMat, false);
        Box("JointC", lower, new Vector3(0f, 0f, lowerLength), new Vector3(0.04f, 0.01f, 0.01f), steelMat, false);

        Transform pinion = Spinning(Group("PinionShaft", steer, pinionTop), Vector3.forward);
        pinion.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        float pinionLength = PinionTopY - RackY;
        Axis("Shaft", pinion, new Vector3(0f, 0f, pinionLength * 0.5f), 0.018f, pinionLength, steelMat);
        Box("JointD", pinion, Vector3.zero, new Vector3(0.01f, 0.04f, 0.01f), steelMat, false);
        GearAlong("Pinion", pinion, new Vector3(0f, 0f, pinionLength), Quaternion.Euler(90f, 0f, 0f), 0.01f, 0.022f, gearIdle, 0.004f);

        // Рейка: стержень с зубьями на передней грани (там, где вал-шестерня), шаровые шарниры на концах.
        Transform rack = Group("Rack", steer, new Vector3(0f, RackY, rackZ));
        Box("Bar", rack, Vector3.zero, new Vector3(2f * rj, 0.014f, 0.016f), steelMat, false);
        for (int k = 0; k < 20; k++)
        {
            Box("Tooth", rack, new Vector3(PinionX + (k - 9.5f) * 0.009f, 0f, 0.0095f), new Vector3(0.004f, 0.012f, 0.005f), gearIdle, false);
        }
        Sph("BallL", rack, new Vector3(-rj, 0f, 0f), 0.026f, steelMat, false);
        Sph("BallR", rack, new Vector3(rj, 0f, 0f), 0.026f, steelMat, false);
        Transform jointL = Empty("JointLeft", rack, new Vector3(-rj, 0f, 0f)).transform;
        Transform jointR = Empty("JointRight", rack, new Vector3(rj, 0f, 0f)).transform;

        // Поворотные кулаки: шкворень, цапфа, рычаг (внутрь на β, назад), шаровой палец. Внутри кулака —
        // ступица с колесом и тормозным диском (Spin) и суппорт (поворачивается с кулаком, не вращается).
        float beta = model.ArmAngle * Mathf.Deg2Rad, arm = model.ArmLength, kx = model.KingpinHalf;
        Transform[] steerPivots = new Transform[2], spins = new Transform[2], armEnds = new Transform[2];
        Renderer[] frontDiscs = new Renderer[2];
        Transform[] frontPads = new Transform[4];
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? -1f : 1f;
            Transform kp = Spinning(Empty(s == 0 ? "FrontLeftSteer" : "FrontRightSteer", steer, new Vector3(side * kx, WheelY, FrontAxleZ)).transform, Vector3.up);
            Vector3 armEnd = new Vector3(-side * arm * Mathf.Sin(beta), -0.05f, -arm * Mathf.Cos(beta));
            Transform knuckle = Group("Knuckle", kp, Vector3.zero);
            Cyl("Kingpin", knuckle, Vector3.zero, 0.03f, 0.16f, steelMat, ColNone);
            AxisX("Spindle", knuckle, new Vector3(side * 0.07f, 0f, 0f), 0.035f, 0.14f, steelMat);
            Segment("Arm", knuckle, new Vector3(0f, -0.05f, 0f), armEnd, 0.022f, steelMat);
            Sph("ArmBall", knuckle, armEnd, 0.024f, steelMat, false);
            armEnds[s] = Empty("ArmEnd", kp, armEnd).transform;

            Transform spin = Spinning(Empty("Spin", kp, new Vector3(side * (TrackHalf - kx), 0f, 0f)).transform, Vector3.right);
            Wheel(spin, Vector3.zero);
            frontDiscs[s] = AxisX("BrakeDisc", spin, new Vector3(-side * (TrackHalf - kx - 0.02f), 0f, 0f), 0.24f, 0.014f, discMat).GetComponent<Renderer>();
            Transform inner, outer;
            Caliper(kp, new Vector3(side * 0.02f, 0f, 0f), 135f, out inner, out outer);
            frontPads[s * 2] = inner;
            frontPads[s * 2 + 1] = outer;
            steerPivots[s] = kp;
            spins[s] = spin;
        }

        // Поперечные тяги: от шарнира рейки к концу рычага (MechanismChassisVisuals тянет их каждый кадр).
        Transform[] tieRods = new Transform[2];
        float tieLength = 0f;
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? -1f : 1f;
            Vector3 from = new Vector3(side * rj, RackY, rackZ);
            Vector3 to = steerPivots[s].localPosition + armEnds[s].localPosition;
            tieLength = (to - from).magnitude;
            Transform rod = Empty(s == 0 ? "TieRodLeft" : "TieRodRight", steer, from).transform;
            rod.localRotation = Quaternion.LookRotation(to - from, Vector3.up);
            Axis("Rod", rod, new Vector3(0f, 0f, tieLength * 0.5f), 0.016f, tieLength, steelMat);
            tieRods[s] = rod;
        }

        Wire(visuals, "steeringWheel", wheel);
        WireArray(visuals, "columnShafts", new Object[] { upper, lower, pinion });
        Wire(visuals, "rack", rack);
        WireArray(visuals, "rackJoints", new Object[] { jointL, jointR });
        WireArray(visuals, "armEnds", armEnds);
        WireArray(visuals, "tieRods", tieRods);
        WireFloat(visuals, "tieRodLength", tieLength);
        Wire(visuals, "frontLeftSteer", steerPivots[0]);
        Wire(visuals, "frontRightSteer", steerPivots[1]);
        Wire(visuals, "frontLeftSpin", spins[0]);
        Wire(visuals, "frontRightSpin", spins[1]);
        WireArray(visuals, "discs", new Object[] { frontDiscs[0], frontDiscs[1], rearDiscs[0], rearDiscs[1] });
        WireArray(visuals, "padsInner", new Object[] { frontPads[0], frontPads[2], rearPads[0], rearPads[2] });
        WireArray(visuals, "padsOuter", new Object[] { frontPads[1], frontPads[3], rearPads[1], rearPads[3] });
        return steer;
    }

    // ---------- Салон: педали, рычаг КПП, ручник ----------

    private static Transform BuildCabin(Transform t, MechanismChassisVisuals visuals)
    {
        Transform cabin = Empty("Cabin", t, Vector3.zero).transform;
        Transform fixedPart = Group("CabinStatic", cabin, Vector3.zero);
        // Педальный узел и щиток слева: ось педалей, кронштейн, поперечина щитка, кожух колонки.
        AxisX("PedalShaft", fixedPart, new Vector3(-0.40f, PedalPivotY, PedalZ), 0.02f, 0.34f, steelMat);
        Box("PedalBracket", fixedPart, new Vector3(-0.40f, (PedalPivotY + 0.66f) * 0.5f, PedalZ), new Vector3(0.03f, 0.66f - PedalPivotY, 0.03f), frameMat, false);
        Box("DashBar", fixedPart, new Vector3(-0.40f, 0.66f, 0.58f), new Vector3(0.44f, 0.04f, 0.04f), frameMat, false);
        Vector3 columnDir = (ColumnJoint - WheelCenter).normalized;
        Segment("ColumnHousing", fixedPart, WheelCenter + columnDir * 0.05f, ColumnJoint - columnDir * 0.03f, 0.045f, frameMat);
        Segment("ColumnBracket", fixedPart, ColumnJoint - columnDir * 0.05f, new Vector3(-0.40f, 0.645f, 0.57f), 0.02f, frameMat);
        // Консоль над КПП с прорезями H-схемы (1 3 5 / 2 4 R) на высоте, где ручка проходит заметный ход.
        Box("Console", fixedPart, new Vector3(0f, 0.635f, LeverZ), new Vector3(0.12f, 0.2f, 0.14f), housingMat, false);
        float gateY = 0.738f, h = gateY - LeverPivotY;
        float gx = h * Mathf.Tan(9f * Mathf.Deg2Rad), gz = h * Mathf.Tan(13f * Mathf.Deg2Rad);
        foreach (float x in new[] { -gx, 0f, gx })
        {
            Box("GateSlot", fixedPart, new Vector3(x, gateY, LeverZ), new Vector3(0.006f, 0.003f, 2f * gz), frameMat, false);
        }
        Box("GateCross", fixedPart, new Vector3(0f, gateY, LeverZ), new Vector3(2f * gx + 0.006f, 0.003f, 0.006f), frameMat, false);

        // Педали: сцепление, тормоз, газ (pivot — на оси вверху).
        string[] names = { "Clutch", "Brake", "Gas" };
        float[] xs = { -0.52f, -0.40f, -0.28f };
        Transform[] pedals = new Transform[3];
        for (int i = 0; i < 3; i++)
        {
            Transform p = Group("Pedal_" + names[i], cabin, new Vector3(xs[i], PedalPivotY, PedalZ));
            Box("Arm", p, new Vector3(0f, -0.13f, -0.01f), new Vector3(0.018f, 0.26f, 0.018f), steelMat, false);
            Vector3 pad = i == 2 ? new Vector3(0.05f, 0.09f, 0.012f) : new Vector3(0.07f, 0.06f, 0.012f);
            Box("Pad", p, new Vector3(0f, -0.26f, -0.03f), pad, tireMat, false);
            pedals[i] = p;
        }

        // Рычаг КПП: шаровая опора на картере, стержень, ручка; нижний палец — к штокам вилок.
        Transform lever = Group("GearLever", cabin, new Vector3(0f, LeverPivotY, LeverZ));
        Sph("Ball", lever, Vector3.zero, 0.04f, steelMat, false);
        Cyl("Stick", lever, new Vector3(0f, 0.13f, 0f), 0.018f, 0.26f, steelMat, ColNone);
        Sph("Knob", lever, new Vector3(0f, 0.265f, 0f), 0.05f, tireMat, false);
        Box("Finger", lever, new Vector3(0f, -0.02f, 0f), new Vector3(0.01f, 0.03f, 0.01f), steelMat, false);

        // Ручник: рычаг вперёд от оси, ручка на конце; поднимается на угол (MechanismChassisVisuals).
        Transform handbrake = Group("HandbrakeLever", cabin, new Vector3(0.14f, 0.40f, -0.42f));
        Box("Arm", handbrake, new Vector3(0f, 0f, 0.12f), new Vector3(0.03f, 0.025f, 0.24f), frameMat, false);
        Axis("Grip", handbrake, new Vector3(0f, 0f, 0.25f), 0.035f, 0.07f, tireMat);

        WireArray(visuals, "pedals", pedals);
        Wire(visuals, "gearLever", lever);
        Wire(visuals, "handbrakeLever", handbrake);
        return cabin;
    }

    // ---------- Подвеска (пока только показ: колесо на месте, ход задаётся в модели) ----------

    private static Transform BuildSuspension(Transform t, MechanismChassisVisuals visuals)
    {
        Transform susp = Empty("Suspension", t, Vector3.zero).transform;
        Transform fixedPart = Group("SuspensionStatic", susp, Vector3.zero);
        Transform[] springs = new Transform[4], rods = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float side = i % 2 == 0 ? -1f : 1f;
            float x = side * 0.42f, z = front ? FrontAxleZ : RearAxleZ;
            float lowerY = front ? 0.345f : 0.365f;           // верх балки / трубы моста
            float upperY = lowerY + SpringLength;
            float shockDz = front ? 0.10f : -0.10f;
            Cyl("UpperSeat", fixedPart, new Vector3(x, upperY + 0.005f, z), 0.11f, 0.01f, frameMat, ColNone);
            Cyl("LowerSeat", fixedPart, new Vector3(x, lowerY + 0.005f, z), 0.11f, 0.01f, frameMat, ColNone);
            Cyl("ShockBody", fixedPart, new Vector3(x, upperY - 0.09f, z + shockDz), 0.04f, 0.18f, frameMat, ColNone);
            Box("ShockMount", fixedPart, new Vector3(x, lowerY - 0.01f, z + shockDz * 0.5f), new Vector3(0.03f, 0.02f, Mathf.Abs(shockDz) + 0.02f), frameMat, false);

            GameObject spring = MeshPart("Spring", susp, new Vector3(x, upperY, z), springMat);
            spring.AddComponent<ProceduralPartMesh>().ConfigureHelix(0.045f, 0.007f, SpringLength, 6f, 10);
            springs[i] = spring.transform;
            Transform rod = Group("ShockRod", susp, new Vector3(x, lowerY, z + shockDz));
            Cyl("Rod", rod, new Vector3(0f, 0.08f, 0f), 0.016f, 0.16f, steelMat, ColNone);
            AxisX("Eye", rod, Vector3.zero, 0.03f, 0.03f, steelMat);
            rods[i] = rod;
        }
        WireArray(visuals, "springs", springs);
        WireArray(visuals, "shockRods", rods);
        WireFloat(visuals, "springLength", SpringLength);
        return susp;
    }

    // ---------- Подъёмник стенда ----------

    private static void BuildLift(Transform t)
    {
        Transform lift = Empty("Lift", t, Vector3.zero).transform;
        float zFront = 1.9f, zRear = -1.7f, length = zFront - zRear, zMid = (zFront + zRear) * 0.5f;
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * RunwayX;
            Box("Runway", lift, new Vector3(x, RunwayTop * 0.5f, zMid), new Vector3(RunwayWidth, RunwayTop, length), standMat, true);
            // Бортики-упоры на концах дорожки (колёса стоят между ними) и низкие ступеньки-заезды.
            Box("WheelStop", lift, new Vector3(x, RunwayTop + 0.02f, zFront - 0.03f), new Vector3(RunwayWidth, 0.04f, 0.05f), liftMat, false);
            Box("WheelStop", lift, new Vector3(x, RunwayTop + 0.02f, zRear + 0.03f), new Vector3(RunwayWidth, 0.04f, 0.05f), liftMat, false);
            Box("Step", lift, new Vector3(x, 0.02f, zFront + 0.15f), new Vector3(RunwayWidth, 0.04f, 0.3f), standMat, false);
            Box("Step", lift, new Vector3(x, 0.02f, zRear - 0.15f), new Vector3(RunwayWidth, 0.04f, 0.3f), standMat, false);
        }
        // Поперечины между дорожками: по концам и посередине.
        float inner = 2f * (RunwayX - RunwayWidth * 0.5f);
        foreach (float z in new[] { zFront - 0.1f, zMid, zRear + 0.1f })
        {
            Box("CrossBeam", lift, new Vector3(0f, 0.03f, z), new Vector3(inner, 0.06f, 0.1f), standMat, false);
        }
    }

    // ---------- Рама машины (днище) ----------

    // Рама: два лонжерона, поперечины, кронштейны к передней балке и к картеру заднего моста, опоры двигателя,
    // стойки радиатора и рейки, башни пружин, основание ручника; балка переднего моста с бобышками шкворней;
    // картер моста — труба вокруг полуосей, корпус дифференциала и нос хвостовика (полупрозрачные).
    // Всегда непрозрачная (кроме картера) — снизу и сбоку видно, на чём держатся мосты.
    private static Transform BuildChassis(Transform t, MechanismModel model)
    {
        Transform frame = Group("Chassis", t, Vector3.zero);
        float railH = 0.06f, railY = FloorTop - railH * 0.5f;
        float zFront = 1.85f, zRear = -1.65f;
        float rackZ = FrontAxleZ - model.RackOffset;
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * FrameRailX;
            Box("Rail", frame, new Vector3(x, railY, (zFront + zRear) * 0.5f), new Vector3(0.08f, railH, zFront - zRear), frameMat, false);
            // Кронштейны: от лонжерона вверх к балке переднего моста и к трубе заднего моста.
            float frontBottom = WheelY - 0.02f, rearBottom = WheelY - 0.04f;
            Box("FrontAxleMount", frame, new Vector3(x, (FloorTop + frontBottom) * 0.5f, FrontAxleZ), new Vector3(0.06f, frontBottom - FloorTop, 0.06f), frameMat, false);
            Box("RearAxleMount", frame, new Vector3(x, (FloorTop + rearBottom) * 0.5f, RearAxleZ), new Vector3(0.06f, rearBottom - FloorTop, 0.06f), frameMat, false);
            // Опоры двигателя: от поперечины к низу блока (сбоку от поддона).
            float blockBottom = CrankY - 0.10f;
            Box("EngineMount", frame, new Vector3(side * 0.165f, (FloorTop + blockBottom + 0.04f) * 0.5f, 0.85f), new Vector3(0.03f, blockBottom + 0.04f - FloorTop, 0.05f), frameMat, false);
            Box("RadiatorPost", frame, new Vector3(side * 0.30f, (FloorTop + 0.30f) * 0.5f, 1.80f), new Vector3(0.03f, 0.30f - FloorTop, 0.03f), frameMat, false);
            Box("RackPost", frame, new Vector3(side * 0.20f, (FloorTop + RackY - 0.02f) * 0.5f, rackZ), new Vector3(0.03f, RackY - 0.02f - FloorTop, 0.03f), frameMat, false);
            Cyl("KingpinBoss", frame, new Vector3(side * model.KingpinHalf, WheelY, FrontAxleZ), 0.045f, 0.06f, steelMat, ColNone);
            // Башни пружин: стойка от лонжерона и кронштейн над пружиной и амортизатором.
            foreach (bool front in new[] { true, false })
            {
                float z = front ? FrontAxleZ : RearAxleZ;
                float towerDz = front ? 0.17f : -0.17f;
                float top = (front ? 0.345f : 0.365f) + SpringLength + 0.02f;
                Box("SpringTower", frame, new Vector3(x, (FloorTop + top) * 0.5f, z + towerDz), new Vector3(0.04f, top - FloorTop, 0.04f), frameMat, false);
                Box("TowerArm", frame, new Vector3(side * 0.41f, top, z + towerDz * 0.4f), new Vector3(0.12f, 0.02f, Mathf.Abs(towerDz) + 0.12f), frameMat, false);
            }
        }
        foreach (float z in new[] { 1.75f, 1.30f, 0.85f, 0f, -0.75f, -1.55f })
        {
            Box("CrossMember", frame, new Vector3(0f, FloorTop - 0.025f, z), new Vector3(2f * FrameRailX - 0.08f, 0.05f, 0.08f), frameMat, false);
        }
        Box("HandbrakeBase", frame, new Vector3(0.14f, (FloorTop + 0.39f) * 0.5f, -0.42f), new Vector3(0.05f, 0.39f - FloorTop, 0.06f), frameMat, false);
        AxisX("FrontBeam", frame, new Vector3(0f, WheelY, FrontAxleZ), 0.04f, 2f * (model.KingpinHalf - 0.02f), steelMat);
        AxisX("RearAxleHousing", frame, new Vector3(0f, WheelY, RearAxleZ), 0.08f, 1.06f, housingMat);
        Sph("DiffHousing", frame, new Vector3(0.03f, WheelY, RearAxleZ), 0.3f, housingMat, false);
        Axis("PinionNose", frame, new Vector3(0f, WheelY, RearAxleZ + 0.17f), 0.09f, 0.14f, housingMat);
        return frame;
    }

    // ---------- Кузов ----------

    // Панели кузова (прозрачность переключает T) и стёкла (всегда стекло). Возвращает рендереры панелей.
    private static Renderer[] BuildBody(Transform t)
    {
        Transform body = Empty("Body", t, Vector3.zero).transform;
        List<Renderer> panels = new List<Renderer>();
        System.Action<string, Vector3, Vector3, float> panel = (name, pos, size, tilt) =>
        {
            GameObject go = Box(name, body, pos, size, bodyMat, false);
            go.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            panels.Add(go.GetComponent<Renderer>());
        };

        // Высоты — от земли; капот и крышка багажника — HoodY. Снизу кузов открыт: там рама (BuildChassis).
        float h = HoodY;
        panel("SideLeft", new Vector3(-0.83f, h - 0.22f, 0.1f), new Vector3(0.03f, 0.42f, 3.7f), 0f);
        panel("SideRight", new Vector3(0.83f, h - 0.22f, 0.1f), new Vector3(0.03f, 0.42f, 3.7f), 0f);
        panel("Hood", new Vector3(0f, h, 1.3f), new Vector3(1.69f, 0.03f, 1.3f), 0f);
        panel("FrontPanel", new Vector3(0f, h - 0.22f, 1.95f), new Vector3(1.69f, 0.45f, 0.03f), 0f);
        panel("RearPanel", new Vector3(0f, h - 0.22f, -1.75f), new Vector3(1.69f, 0.45f, 0.03f), 0f);
        panel("TrunkLid", new Vector3(0f, h, -1.4f), new Vector3(1.69f, 0.03f, 0.7f), 0f);
        panel("Roof", new Vector3(0f, h + 0.45f, -0.35f), new Vector3(1.5f, 0.03f, 1.2f), 0f);
        panel("FenderFL", new Vector3(-0.72f, h - 0.18f, FrontAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        panel("FenderFR", new Vector3(0.72f, h - 0.18f, FrontAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        panel("FenderRL", new Vector3(-0.72f, h - 0.18f, RearAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        panel("FenderRR", new Vector3(0.72f, h - 0.18f, RearAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        float[] pillarX = { -0.73f, 0.73f };
        foreach (float x in pillarX)
        {
            panel("PillarA", new Vector3(x, h + 0.225f, 0.45f), new Vector3(0.04f, 0.6f, 0.04f), -41.6f);
            panel("PillarC", new Vector3(x, h + 0.225f, -1.0f), new Vector3(0.04f, 0.46f, 0.04f), 12.5f);
        }

        // Стёкла: лобовое (от капота к крыше), заднее и боковые.
        GameObject windshield = Box("Windshield", body, new Vector3(0f, h + 0.225f, 0.45f), new Vector3(1.44f, 0.6f, 0.02f), glass, false);
        windshield.transform.localRotation = Quaternion.Euler(-41.6f, 0f, 0f);
        GameObject rear = Box("RearWindow", body, new Vector3(0f, h + 0.225f, -1.0f), new Vector3(1.44f, 0.46f, 0.02f), glass, false);
        rear.transform.localRotation = Quaternion.Euler(12.5f, 0f, 0f);
        Box("SideWindowLeft", body, new Vector3(-0.78f, h + 0.225f, -0.35f), new Vector3(0.02f, 0.42f, 1.15f), glass, false);
        Box("SideWindowRight", body, new Vector3(0.78f, h + 0.225f, -0.35f), new Vector3(0.02f, 0.42f, 1.15f), glass, false);
        NoShadows(body.gameObject);
        return panels.ToArray();
    }

    // ---------- Проверка габаритов и счёт рендереров ----------

    // Габарит всех внутренних деталей (двигатель, охлаждение, КПП, трансмиссия, рулевое, салон, подвеска; без колёс)
    // в координатах машины. Вращающиеся узлы учитываются «заметённым» цилиндром вокруг своей оси (кулачки, шейки,
    // сателлиты, обод руля в любом положении), поршни стоят в ВМТ, клапаны закрыты — это их верхние положения.
    // Запас до кузова (капот сверху, боковины, передняя и задняя панели) и до верха рамы снизу ≥ BodyMargin.
    private static void CheckBounds(Transform car, Transform[] groups, Transform chassis)
    {
        Bounds all = new Bounds();
        bool any = false;
        string topName = "", bottomName = "", sideName = "", frontName = "", rearName = "";
        float top = float.MinValue, bottom = float.MaxValue, sideMax = 0f, front = float.MinValue, rear = float.MaxValue;
        foreach (Transform g in groups)
        {
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
            {
                if (UnderWheel(r.transform)) continue;
                Bounds b = PartBounds(r, car);
                if (!any) { all = b; any = true; } else all.Encapsulate(b);
                string path = Path(r.transform, car);
                if (b.max.y > top) { top = b.max.y; topName = path; }
                if (b.min.y < bottom) { bottom = b.min.y; bottomName = path; }
                float side = Mathf.Max(-b.min.x, b.max.x);
                if (side > sideMax) { sideMax = side; sideName = path; }
                if (b.max.z > front) { front = b.max.z; frontName = path; }
                if (b.min.z < rear) { rear = b.min.z; rearName = path; }
            }
        }

        float hoodBottom = HoodY - 0.015f;
        float topGap = hoodBottom - all.max.y;
        float bottomGap = all.min.y - FloorTop;
        float sideGap = SideInnerX - sideMax;
        float frontGap = FrontInnerZ - all.max.z;
        float rearGap = all.min.z - RearInnerZ;
        string report = "MechanismStandBuilder: габариты внутренних деталей (от земли под машиной, м):\n" +
            "  верх = " + top.ToString("0.000") + " (" + topName + "), низ капота = " + hoodBottom.ToString("0.000") +
            ", запас сверху = " + topGap.ToString("0.000") + "\n" +
            "  низ = " + bottom.ToString("0.000") + " (" + bottomName + "), верх рамы = " + FloorTop.ToString("0.000") +
            ", запас снизу = " + bottomGap.ToString("0.000") + "\n" +
            "  бока: |x| ≤ " + sideMax.ToString("0.000") + " (" + sideName + "), боковины ±" + SideInnerX.ToString("0.000") +
            ", запас = " + sideGap.ToString("0.000") + "\n" +
            "  перед: z = " + front.ToString("0.000") + " (" + frontName + "), запас = " + frontGap.ToString("0.000") + "\n" +
            "  зад: z = " + rear.ToString("0.000") + " (" + rearName + "), запас = " + rearGap.ToString("0.000");
        // Рама и картер моста: внутри кузова по бокам, спереди и сзади, над землёй (дорожный просвет).
        Bounds frame = new Bounds();
        bool anyFrame = false;
        foreach (Renderer r in chassis.GetComponentsInChildren<Renderer>(true))
        {
            Bounds b = PartBounds(r, car);
            if (!anyFrame) { frame = b; anyFrame = true; } else frame.Encapsulate(b);
        }
        float frameSide = SideInnerX - Mathf.Max(-frame.min.x, frame.max.x);
        float frameFront = FrontInnerZ - frame.max.z, frameRear = frame.min.z - RearInnerZ;
        float frameTop = hoodBottom - frame.max.y;
        float clearance = frame.min.y;
        report += "\n  рама: x = " + frame.min.x.ToString("0.000") + "…" + frame.max.x.ToString("0.000") + " (запас " + frameSide.ToString("0.000") +
                  "), z = " + frame.min.z.ToString("0.000") + "…" + frame.max.z.ToString("0.000") + " (запас " + frameFront.ToString("0.000") +
                  " / " + frameRear.ToString("0.000") + "), верх = " + frame.max.y.ToString("0.000") + " (запас до капота " + frameTop.ToString("0.000") +
                  "), низ = " + clearance.ToString("0.000") + " над землёй";
        float worst = Mathf.Min(Mathf.Min(topGap, bottomGap), Mathf.Min(sideGap, Mathf.Min(frontGap, rearGap)));
        worst = Mathf.Min(worst, Mathf.Min(Mathf.Min(frameSide, frameTop), Mathf.Min(frameFront, Mathf.Min(frameRear, clearance))));
        if (worst < BodyMargin - 0.0005f) Debug.LogError(report + "\n  ЗАПАС МЕНЬШЕ " + BodyMargin + " м!");
        else Debug.Log(report + "\n  всё внутри кузова, запас ≥ " + BodyMargin + " м");
    }

    // Рендереры машины: сколько в сцене (детали из примитивов) и сколько останется в игре после MechanismMeshMerge.
    private static void ReportRenderers(Transform car)
    {
        int scene = 0, runtime = 0;
        foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
        {
            scene++;
            if (r.GetComponentInParent<MechanismMeshMerge>(true) == null) runtime++;
        }
        int groups = 0;
        foreach (MechanismMeshMerge m in car.GetComponentsInChildren<MechanismMeshMerge>(true))
        {
            groups++;
            runtime += MechanismMeshMerge.MergedCount(m.transform);
        }
        string text = "MechanismStandBuilder: рендереров машины в сцене " + scene + ", в игре после объединения " + runtime +
                      " (жёстких групп " + groups + ", лимит " + RendererBudget + ")";
        if (runtime > RendererBudget) Debug.LogError(text + " — ПРЕВЫШЕН ЛИМИТ");
        else Debug.Log(text);
    }

    private static bool UnderWheel(Transform x)
    {
        for (; x != null; x = x.parent)
        {
            if (x.name == "Wheel") return true;
        }
        return false;
    }

    private static string Path(Transform x, Transform car)
    {
        string p = x.name;
        for (Transform y = x.parent; y != null && y != car; y = y.parent) p = y.name + "/" + p;
        return p;
    }

    // Локальный габарит детали (сгенерированные меши строятся только в игре — берём размеры из их компонентов).
    private static Bounds LocalBounds(Renderer r)
    {
        GearVisual gear = r.GetComponent<GearVisual>();
        if (gear != null) return new Bounds(Vector3.zero, new Vector3(2f * gear.OuterRadius, gear.Thickness, 2f * gear.OuterRadius));
        ProceduralPartMesh part = r.GetComponent<ProceduralPartMesh>();
        if (part != null) return part.LocalBounds;
        LoopBeltVisual belt = r.GetComponent<LoopBeltVisual>();
        if (belt != null) return belt.LocalBounds;
        MeshFilter mf = r.GetComponent<MeshFilter>();
        return mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.zero);
    }

    private static Bounds PartBounds(Renderer r, Transform car)
    {
        Bounds local = LocalBounds(r);
        Transform pivot = null;
        for (Transform x = r.transform; x != null && x != car; x = x.parent)
        {
            if (sweeps.ContainsKey(x)) { pivot = x; break; }   // ближайший вращающийся предок
        }

        List<Vector3> points = new List<Vector3>();
        foreach (Vector3 p in SamplePoints(r, local)) points.Add(r.transform.TransformPoint(p));
        if (pivot != null)
        {
            // Заметаем вокруг оси pivot: радиус — наибольшее удаление точек от оси, вдоль оси — как есть;
            // окружность — 48-угольник, описанный вокруг круга (радиус / cos(π/48)).
            Vector3 axis = sweeps[pivot].normalized;
            float radius = 0f, amin = float.MaxValue, amax = float.MinValue;
            foreach (Vector3 w in points)
            {
                Vector3 p = pivot.InverseTransformPoint(w);
                float a = Vector3.Dot(p, axis);
                radius = Mathf.Max(radius, (p - axis * a).magnitude);
                amin = Mathf.Min(amin, a);
                amax = Mathf.Max(amax, a);
            }
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            float outer = radius / Mathf.Cos(Mathf.PI / 48f);
            points.Clear();
            for (int k = 0; k < 48; k++)
            {
                float ang = k * Mathf.PI * 2f / 48f;
                Vector3 rim = (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * outer;
                points.Add(pivot.TransformPoint(rim + axis * amin));
                points.Add(pivot.TransformPoint(rim + axis * amax));
            }
        }

        Bounds result = new Bounds(car.InverseTransformPoint(points[0]), Vector3.zero);
        foreach (Vector3 w in points) result.Encapsulate(car.InverseTransformPoint(w));
        return result;
    }

    // Точки контура детали: у круглых (цилиндр, шестерня, тор; ось — локальная Y) — две окружности торцов,
    // чтобы заметание вокруг оси не завышало радиус; у остальных — углы габарита.
    private static IEnumerable<Vector3> SamplePoints(Renderer r, Bounds local)
    {
        GearVisual gear = r.GetComponent<GearVisual>();
        ProceduralPartMesh part = r.GetComponent<ProceduralPartMesh>();
        MeshFilter mf = r.GetComponent<MeshFilter>();
        bool round = gear != null || (part != null && local.center == Vector3.zero) ||
                     (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Cylinder");
        if (!round)
        {
            foreach (Vector3 c in Corners(local)) yield return c;
            yield break;
        }
        float radius = local.extents.x, half = local.extents.y;
        for (int k = 0; k < 64; k++)
        {
            float a = k * Mathf.PI * 2f / 64f;
            Vector3 rim = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius) + new Vector3(local.center.x, 0f, local.center.z);
            yield return rim + Vector3.up * (local.center.y + half);
            yield return rim + Vector3.up * (local.center.y - half);
        }
    }

    private static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
        {
            yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
        }
    }
}
