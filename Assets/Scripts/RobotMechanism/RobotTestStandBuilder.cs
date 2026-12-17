using System.Collections.Generic;
using UnityEngine;

// Строит испытательный стенд и четвероногого биомеханического робота БМШ-4 за пределами стройплощадки
// (через дорогу от южных ворот, позиция (0, 0, -57.5), лицом к стройке).
// Метод EnsureInScene запускается автоматически при старте сцены, если стенда ещё нет в иерархии —
// поэтому работает сразу при нажатии Play даже без ручной пересборки файла сцены.
public static class RobotTestStandBuilder
{
    public const string StandRootName = "RobotTestStand";
    public static readonly Vector3 StandOrigin = new Vector3(0f, 0f, -57.5f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void BootstrapOnLoad()
    {
        if (GameObject.Find(StandRootName) != null) return;
        SiteVehicleManager mgr = Object.FindObjectOfType<SiteVehicleManager>();
        if (mgr == null) return;
        BuildInScene(mgr);
    }

    public static QuadrupedVehicle BuildInScene(SiteVehicleManager manager)
    {
        // Набор общих материалов (без сохранения на диск, чтобы сцена легко работала и при динамическом спауне)
        Material platformMat = Mat("StandConcrete", new Color(0.32f, 0.34f, 0.36f), 0.15f, 0.1f);
        Material hazardMat = Mat("StandHazard", new Color(0.92f, 0.72f, 0.12f), 0.25f, 0f);
        Material frameMat = Mat("RobotFrame", new Color(0.24f, 0.27f, 0.31f), 0.45f, 0.6f);
        Material darkSteelMat = Mat("RobotDarkSteel", new Color(0.14f, 0.15f, 0.18f), 0.50f, 0.75f);
        Material chromeMat = Mat("RobotChrome", new Color(0.80f, 0.83f, 0.87f), 0.82f, 0.90f);
        Material brassMat = Mat("RobotBrass", new Color(0.86f, 0.66f, 0.24f), 0.65f, 0.80f);
        Material cylMat = Mat("RobotHydraulic", new Color(0.16f, 0.46f, 0.76f), 0.50f, 0.4f);
        Material beltMat = Mat("RobotBelt", new Color(0.12f, 0.12f, 0.13f), 0.15f, 0f);
        Material muscleMat = Mat("RobotMuscle", new Color(0.42f, 0.12f, 0.15f), 0.35f, 0.1f);
        Material rubberMat = Mat("RobotRubber", new Color(0.11f, 0.11f, 0.12f), 0.10f, 0f);
        Material shellMat = Mat("RobotArmorShell", new Color(0.24f, 0.66f, 0.90f), 0.65f, 0.25f);
        Material opticMat = Mat("RobotOptics", new Color(0.10f, 0.85f, 0.95f), 0.85f, 0.2f);
        opticMat.EnableKeyword("_EMISSION");
        opticMat.SetColor("_EmissionColor", new Color(0.15f, 0.9f, 1.0f) * 1.4f);

        GameObject stand = new GameObject(StandRootName);
        stand.transform.position = StandOrigin;

        // 1. Подиум испытательного стенда + рампа в сторону дороги (к южным воротам) + освещение
        float deckY = 0.14f;
        Box(stand.transform, "Deck", new Vector3(0f, deckY * 0.5f, 0f), new Vector3(7.4f, deckY, 5.4f), platformMat, true);
        Box(stand.transform, "TrimN", new Vector3(0f, deckY + 0.01f, 2.65f), new Vector3(7.4f, 0.02f, 0.12f), hazardMat, false);
        Box(stand.transform, "TrimS", new Vector3(0f, deckY + 0.01f, -2.65f), new Vector3(7.4f, 0.02f, 0.12f), hazardMat, false);
        Box(stand.transform, "TrimW", new Vector3(-3.65f, deckY + 0.01f, 0f), new Vector3(0.12f, 0.02f, 5.2f), hazardMat, false);
        Box(stand.transform, "TrimE", new Vector3(3.65f, deckY + 0.01f, 0f), new Vector3(0.12f, 0.02f, 5.2f), hazardMat, false);

        GameObject ramp = Box(stand.transform, "WalkOffRamp", new Vector3(0f, 0.06f, 3.65f), new Vector3(2.8f, 0.12f, 2.1f), platformMat, true);
        ramp.transform.localRotation = Quaternion.Euler(4.0f, 0f, 0f);

        // Опоры подсветки по углам стенда
        float[] px = { -3.2f, 3.2f }, pz = { -2.2f, 2.2f };
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                Box(stand.transform, "LightPost", new Vector3(px[ix], deckY + 1.25f, pz[iz]), new Vector3(0.10f, 2.5f, 0.10f), darkSteelMat, true);
                Box(stand.transform, "LampBar", new Vector3(px[ix] * 0.92f, deckY + 2.45f, pz[iz]), new Vector3(0.45f, 0.08f, 0.18f), opticMat, false);
            }
        }
        GameObject lightGo = new GameObject("StandSpotLight");
        lightGo.transform.SetParent(stand.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 3.1f, 0f);
        Light pLight = lightGo.AddComponent<Light>();
        pLight.type = LightType.Point;
        pLight.range = 12f;
        pLight.intensity = 1.6f;
        pLight.color = new Color(0.95f, 0.98f, 1.0f);

        // Центральный телескопический домкрат стенда (поддерживает робота на демо-режиме, опускается при старте ходьбы)
        Box(stand.transform, "JackBase", new Vector3(0f, deckY + 0.03f, 0f), new Vector3(0.65f, 0.06f, 0.90f), darkSteelMat, false);
        Transform jackPost = Empty("StandJackPost", stand.transform, new Vector3(0f, deckY + 0.05f, 0f));
        Box(jackPost, "JackColumn", new Vector3(0f, 0.42f, 0f), new Vector3(0.24f, 0.84f, 0.24f), chromeMat, false);
        Box(jackPost, "Cradle", new Vector3(0f, 0.86f, 0f), new Vector3(0.55f, 0.06f, 0.75f), hazardMat, false);

        // 2. Корень робота-шагохода
        Vector3 robotSpawn = StandOrigin + new Vector3(0f, deckY, 0f);
        GameObject robotGo = new GameObject("QuadrupedRobot_BMSH4");
        robotGo.transform.SetParent(stand.transform, true);
        robotGo.transform.position = robotSpawn;
        robotGo.transform.rotation = Quaternion.identity;

        Rigidbody rb = robotGo.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        QuadrupedKinematicsModel model = robotGo.AddComponent<QuadrupedKinematicsModel>();
        QuadrupedVehicle vehicle = robotGo.AddComponent<QuadrupedVehicle>();
        vehicle.vehicleTitle = "Робот-шагоход БМШ-4";
        vehicle.model = model;
        vehicle.standJackPost = jackPost;
        vehicle.standAnchorPos = robotSpawn;
        vehicle.standAnchorYaw = 0f;
        vehicle.standDeckY = deckY;

        // Коллайдеры на туловище, чтобы игрок видел подсказку [E] и не проходил сквозь робота
        Transform bodyPivot = Empty("BodyPivot", robotGo.transform, new Vector3(0f, model.nominalHeight, 0f));
        vehicle.bodyPivot = bodyPivot;
        AddTorsoCollider(bodyPivot, new Vector3(0f, 0.14f, 0.08f), new Vector3(0.76f, 0.48f, 1.85f));
        AddTorsoCollider(bodyPivot, new Vector3(0f, 0.22f, 1.05f), new Vector3(0.45f, 0.42f, 0.45f));

        vehicle.cameraFocus = Empty("CameraFocus", bodyPivot, new Vector3(0f, 0.18f, 0f));
        vehicle.exitMarker = Empty("ExitMarker", robotGo.transform, new Vector3(-1.85f, 0f, 0f));

        // 3. Несущий хребет, передняя грудная секция и поворотный поясничный шарнир
        Transform frontChassis = Empty("FrontThorax", bodyPivot, Vector3.zero);
        // Две продольные балки рамы (оставляют середину открытой, чтобы был виден весь механизм!)
        Box(frontChassis, "RailL", new Vector3(-0.24f, 0f, 0.05f), new Vector3(0.05f, 0.07f, 1.65f), frameMat, false);
        Box(frontChassis, "RailR", new Vector3(0.24f, 0f, 0.05f), new Vector3(0.05f, 0.07f, 1.65f), frameMat, false);
        Box(frontChassis, "CrossFront", new Vector3(0f, 0f, 0.78f), new Vector3(0.62f, 0.09f, 0.12f), darkSteelMat, false);
        Box(frontChassis, "CrossMid", new Vector3(0f, 0f, 0.12f), new Vector3(0.54f, 0.07f, 0.09f), darkSteelMat, false);

        // Поясничный шарнир и задняя секция хребта + пара антагонистических боковых мышц спины
        Transform rearSpine = Empty("RearSpinePivot", bodyPivot, new Vector3(0f, 0f, -0.30f));
        vehicle.rearSpinePivot = rearSpine;
        Cyl(rearSpine, "SpineBearing", Vector3.zero, 0.13f, 0.16f, brassMat, false);
        Box(rearSpine, "RearCross", new Vector3(0f, 0f, -0.48f), new Vector3(0.62f, 0.09f, 0.12f), darkSteelMat, false);
        Box(rearSpine, "RearRailL", new Vector3(-0.18f, 0f, -0.24f), new Vector3(0.045f, 0.06f, 0.56f), frameMat, false);
        Box(rearSpine, "RearRailR", new Vector3(0.18f, 0f, -0.24f), new Vector3(0.045f, 0.06f, 0.56f), frameMat, false);

        Transform spLA = Empty("SpMuscleLA", frontChassis, new Vector3(-0.22f, 0.06f, -0.05f));
        Transform spLB = Empty("SpMuscleLB", rearSpine, new Vector3(-0.22f, 0.06f, -0.38f));
        Transform spRA = Empty("SpMuscleRA", frontChassis, new Vector3(0.22f, 0.06f, -0.05f));
        Transform spRB = Empty("SpMuscleRB", rearSpine, new Vector3(0.22f, 0.06f, -0.38f));
        vehicle.spineMuscleLeft = CreateStandMuscle(bodyPivot, "SpineMuscleL", spLA, spLB, 0.63f, 0.032f, muscleMat, chromeMat);
        vehicle.spineMuscleRight = CreateStandMuscle(bodyPivot, "SpineMuscleR", spRA, spRB, 0.63f, 0.032f, muscleMat, chromeMat);

        // 4. Центральная силовая установка: мотор + редуктор + продольный вал + гидронасос + ремни + гироскоп
        BuildPowertrain(frontChassis, rearSpine, vehicle, frameMat, darkSteelMat, chromeMat, brassMat, cylMat, beltMat);

        // 5. Шея, голова с оптикой, привод поворота и LiDAR
        BuildSensorHead(frontChassis, vehicle, frameMat, darkSteelMat, chromeMat, brassMat, cylMat, opticMat);

        // 6. Четыре многозвенные лапы (FL, FR крепятся к передней раме; RL, RR — к подвижной задней секции!)
        vehicle.legs = new QuadrupedLegRig[4];
        vehicle.legs[0] = QuadrupedLegRig.BuildLeg(frontChassis, 0, new Vector3(-model.halfWidth, 0f, model.halfLength),
            model.femurLength, model.tibiaLength, frameMat, darkSteelMat, chromeMat, brassMat, cylMat, beltMat, muscleMat, rubberMat);
        vehicle.legs[1] = QuadrupedLegRig.BuildLeg(frontChassis, 1, new Vector3(model.halfWidth, 0f, model.halfLength),
            model.femurLength, model.tibiaLength, frameMat, darkSteelMat, chromeMat, brassMat, cylMat, beltMat, muscleMat, rubberMat);
        vehicle.legs[2] = QuadrupedLegRig.BuildLeg(rearSpine, 2, new Vector3(-model.halfWidth, 0f, -0.48f),
            model.femurLength, model.tibiaLength, frameMat, darkSteelMat, chromeMat, brassMat, cylMat, beltMat, muscleMat, rubberMat);
        vehicle.legs[3] = QuadrupedLegRig.BuildLeg(rearSpine, 3, new Vector3(model.halfWidth, 0f, -0.48f),
            model.femurLength, model.tibiaLength, frameMat, darkSteelMat, chromeMat, brassMat, cylMat, beltMat, muscleMat, rubberMat);

        // 7. Прозрачный внешний кожух (сквозь него видно всё нутро)
        List<Renderer> shellRenderers = new List<Renderer>();
        BuildOuterShell(frontChassis, rearSpine, shellRenderers, shellMat);
        ShellOpacityController shellCtrl = robotGo.AddComponent<ShellOpacityController>();
        shellCtrl.SetRenderers(shellRenderers.ToArray());
        vehicle.shell = shellCtrl;

        SetLayerRecursive(robotGo, SitePhysicsLayers.Machine);

        // Подключаем к общему диспетчеру, чтобы посадка/выход по E работали так же, как у техники
        if (manager != null)
        {
            VehicleEntryTrigger trigger = robotGo.AddComponent<VehicleEntryTrigger>();
            trigger.vehicle = vehicle;
            trigger.manager = manager;

            List<ConstructionVehicle> list = new List<ConstructionVehicle>(manager.vehicles ?? new ConstructionVehicle[0]);
            if (!list.Contains(vehicle)) list.Add(vehicle);
            manager.vehicles = list.ToArray();
        }
        return vehicle;
    }

    private static void BuildPowertrain(Transform front, Transform rear, QuadrupedVehicle v,
        Material frameMat, Material darkMat, Material chromeMat, Material brassMat, Material cylMat, Material beltMat)
    {
        // Мотор и турбина охлаждения
        Transform motor = Empty("MotorRotor", front, new Vector3(0f, 0.14f, 0.50f));
        Cyl(motor, "Core", Vector3.zero, 0.14f, 0.22f, cylMat, true);
        Box(motor, "CoilA", Vector3.zero, new Vector3(0.16f, 0.03f, 0.24f), brassMat, false);
        Box(motor, "CoilB", Vector3.zero, new Vector3(0.03f, 0.16f, 0.24f), brassMat, false);
        v.motorRotor = motor;

        Transform turbine = Empty("CoolingTurbine", front, new Vector3(0f, 0.14f, 0.65f));
        for (int b = 0; b < 6; b++)
        {
            GameObject blade = Box(turbine, "FanBlade", Vector3.zero, new Vector3(0.16f, 0.025f, 0.014f), chromeMat, false);
            blade.transform.localRotation = Quaternion.Euler(0f, 0f, b * 30f);
        }
        v.coolingTurbine = turbine;

        // 2-ступенчатый зубчатый редуктор (межосевое расстояние 0.130 м: 0.042+0.088 и 0.046+0.084)
        AddGearZ(motor, 10, 0.042f, 0.034f, 0.012f, brassMat, new Vector3(0f, 0f, -0.14f));
        Transform st1 = Empty("Stage1Gear", front, new Vector3(0.128f, 0.16f, 0.36f));
        AddGearZ(st1, 24, 0.088f, 0.032f, 0.012f, chromeMat, Vector3.zero);
        AddGearZ(st1, 12, 0.046f, 0.032f, 0.011f, brassMat, new Vector3(0f, 0f, -0.04f));
        v.stage1Gear = st1;

        Transform spine = Empty("MainSpineShaft", front, new Vector3(0f, 0.14f, 0.02f));
        Cyl(spine, "DriveShaft", Vector3.zero, 0.036f, 1.35f, chromeMat, true);
        AddGearZ(spine, 22, 0.084f, 0.030f, 0.012f, brassMat, new Vector3(0f, 0f, 0.30f));
        v.spineShaft = spine;

        // Передний и задний зубчатые ремни привода дифференциалов
        GameObject fBeltGo = new GameObject("FrontTimingBelt");
        fBeltGo.transform.SetParent(front, false);
        fBeltGo.transform.localPosition = new Vector3(0f, 0.14f, 0.78f);
        fBeltGo.AddComponent<MeshRenderer>().sharedMaterial = beltMat;
        ToothedBeltVisual fBelt = fBeltGo.AddComponent<ToothedBeltVisual>();
        fBelt.Configure(new Vector2(-0.18f, 0f), 0.055f, new Vector2(0.18f, 0f), 0.055f, 24, 0.032f, 0.014f);
        v.frontBelt = fBelt;

        GameObject rBeltGo = new GameObject("RearTimingBelt");
        rBeltGo.transform.SetParent(rear, false);
        rBeltGo.transform.localPosition = new Vector3(0f, 0.14f, -0.48f);
        rBeltGo.AddComponent<MeshRenderer>().sharedMaterial = beltMat;
        ToothedBeltVisual rBelt = rBeltGo.AddComponent<ToothedBeltVisual>();
        rBelt.Configure(new Vector2(-0.18f, 0f), 0.055f, new Vector2(0.18f, 0f), 0.055f, 24, 0.032f, 0.014f);
        v.rearBelt = rBelt;

        v.differentialGears = new Transform[4];
        Vector3[] diffPos =
        {
            new Vector3(-0.18f, 0.14f, 0.78f), new Vector3(0.18f, 0.14f, 0.78f),
            new Vector3(-0.18f, 0.14f, -0.48f), new Vector3(0.18f, 0.14f, -0.48f)
        };
        for (int i = 0; i < 4; i++)
        {
            Transform dp = Empty("DiffGear_" + i, i < 2 ? front : rear, diffPos[i]);
            AddGearZ(dp, 14, 0.052f, 0.032f, 0.010f, brassMat, Vector3.zero);
            v.differentialGears[i] = dp;
        }

        // Двухцилиндровый кривошипно-шатунный гидронасос с подвижными поршнями и клапанами
        Transform crank = Empty("PumpCrankshaft", front, new Vector3(0f, 0.14f, 0.14f));
        Cyl(crank, "CrankPinL", new Vector3(-0.04f, 0.038f, -0.05f), 0.024f, 0.04f, brassMat, true);
        Cyl(crank, "CrankPinR", new Vector3(0.04f, -0.038f, 0.05f), 0.024f, 0.04f, brassMat, true);
        Box(crank, "WebL", new Vector3(-0.04f, 0.019f, -0.05f), new Vector3(0.035f, 0.055f, 0.018f), darkMat, false);
        Box(crank, "WebR", new Vector3(0.04f, -0.019f, 0.05f), new Vector3(0.035f, 0.055f, 0.018f), darkMat, false);
        v.pumpCrank = crank;

        // Оконные гильзы цилиндров (4 стойки по углам гильзы вместо сплошной трубы, чтобы было видно поршни!)
        for (int c = 0; c < 2; c++)
        {
            float cz = c == 0 ? 0.09f : 0.19f;
            float cx = c == 0 ? -0.04f : 0.04f;
            for (int corner = 0; corner < 4; corner++)
            {
                float sx = ((corner & 1) == 0 ? -1f : 1f) * 0.048f;
                float sz = ((corner & 2) == 0 ? -1f : 1f) * 0.048f;
                Cyl(front, "PumpSleevePost", new Vector3(cx + sx, 0.27f, cz + sz), 0.010f, 0.15f, darkMat, false);
            }
            Box(front, "PumpHead", new Vector3(cx, 0.355f, cz), new Vector3(0.11f, 0.02f, 0.11f), frameMat, false);
        }

        Transform pL = Empty("PistonL", front, new Vector3(-0.04f, 0.26f, 0.09f));
        Cyl(pL, "Head", Vector3.zero, 0.072f, 0.05f, chromeMat, false);
        Transform rL = Empty("ConRodL", pL, new Vector3(0f, -0.02f, 0f));
        Box(rL, "Rod", new Vector3(0f, -0.055f, 0f), new Vector3(0.018f, 0.11f, 0.018f), brassMat, false);
        v.pistonLeft = pL; v.conRodLeft = rL;

        Transform pR = Empty("PistonR", front, new Vector3(0.04f, 0.26f, 0.19f));
        Cyl(pR, "Head", Vector3.zero, 0.072f, 0.05f, chromeMat, false);
        Transform rR = Empty("ConRodR", pR, new Vector3(0f, -0.02f, 0f));
        Box(rR, "Rod", new Vector3(0f, -0.055f, 0f), new Vector3(0.018f, 0.11f, 0.018f), brassMat, false);
        v.pistonRight = pR; v.conRodRight = rR;

        Transform vL = Empty("ValveL", front, new Vector3(-0.04f, 0.39f, 0.09f));
        Cyl(vL, "Stem", Vector3.zero, 0.014f, 0.07f, chromeMat, false);
        Cyl(vL, "Cap", new Vector3(0f, 0.032f, 0f), 0.032f, 0.012f, brassMat, false);
        v.valveLeft = vL;
        v.valveSpringLeft = AddSpring(front, "ValveSpringL", new Vector3(-0.04f, 0.41f, 0.09f), 0.018f, 0.004f, 0.055f, 4.5f, brassMat);

        Transform vR = Empty("ValveR", front, new Vector3(0.04f, 0.39f, 0.19f));
        Cyl(vR, "Stem", Vector3.zero, 0.014f, 0.07f, chromeMat, false);
        Cyl(vR, "Cap", new Vector3(0f, 0.032f, 0f), 0.032f, 0.012f, brassMat, false);
        v.valveRight = vR;
        v.valveSpringRight = AddSpring(front, "ValveSpringR", new Vector3(0.04f, 0.41f, 0.19f), 0.018f, 0.004f, 0.055f, 4.5f, brassMat);

        // Двухосевой гироскоп стабилизации
        Transform outerG = Empty("GyroOuterGimbal", front, new Vector3(0f, 0.20f, -0.10f));
        AddRing(outerG, 0.135f, 0.012f, darkMat, false);
        v.gyroOuterGimbal = outerG;

        Transform innerG = Empty("GyroInnerGimbal", outerG, Vector3.zero);
        AddRing(innerG, 0.112f, 0.010f, chromeMat, false);
        v.gyroInnerGimbal = innerG;

        Transform fly = Empty("GyroFlywheel", innerG, Vector3.zero);
        Cyl(fly, "Disc", Vector3.zero, 0.16f, 0.028f, brassMat, false);
        Box(fly, "CrossBar", Vector3.zero, new Vector3(0.17f, 0.034f, 0.025f), darkMat, false);
        v.gyroFlywheel = fly;
    }

    private static void BuildSensorHead(Transform front, QuadrupedVehicle v,
        Material frameMat, Material darkMat, Material chromeMat, Material brassMat, Material cylMat, Material opticMat)
    {
        Transform neckBase = Empty("NeckBase", front, new Vector3(0f, 0.10f, 0.88f));
        GameObject neckArm = Box(neckBase, "NeckArm", new Vector3(0f, 0.05f, 0.04f), new Vector3(0.09f, 0.16f, 0.07f), darkMat, false);
        neckArm.transform.localRotation = Quaternion.Euler(28f, 0f, 0f);
        Transform headYaw = Empty("HeadYawPivot", neckBase, new Vector3(0f, 0.12f, 0.08f));
        AddGearY(headYaw, 16, 0.075f, 0.024f, 0.010f, brassMat, Vector3.zero);
        v.headYawPivot = headYaw;

        Transform headPitch = Empty("HeadPitchPivot", headYaw, new Vector3(0f, 0.10f, 0.06f));
        v.headPitchPivot = headPitch;

        Box(headPitch, "HeadCore", new Vector3(0f, 0.04f, 0.08f), new Vector3(0.24f, 0.14f, 0.24f), frameMat, false);
        Cyl(headPitch, "OpticL", new Vector3(-0.075f, 0.045f, 0.21f), 0.058f, 0.05f, opticMat, true);
        Cyl(headPitch, "OpticR", new Vector3(0.075f, 0.045f, 0.21f), 0.058f, 0.05f, opticMat, true);
        Cyl(headPitch, "BezelL", new Vector3(-0.075f, 0.045f, 0.19f), 0.072f, 0.04f, darkMat, true);
        Cyl(headPitch, "BezelR", new Vector3(0.075f, 0.045f, 0.19f), 0.072f, 0.04f, darkMat, true);

        Transform lidar = Empty("LidarRotor", headPitch, new Vector3(0f, 0.14f, 0.05f));
        Cyl(lidar, "Turret", Vector3.zero, 0.09f, 0.06f, darkMat, false);
        Box(lidar, "Visor", new Vector3(0f, 0f, 0.04f), new Vector3(0.06f, 0.03f, 0.02f), opticMat, false);
        v.lidarRotor = lidar;

        Transform nA = Empty("NeckCylA", front, new Vector3(0f, 0.03f, 0.72f));
        Transform nB = Empty("NeckCylB", headPitch, new Vector3(0f, -0.02f, 0.08f));
        GameObject actGo = new GameObject("NeckHydraulic");
        actGo.transform.SetParent(front, false);
        TelescopicActuatorVisual act = actGo.AddComponent<TelescopicActuatorVisual>();
        act.anchorA = nA; act.anchorB = nB; act.minLength = 0.20f; act.maxLength = 0.36f;
        Transform bar = Empty("Barrel", actGo.transform, Vector3.zero);
        Cyl(bar, "Sleeve", new Vector3(0f, 0.08f, 0f), 0.024f, 0.16f, cylMat, false);
        Transform rod = Empty("Rod", actGo.transform, Vector3.zero);
        Cyl(rod, "Piston", new Vector3(0f, 0.07f, 0f), 0.014f, 0.14f, chromeMat, false);
        act.barrelTransform = bar; act.rodTransform = rod;
        v.neckActuator = act;
    }

    private static void BuildOuterShell(Transform front, Transform rear, List<Renderer> list, Material shellMat)
    {
        AddShellPanel(front, "ShellTopFront", new Vector3(0f, 0.39f, 0.24f), new Vector3(0.68f, 0.03f, 1.12f), shellMat, list);
        AddShellPanel(front, "ShellSideL", new Vector3(-0.34f, 0.18f, 0.26f), new Vector3(0.025f, 0.40f, 1.10f), shellMat, list);
        AddShellPanel(front, "ShellSideR", new Vector3(0.34f, 0.18f, 0.26f), new Vector3(0.025f, 0.40f, 1.10f), shellMat, list);
        AddShellPanel(front, "ShellNose", new Vector3(0f, 0.18f, 0.85f), new Vector3(0.66f, 0.36f, 0.03f), shellMat, list);

        AddShellPanel(rear, "ShellTopRear", new Vector3(0f, 0.36f, -0.26f), new Vector3(0.62f, 0.03f, 0.62f), shellMat, list);
        AddShellPanel(rear, "ShellRearL", new Vector3(-0.31f, 0.17f, -0.26f), new Vector3(0.025f, 0.36f, 0.60f), shellMat, list);
        AddShellPanel(rear, "ShellRearR", new Vector3(0.31f, 0.17f, -0.26f), new Vector3(0.025f, 0.36f, 0.60f), shellMat, list);
        AddShellPanel(rear, "ShellTail", new Vector3(0f, 0.17f, -0.57f), new Vector3(0.60f, 0.34f, 0.03f), shellMat, list);
    }

    private static void AddShellPanel(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, List<Renderer> list)
    {
        GameObject g = Box(parent, name, pos, scale, mat, false);
        list.Add(g.GetComponent<Renderer>());
    }

    // ---------- Утилиты ----------

    private static BiomechanicalMuscleVisual CreateStandMuscle(Transform parent, string name, Transform origin, Transform insert,
        float restLen, float rad, Material muscleMat, Material chromeMat)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        BiomechanicalMuscleVisual m = root.AddComponent<BiomechanicalMuscleVisual>();
        m.originAnchor = origin; m.insertionAnchor = insert;
        m.restLength = restLen; m.baseRadius = rad; m.tendonLength = 0.05f;

        Transform tA = Empty("TStart", root.transform, Vector3.zero);
        Cyl(tA, "R", new Vector3(0f, 0.025f, 0f), 0.015f, 0.05f, chromeMat, false);
        Transform tB = Empty("TEnd", root.transform, Vector3.zero);
        Cyl(tB, "R", new Vector3(0f, 0.025f, 0f), 0.015f, 0.05f, chromeMat, false);
        m.tendonStart = tA; m.tendonEnd = tB;

        GameObject belly = new GameObject("Belly");
        belly.transform.SetParent(root.transform, false);
        Mesh mesh = RobotMeshGenerator.CreateMuscleBellyMesh(12, 10);
        m.AssignGeneratedMesh(mesh);
        belly.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = belly.AddComponent<MeshRenderer>();
        mr.sharedMaterial = muscleMat;
        m.bellyTransform = belly.transform;
        m.bellyRenderer = mr;
        return m;
    }

    private static Transform Empty(string name, Transform parent, Vector3 localPos)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        return g.transform;
    }

    private static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool collider)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        return g;
    }

    private static void Cyl(Transform parent, string name, Vector3 pos, float diam, float len, Material mat, bool axisZ)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = new Vector3(diam, len * 0.5f, diam);
        if (axisZ) g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        g.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void AddGearZ(Transform parent, int teeth, float r, float w, float d, Material mat, Vector3 localPos)
    {
        GameObject g = new GameObject("GearZ");
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        g.AddComponent<MeshFilter>().sharedMesh = RobotMeshGenerator.CreateGearMesh(teeth, r, w, d);
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    private static void AddGearY(Transform parent, int teeth, float r, float w, float d, Material mat, Vector3 localPos)
    {
        GameObject g = new GameObject("GearY");
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.AddComponent<MeshFilter>().sharedMesh = RobotMeshGenerator.CreateGearMesh(teeth, r, w, d);
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    private static Transform AddSpring(Transform parent, string name, Vector3 pos, float r, float wire, float len, float turns, Material mat)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.AddComponent<MeshFilter>().sharedMesh = RobotMeshGenerator.CreateHelixSpringMesh(r, wire, len, turns, 10, 4);
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return g.transform;
    }

    private static void AddRing(Transform parent, float r, float tube, Material mat, bool vertical)
    {
        GameObject g = new GameObject("Ring");
        g.transform.SetParent(parent, false);
        if (vertical) g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        g.AddComponent<MeshFilter>().sharedMesh = RobotMeshGenerator.CreateRingMesh(r, tube, 24, 6);
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    private static void AddTorsoCollider(Transform parent, Vector3 center, Vector3 size)
    {
        GameObject g = new GameObject("TorsoHitbox");
        g.transform.SetParent(parent, false);
        BoxCollider bc = g.AddComponent<BoxCollider>();
        bc.center = center;
        bc.size = size;
    }

    private static Material Mat(string name, Color color, float gloss, float metal)
    {
        Shader s = Shader.Find("Standard");
        Material m = new Material(s) { name = name, color = color };
        m.SetFloat("_Glossiness", gloss);
        m.SetFloat("_Metallic", metal);
        return m;
    }

    private static void SetLayerRecursive(GameObject root, string layerName)
    {
        int layer = SitePhysicsLayers.Get(layerName);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }
}
