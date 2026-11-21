using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using static BuildKit;

// Editor-инструмент, ПЗ 4–7: собирает сцену 02_City — процедурный город из примитивов
// (дороги, тротуары, здания, деревья, фонари, площадь), светофоры, пути машин и пешеходов,
// вокзал с поездом, аэродром с самолётом, игрока и портал в комнату.
// План города: две дороги север–юг (x = ±40) и две запад–восток (z = ±40), между ними 9 кварталов.
// Юго-западный квартал отдан под стройплощадку ПЗ 12–16 (ConstructionSiteBuilder).
// Тротуары: у каждой улицы с обеих сторон плита 0.15 м — бордюрный камень и плитка 3 м (SidewalkBuilder),
// углы у перекрёстков скруглены, у «зебр» пандусы; внутри кварталов газон. От перекрёстка (40; −40) дорога
// идёт к вокзалу, от (−40; 40) — к аэродрому (TransitHubBuilder); по ним ездят маршруты Path_Station/Path_Airport.
// Batch: -executeMethod CitySceneBuilder.BuildBatch (префабы и только сцена 02_City).
public static class CitySceneBuilder
{
    public const string SceneName = "02_City";

    private const float RoadCenter = 40f;      // координата осевой линии дорог
    private const float RoadHalfWidth = 6f;
    private const float LaneOffset = 3f;       // смещение полосы от осевой (правостороннее движение)
    private const float CityHalf = 100f;
    private const float PathEnd = 104f;        // машины появляются и исчезают внутри «тоннелей» на краю
    private const float PadHeight = SidewalkSlab.Height;   // высота тротуара (бордюр 0.15 м)
    private const float RoadY = 0.03f;
    private const float StopDistance = 14.8f;  // от центра перекрёстка до точки остановки машины (перед стоп-линией 12.6)
    private const float CrosswalkOffset = RoadMarkings.ZebraOffset;  // от центра перекрёстка до середины «зебры»
    private const float WalkLine = RoadHalfWidth + SidewalkSlab.CurbWidth + 1.35f;  // середина плиточной части тротуара от оси дороги
    private const float TreeInset = 4.2f;      // деревья — в газоне за тротуаром
    private const float LampSpacing = 16f;

    private static readonly float[] BlockMin = { -100f, -34f, 46f };
    private static readonly float[] BlockMax = { -46f, 34f, 100f };

    private static System.Random random;
    private static TrafficLight[,] signalNS;   // [ix, iz] — сигнал для движения север–юг
    private static TrafficLight[,] signalEW;   // [ix, iz] — сигнал для движения запад–восток

    private static Material asphalt, padMaterial, plazaMaterial, lineMaterial, grass, trunk, lampGlow, metal, glassBand;
    private static Material[] leaves;
    private static Material[] buildingMaterials;

    // Префабы и только сцена 02_City (01 и 03 не пересобираются). Код выхода 0 — успех.
    public static void BuildBatch()
    {
        bool ok = false;
        try
        {
            ProjectSetup.Apply();
            EnsureFolders();
            PrefabFactory.BuildAll();
            Build();
            AssetDatabase.SaveAssets();
            ok = true;
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
        }
        EditorApplication.Exit(ok ? 0 : 1);
    }

    public static void Build()
    {
        Scene scene = NewScene();
        StreetPrefabs.BuildAll();   // фонарь, урна, указатели: заготовки сохраняются в префабы и удаляются из сцены
        random = new System.Random(2025);
        signalNS = new TrafficLight[2, 2];
        signalEW = new TrafficLight[2, 2];
        keepOut = null;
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
        TransitHubBuilder.Build(1, s, asphalt, lineMaterial);    // подъезд и площадь вокзала
        TransitHubBuilder.Build(-1, s, asphalt, lineMaterial);   // подъезд и площадь аэропорта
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
            "Вокзал с поездом — на юге (дорога x = 40), аэродром — на севере (дорога x = −40)\n" +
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
        SidewalkBuilder.CreateMaterials();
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
        Material tunnel = Mat("Tunnel", C(40, 40, 45));
        MeshBatch markings = new MeshBatch(1);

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

            // Разметка: по три участка на каждой дороге (край города — перекрёсток — перекрёсток — край).
            float[] stops = { -CityHalf, -RoadCenter, RoadCenter, CityHalf };
            for (int k = 0; k < 3; k++)
            {
                RoadMarkings.Segment(markings, true, c, stops[k], stops[k + 1], k > 0, k < 2);
                RoadMarkings.Segment(markings, false, c, stops[k], stops[k + 1], k > 0, k < 2);
            }

            // «Тоннели» на краях города: в них появляются и исчезают машины. Юг дороги x = 40 ведёт к вокзалу,
            // север дороги x = −40 — к аэродрому, там тоннелей нет.
            if (i == 0) Box("Tunnel", roads, new Vector3(c, 2.5f, -CityHalf - 4.5f), new Vector3(width + 2f, 5f, 9f), tunnel, false);
            if (i == 1) Box("Tunnel", roads, new Vector3(c, 2.5f, CityHalf + 4.5f), new Vector3(width + 2f, 5f, 9f), tunnel, false);
            Box("Tunnel", roads, new Vector3(CityHalf + 4.5f, 2.5f, c), new Vector3(9f, 5f, width + 2f), tunnel, false);
            Box("Tunnel", roads, new Vector3(-CityHalf - 4.5f, 2.5f, c), new Vector3(9f, 5f, width + 2f), tunnel, false);
        }

        // Пешеходные переходы («зебры») на всех четырёх подходах к каждому перекрёстку.
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                RoadMarkings.Zebras(markings, ix == 0 ? -RoadCenter : RoadCenter, iz == 0 ? -RoadCenter : RoadCenter);
            }
        }
        markings.Bake("RoadMarkings", roads, new[] { lineMaterial });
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

                // Плита квартала: по краям у дорог — тротуар с бордюром, внутри газон.
                SidewalkSlab slab = BlockSlab(ix, iz);
                SidewalkBuilder.Build(slab, block);
                SidewalkBuilder.Furniture(slab, block, LampSpacing, KeepOut(), 2.5f);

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

                PlaceStreetTrees(block, x0, x1, z0, z1);
            }
        }
    }

    // Описание плиты квартала (ix, iz): стороны у дорог — тротуар, у края города — бордюр на газон.
    // Углы у перекрёстков скруглены, на обеих сторонах угла — пандус под «зебру» (2…5 м от угла).
    // Южная сторона среднего южного квартала выходит на площадь вокзала, северная среднего северного — к аэропорту.
    private static SidewalkSlab BlockSlab(int ix, int iz)
    {
        SidewalkSlab s = new SidewalkSlab("Block_" + ix + "_" + iz, BlockMin[ix], BlockMax[ix], BlockMin[iz], BlockMax[iz])
        {
            padName = "Pad",
            band = 3f,
            interior = ix == 1 && iz == 1 ? SidewalkSlab.Plaza : SidewalkSlab.Lawn
        };
        bool[] road = new bool[4];
        for (int side = 0; side < 4; side++)
        {
            float coord = side == 0 ? s.z0 : side == 1 ? s.x1 : side == 2 ? s.z1 : s.x0;
            road[side] = Mathf.Abs(coord) < CityHalf - 1f;
            if (road[side]) s.Road(side);
        }
        if (ix == 1 && iz == 0) s.Edge(0, s.x0, -31f).Road(0, -28.3f, s.x1).Round(1);       // к вокзалу
        else if (ix == 1 && iz == 2) s.Road(2, s.x0, 28.3f).Edge(2, 31f, s.x1).Round(3);    // к аэропорту
        else if (ix == 2 && iz == 0) s.Edge(0, 49f, s.x1);                                   // тротуар подъезда к вокзалу
        else if (ix == 0 && iz == 2) s.Edge(2, s.x0, -49f);                                  // тротуар подъезда к аэропорту
        for (int side = 0; side < 4; side++)
        {
            if (!road[side] && s.road[side].Count == 0 && s.edge[side].Count == 0) s.Edge(side);
        }
        // Угол k лежит между сторонами k (юг/восток/север/запад по кругу) — скругляем, если обе стороны у дорог города.
        int[,] sidesOfCorner = { { 0, 3 }, { 0, 1 }, { 2, 1 }, { 2, 3 } };
        for (int corner = 0; corner < 4; corner++)
        {
            int a = sidesOfCorner[corner, 0], b = sidesOfCorner[corner, 1];
            if (!road[a] || !road[b]) continue;
            s.Round(corner);
            float ax = corner == 0 || corner == 3 ? s.x0 + 3.5f : s.x1 - 3.5f;
            float az = corner == 0 || corner == 1 ? s.z0 + 3.5f : s.z1 - 3.5f;
            s.Notch(a, ax).Notch(b, az);
        }
        return s;
    }

    // Места, где не ставятся фонари и урны: светофорные столбы, указатели, стенд механизма.
    private static List<Vector3> keepOut;

    private static List<Vector3> KeepOut()
    {
        if (keepOut != null) return keepOut;
        keepOut = TransitHubBuilder.SignPoints();
        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                Vector3 c = new Vector3(ix == 0 ? -RoadCenter : RoadCenter, 0f, iz == 0 ? -RoadCenter : RoadCenter);
                foreach (Vector3 o in SignalPosts) keepOut.Add(c + o);
            }
        }
        return keepOut;
    }

    // Светофорные столбы относительно центра перекрёстка: справа от подъезжающей машины, у стоп-линии,
    // в 0.5 м от края дороги (позади «зебры» и пандуса).
    private static readonly Vector3[] SignalPosts =
    {
        new Vector3(6.5f, 0f, -12.8f), new Vector3(-6.5f, 0f, 12.8f), new Vector3(-12.8f, 0f, -6.5f), new Vector3(12.8f, 0f, 6.5f)
    };

    // Тротуары вдоль забора стройплощадки (на месте краёв квартала) с разрывом под въезд: 2 м (бордюр и плитка),
    // скругление угла у перекрёстка (−40; −40) и пандусы под «зебры». Плиты Sidewalk_E (под стендом механизма)
    // и Sidewalk_N_* сохраняют прежние границы — меняется только вид и угол у перекрёстка.
    private static void BuildSiteSidewalks(Transform parent)
    {
        Transform walks = Empty("SiteSidewalks", parent, Vector3.zero).transform;
        float fenceZ = ConstructionSiteBuilder.MaxZ;        // −48
        float fenceX = ConstructionSiteBuilder.MaxX;        // −48
        float roadEdge = -RoadCenter - RoadHalfWidth;       // −46
        float gateCenter = ConstructionSiteBuilder.Origin.x + ConstructionSiteBuilder.GateLocalX;
        float gateMin = gateCenter - ConstructionSiteBuilder.GateWidth * 0.5f;
        float gateMax = gateCenter + ConstructionSiteBuilder.GateWidth * 0.5f;
        float crossing = -RoadCenter - CrosswalkOffset;     // −49.5: «зебры» у угла площадки

        SidewalkSlab northWest = new SidewalkSlab("N_W", BlockMin[0], gateMin, fenceZ, roadEdge) { band = 2f, interior = SidewalkSlab.Tiles };
        northWest.Road(2).Edge(0).Edge(1).Edge(3);
        SidewalkSlab northEast = new SidewalkSlab("N_E", gateMax, roadEdge, fenceZ, roadEdge) { band = 2f, interior = SidewalkSlab.Tiles };
        northEast.Road(2).Road(1).Edge(0, gateMax, fenceX).Edge(3).Round(2).Notch(2, crossing);
        SidewalkSlab east = new SidewalkSlab("E", fenceX, roadEdge, BlockMin[0], fenceZ) { band = 2f, interior = SidewalkSlab.Tiles };
        east.Road(1).Edge(3).Edge(0).Notch(1, crossing);

        // Стенд механизма стоит на восточном тротуаре (z ≈ −60): рядом с ним фонарей нет.
        List<Vector3> keep = new List<Vector3>(KeepOut()) { MechanismStandBuilder.StandPosition };
        foreach (SidewalkSlab slab in new[] { northWest, northEast, east })
        {
            Transform t = Empty("Sidewalk_" + slab.name, walks, Vector3.zero).transform;
            SidewalkBuilder.Build(slab, t);
            SidewalkBuilder.Furniture(slab, t, LampSpacing, keep, slab == east ? 11f : 2.5f);
        }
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

    // Деревья в газоне за тротуаром вдоль тех сторон квартала, которые выходят на дорогу.
    private static void PlaceStreetTrees(Transform parent, float x0, float x1, float z0, float z1)
    {
        for (float x = x0 + 8f; x < x1 - 7f; x += 13f)
        {
            if (z0 > -CityHalf + 1f) MakeTree(parent, new Vector3(x, PadHeight, z0 + TreeInset));
            if (z1 < CityHalf - 1f) MakeTree(parent, new Vector3(x, PadHeight, z1 - TreeInset));
        }
        for (float z = z0 + 8f; z < z1 - 7f; z += 13f)
        {
            if (x0 > -CityHalf + 1f) MakeTree(parent, new Vector3(x0 + TreeInset, PadHeight, z));
            if (x1 < CityHalf - 1f) MakeTree(parent, new Vector3(x1 - TreeInset, PadHeight, z));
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
        SidewalkBuilder.Instance(StreetPrefabs.Lamp, parent, position, Quaternion.identity);
    }

    // ---------- Площадь ----------

    private static void BuildPlaza(Transform parent)
    {
        Transform plaza = Empty("Plaza", parent, Vector3.zero).transform;
        SidewalkSlab slab = BlockSlab(1, 1);   // брусчатка внутри, по краям тротуар с бордюром, как у кварталов
        SidewalkBuilder.Build(slab, plaza);
        SidewalkBuilder.Furniture(slab, plaza, LampSpacing, KeepOut(), 2.5f);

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

        // Деревья площади — в газонных вставках с низким бордюром (одним мешем на все вставки).
        List<Vector3> trees = new List<Vector3>();
        float[] corner = { -26f, 26f };
        for (int i = 0; i < 2; i++)
        {
            for (int j = 0; j < 2; j++)
            {
                trees.Add(new Vector3(corner[i], PadHeight, corner[j]));
                MakeLamp(plaza, new Vector3(corner[i] * 0.5f, PadHeight, corner[j] * 0.5f));
            }
            trees.Add(new Vector3(corner[i], PadHeight, 0f));
        }
        trees.Add(new Vector3(0f, PadHeight, -27f));
        MeshBatch inserts = new MeshBatch(2);
        foreach (Vector3 t in trees)
        {
            MakeTree(plaza, t);
            const float half = 1.2f, rim = 0.12f, top = PadHeight + 0.06f;
            inserts.TopRect(0, t.x - half, t.x + half, t.z - half, t.z + half, PadHeight + 0.004f, 4f);
            Matrix4x4 m = Matrix4x4.identity;
            inserts.Box(1, m, new Vector3(t.x, (PadHeight + top) * 0.5f, t.z - half), new Vector3(half * 2f + rim, top - PadHeight, rim));
            inserts.Box(1, m, new Vector3(t.x, (PadHeight + top) * 0.5f, t.z + half), new Vector3(half * 2f + rim, top - PadHeight, rim));
            inserts.Box(1, m, new Vector3(t.x - half, (PadHeight + top) * 0.5f, t.z), new Vector3(rim, top - PadHeight, half * 2f - rim));
            inserts.Box(1, m, new Vector3(t.x + half, (PadHeight + top) * 0.5f, t.z), new Vector3(rim, top - PadHeight, half * 2f - rim));
        }
        inserts.Bake("TreeInserts", plaza, new[] { Mat("Lawn", C(98, 146, 74)), StreetTextures.Curb() });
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
                TrafficLight northbound = Post(n, SignalPosts[0] + Vector3.up * PadHeight, 180f, housing, off, red, yellow, green);
                TrafficLight southbound = Post(n, SignalPosts[1] + Vector3.up * PadHeight, 0f, housing, off, red, yellow, green);
                TrafficLight eastbound = Post(n, SignalPosts[2] + Vector3.up * PadHeight, 270f, housing, off, red, yellow, green);
                TrafficLight westbound = Post(n, SignalPosts[3] + Vector3.up * PadHeight, 90f, housing, off, red, yellow, green);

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

        float nearStop = RoadCenter - StopDistance;   // 25.2 — стоп-линия перед «дальним» перекрёстком
        float farStop = RoadCenter + StopDistance;    // 54.8 — перед «ближним»

        // Дороги запад–восток: на восток по z = c − 3, на запад по z = c + 3 — сквозь оба перекрёстка.
        for (int i = 0; i < 2; i++)
        {
            float c = i == 0 ? -RoadCenter : RoadCenter;
            float ze = c - LaneOffset;
            float zw = c + LaneOffset;
            WaypointPath east = Path(traffic, "Path_EW" + i + "_East", false, 0f,
                new Vector3[] { R(-PathEnd, ze), R(-farStop, ze), R(nearStop, ze), R(PathEnd, ze) },
                new TrafficLight[] { null, signalEW[0, i], signalEW[1, i], null });
            WaypointPath west = Path(traffic, "Path_EW" + i + "_West", false, 0f,
                new Vector3[] { R(PathEnd, zw), R(farStop, zw), R(-nearStop, zw), R(-PathEnd, zw) },
                new TrafficLight[] { null, signalEW[1, i], signalEW[0, i], null });
            ThroughSpawner(east, pools, 3);
            ThroughSpawner(west, pools, 3);
        }

        // Дороги север–юг: x = 40 на юге упирается в площадь вокзала, x = −40 на севере — в площадь аэропорта.
        // Поэтому сквозных путей север–юг нет: прямо по этим полосам ездят до вокзала/аэропорта и обратно
        // (те же полосы и стоп-линии, что у прежних Path_NS*), плюс маршруты с правым поворотом с дорог запад–восток.
        foreach (int sign in new[] { 1, -1 })
        {
            string target = sign > 0 ? "Station" : "Airport";
            WaypointPath straight = Path(traffic, "Path_" + target, false, 6f,
                Hub(sign, new[] { Hp(sign, RoadCenter - LaneOffset, PathEnd), Hp(sign, RoadCenter - LaneOffset, farStop), Hp(sign, RoadCenter - LaneOffset, -nearStop) },
                    new[] { Hp(sign, RoadCenter + LaneOffset, -farStop), Hp(sign, RoadCenter + LaneOffset, nearStop), Hp(sign, RoadCenter + LaneOffset, PathEnd) }),
                HubStops(new[] { null, Ns(sign, 1, 1), Ns(sign, 1, 0) }, new[] { Ns(sign, 1, 0), Ns(sign, 1, 1), null }));
            ThroughSpawner(straight, pools, 4);

            // С дороги z = −40 (для аэропорта — z = 40): прямо через ближний перекрёсток, направо на подъезд;
            // обратно — с подъезда направо на ту же дорогу, дальше в тоннель. Повороты только направо:
            // поперечный поток в это время стоит на красном, новых пересечений траекторий на перекрёстке нет.
            float lane = -RoadCenter - LaneOffset;   // z = −43 — полоса на восток
            WaypointPath turning = Path(traffic, "Path_" + target + "_Turn", false, 6f,
                Hub(sign, new[] { Hp(sign, -PathEnd, lane), Hp(sign, -farStop, lane), Hp(sign, nearStop, lane), Hp(sign, RoadCenter - LaneOffset, lane) },
                    new[] { Hp(sign, RoadCenter + LaneOffset, -farStop), Hp(sign, RoadCenter + LaneOffset, lane), Hp(sign, PathEnd, lane) }),
                HubStops(new[] { null, Ew(sign, 0, 0), Ew(sign, 1, 0), null }, new[] { Ns(sign, 1, 0), null, null }));
            ThroughSpawner(turning, pools, 2);
            turning.GetComponent<CarSpawner>().spawnInterval = Rand(11f, 15f);
        }

        // Кольцевой маршрут вокруг площади по часовой стрелке — только правые повороты.
        float ringLane = RoadCenter - LaneOffset; // 37
        WaypointPath ring = Path(traffic, "Path_Ring", true, 5f,
            new Vector3[]
            {
                R(-ringLane, nearStop), R(-ringLane, ringLane),
                R(nearStop, ringLane), R(ringLane, ringLane),
                R(ringLane, -nearStop), R(ringLane, -ringLane),
                R(-nearStop, -ringLane), R(-ringLane, -ringLane)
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

    // Точка пути в координатах вокзала (для аэропорта — повёрнутая на 180°).
    private static Vector3 Hp(int sign, float x, float z)
    {
        return TransitHubBuilder.P(sign, x, RoadY, z);
    }

    // Путь «туда» + петля по площади (въезд, разворот у здания, выезд) + путь «обратно».
    private static Vector3[] Hub(int sign, Vector3[] there, Vector3[] back)
    {
        float x = RoadCenter - LaneOffset, xOut = RoadCenter + LaneOffset;
        List<Vector3> points = new List<Vector3>(there)
        {
            Hp(sign, x, TransitHubBuilder.InLaneZ), Hp(sign, -12f, TransitHubBuilder.InLaneZ), Hp(sign, -17f, -102.6f),
            Hp(sign, -22.4f, -106.5f), Hp(sign, -17f, -110.6f), Hp(sign, -12f, TransitHubBuilder.OutLaneZ), Hp(sign, xOut, TransitHubBuilder.OutLaneZ)
        };
        points.AddRange(back);
        return points.ToArray();
    }

    private static TrafficLight[] HubStops(TrafficLight[] there, TrafficLight[] back)
    {
        List<TrafficLight> stops = new List<TrafficLight>(there);
        for (int i = 0; i < 7; i++) stops.Add(null);
        stops.AddRange(back);
        return stops.ToArray();
    }

    // Светофор перекрёстка (ix, iz) в координатах вокзала; для аэропорта — симметричный перекрёсток.
    private static TrafficLight Ns(int sign, int ix, int iz) { return sign > 0 ? signalNS[ix, iz] : signalNS[1 - ix, 1 - iz]; }
    private static TrafficLight Ew(int sign, int ix, int iz) { return sign > 0 ? signalEW[ix, iz] : signalEW[1 - ix, 1 - iz]; }

    private static void ThroughSpawner(WaypointPath path, ObjectPool[] pools, int maxActive)
    {
        CarSpawner spawner = path.gameObject.AddComponent<CarSpawner>();
        spawner.path = path;
        spawner.pools = pools;
        spawner.spawnInterval = Rand(6f, 9f);
        spawner.intervalRandom = 3f;
        spawner.maxActive = maxActive;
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
        ObjectPool a = pools[0], b = pools[pools.Length - 1];

        // 1. Круг по брусчатке площади — без переходов.
        float p = PadHeight;
        WaypointPath plazaWalk = Path(root, "Walk_Plaza", true, 1.5f,
            new Vector3[] { new Vector3(-28f, p, -28f), new Vector3(28f, p, -28f), new Vector3(28f, p, 28f), new Vector3(-28f, p, 28f) }, null);
        Walkers(plazaWalk, a, 5);

        // 2–5. Петли через дороги по середине тротуаров, переходы — только по «зебрам». Через дорогу север–юг
        //      идём на зелёный направления запад–восток (поперечный поток стоит) и наоборот.
        float inner = RoadCenter - WalkLine, outer = RoadCenter + WalkLine, cross = RoadCenter - CrosswalkOffset;
        Walkers(Crossings(root, "Walk_East", true, inner, outer, cross, signalEW[1, 1], signalEW[1, 0]), b, 4);
        Walkers(Crossings(root, "Walk_West", true, -inner, -outer, -cross, signalEW[0, 0], signalEW[0, 1]), a, 3);
        Walkers(Crossings(root, "Walk_North", false, inner, outer, cross, signalNS[0, 1], signalNS[1, 1]), a, 4);
        Walkers(Crossings(root, "Walk_South", false, -inner, -outer, -cross, signalNS[1, 0], signalNS[0, 0]), b, 3);

        // 6–7. К входу вокзала и терминала по тротуару квартала и подъезда; туда и обратно — по разным
        //      половинам тротуара (держась правой стороны), разворот у входа и у перекрёстка.
        foreach (int sign in new[] { 1, -1 })
        {
            float xOut = RoadCenter + WalkLine - 0.45f, xBack = RoadCenter + WalkLine + 0.45f;
            float zOut = TransitHubBuilder.FrontWalkZ + 0.15f, zBack = TransitHubBuilder.FrontWalkZ - 0.5f;
            float start = -RoadCenter - 12f, end = TransitHubBuilder.EntranceX + 1f;
            WaypointPath walk = Path(root, sign > 0 ? "Walk_Station" : "Walk_Airport", true, 0.4f,
                new Vector3[]
                {
                    Wp(sign, xOut, start), Wp(sign, xOut, zOut), Wp(sign, end, zOut),
                    Wp(sign, end, zBack), Wp(sign, xBack, zBack), Wp(sign, xBack, start)
                }, null);
            Walkers(walk, sign > 0 ? b : a, 3);
        }
    }

    private static Vector3 Wp(int sign, float x, float z)
    {
        return TransitHubBuilder.P(sign, x, PadHeight, z);
    }

    // Петля с двумя переходами через дорогу x = ±40 (alongX = true, переходы на z = ±cross) или z = ±40.
    // inner/outer — середина тротуара по обе стороны дороги; на переходе пешеход спускается по пандусу до асфальта.
    private static WaypointPath Crossings(Transform root, string name, bool roadAlongZ, float inner, float outer, float cross,
        TrafficLight first, TrafficLight second)
    {
        float p = PadHeight, r = RoadY;
        float edgeIn = inner + Mathf.Sign(outer - inner) * (WalkLine - RoadHalfWidth);
        float edgeOut = outer - Mathf.Sign(outer - inner) * (WalkLine - RoadHalfWidth);
        float[,] raw =
        {
            { inner, p, cross }, { edgeIn, r, cross }, { edgeOut, r, cross }, { outer, p, cross },
            { outer, p, -cross }, { edgeOut, r, -cross }, { edgeIn, r, -cross }, { inner, p, -cross }
        };
        Vector3[] points = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            points[i] = roadAlongZ ? new Vector3(raw[i, 0], raw[i, 1], raw[i, 2]) : new Vector3(-raw[i, 2], raw[i, 1], raw[i, 0]);
        }
        return Path(root, name, true, 1f, points, new TrafficLight[] { first, null, null, null, second, null, null, null });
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
