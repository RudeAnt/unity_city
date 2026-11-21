using UnityEngine;
using UnityEngine.SceneManagement;
using static BuildKit;

// Editor-инструмент, ПЗ 4–7: собирает сцену 02_City — процедурный город из примитивов
// (дороги, тротуары, здания, деревья, фонари, площадь), светофоры, пути машин и пешеходов,
// вокзал с поездом, аэродром с самолётом, игрока и портал в комнату.
// План города: две дороги север–юг (x = ±40) и две запад–восток (z = ±40), между ними 9 кварталов.
// Юго-западный квартал отдан под стройплощадку ПЗ 12–16 (ConstructionSiteBuilder).
public static class CitySceneBuilder
{
    public const string SceneName = "02_City";

    private const float RoadCenter = 40f;      // координата осевой линии дорог
    private const float RoadHalfWidth = 6f;
    private const float LaneOffset = 3f;       // смещение полосы от осевой (правостороннее движение)
    private const float CityHalf = 100f;
    private const float PathEnd = 104f;        // машины появляются и исчезают внутри «тоннелей» на краю
    private const float PadHeight = 0.15f;     // высота тротуарной плиты квартала
    private const float RoadY = 0.03f;
    private const float StopDistance = 12.5f;  // от центра перекрёстка до точки остановки машины
    private const float CrosswalkOffset = 8f;  // от центра перекрёстка до середины «зебры»

    private static readonly float[] BlockMin = { -100f, -34f, 46f };
    private static readonly float[] BlockMax = { -46f, 34f, 100f };

    private static System.Random random;
    private static TrafficLight[,] signalNS;   // [ix, iz] — сигнал для движения север–юг
    private static TrafficLight[,] signalEW;   // [ix, iz] — сигнал для движения запад–восток

    private static Material asphalt, padMaterial, plazaMaterial, lineMaterial, grass, trunk, lampGlow, metal, glassBand;
    private static Material[] leaves;
    private static Material[] buildingMaterials;

    public static void Build()
    {
        Scene scene = NewScene();
        random = new System.Random(2025);
        signalNS = new TrafficLight[2, 2];
        signalEW = new TrafficLight[2, 2];
        CreateMaterials();

        OutdoorLighting();
        Sun(new Vector3(48f, -35f, 0f), 1.1f, new Color(1f, 0.96f, 0.9f));

        // --- Неподвижная часть города (ПЗ 4–5) ---
        GameObject staticRoot = new GameObject("City_Static");
        Transform s = staticRoot.transform;
        BuildGround(s);
        BuildRoads(s);
        BuildBlocks(s);
        BuildPlaza(s);
        BuildStation(s);
        BuildRunway(s);
        BuildSiteSidewalks(s);
        MakeStatic(staticRoot);

        // --- Стройплощадка с техникой (ПЗ 12–16) ---
        ConstructionSiteBuilder.Build(null);
        CurbChamferBuilder.Build();   // невидимые фаски у бордюров (после плит, тротуаров и площадки)

        // --- Динамические объекты (ПЗ 6–7) ---
        GameObject dynamicRoot = new GameObject("City_Dynamic");
        Transform d = dynamicRoot.transform;
        BuildTrafficLights(d);
        BuildCarTraffic(d);
        BuildPedestrians(d);
        BuildTrain(d);
        BuildAirplane(d);

        // --- Игрок и портал (ПЗ 8–9) ---
        Portal("Portal_ToRoom", new Vector3(0f, PadHeight, 22f), 0f, RoomSceneBuilder.SceneName, "FromCity", C(130, 100, 255));
        SpawnPoint("FromRoom", new Vector3(0f, PadHeight + 0.05f, 16f), 180f);
        SpawnPoint("Default", new Vector3(0f, PadHeight + 0.05f, -22f), 0f);
        Spawn(PrefabFactory.Player, new Vector3(0f, PadHeight + 0.05f, -22f), 0f);

        Hint("ПЗ 4–7: город",
            "Мышь — обзор,  WASD — ходьба,  Shift — бег,  Space — прыжок\n" +
            "Esc — освободить курсор, щелчок — снова захватить\n" +
            "Портал в комнату — фиолетовая арка на площади\n" +
            "Вокзал с поездом — на юге, аэродром — на севере\n" +
            "Стройплощадка — юго-западный квартал, ворота с дороги у перекрёстка (−40; −40)\n" +
            "Подойдите к машине: E — сесть, в машине E — выйти\n" +
            "C — включить/выключить отправку телеметрии в облако");

        SaveScene(scene, SceneName);
    }

    private static float Rand(float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }

    private static void CreateMaterials()
    {
        asphalt = Mat("Asphalt", C(55, 57, 62));
        padMaterial = Mat("Sidewalk", C(165, 165, 160));
        plazaMaterial = Mat("PlazaTiles", C(190, 175, 150));
        lineMaterial = Mat("RoadLine", C(235, 235, 230));
        grass = Mat("Grass", C(95, 140, 75));
        trunk = Mat("TreeTrunk", C(95, 70, 50));
        metal = Mat("Metal", C(90, 95, 100));
        glassBand = Mat("WindowBand", C(60, 85, 110));
        lampGlow = Glow("StreetLampGlow", C(255, 240, 200), new Color(1f, 0.9f, 0.6f));
        leaves = new Material[]
        {
            Mat("Leaves_A", C(60, 130, 60)),
            Mat("Leaves_B", C(85, 150, 70))
        };
        buildingMaterials = new Material[]
        {
            Mat("Building_A", C(200, 190, 175)),
            Mat("Building_B", C(170, 120, 100)),
            Mat("Building_C", C(150, 160, 175)),
            Mat("Building_D", C(215, 200, 150)),
            Mat("Building_E", C(130, 140, 130)),
            Mat("Building_F", C(185, 185, 195))
        };
    }

    // ---------- Земля и дороги ----------

    private static void BuildGround(Transform parent)
    {
        // Толстая плита: верхняя грань на высоте y = 0, с проёмом под Terrain стройплощадки.
        float x0 = -360f, x1 = 360f, z0 = -220f, z1 = 200f;
        Rect hole = ConstructionSiteBuilder.TerrainRect;
        GroundPiece(parent, "Ground_W", x0, hole.xMin, z0, z1);
        GroundPiece(parent, "Ground_E", hole.xMax, x1, z0, z1);
        GroundPiece(parent, "Ground_S", hole.xMin, hole.xMax, z0, hole.yMin);
        GroundPiece(parent, "Ground_N", hole.xMin, hole.xMax, hole.yMax, z1);
    }

    private static void GroundPiece(Transform parent, string name, float xa, float xb, float za, float zb)
    {
        Box(name, parent, new Vector3((xa + xb) * 0.5f, -1f, (za + zb) * 0.5f), new Vector3(xb - xa, 2f, zb - za), grass);
    }

    private static void BuildRoads(Transform parent)
    {
        Transform roads = Empty("Roads", parent, Vector3.zero).transform;
        float length = CityHalf * 2f;
        float width = RoadHalfWidth * 2f;

        for (int i = 0; i < 2; i++)
        {
            float c = i == 0 ? -RoadCenter : RoadCenter;

            // Дорога север–юг — цельная полоса.
            Box("Road_NS_" + i, roads, new Vector3(c, RoadY - 0.02f, 0f), new Vector3(width, 0.04f, length), asphalt, false);

            // Дорога запад–восток — три куска между дорогами север–юг, чтобы не было наложений.
            for (int k = 0; k < 3; k++)
            {
                float x0 = BlockMin[k];
                float x1 = BlockMax[k];
                Box("Road_EW_" + i + "_" + k, roads, new Vector3((x0 + x1) * 0.5f, RoadY - 0.02f, c),
                    new Vector3(x1 - x0, 0.04f, width), asphalt, false);
            }

            // Прерывистая осевая линия (кроме зон перекрёстков).
            for (float p = -CityHalf + 3f; p < CityHalf; p += 8f)
            {
                if (Mathf.Abs(Mathf.Abs(p) - RoadCenter) < 12f) continue;
                Box("Dash", roads, new Vector3(c, RoadY + 0.005f, p), new Vector3(0.18f, 0.02f, 3f), lineMaterial, false);
                Box("Dash", roads, new Vector3(p, RoadY + 0.005f, c), new Vector3(3f, 0.02f, 0.18f), lineMaterial, false);
            }

            // «Тоннели» на краях города: в них появляются и исчезают машины.
            Material tunnel = Mat("Tunnel", C(40, 40, 45));
            Box("Tunnel", roads, new Vector3(c, 2.5f, CityHalf + 4.5f), new Vector3(width + 2f, 5f, 9f), tunnel, false);
            Box("Tunnel", roads, new Vector3(c, 2.5f, -CityHalf - 4.5f), new Vector3(width + 2f, 5f, 9f), tunnel, false);
            Box("Tunnel", roads, new Vector3(CityHalf + 4.5f, 2.5f, c), new Vector3(9f, 5f, width + 2f), tunnel, false);
            Box("Tunnel", roads, new Vector3(-CityHalf - 4.5f, 2.5f, c), new Vector3(9f, 5f, width + 2f), tunnel, false);
        }

        // Пешеходные переходы («зебры») на всех четырёх подходах к каждому перекрёстку.
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                float cx = ix == 0 ? -RoadCenter : RoadCenter;
                float cz = iz == 0 ? -RoadCenter : RoadCenter;
                for (int k = 0; k < 5; k++)
                {
                    float offset = -4.8f + k * 2.4f;
                    Box("Zebra", roads, new Vector3(cx + offset, RoadY + 0.005f, cz - CrosswalkOffset), new Vector3(0.7f, 0.02f, 3f), lineMaterial, false);
                    Box("Zebra", roads, new Vector3(cx + offset, RoadY + 0.005f, cz + CrosswalkOffset), new Vector3(0.7f, 0.02f, 3f), lineMaterial, false);
                    Box("Zebra", roads, new Vector3(cx - CrosswalkOffset, RoadY + 0.005f, cz + offset), new Vector3(3f, 0.02f, 0.7f), lineMaterial, false);
                    Box("Zebra", roads, new Vector3(cx + CrosswalkOffset, RoadY + 0.005f, cz + offset), new Vector3(3f, 0.02f, 0.7f), lineMaterial, false);
                }
            }
        }
    }

    // ---------- Кварталы ----------

    private static void BuildBlocks(Transform parent)
    {
        for (int ix = 0; ix < 3; ix++)
        {
            for (int iz = 0; iz < 3; iz++)
            {
                if (ix == 1 && iz == 1) continue; // центральный квартал — площадь
                if (ix == 0 && iz == 0) continue; // юго-западный квартал — стройплощадка

                float x0 = BlockMin[ix], x1 = BlockMax[ix];
                float z0 = BlockMin[iz], z1 = BlockMax[iz];
                Transform block = Empty("Block_" + ix + "_" + iz, parent, Vector3.zero).transform;

                // Плита квартала: её края служат тротуаром.
                Box("Pad", block, new Vector3((x0 + x1) * 0.5f, PadHeight * 0.5f, (z0 + z1) * 0.5f),
                    new Vector3(x1 - x0, PadHeight, z1 - z0), padMaterial);

                const float inset = 6f;
                float ux0 = x0 + inset, ux1 = x1 - inset;
                float uz0 = z0 + inset, uz1 = z1 - inset;
                int nx = (ux1 - ux0) > 50f ? 3 : 2;
                int nz = (uz1 - uz0) > 50f ? 3 : 2;
                float lotW = (ux1 - ux0) / nx;
                float lotD = (uz1 - uz0) / nz;

                for (int i = 0; i < nx; i++)
                {
                    for (int j = 0; j < nz; j++)
                    {
                        float cx = ux0 + lotW * (i + 0.5f);
                        float cz = uz0 + lotD * (j + 0.5f);
                        if (random.NextDouble() < 0.12)
                        {
                            // Сквер вместо здания.
                            MakeTree(block, new Vector3(cx - 3f, PadHeight, cz - 2f));
                            MakeTree(block, new Vector3(cx + 3f, PadHeight, cz + 1f));
                            MakeTree(block, new Vector3(cx, PadHeight, cz + 4f));
                            continue;
                        }
                        float w = lotW - Rand(3f, 6f);
                        float dpt = lotD - Rand(3f, 6f);
                        float h = Rand(9f, 38f);
                        Building(block, new Vector3(cx, PadHeight, cz), w, dpt, h);
                    }
                }

                PlaceStreetFurniture(block, x0, x1, z0, z1);
            }
        }
    }

    // Тротуары вдоль забора стройплощадки (на месте краёв квартала) с разрывом под въезд.
    private static void BuildSiteSidewalks(Transform parent)
    {
        Transform walks = Empty("SiteSidewalks", parent, Vector3.zero).transform;
        float fenceZ = ConstructionSiteBuilder.MaxZ;        // −48
        float fenceX = ConstructionSiteBuilder.MaxX;        // −48
        float roadEdge = -RoadCenter - RoadHalfWidth;       // −46
        float gateCenter = ConstructionSiteBuilder.Origin.x + ConstructionSiteBuilder.GateLocalX;
        float gateMin = gateCenter - ConstructionSiteBuilder.GateWidth * 0.5f;
        float gateMax = gateCenter + ConstructionSiteBuilder.GateWidth * 0.5f;
        float depth = roadEdge - fenceZ;
        float zMid = (roadEdge + fenceZ) * 0.5f;

        // Северная сторона: от края квартала (x = −100) до ворот и от ворот до угла.
        Box("Sidewalk_N_W", walks, new Vector3((BlockMin[0] + gateMin) * 0.5f, PadHeight * 0.5f, zMid),
            new Vector3(gateMin - BlockMin[0], PadHeight, depth), padMaterial);
        Box("Sidewalk_N_E", walks, new Vector3((gateMax + roadEdge) * 0.5f, PadHeight * 0.5f, zMid),
            new Vector3(roadEdge - gateMax, PadHeight, depth), padMaterial);
        // Восточная сторона вдоль дороги x = −40.
        Box("Sidewalk_E", walks, new Vector3((fenceX + roadEdge) * 0.5f, PadHeight * 0.5f, (BlockMin[0] + fenceZ) * 0.5f),
            new Vector3(roadEdge - fenceX, PadHeight, fenceZ - BlockMin[0]), padMaterial);
    }

    // Здание: коробка с BoxCollider, надстройка на крыше и «ленты» окон (без коллайдеров).
    private static void Building(Transform parent, Vector3 basePosition, float width, float depth, float height)
    {
        // Модель Kenney City Kit (Suburban): подбираем по размеру участка; коллайдер — BoxCollider по габаритам.
        string path = "kenney_city-kit-suburban_20/Models/FBX format/building-type-"
            + (char)('a' + random.Next(21)) + ".fbx";
        Vector3 size = ModelSize(path);
        if (size.x > 0.01f)
        {
            float scale = Mathf.Clamp(Mathf.Min(width / size.x, depth / size.z), 0.5f, 16f);
            Bounds b;
            GameObject model = Model(path, "Building", parent, basePosition, scale, out b);
            if (model != null)
            {
                BoxCollider col = model.AddComponent<BoxCollider>();
                col.center = b.center;
                col.size = b.size;
                return;
            }
        }
        BuildingPrimitive(parent, basePosition, width, depth, height);
    }

    private static void BuildingPrimitive(Transform parent, Vector3 basePosition, float width, float depth, float height)
    {
        Material wall = buildingMaterials[random.Next(buildingMaterials.Length)];
        Transform root = Empty("Building", parent, basePosition).transform;

        Box("Body", root, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, depth), wall);
        Box("Roof", root, new Vector3(0f, height + 0.75f, 0f), new Vector3(width * 0.5f, 1.5f, depth * 0.5f), metal, false);

        int bands = 0;
        for (float y = 3f; y < height - 1.5f && bands < 7; y += 4.5f)
        {
            Box("Windows", root, new Vector3(0f, y, 0f), new Vector3(width + 0.08f, 1.5f, depth + 0.08f), glassBand, false);
            bands++;
        }
    }

    // Деревья и фонари вдоль тех сторон квартала, которые выходят на дорогу.
    private static void PlaceStreetFurniture(Transform parent, float x0, float x1, float z0, float z1)
    {
        const float treeInset = 3.4f;
        const float lampInset = 0.8f;
        int index = 0;

        for (float x = x0 + 8f; x < x1 - 7f; x += 13f)
        {
            if (z0 > -CityHalf + 1f) { MakeTree(parent, new Vector3(x, PadHeight, z0 + treeInset)); if (index % 2 == 0) MakeLamp(parent, new Vector3(x + 6.5f, PadHeight, z0 + lampInset)); }
            if (z1 < CityHalf - 1f) { MakeTree(parent, new Vector3(x, PadHeight, z1 - treeInset)); if (index % 2 == 0) MakeLamp(parent, new Vector3(x + 6.5f, PadHeight, z1 - lampInset)); }
            index++;
        }
        index = 0;
        for (float z = z0 + 8f; z < z1 - 7f; z += 13f)
        {
            if (x0 > -CityHalf + 1f) { MakeTree(parent, new Vector3(x0 + treeInset, PadHeight, z)); if (index % 2 == 0) MakeLamp(parent, new Vector3(x0 + lampInset, PadHeight, z + 6.5f)); }
            if (x1 < CityHalf - 1f) { MakeTree(parent, new Vector3(x1 - treeInset, PadHeight, z)); if (index % 2 == 0) MakeLamp(parent, new Vector3(x1 - lampInset, PadHeight, z + 6.5f)); }
            index++;
        }
    }

    private static readonly string[] TreeModels =
        { "tree_oak", "tree_default", "tree_detailed", "tree_fat", "tree_pineDefaultA", "tree_pineRoundA" };

    private static void MakeTree(Transform parent, Vector3 position)
    {
        string path = "kenney_nature-kit/Models/FBX format/" + TreeModels[random.Next(TreeModels.Length)] + ".fbx";
        Vector3 size = ModelSize(path);
        if (size.y > 0.01f)
        {
            Bounds b;
            GameObject model = Model(path, "Tree", parent, position, Rand(5.5f, 8f) / size.y, out b);
            if (model != null)
            {
                CapsuleCollider col = model.AddComponent<CapsuleCollider>(); // только ствол
                col.center = new Vector3(0f, 1.2f, 0f);
                col.radius = 0.4f;
                col.height = 2.4f;
                AddCullLod(model, 0.02f);
                return;
            }
        }
        GameObject root = Empty("Tree", parent, position);
        Cyl("Trunk", root.transform, new Vector3(0f, 1.2f, 0f), 0.4f, 2.4f, trunk, ColCapsule);
        float crown = Rand(2.6f, 3.6f);
        Sph("Crown", root.transform, new Vector3(0f, 2.2f + crown * 0.4f, 0f), crown, leaves[random.Next(leaves.Length)], false);
        AddCullLod(root, 0.02f); // дальние деревья не рисуются
    }

    private static void MakeLamp(Transform parent, Vector3 position)
    {
        GameObject root = Empty("Lamp", parent, position);
        Cyl("Pole", root.transform, new Vector3(0f, 2.5f, 0f), 0.14f, 5f, metal, ColCapsule);
        Sph("Head", root.transform, new Vector3(0f, 5.1f, 0f), 0.45f, lampGlow, false);
        AddCullLod(root, 0.015f);
    }

    // ---------- Площадь ----------

    private static void BuildPlaza(Transform parent)
    {
        Transform plaza = Empty("Plaza", parent, Vector3.zero).transform;
        float size = BlockMax[1] - BlockMin[1];
        Box("Pad", plaza, new Vector3(0f, PadHeight * 0.5f, 0f), new Vector3(size, PadHeight, size), plazaMaterial);

        // Фонтан в центре.
        Material stone = Mat("FountainStone", C(150, 150, 155));
        Material water = Mat("Water", C(70, 150, 210));
        Cyl("FountainBasin", plaza, new Vector3(0f, PadHeight + 0.3f, 0f), 8f, 0.6f, stone, ColBox);
        Cyl("FountainWater", plaza, new Vector3(0f, PadHeight + 0.33f, 0f), 7.2f, 0.6f, water, ColNone);
        Cyl("FountainColumn", plaza, new Vector3(0f, PadHeight + 1.4f, 0f), 0.9f, 2.2f, stone, ColCapsule);
        Sph("FountainTop", plaza, new Vector3(0f, PadHeight + 2.8f, 0f), 1.3f, water, false);

        // Скамейки вокруг фонтана.
        Material wood = Mat("BenchWood", C(140, 100, 65));
        Box("Bench", plaza, new Vector3(8f, PadHeight + 0.23f, 0f), new Vector3(0.7f, 0.46f, 2.6f), wood);
        Box("Bench", plaza, new Vector3(-8f, PadHeight + 0.23f, 0f), new Vector3(0.7f, 0.46f, 2.6f), wood);
        Box("Bench", plaza, new Vector3(0f, PadHeight + 0.23f, -8f), new Vector3(2.6f, 0.46f, 0.7f), wood);

        float[] corner = { -26f, 26f };
        for (int i = 0; i < 2; i++)
        {
            for (int j = 0; j < 2; j++)
            {
                MakeTree(plaza, new Vector3(corner[i], PadHeight, corner[j]));
                MakeLamp(plaza, new Vector3(corner[i] * 0.5f, PadHeight, corner[j] * 0.5f));
            }
            MakeTree(plaza, new Vector3(corner[i], PadHeight, 0f));
        }
        MakeTree(plaza, new Vector3(0f, PadHeight, -27f));
    }

    // ---------- Светофоры ----------

    private static void BuildTrafficLights(Transform parent)
    {
        Material housing = Mat("TrafficLightHousing", C(35, 35, 35));
        Material off = Mat("LampOff", C(45, 45, 45));
        Material red = Glow("LampRed", C(255, 40, 30), new Color(1.6f, 0.1f, 0.05f));
        Material yellow = Glow("LampYellow", C(255, 200, 30), new Color(1.6f, 1.1f, 0.05f));
        Material green = Glow("LampGreen", C(40, 230, 80), new Color(0.1f, 1.5f, 0.3f));

        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                float cx = ix == 0 ? -RoadCenter : RoadCenter;
                float cz = iz == 0 ? -RoadCenter : RoadCenter;
                GameObject node = Empty("Intersection_" + ix + "_" + iz, parent, new Vector3(cx, 0f, cz));
                Transform n = node.transform;

                // Столб стоит справа от подъезжающей машины и «смотрит» ей навстречу.
                TrafficLight northbound = Post(n, new Vector3(6.5f, PadHeight, -10.5f), 180f, housing, off, red, yellow, green);
                TrafficLight southbound = Post(n, new Vector3(-6.5f, PadHeight, 10.5f), 0f, housing, off, red, yellow, green);
                TrafficLight eastbound = Post(n, new Vector3(-10.5f, PadHeight, -6.5f), 270f, housing, off, red, yellow, green);
                TrafficLight westbound = Post(n, new Vector3(10.5f, PadHeight, 6.5f), 90f, housing, off, red, yellow, green);

                TrafficLightController controller = node.AddComponent<TrafficLightController>();
                controller.groupA = new TrafficLight[] { northbound, southbound };
                controller.groupB = new TrafficLight[] { eastbound, westbound };

                signalNS[ix, iz] = northbound;
                signalEW[ix, iz] = eastbound;
            }
        }
    }

    private static TrafficLight Post(Transform parent, Vector3 localPosition, float rotationY, Material housing,
        Material off, Material red, Material yellow, Material green)
    {
        GameObject root = Empty("TrafficLight", parent, localPosition);
        root.transform.localRotation = Quaternion.Euler(0f, rotationY, 0f);
        Transform t = root.transform;

        Cyl("Pole", t, new Vector3(0f, 1.6f, 0f), 0.18f, 3.2f, metal, ColCapsule);
        Box("Housing", t, new Vector3(0f, 3.75f, 0f), new Vector3(0.42f, 1.25f, 0.36f), housing, false);
        GameObject redLamp = Sph("Red", t, new Vector3(0f, 4.15f, 0.17f), 0.28f, off, false);
        GameObject yellowLamp = Sph("Yellow", t, new Vector3(0f, 3.75f, 0.17f), 0.28f, off, false);
        GameObject greenLamp = Sph("Green", t, new Vector3(0f, 3.35f, 0.17f), 0.28f, off, false);

        TrafficLight light = root.AddComponent<TrafficLight>();
        light.redLamp = redLamp.GetComponent<Renderer>();
        light.yellowLamp = yellowLamp.GetComponent<Renderer>();
        light.greenLamp = greenLamp.GetComponent<Renderer>();
        light.redOn = red;
        light.yellowOn = yellow;
        light.greenOn = green;
        light.lampOff = off;
        return light;
    }

    // ---------- Пути ----------

    // Создаёт путь из точек; stops[i] — светофор, перед которым нужно остановиться в точке i (или null).
    private static WaypointPath Path(Transform parent, string name, bool loop, float cornerRadius,
        Vector3[] positions, TrafficLight[] stops)
    {
        GameObject root = Empty(name, parent, Vector3.zero);
        WaypointPath path = root.AddComponent<WaypointPath>();
        path.loop = loop;
        path.cornerRadius = cornerRadius;
        path.points = new Transform[positions.Length];

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject point = Empty("P" + i, root.transform, positions[i]);
            path.points[i] = point.transform;
            if (stops != null && i < stops.Length && stops[i] != null)
            {
                point.AddComponent<TrafficStop>().signal = stops[i];
            }
        }
        return path;
    }

    private static Vector3 R(float x, float z)
    {
        return new Vector3(x, RoadY, z);
    }

    private static void BuildCarTraffic(Transform parent)
    {
        Transform traffic = Empty("CarTraffic", parent, Vector3.zero).transform;

        // Пулы машин — по одному на каждый префаб.
        Transform poolsRoot = Empty("CarPools", traffic, Vector3.zero).transform;
        ObjectPool[] pools = new ObjectPool[PrefabFactory.Cars.Length];
        for (int i = 0; i < pools.Length; i++)
        {
            GameObject poolObject = Empty("Pool_" + PrefabFactory.Cars[i].name, poolsRoot, Vector3.zero);
            pools[i] = poolObject.AddComponent<ObjectPool>();
            pools[i].prefab = PrefabFactory.Cars[i];
        }

        float nearStop = RoadCenter - StopDistance;   // 27.5 — стоп-линия перед «дальним» перекрёстком
        float farStop = RoadCenter + StopDistance;    // 52.5 — перед «ближним»

        for (int i = 0; i < 2; i++)
        {
            float c = i == 0 ? -RoadCenter : RoadCenter;

            // Дорога север–юг: на север едем по правой полосе (x = c + 3), на юг — по x = c - 3.
            float xn = c + LaneOffset;
            float xs = c - LaneOffset;
            WaypointPath north = Path(traffic, "Path_NS" + i + "_North", false, 0f,
                new Vector3[] { R(xn, -PathEnd), R(xn, -farStop), R(xn, nearStop), R(xn, PathEnd) },
                new TrafficLight[] { null, signalNS[i, 0], signalNS[i, 1], null });
            WaypointPath south = Path(traffic, "Path_NS" + i + "_South", false, 0f,
                new Vector3[] { R(xs, PathEnd), R(xs, farStop), R(xs, -nearStop), R(xs, -PathEnd) },
                new TrafficLight[] { null, signalNS[i, 1], signalNS[i, 0], null });

            // Дорога запад–восток: на восток по z = c - 3, на запад по z = c + 3.
            float ze = c - LaneOffset;
            float zw = c + LaneOffset;
            WaypointPath east = Path(traffic, "Path_EW" + i + "_East", false, 0f,
                new Vector3[] { R(-PathEnd, ze), R(-farStop, ze), R(nearStop, ze), R(PathEnd, ze) },
                new TrafficLight[] { null, signalEW[0, i], signalEW[1, i], null });
            WaypointPath west = Path(traffic, "Path_EW" + i + "_West", false, 0f,
                new Vector3[] { R(PathEnd, zw), R(farStop, zw), R(-nearStop, zw), R(-PathEnd, zw) },
                new TrafficLight[] { null, signalEW[1, i], signalEW[0, i], null });

            ThroughSpawner(north, pools);
            ThroughSpawner(south, pools);
            ThroughSpawner(east, pools);
            ThroughSpawner(west, pools);
        }

        // Кольцевой маршрут вокруг площади по часовой стрелке — только правые повороты.
        float lane = RoadCenter - LaneOffset; // 37
        WaypointPath ring = Path(traffic, "Path_Ring", true, 5f,
            new Vector3[]
            {
                R(-lane, nearStop), R(-lane, lane),
                R(nearStop, lane), R(lane, lane),
                R(lane, -nearStop), R(lane, -lane),
                R(-nearStop, -lane), R(-lane, -lane)
            },
            new TrafficLight[]
            {
                signalNS[0, 1], null,
                signalEW[1, 1], null,
                signalNS[1, 0], null,
                signalEW[0, 0], null
            });
        CarSpawner ringSpawner = ring.gameObject.AddComponent<CarSpawner>();
        ringSpawner.path = ring;
        ringSpawner.pools = pools;
        ringSpawner.initialCount = 4;
    }

    private static void ThroughSpawner(WaypointPath path, ObjectPool[] pools)
    {
        CarSpawner spawner = path.gameObject.AddComponent<CarSpawner>();
        spawner.path = path;
        spawner.pools = pools;
        spawner.spawnInterval = Rand(6f, 9f);
        spawner.intervalRandom = 3f;
        spawner.maxActive = 3;
        spawner.firstSpawnDelay = Rand(0.5f, 5f);
    }

    private static void BuildPedestrians(Transform parent)
    {
        Transform root = Empty("Pedestrians", parent, Vector3.zero).transform;

        ObjectPool[] pools = new ObjectPool[PrefabFactory.Pedestrians.Length];
        for (int i = 0; i < pools.Length; i++)
        {
            GameObject poolObject = Empty("Pool_" + PrefabFactory.Pedestrians[i].name, root, Vector3.zero);
            pools[i] = poolObject.AddComponent<ObjectPool>();
            pools[i].prefab = PrefabFactory.Pedestrians[i];
        }

        float p = PadHeight;
        float r = RoadY;

        // 1. Круг по площади — без переходов.
        WaypointPath plazaWalk = Path(root, "Walk_Plaza", true, 1.5f,
            new Vector3[]
            {
                new Vector3(-31f, p, -31f), new Vector3(31f, p, -31f),
                new Vector3(31f, p, 31f), new Vector3(-31f, p, 31f)
            }, null);
        Walkers(plazaWalk, pools[0], 5);

        // 2. Маршрут через восточную дорогу: два перехода. Пешеход идёт на зелёный
        //    «параллельного» направления запад–восток (в это время поперечный поток стоит).
        WaypointPath eastWalk = Path(root, "Walk_East", true, 1f,
            new Vector3[]
            {
                new Vector3(32.5f, p, 32f), new Vector3(34.3f, r, 32f), new Vector3(45.7f, r, 32f), new Vector3(47.5f, p, 32f),
                new Vector3(47.5f, p, -32f), new Vector3(45.7f, r, -32f), new Vector3(34.3f, r, -32f), new Vector3(32.5f, p, -32f)
            },
            new TrafficLight[]
            {
                signalEW[1, 1], null, null, null,
                signalEW[1, 0], null, null, null
            });
        Walkers(eastWalk, pools[pools.Length - 1], 4);

        // 3. Маршрут через северную дорогу: идём на зелёный направления север–юг.
        WaypointPath northWalk = Path(root, "Walk_North", true, 1f,
            new Vector3[]
            {
                new Vector3(-32f, p, 32.5f), new Vector3(-32f, r, 34.3f), new Vector3(-32f, r, 45.7f), new Vector3(-32f, p, 47.5f),
                new Vector3(32f, p, 47.5f), new Vector3(32f, r, 45.7f), new Vector3(32f, r, 34.3f), new Vector3(32f, p, 32.5f)
            },
            new TrafficLight[]
            {
                signalNS[0, 1], null, null, null,
                signalNS[1, 1], null, null, null
            });
        Walkers(northWalk, pools[0], 4);
    }

    private static void Walkers(WaypointPath path, ObjectPool pool, int count)
    {
        PedestrianSpawner spawner = path.gameObject.AddComponent<PedestrianSpawner>();
        spawner.path = path;
        spawner.pool = pool;
        spawner.count = count;
    }

    // ---------- Вокзал и поезд ----------

    private const float TrackZ = -125f;

    private static void BuildStation(Transform parent)
    {
        Transform station = Empty("Station", parent, Vector3.zero).transform;
        Material gravel = Mat("Gravel", C(110, 105, 100));
        Material concrete = Mat("Concrete", C(175, 175, 170));
        Material brick = Mat("StationWall", C(180, 110, 85));

        Box("TrackBed", station, new Vector3(0f, 0.04f, TrackZ), new Vector3(680f, 0.08f, 3.6f), gravel, false);
        Box("RailLeft", station, new Vector3(0f, 0.14f, TrackZ - 0.75f), new Vector3(680f, 0.14f, 0.12f), metal, false);
        Box("RailRight", station, new Vector3(0f, 0.14f, TrackZ + 0.75f), new Vector3(680f, 0.14f, 0.12f), metal, false);

        Box("Platform", station, new Vector3(0f, 0.45f, TrackZ + 5f), new Vector3(72f, 0.9f, 6f), concrete);
        Box("PlatformRamp", station, new Vector3(0f, 0.2f, TrackZ + 9.5f), new Vector3(10f, 0.4f, 3f), concrete);
        Box("StationBuilding", station, new Vector3(-22f, 3.4f, TrackZ + 5.5f), new Vector3(16f, 5f, 4f), brick);
        Box("StationRoof", station, new Vector3(-22f, 6.1f, TrackZ + 5.5f), new Vector3(18f, 0.4f, 5.5f), metal, false);
        Box("Canopy", station, new Vector3(14f, 4.2f, TrackZ + 5f), new Vector3(40f, 0.25f, 5f), metal, false);
        for (int i = 0; i < 4; i++)
        {
            Cyl("CanopyPost", station, new Vector3(-3f + i * 11f, 2.5f, TrackZ + 6.8f), 0.25f, 3.3f, metal, ColCapsule);
        }
    }

    private static void BuildTrain(Transform parent)
    {
        Material locoPaint = Mat("TrainLoco", C(190, 45, 40));
        Material wagonPaint = Mat("TrainWagon", C(60, 110, 160));
        Material dark = Mat("TrainDark", C(40, 40, 45));

        Vector3 stopPosition = new Vector3(0f, 0.2f, TrackZ);
        GameObject stop = Empty("TrainStop", parent, stopPosition);

        GameObject train = Empty("Train", parent, stopPosition);
        train.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // едет вдоль оси X, на восток
        KinematicBody(train);

        GameObject visuals = Empty("Visuals", train.transform, Vector3.zero);
        float[] offsets = { 21f, 7f, -7f, -21f };
        for (int i = 0; i < offsets.Length; i++)
        {
            bool loco = i == 0;
            Transform unit = Empty(loco ? "Locomotive" : "Wagon" + i, visuals.transform, new Vector3(0f, 0f, offsets[i])).transform;
            Box("Body", unit, new Vector3(0f, 2.2f, 0f), new Vector3(2.9f, 3.0f, 13f), loco ? locoPaint : wagonPaint);
            Box("Roof", unit, new Vector3(0f, 3.82f, 0f), new Vector3(2.5f, 0.25f, 12.4f), dark, false);
            Box("Windows", unit, new Vector3(0f, 2.75f, loco ? 4.5f : 0f), new Vector3(2.96f, 0.8f, loco ? 3f : 11f), glassBand, false);
            Box("BogieFront", unit, new Vector3(0f, 0.4f, 4.2f), new Vector3(2.2f, 0.7f, 2.6f), dark, false);
            Box("BogieRear", unit, new Vector3(0f, 0.4f, -4.2f), new Vector3(2.2f, 0.7f, 2.6f), dark, false);
        }

        TrainController controller = train.AddComponent<TrainController>();
        controller.stationStop = stop.transform;
        controller.visualsRoot = visuals;
        controller.approachDistance = 300f;
        controller.departDistance = 300f;
    }

    // ---------- Аэродром и самолёт ----------

    private const float RunwayZ = 150f;

    private static void BuildRunway(Transform parent)
    {
        Transform airport = Empty("Airport", parent, Vector3.zero).transform;
        Box("Runway", airport, new Vector3(0f, 0.02f, RunwayZ), new Vector3(330f, 0.04f, 28f), asphalt, false);
        for (int i = 0; i < 14; i++)
        {
            Box("RunwayMark", airport, new Vector3(-143f + i * 22f, 0.045f, RunwayZ), new Vector3(10f, 0.02f, 0.6f), lineMaterial, false);
        }
        Box("Hangar", airport, new Vector3(-60f, 5f, RunwayZ + 30f), new Vector3(40f, 10f, 16f), buildingMaterials[5]);
        Box("Tower", airport, new Vector3(-20f, 9f, RunwayZ + 28f), new Vector3(5f, 18f, 5f), buildingMaterials[2]);
        Box("TowerCab", airport, new Vector3(-20f, 19.5f, RunwayZ + 28f), new Vector3(7f, 3f, 7f), glassBand, false);
    }

    private static void BuildAirplane(Transform parent)
    {
        Material white = Mat("PlaneWhite", C(235, 235, 240));
        Material blue = Mat("PlaneBlue", C(40, 80, 160));
        Material dark = Mat("PlaneDark", C(50, 50, 55));

        // Точки кривой Безье: разворот и снижение к полосе.
        Transform pathRoot = Empty("AirplanePath", parent, Vector3.zero).transform;
        Transform start = Empty("ApproachStart", pathRoot, new Vector3(430f, 115f, 30f)).transform;
        Transform control1 = Empty("Control1", pathRoot, new Vector3(340f, 75f, RunwayZ)).transform;
        Transform control2 = Empty("Control2", pathRoot, new Vector3(200f, 7f, RunwayZ)).transform;
        Transform touchdown = Empty("Touchdown", pathRoot, new Vector3(115f, 0.06f, RunwayZ)).transform;
        Transform rollEnd = Empty("RollOutEnd", pathRoot, new Vector3(-110f, 0.06f, RunwayZ)).transform;

        GameObject plane = Empty("Airplane", parent, start.position);
        GameObject visuals = Empty("Visuals", plane.transform, Vector3.zero);
        Transform v = visuals.transform;

        // Модель смотрит вдоль +Z, нижняя точка шасси — на высоте 0.
        GameObject fuselage = Cap("Fuselage", v, new Vector3(0f, 2.8f, 0f), 3.2f, 24f, white, false);
        fuselage.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Box("Wings", v, new Vector3(0f, 2.5f, 0.5f), new Vector3(27f, 0.3f, 4f), white, false);
        Box("TailPlane", v, new Vector3(0f, 3.4f, -10f), new Vector3(9.5f, 0.25f, 2.2f), white, false);
        Box("Fin", v, new Vector3(0f, 5.2f, -10f), new Vector3(0.3f, 4f, 2.8f), blue, false);
        Box("Stripe", v, new Vector3(0f, 2.8f, 0f), new Vector3(3.26f, 0.35f, 17f), blue, false);
        float[] side = { -5.5f, 5.5f };
        for (int i = 0; i < 2; i++)
        {
            GameObject engine = Cyl("Engine", v, new Vector3(side[i], 1.7f, 1.6f), 1.3f, 3.2f, dark, ColNone);
            engine.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Box("MainGear", v, new Vector3(side[i] * 0.4f, 0.6f, -0.5f), new Vector3(0.35f, 1.2f, 0.6f), dark, false);
        }
        Box("NoseGear", v, new Vector3(0f, 0.6f, 8f), new Vector3(0.3f, 1.2f, 0.5f), dark, false);

        AirplaneController controller = plane.AddComponent<AirplaneController>();
        controller.approachStart = start;
        controller.control1 = control1;
        controller.control2 = control2;
        controller.touchdown = touchdown;
        controller.rollOutEnd = rollEnd;
        controller.visualsRoot = visuals;
    }
}
