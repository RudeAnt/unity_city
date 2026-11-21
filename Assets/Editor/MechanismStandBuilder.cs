using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BuildKit;

// Editor-инструмент, ПЗ 13–16 (цифровой двойник): стенд «полупрозрачная машина» в 02_City —
// на тротуаре у восточного забора стройплощадки (вне забора). Стенд (подъёмник: дорожки и домкраты) неподвижен,
// машина — его дочерний объект «Car» с кинематическим Rigidbody: на стенде стоит на домкратах, с передачей
// съезжает и едет (MechanismDrive, MechanismStandMount). Всё из примитивов; зубчатые колёса — меши из кода
// (GearVisual). Координаты машины — локальные: начало — на земле под серединой, машина смотрит вдоль +Z,
// двигатель продольно спереди, за ним коробка, карданный вал к заднему мосту.
// После сборки в лог пишутся габариты внутренних деталей относительно кузова (запас ≥ 0.05 м).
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
    private const float CrankY = 0.405f;        // ось коленвала и первичного вала
    private const float GearCenters = 0.11f;    // межосевое расстояние валов коробки
    private const float GearModule = 0.01f;     // модуль: число зубьев = 2r / m
    private const float RodLength = 0.15f;      // = MechanismModel.rodLength по умолчанию
    private const float CrankRadius = 0.06f;    // = MechanismModel.crankRadius
    private const float BodyMargin = 0.05f;     // требуемый запас внутренних деталей до кузова

    // Кузов (в координатах машины): по ним же проверяются габариты.
    private const float HoodY = 0.93f;          // центр капота и крышки багажника (толщина 0.03)
    private const float FloorTop = 0.13f;       // верх рамы (лонжеронов) — нижняя граница для внутренних деталей
    private const float RailX = 0.37f;          // лонжероны рамы: внутри колёс даже при полном повороте руля
    private const float SideInnerX = 0.815f;    // внутренняя грань боковин
    private const float FrontInnerZ = 1.935f;
    private const float RearInnerZ = -1.735f;

    private static readonly float[] CylinderZ = { 0.55f, 0.75f, 0.95f, 1.15f };
    private static readonly float[] GearZ = { 0.2f, 0.1f, 0f, -0.1f, -0.2f };   // пары 1…5 передач

    private static Material bodyMat, housingMat, glass, crankMat, pistonMat, rodMat, valveMat, gearIdle, gearActive,
        shaftMat, diffMat, spiderMat, tireMat, rimMat, standMat, steelMat, sparkMat, plugMat, liftMat, frameMat;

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
        // MechanismDrive не считает препятствием.
        BoxCollider col = car.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.76f, 0.1f);
        col.size = new Vector3(1.69f, 1.28f, 3.72f);
        Rigidbody rb = KinematicBody(car);
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        MechanismModel model = car.AddComponent<MechanismModel>();
        model.ConfigureChassis(TrackHalf * 2f, FrontAxleZ - RearAxleZ, WheelRadius);
        MechanismVisuals visuals = car.AddComponent<MechanismVisuals>();

        Transform engine = BuildEngine(c, model, visuals);
        Transform gearbox = BuildGearbox(c, visuals);
        Transform driveline = BuildDriveline(c, visuals);
        Transform chassis = BuildChassis(c);
        Renderer[] panels = BuildBody(c);

        BodyTransparency transparency = car.AddComponent<BodyTransparency>();
        transparency.SetRenderers(panels);

        MechanismDrive drive = car.AddComponent<MechanismDrive>();
        drive.Configure(model);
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

        // Колея на Terrain площадки (если машина заехала туда): четыре колеса, шина 0.2 м.
        car.AddComponent<TrackMarker>().Configure(new[]
        {
            new Vector3(-TrackHalf, 0f, FrontAxleZ), new Vector3(TrackHalf, 0f, FrontAxleZ),
            new Vector3(-TrackHalf, 0f, RearAxleZ), new Vector3(TrackHalf, 0f, RearAxleZ),
        }, null, 0.2f);

        CheckBounds(c, new[] { engine, gearbox, driveline }, chassis);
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
        shaftMat = Mat("MechShaft", C(40, 190, 80));           // валы и кардан — зелёные
        diffMat = Mat("MechDiff", C(190, 60, 200));            // дифференциал — фиолетовый
        spiderMat = Mat("MechSpider", C(255, 150, 230));
        tireMat = Mat("MechTire", C(30, 30, 32));
        rimMat = Mat("MechRim", C(210, 210, 215));
        standMat = Mat("MechStand", C(70, 75, 80));
        steelMat = Mat("MechSteel", C(150, 150, 155));
        sparkMat = Glow("MechSpark", C(255, 255, 160), new Color(2f, 2f, 0.6f));
        plugMat = Mat("MechPlug", C(240, 240, 235));          // изолятор свечи — белый
        liftMat = Mat("MechLift", C(235, 185, 30));           // упоры и основания подъёмника — жёлтые
        frameMat = Mat("MechFrame", C(55, 58, 64));           // рама машины — тёмная сталь
    }

    // ---------- Двигатель ----------

    // Высоты от оси коленвала (вверх — ВМТ): блок −0.10…0.29, головка 0.29…0.38, клапанная крышка 0.38…0.45.
    // Поршень в ВМТ: палец на r + l = 0.21, верх поршня 0.28 — под головкой. Клапаны и свеча — в головке,
    // распредвал — под крышкой. Так весь двигатель лежит под капотом с запасом (см. CheckBounds).
    private const float HeadBottom = 0.29f, HeadTop = 0.38f, CoverTop = 0.45f;
    private const float CamY = 0.40f, ValveY = 0.33f, ValveStem = 0.07f;
    private const float PlugX = 0.055f, SparkY = 0.30f;

    private static Transform BuildEngine(Transform t, MechanismModel model, MechanismVisuals visuals)
    {
        Transform engine = Empty("Engine", t, new Vector3(0f, CrankY, 0f)).transform;
        float r = CrankRadius;

        Box("Block", engine, new Vector3(0f, (HeadBottom - 0.10f) * 0.5f, 0.85f), new Vector3(0.3f, HeadBottom + 0.10f, 0.86f), housingMat, false);
        Box("CylinderHead", engine, new Vector3(0f, (HeadBottom + HeadTop) * 0.5f, 0.85f), new Vector3(0.3f, HeadTop - HeadBottom, 0.86f), housingMat, false);
        Box("ValveCover", engine, new Vector3(0f, (HeadTop + CoverTop) * 0.5f, 0.85f), new Vector3(0.26f, CoverTop - HeadTop, 0.8f), housingMat, false);

        // Коленвал: коренная шейка, маховик, на каждый цилиндр — щека и шатунная шейка под углом −смещение цикла.
        Transform crank = Empty("Crankshaft", engine, Vector3.zero).transform;
        Axis("MainJournal", crank, new Vector3(0f, 0f, 0.82f), 0.05f, 0.9f, crankMat);
        Axis("Flywheel", crank, new Vector3(0f, 0f, 0.36f), 0.3f, 0.04f, crankMat);
        Box("FlywheelMark", crank, new Vector3(0f, 0.12f, 0.335f), new Vector3(0.03f, 0.06f, 0.01f), rimMat, false);
        for (int i = 0; i < 4; i++)
        {
            float beta = -MechanismModel.CycleOffset[i] * Mathf.Deg2Rad;
            Vector3 pin = new Vector3(r * Mathf.Sin(beta), r * Mathf.Cos(beta), CylinderZ[i]);
            Axis("CrankPin_" + (i + 1), crank, pin, 0.04f, 0.05f, crankMat);
            GameObject web = Box("CrankWeb_" + (i + 1), crank, new Vector3(pin.x * 0.5f, pin.y * 0.5f, CylinderZ[i] - 0.04f),
                new Vector3(0.05f, r + 0.05f, 0.02f), crankMat, false);
            web.transform.localRotation = Quaternion.Euler(0f, 0f, -beta * Mathf.Rad2Deg);
        }

        // Поршни (поставлены в ВМТ — самое высокое положение), шатуны (MechanismVisuals ставит их от шейки
        // к пальцу), свечи с искрой, клапаны.
        float pistonTdc = r + RodLength + 0.03f;   // центр поршня в ВМТ (палец + pistonPinOffset)
        Transform[] pistons = new Transform[4], rods = new Transform[4], intake = new Transform[4], exhaust = new Transform[4];
        Renderer[] sparks = new Renderer[4];
        for (int i = 0; i < 4; i++)
        {
            float z = CylinderZ[i];
            pistons[i] = Axis("Piston_" + (i + 1), engine, new Vector3(0f, pistonTdc, z), 0.13f, 0.08f, pistonMat, true).transform;
            rods[i] = Box("Rod_" + (i + 1), engine, new Vector3(0f, 0.12f, z), new Vector3(0.025f, 0.15f, 0.025f), rodMat, false).transform;
            // Свеча: металлический корпус в головке (электрод — у камеры сгорания), белый изолятор под крышкой.
            Transform plug = Empty("SparkPlug_" + (i + 1), engine, new Vector3(PlugX, 0f, z)).transform;
            Cyl("Body", plug, new Vector3(0f, SparkY + 0.025f, 0f), 0.022f, 0.05f, steelMat, ColNone);
            Cyl("Insulator", plug, new Vector3(0f, SparkY + 0.075f, 0f), 0.014f, 0.05f, plugMat, ColNone);
            GameObject spark = Sph("Spark_" + (i + 1), engine, new Vector3(PlugX, SparkY, z), 0.035f, sparkMat, false);
            sparks[i] = spark.GetComponent<Renderer>();
            sparks[i].enabled = false;
            intake[i] = Valve("IntakeValve_" + (i + 1), engine, new Vector3(0f, ValveY, z - 0.04f));
            exhaust[i] = Valve("ExhaustValve_" + (i + 1), engine, new Vector3(0f, ValveY, z + 0.04f));
        }

        // Распредвал (φ/2): кулачки направлены так, что при середине открытия клапана смотрят вниз (на клапан).
        Transform cam = Empty("Camshaft", engine, new Vector3(0f, CamY, 0f)).transform;
        Axis("CamShaft", cam, new Vector3(0f, 0f, 0.85f), 0.03f, 0.8f, valveMat);
        for (int i = 0; i < 4; i++)
        {
            Lobe(cam, "IntakeLobe_" + (i + 1), CylinderZ[i] - 0.04f, LobeAngle(i, model.IntakeCenter));
            Lobe(cam, "ExhaustLobe_" + (i + 1), CylinderZ[i] + 0.04f, LobeAngle(i, model.ExhaustCenter));
        }

        visuals.Configure(model, crank, cam, pistons, rods, intake, exhaust, sparks, (float[])CylinderZ.Clone());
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
        Transform valve = Empty(name, engine, position).transform;
        Cyl("Stem", valve, Vector3.zero, 0.012f, ValveStem, valveMat, ColNone);
        Cyl("Head", valve, new Vector3(0f, -ValveStem * 0.5f, 0f), 0.035f, 0.008f, valveMat, ColNone);
        return valve;
    }

    // ---------- Коробка передач ----------

    private static Transform BuildGearbox(Transform t, MechanismVisuals visuals)
    {
        Transform box = Empty("Gearbox", t, Vector3.zero).transform;
        // Картер: от оси первичного вала +0.09 до −0.22 (под ведомой шестернёй 1-й передачи).
        Box("Housing", box, new Vector3(0f, CrankY - 0.065f, 0f), new Vector3(0.32f, 0.31f, 0.56f), housingMat, false);

        // Первичный вал соосен коленвалу, выходной — ниже на межосевое расстояние; он же переходит в кардан.
        Transform input = Empty("InputShaft", box, new Vector3(0f, CrankY, 0f)).transform;
        Axis("Shaft", input, new Vector3(0f, 0f, 0.05f), 0.03f, 0.6f, shaftMat);
        Transform output = Empty("OutputShaft", box, new Vector3(0f, CrankY - GearCenters, 0f)).transform;
        Axis("Shaft", output, new Vector3(0f, 0f, -0.05f), 0.03f, 0.6f, shaftMat);

        Transform[] outGears = new Transform[5];
        Renderer[] inRenderers = new Renderer[5], outRenderers = new Renderer[5];
        float[] ratios = { 3.67f, 2.10f, 1.36f, 1.00f, 0.82f };   // = MechanismModel.gearRatios по умолчанию
        for (int i = 0; i < 5; i++)
        {
            // Пара i: r1 + r2 = межосевое, r2 / r1 = передаточное число.
            float r1 = GearCenters / (1f + ratios[i]);
            float r2 = GearCenters - r1;
            inRenderers[i] = Gear("InputGear_" + (i + 1), input, new Vector3(0f, 0f, GearZ[i]), r1, gearIdle);
            outGears[i] = Empty("OutputGear_" + (i + 1), box, new Vector3(0f, CrankY - GearCenters, GearZ[i])).transform;
            outRenderers[i] = Gear("Gear", outGears[i], Vector3.zero, r2, gearIdle);
        }
        visuals.ConfigureGearbox(input, output, outGears, inRenderers, outRenderers, gearActive, gearIdle);
        return box;
    }

    // Шестерня с осью Z (дочерний объект повёрнут: ось меша Y → Z).
    private static Renderer Gear(string name, Transform parent, Vector3 position, float radius, Material material)
    {
        return GearAlong(name, parent, position, Quaternion.Euler(90f, 0f, 0f), radius, 0.035f, material);
    }

    private static Renderer GearAlong(string name, Transform parent, Vector3 position, Quaternion rotation, float radius,
        float width, Material material)
    {
        GameObject go = Empty(name, parent, position);
        go.transform.localRotation = rotation;
        go.AddComponent<MeshFilter>();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        int teeth = Mathf.Max(6, Mathf.RoundToInt(2f * radius / GearModule));
        go.AddComponent<GearVisual>().Configure(teeth, radius, Mathf.Min(0.008f, radius * 0.3f), width);
        return renderer;
    }

    // ---------- Кардан, дифференциал, колёса ----------

    private static Transform BuildDriveline(Transform t, MechanismVisuals visuals)
    {
        Transform line = Empty("Driveline", t, Vector3.zero).transform;

        // Кардан: от выходного вала коробки к шестерне главной передачи, с крестовинами на концах.
        Vector3 from = new Vector3(0f, CrankY - GearCenters, -0.35f);
        Vector3 to = new Vector3(0.1f, WheelY, RearAxleZ + 0.15f);
        Vector3 dir = to - from;
        Transform cardan = Empty("Cardan", line, from).transform;
        cardan.localRotation = Quaternion.LookRotation(dir, Vector3.up);   // ось вращения — локальная Z
        float length = dir.magnitude;
        Axis("Tube", cardan, new Vector3(0f, 0f, length * 0.5f), 0.045f, length - 0.06f, shaftMat);
        Box("UJointFront", cardan, new Vector3(0f, 0f, 0.02f), new Vector3(0.07f, 0.02f, 0.02f), steelMat, false);
        Box("UJointRear", cardan, new Vector3(0f, 0f, length - 0.04f), new Vector3(0.02f, 0.07f, 0.02f), steelMat, false);
        Box("TubeMark", cardan, new Vector3(0.025f, 0f, length * 0.5f), new Vector3(0.01f, 0.01f, 0.2f), rimMat, false);
        // Ведущая шестерня главной передачи (ось — вдоль кардана).
        GearAlong("Pinion", cardan, new Vector3(0f, 0f, length), Quaternion.Euler(90f, 0f, 0f), 0.035f, 0.03f, diffMat);

        // Корпус дифференциала (ось X): ведомая шестерня ГП, рамка, крестовина и 4 сателлита.
        Transform carrier = Empty("DiffCarrier", line, new Vector3(0f, WheelY, RearAxleZ)).transform;
        GearAlong("RingGear", carrier, new Vector3(0.07f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), 0.12f, 0.02f, diffMat);
        for (int k = 0; k < 4; k++)
        {
            float a = (45f + k * 90f) * Mathf.Deg2Rad;
            Box("CageBar", carrier, new Vector3(0f, 0.09f * Mathf.Sin(a), 0.09f * Mathf.Cos(a)), new Vector3(0.16f, 0.015f, 0.015f), diffMat, false);
        }
        Cyl("CrossPinY", carrier, Vector3.zero, 0.015f, 0.14f, steelMat, ColNone);
        GameObject pinZ = Cyl("CrossPinZ", carrier, Vector3.zero, 0.015f, 0.14f, steelMat, ColNone);
        pinZ.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        Vector3[] spiderDirs = { Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        Transform[] spiders = new Transform[4];
        for (int k = 0; k < 4; k++)
        {
            Transform pivot = Empty("Spider_" + (k + 1), carrier, spiderDirs[k] * 0.05f).transform;
            pivot.localRotation = Quaternion.FromToRotation(Vector3.up, spiderDirs[k]);   // своя ось — наружу
            GearAlong("Gear", pivot, Vector3.zero, Quaternion.identity, 0.025f, 0.02f, spiderMat);
            Box("Mark", pivot, new Vector3(0.02f, 0.012f, 0f), new Vector3(0.012f, 0.006f, 0.006f), rimMat, false);
            spiders[k] = pivot;
        }

        // Полуоси: полуосевая шестерня, вал и колесо крутятся как одно целое вокруг X.
        Transform left = HalfShaft(line, "HalfShaftLeft", -1f);
        Transform right = HalfShaft(line, "HalfShaftRight", 1f);

        // Передние колёса: поворот руля и свободное вращение; балка моста неподвижна.
        GameObject beam = Axis("FrontBeam", line, new Vector3(0f, WheelY, FrontAxleZ), 0.04f, 1.2f, steelMat);
        beam.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // ось цилиндра — вдоль X
        Transform flSteer = Empty("FrontLeftSteer", line, new Vector3(-TrackHalf, WheelY, FrontAxleZ)).transform;
        Transform frSteer = Empty("FrontRightSteer", line, new Vector3(TrackHalf, WheelY, FrontAxleZ)).transform;
        Transform flSpin = Empty("Spin", flSteer, Vector3.zero).transform;
        Transform frSpin = Empty("Spin", frSteer, Vector3.zero).transform;
        Wheel(flSpin, Vector3.zero);
        Wheel(frSpin, Vector3.zero);

        visuals.ConfigureDriveline(cardan, carrier, spiders, left, right, flSteer, frSteer, flSpin, frSpin);
        return line;
    }

    private static Transform HalfShaft(Transform line, string name, float side)
    {
        Transform pivot = Empty(name, line, new Vector3(0f, WheelY, RearAxleZ)).transform;
        GearAlong("SideGear", pivot, new Vector3(side * 0.05f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), 0.04f, 0.02f, spiderMat);
        GameObject shaft = Cyl("Shaft", pivot, new Vector3(side * 0.37f, 0f, 0f), 0.035f, 0.6f, shaftMat, ColNone);
        shaft.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        Box("ShaftMark", pivot, new Vector3(side * 0.37f, 0.02f, 0f), new Vector3(0.2f, 0.01f, 0.01f), rimMat, false);
        Wheel(pivot, new Vector3(side * TrackHalf, 0f, 0f));
        return pivot;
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

    // Цилиндр с осью Z (вал, шейка, маховик).
    private static GameObject Axis(string name, Transform parent, Vector3 position, float diameter, float length,
        Material material, bool alongY = false)
    {
        GameObject go = Cyl(name, parent, position, diameter, length, material, ColNone);
        if (!alongY) go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        return go;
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

    // Рама: два лонжерона, поперечины, кронштейны к передней балке и к картеру заднего моста, опоры двигателя;
    // картер моста — труба вокруг полуосей и корпус дифференциала (полупрозрачные, видно шестерни).
    // Всегда непрозрачная (кроме картера) — снизу и сбоку видно, на чём держатся мосты.
    private static Transform BuildChassis(Transform t)
    {
        Transform frame = Empty("Chassis", t, Vector3.zero).transform;
        float railH = 0.06f, railY = FloorTop - railH * 0.5f;
        float zFront = 1.85f, zRear = -1.65f;
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * RailX;
            Box("Rail", frame, new Vector3(x, railY, (zFront + zRear) * 0.5f), new Vector3(0.08f, railH, zFront - zRear), frameMat, false);
            // Кронштейны: от лонжерона вверх к балке переднего моста и к трубе заднего моста.
            float frontBottom = WheelY - 0.02f, rearBottom = WheelY - 0.04f;
            Box("FrontAxleMount", frame, new Vector3(x, (FloorTop + frontBottom) * 0.5f, FrontAxleZ), new Vector3(0.06f, frontBottom - FloorTop, 0.06f), frameMat, false);
            Box("RearAxleMount", frame, new Vector3(x, (FloorTop + rearBottom) * 0.5f, RearAxleZ), new Vector3(0.06f, rearBottom - FloorTop, 0.06f), frameMat, false);
            // Опоры двигателя: от поперечины к низу блока.
            float blockBottom = CrankY - 0.10f;
            Box("EngineMount", frame, new Vector3(side * 0.1f, (FloorTop + blockBottom) * 0.5f, 0.85f), new Vector3(0.05f, blockBottom - FloorTop, 0.05f), frameMat, false);
        }
        foreach (float z in new[] { 1.75f, 0.85f, 0f, -0.75f, -1.55f })
        {
            Box("CrossMember", frame, new Vector3(0f, FloorTop - 0.025f, z), new Vector3(2f * RailX - 0.08f, 0.05f, 0.08f), frameMat, false);
        }
        GameObject axleTube = Cyl("RearAxleHousing", frame, new Vector3(0f, WheelY, RearAxleZ), 0.08f, 1.1f, housingMat, ColNone);
        axleTube.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        Sph("DiffHousing", frame, new Vector3(0.03f, WheelY, RearAxleZ), 0.3f, housingMat, false);
        return frame;
    }

    // ---------- Кузов ----------

    // Панели кузова (прозрачность переключает T) и стёкла (всегда стекло). Возвращает рендереры панелей.
    private static Renderer[] BuildBody(Transform t)
    {
        Transform body = Empty("Body", t, Vector3.zero).transform;
        System.Collections.Generic.List<Renderer> panels = new System.Collections.Generic.List<Renderer>();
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

    // ---------- Проверка габаритов ----------

    // Габарит всех внутренних деталей (двигатель, коробка, трансмиссия без колёс) в координатах машины.
    // Вращающиеся узлы учитываются «заметённым» цилиндром вокруг своей оси (кулачки, шейки, сателлиты в любом
    // положении), поршни стоят в ВМТ, клапаны закрыты — это их верхние положения. Запас до кузова ≥ BodyMargin.
    private static void CheckBounds(Transform car, Transform[] groups, Transform chassis)
    {
        Dictionary<Transform, Vector3> sweeps = new Dictionary<Transform, Vector3>();
        foreach (Transform g in groups)
        {
            foreach (Transform x in g.GetComponentsInChildren<Transform>(true))
            {
                if (x.name == "Crankshaft" || x.name == "Camshaft" || x.name == "InputShaft" || x.name == "OutputShaft" ||
                    x.name == "Cardan" || x.name.StartsWith("OutputGear_")) sweeps[x] = Vector3.forward;
                else if (x.name == "DiffCarrier" || x.name.StartsWith("HalfShaft")) sweeps[x] = Vector3.right;
            }
        }

        Bounds all = new Bounds();
        bool any = false;
        string topName = "", bottomName = "";
        float top = float.MinValue, bottom = float.MaxValue;
        foreach (Transform g in groups)
        {
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
            {
                if (UnderWheel(r.transform)) continue;
                Bounds b = PartBounds(r, car, sweeps);
                if (!any) { all = b; any = true; } else all.Encapsulate(b);
                if (b.max.y > top) { top = b.max.y; topName = Path(r.transform, car); }
                if (b.min.y < bottom) { bottom = b.min.y; bottomName = Path(r.transform, car); }
            }
        }

        float hoodBottom = HoodY - 0.015f;
        float topGap = hoodBottom - all.max.y;
        float bottomGap = all.min.y - FloorTop;
        float sideGap = SideInnerX - Mathf.Max(-all.min.x, all.max.x);
        float frontGap = FrontInnerZ - all.max.z;
        float rearGap = all.min.z - RearInnerZ;
        string report = "MechanismStandBuilder: габариты внутренних деталей (от земли под машиной, м):\n" +
            "  верх внутренних деталей = " + top.ToString("0.000") + " (" + topName + "), низ капота = " + hoodBottom.ToString("0.000") +
            ", запас сверху = " + topGap.ToString("0.000") + "\n" +
            "  низ = " + bottom.ToString("0.000") + " (" + bottomName + "), верх рамы = " + FloorTop.ToString("0.000") +
            ", запас снизу = " + bottomGap.ToString("0.000") + "\n" +
            "  бока: x = " + all.min.x.ToString("0.000") + "…" + all.max.x.ToString("0.000") + ", боковины ±" + SideInnerX.ToString("0.000") +
            ", запас = " + sideGap.ToString("0.000") + "\n" +
            "  перед/зад: z = " + all.min.z.ToString("0.000") + "…" + all.max.z.ToString("0.000") + ", запас спереди = " +
            frontGap.ToString("0.000") + ", сзади = " + rearGap.ToString("0.000");
        // Рама и картер моста: внутри кузова по бокам, спереди и сзади, над землёй (дорожный просвет).
        Bounds frame = new Bounds();
        bool anyFrame = false;
        foreach (Renderer r in chassis.GetComponentsInChildren<Renderer>(true))
        {
            Bounds b = PartBounds(r, car, sweeps);
            if (!anyFrame) { frame = b; anyFrame = true; } else frame.Encapsulate(b);
        }
        float frameSide = SideInnerX - Mathf.Max(-frame.min.x, frame.max.x);
        float frameFront = FrontInnerZ - frame.max.z, frameRear = frame.min.z - RearInnerZ;
        float clearance = frame.min.y;
        report += "\n  рама: x = " + frame.min.x.ToString("0.000") + "…" + frame.max.x.ToString("0.000") + " (запас " + frameSide.ToString("0.000") +
                  "), z = " + frame.min.z.ToString("0.000") + "…" + frame.max.z.ToString("0.000") + " (запас " + frameFront.ToString("0.000") +
                  " / " + frameRear.ToString("0.000") + "), низ = " + clearance.ToString("0.000") + " над землёй, верх рамы = " + FloorTop.ToString("0.000");
        float worst = Mathf.Min(Mathf.Min(topGap, bottomGap), Mathf.Min(sideGap, Mathf.Min(frontGap, rearGap)));
        worst = Mathf.Min(worst, Mathf.Min(frameSide, Mathf.Min(frameFront, Mathf.Min(frameRear, clearance))));
        if (worst < BodyMargin - 0.0005f) Debug.LogError(report + "\n  ЗАПАС МЕНЬШЕ " + BodyMargin + " м!");
        else Debug.Log(report + "\n  всё внутри кузова, запас ≥ " + BodyMargin + " м");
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

    // Локальный габарит детали (меш шестерни строится только в игре — берём его размеры из GearVisual).
    private static Bounds LocalBounds(Renderer r)
    {
        GearVisual gear = r.GetComponent<GearVisual>();
        if (gear != null) return new Bounds(Vector3.zero, new Vector3(2f * gear.OuterRadius, gear.Thickness, 2f * gear.OuterRadius));
        MeshFilter mf = r.GetComponent<MeshFilter>();
        return mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.zero);
    }

    private static Bounds PartBounds(Renderer r, Transform car, Dictionary<Transform, Vector3> sweeps)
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
            // Заметаем вокруг оси pivot: радиус — наибольшее удаление углов от оси, вдоль оси — как есть.
            Vector3 axis = sweeps[pivot];
            float radius = 0f, amin = float.MaxValue, amax = float.MinValue;
            foreach (Vector3 w in points)
            {
                Vector3 p = pivot.InverseTransformPoint(w);
                float a = Vector3.Dot(p, axis);
                radius = Mathf.Max(radius, (p - axis * a).magnitude);
                amin = Mathf.Min(amin, a);
                amax = Mathf.Max(amax, a);
            }
            Vector3 size = Vector3.one * (2f * radius);
            Vector3 center = Vector3.zero;
            if (axis == Vector3.forward) { size.z = amax - amin; center.z = (amax + amin) * 0.5f; }
            else { size.x = amax - amin; center.x = (amax + amin) * 0.5f; }
            points.Clear();
            foreach (Vector3 corner in Corners(new Bounds(center, size))) points.Add(pivot.TransformPoint(corner));
        }

        Bounds result = new Bounds(car.InverseTransformPoint(points[0]), Vector3.zero);
        foreach (Vector3 w in points) result.Encapsulate(car.InverseTransformPoint(w));
        return result;
    }

    // Точки контура детали: у круглых (цилиндр, шестерня; ось — локальная Y) — две окружности торцов,
    // чтобы заметание вокруг оси не завышало радиус; у остальных — углы габарита.
    private static IEnumerable<Vector3> SamplePoints(Renderer r, Bounds local)
    {
        GearVisual gear = r.GetComponent<GearVisual>();
        MeshFilter mf = r.GetComponent<MeshFilter>();
        bool round = gear != null || (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Cylinder");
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
