using UnityEngine;
using UnityEngine.Rendering;
using static BuildKit;

// Editor-инструмент, ПЗ 13–16 (цифровой двойник): стенд «полупрозрачная машина» в 02_City —
// на тротуаре у восточного забора стройплощадки (вне забора). Машина стоит на домкратах, ничего не едет.
// Всё из примитивов; зубчатые колёса — меши из кода (GearVisual). Координаты — локальные у корня стенда,
// машина смотрит вдоль +Z: двигатель продольно спереди, за ним коробка, карданный вал к заднему мосту.
// Вызывается из ConstructionSiteBuilder после создания ConstructionManager (посадка по E — как в технику).
public static class MechanismStandBuilder
{
    // Тротуар между забором (x = −48) и дорогой (x = −46), высота плиты 0.15.
    public static readonly Vector3 StandPosition = new Vector3(-46.95f, 0.15f, -60f);

    private const float WheelY = 0.45f;          // ось колёс (машина поднята домкратами)
    private const float WheelRadius = 0.32f;
    private const float TrackHalf = 0.7f;        // половина колеи
    private const float FrontAxleZ = 1.45f;
    private const float RearAxleZ = -1.25f;
    private const float CrankY = 0.55f;          // ось коленвала и первичного вала
    private const float GearCenters = 0.14f;     // межосевое расстояние валов коробки
    private const float GearModule = 0.01f;      // модуль: число зубьев = 2r / m

    private static readonly float[] CylinderZ = { 0.55f, 0.75f, 0.95f, 1.15f };
    private static readonly float[] GearZ = { 0.2f, 0.1f, 0f, -0.1f, -0.2f };   // пары 1…5 передач

    private static Material bodyMat, housingMat, glass, crankMat, pistonMat, rodMat, valveMat, gearIdle, gearActive,
        shaftMat, diffMat, spiderMat, tireMat, rimMat, standMat, steelMat, sparkMat;

    public static void Build(ConstructionManager manager)
    {
        CreateMaterials();

        GameObject root = new GameObject("MechanismStand");
        root.transform.position = StandPosition;
        Transform t = root.transform;

        // Стенд: плита и четыре домкрата под мостами.
        Box("StandPlate", t, new Vector3(0f, 0.06f, 0f), new Vector3(1.8f, 0.12f, 4f), standMat, false);
        float[] jackZ = { FrontAxleZ, RearAxleZ };
        foreach (float z in jackZ)
        {
            Box("Jack", t, new Vector3(-0.45f, 0.27f, z), new Vector3(0.12f, 0.3f, 0.12f), steelMat, false);
            Box("Jack", t, new Vector3(0.45f, 0.27f, z), new Vector3(0.12f, 0.3f, 0.12f), steelMat, false);
        }
        // Один коллайдер на весь стенд: игрок не проходит сквозь машину и может навести на неё прицел.
        BoxCollider col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.75f, 0.1f);
        col.size = new Vector3(1.7f, 1.5f, 3.95f);

        MechanismModel model = root.AddComponent<MechanismModel>();
        MechanismVisuals visuals = root.AddComponent<MechanismVisuals>();

        BuildEngine(t, model, visuals);
        BuildGearbox(t, visuals);
        BuildDriveline(t, visuals);
        Renderer[] panels = BuildBody(t);

        BodyTransparency transparency = root.AddComponent<BodyTransparency>();
        transparency.SetRenderers(panels);

        MechanismController controller = root.AddComponent<MechanismController>();
        controller.machineId = "mechanism-1";
        controller.displayName = "Стенд: полупрозрачная машина";
        controller.cameraTarget = Empty("CameraTarget", t, new Vector3(0f, 0.8f, 0f)).transform;
        controller.exitPoint = Empty("ExitPoint", t, new Vector3(0f, 0f, 2.6f)).transform;   // на тротуар, не на дорогу
        controller.Configure(model, transparency);

        MachineSeat seat = root.AddComponent<MachineSeat>();
        seat.machine = controller;
        seat.manager = manager;
        seat.highlightRenderers = new[] { t.Find("StandPlate").GetComponent<Renderer>() };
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
    }

    // ---------- Двигатель ----------

    private static void BuildEngine(Transform t, MechanismModel model, MechanismVisuals visuals)
    {
        Transform engine = Empty("Engine", t, new Vector3(0f, CrankY, 0f)).transform;
        float r = 0.06f;   // = MechanismModel.crankRadius по умолчанию

        Box("Block", engine, new Vector3(0f, 0.18f, 0.85f), new Vector3(0.3f, 0.56f, 0.86f), housingMat, false);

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

        // Поршни, шатуны (кубы, MechanismVisuals ставит их от шейки к пальцу), искры, клапаны.
        Transform[] pistons = new Transform[4], rods = new Transform[4], intake = new Transform[4], exhaust = new Transform[4];
        Renderer[] sparks = new Renderer[4];
        for (int i = 0; i < 4; i++)
        {
            float z = CylinderZ[i];
            pistons[i] = Axis("Piston_" + (i + 1), engine, new Vector3(0f, 0.27f, z), 0.13f, 0.08f, pistonMat, true).transform;
            rods[i] = Box("Rod_" + (i + 1), engine, new Vector3(0f, 0.12f, z), new Vector3(0.025f, 0.18f, 0.025f), rodMat, false).transform;
            GameObject spark = Sph("Spark_" + (i + 1), engine, new Vector3(0f, 0.37f, z), 0.05f, sparkMat, false);
            sparks[i] = spark.GetComponent<Renderer>();
            sparks[i].enabled = false;
            intake[i] = Valve("IntakeValve_" + (i + 1), engine, new Vector3(0f, 0.395f, z - 0.04f));
            exhaust[i] = Valve("ExhaustValve_" + (i + 1), engine, new Vector3(0f, 0.395f, z + 0.04f));
        }

        // Распредвал (φ/2): кулачки направлены так, что при середине открытия клапана смотрят вниз (на клапан).
        Transform cam = Empty("Camshaft", engine, new Vector3(0f, 0.47f, 0f)).transform;
        Axis("CamShaft", cam, new Vector3(0f, 0f, 0.85f), 0.03f, 0.8f, valveMat);
        for (int i = 0; i < 4; i++)
        {
            Lobe(cam, "IntakeLobe_" + (i + 1), CylinderZ[i] - 0.04f, LobeAngle(i, model.IntakeCenter));
            Lobe(cam, "ExhaustLobe_" + (i + 1), CylinderZ[i] + 0.04f, LobeAngle(i, model.ExhaustCenter));
        }

        visuals.Configure(model, crank, cam, pistons, rods, intake, exhaust, sparks, (float[])CylinderZ.Clone());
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
        Cyl("Stem", valve, Vector3.zero, 0.012f, 0.1f, valveMat, ColNone);
        Cyl("Head", valve, new Vector3(0f, -0.05f, 0f), 0.035f, 0.008f, valveMat, ColNone);
        return valve;
    }

    // ---------- Коробка передач ----------

    private static void BuildGearbox(Transform t, MechanismVisuals visuals)
    {
        Transform box = Empty("Gearbox", t, Vector3.zero).transform;
        Box("Housing", box, new Vector3(0f, CrankY - GearCenters * 0.5f, 0f), new Vector3(0.32f, 0.36f, 0.56f), housingMat, false);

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

    private static void BuildDriveline(Transform t, MechanismVisuals visuals)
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
        GearAlong("RingGear", carrier, new Vector3(0.07f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), 0.135f, 0.02f, diffMat);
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

        panel("SideLeft", new Vector3(-0.83f, 0.78f, 0.1f), new Vector3(0.03f, 0.42f, 3.7f), 0f);
        panel("SideRight", new Vector3(0.83f, 0.78f, 0.1f), new Vector3(0.03f, 0.42f, 3.7f), 0f);
        panel("Hood", new Vector3(0f, 1.0f, 1.3f), new Vector3(1.69f, 0.03f, 1.3f), 0f);
        panel("FrontPanel", new Vector3(0f, 0.78f, 1.95f), new Vector3(1.69f, 0.45f, 0.03f), 0f);
        panel("RearPanel", new Vector3(0f, 0.78f, -1.75f), new Vector3(1.69f, 0.45f, 0.03f), 0f);
        panel("TrunkLid", new Vector3(0f, 1.0f, -1.4f), new Vector3(1.69f, 0.03f, 0.7f), 0f);
        panel("Roof", new Vector3(0f, 1.45f, -0.35f), new Vector3(1.5f, 0.03f, 1.2f), 0f);
        panel("FenderFL", new Vector3(-0.72f, 0.82f, FrontAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        panel("FenderFR", new Vector3(0.72f, 0.82f, FrontAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        panel("FenderRL", new Vector3(-0.72f, 0.82f, RearAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        panel("FenderRR", new Vector3(0.72f, 0.82f, RearAxleZ), new Vector3(0.24f, 0.04f, 0.8f), 0f);
        float[] pillarX = { -0.73f, 0.73f };
        foreach (float x in pillarX)
        {
            panel("PillarA", new Vector3(x, 1.225f, 0.45f), new Vector3(0.04f, 0.6f, 0.04f), -41.6f);
            panel("PillarC", new Vector3(x, 1.225f, -1.0f), new Vector3(0.04f, 0.46f, 0.04f), 12.5f);
        }

        // Стёкла: лобовое (от капота к крыше), заднее и боковые.
        GameObject windshield = Box("Windshield", body, new Vector3(0f, 1.225f, 0.45f), new Vector3(1.44f, 0.6f, 0.02f), glass, false);
        windshield.transform.localRotation = Quaternion.Euler(-41.6f, 0f, 0f);
        GameObject rear = Box("RearWindow", body, new Vector3(0f, 1.225f, -1.0f), new Vector3(1.44f, 0.46f, 0.02f), glass, false);
        rear.transform.localRotation = Quaternion.Euler(12.5f, 0f, 0f);
        Box("SideWindowLeft", body, new Vector3(-0.78f, 1.225f, -0.35f), new Vector3(0.02f, 0.42f, 1.15f), glass, false);
        Box("SideWindowRight", body, new Vector3(0.78f, 1.225f, -0.35f), new Vector3(0.02f, 0.42f, 1.15f), glass, false);
        NoShadows(body.gameObject);
        return panels.ToArray();
    }
}
