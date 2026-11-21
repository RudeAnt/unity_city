using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using static BuildKit;

// Editor-инструмент, ПЗ 8–11: собирает сцену 03_Room.
// Прихожая с порталом → входная дверь → комната: столы, стулья, шкафы с дверцами, мелкие предметы,
// выключатель света, вентилятор, окно с жалюзи.
// Размеры: комната x ∈ [-5; 5], z ∈ [-4; 4], высота 3; прихожая x ∈ [5.2; 9.2], z ∈ [-2; 2].
public static class RoomSceneBuilder
{
    public const string SceneName = "03_Room";

    private static Material wallMaterial, floorMaterial, ceilingMaterial, wood, darkWood, metal, plastic;
    private static Material[] itemMaterials;
    private static PhysicMaterial itemPhysics;

    public static void Build()
    {
        Scene scene = NewScene();
        CreateMaterials();
        IndoorLighting(new Color(0.42f, 0.42f, 0.45f));

        Transform room = new GameObject("Room").transform;
        BuildShell(room);

        // --- Свет и выключатель (ПЗ 8–9, задание 2) ---
        Light[] roomLights;
        Renderer[] lampRenderers;
        BuildCeilingLamps(room, out roomLights, out lampRenderers);
        BuildLightSwitch(room, roomLights, lampRenderers);
        PointLight("HallLight", room, new Vector3(7.2f, 2.6f, 0f), new Color(1f, 0.95f, 0.85f), 1.1f, 7f);

        // --- Мебель и предметы (ПЗ 8–9, задание 1) ---
        Transform furniture = Empty("Furniture", room, Vector3.zero).transform;
        Transform items = Empty("Items", room, Vector3.zero).transform;

        Table(furniture, "Table_Desk", new Vector3(-2.2f, 0f, 0.9f), 1.6f, 0.8f);
        Chair(furniture, new Vector3(-2.2f, 0f, 0.1f), 0f);
        Chair(furniture, new Vector3(-3.4f, 0f, 0.9f), 90f);

        Table(furniture, "Table_Fan", new Vector3(1.5f, 0f, -2.2f), 1.6f, 0.8f);
        Chair(furniture, new Vector3(1.5f, 0f, -3.1f), 0f);

        // Предметы на письменном столе (высота столешницы 0.75).
        Item(items, PrimitiveType.Cube, "книга", new Vector3(-2.6f, 0.79f, 0.9f), new Vector3(0.22f, 0.05f, 0.16f), 0, 0.4f);
        Item(items, PrimitiveType.Cube, "книга", new Vector3(-2.6f, 0.85f, 0.9f), new Vector3(0.2f, 0.05f, 0.15f), 1, 0.4f);
        Item(items, PrimitiveType.Sphere, "мяч", new Vector3(-2.0f, 0.84f, 1.0f), new Vector3(0.14f, 0.14f, 0.14f), 2, 0.15f);
        Item(items, PrimitiveType.Cylinder, "кружка", new Vector3(-1.7f, 0.82f, 0.8f), new Vector3(0.09f, 0.055f, 0.09f), 3, 0.25f);

        // Лёгкие предметы на столе перед вентилятором — их сдувает (ПЗ 10–11, задание 2).
        Item(items, PrimitiveType.Cylinder, "бумажный стакан", new Vector3(1.9f, 0.82f, -2.1f), new Vector3(0.08f, 0.055f, 0.08f), 4, 0.03f);
        Item(items, PrimitiveType.Cylinder, "бумажный стакан", new Vector3(1.6f, 0.82f, -2.35f), new Vector3(0.08f, 0.055f, 0.08f), 4, 0.03f);
        Item(items, PrimitiveType.Cylinder, "бумажный стакан", new Vector3(1.3f, 0.82f, -2.05f), new Vector3(0.08f, 0.055f, 0.08f), 4, 0.03f);
        Item(items, PrimitiveType.Sphere, "бумажный комок", new Vector3(1.75f, 0.81f, -2.3f), new Vector3(0.09f, 0.09f, 0.09f), 5, 0.03f);
        Item(items, PrimitiveType.Sphere, "бумажный комок", new Vector3(1.1f, 0.81f, -2.3f), new Vector3(0.09f, 0.09f, 0.09f), 5, 0.03f);
        Item(items, PrimitiveType.Cube, "тяжёлая книга", new Vector3(1.0f, 0.8f, -2.0f), new Vector3(0.24f, 0.07f, 0.18f), 1, 0.9f);

        // Предметы на полу.
        Item(items, PrimitiveType.Cube, "ящик", new Vector3(-0.5f, 0.16f, -1.0f), new Vector3(0.3f, 0.3f, 0.3f), 0, 2f);
        Item(items, PrimitiveType.Sphere, "большой мяч", new Vector3(0.3f, 0.14f, 1.6f), new Vector3(0.26f, 0.26f, 0.26f), 2, 0.3f);
        Item(items, PrimitiveType.Cube, "кубик", new Vector3(-3.8f, 0.09f, -2.4f), new Vector3(0.15f, 0.15f, 0.15f), 3, 0.2f);
        Item(items, PrimitiveType.Cube, "кубик", new Vector3(-3.5f, 0.09f, -2.7f), new Vector3(0.15f, 0.15f, 0.15f), 5, 0.2f);

        // --- Шкафы с дверцами (ПЗ 10–11, задание 1) ---
        Cabinet(furniture, items, "Cabinet_A", -3.2f);
        Cabinet(furniture, items, "Cabinet_B", 0.4f);

        // --- Входная дверь, вентилятор, жалюзи (ПЗ 10–11) ---
        BuildEntranceDoor(room);
        BuildFan(room);
        BuildWindowAndBlinds(room);

        // --- Портал, игрок, подсказки ---
        GameObject portal = Portal("Portal_ToCity", new Vector3(8.5f, 0f, 0f), 90f, CitySceneBuilder.SceneName, "FromRoom", C(255, 150, 60));
        TamePortalLight(portal);
        SpawnPoint("FromCity", new Vector3(6.8f, 0.05f, 0f), 270f);
        Spawn(PrefabFactory.Player, new Vector3(6.8f, 0.05f, 0f), 270f);

        Hint("ПЗ 8–11: комната",
            "Мышь — обзор,  WASD — ходьба,  Space — прыжок\n" +
            "E — взять предмет / положить, открыть дверь, выключатель, вентилятор\n" +
            "ЛКМ — бросить предмет\n" +
            "O — входная дверь,  P — дверцы шкафов\n" +
            "F — вентилятор,  B — повернуть рейки жалюзи,  N — поднять жалюзи\n" +
            "Столы и стулья двигаются, если идти на них\n" +
            "Оранжевый портал в прихожей — обратно в город");

        SaveScene(scene, SceneName);
    }

    private static void CreateMaterials()
    {
        wallMaterial = Mat("RoomWall", C(225, 215, 195));
        floorMaterial = Mat("RoomFloor", C(150, 110, 75));
        ceilingMaterial = Mat("RoomCeiling", C(240, 240, 240));
        wood = Mat("FurnitureWood", C(170, 125, 80));
        darkWood = Mat("FurnitureDarkWood", C(105, 75, 50));
        metal = Mat("RoomMetal", C(120, 125, 130));
        plastic = Mat("RoomPlastic", C(235, 235, 230));
        itemMaterials = new Material[]
        {
            Mat("Item_Red", C(205, 70, 60)),
            Mat("Item_Blue", C(60, 110, 200)),
            Mat("Item_Green", C(80, 170, 90)),
            Mat("Item_Yellow", C(235, 195, 60)),
            Mat("Item_Paper", C(240, 235, 220)),
            Mat("Item_Purple", C(150, 90, 180))
        };
        itemPhysics = PhysMat("ItemPhysics", 0.6f, 0.1f);
    }

    // ---------- Лампа портала ----------

    // ПЗ 8–9: лампа портала светит только в пределах самого портала (≈1.5 м). У общего Portal() она стоит за
    // плоскостью портала вплотную к задней стене прихожей и с range 7 м доставала через проём до стен и потолка
    // комнаты, особенно заметно при выключенном свете. Здесь она переносится перед порталом, range сокращается
    // до 1.2 м (до потолка 1.3 м, до боковых стен прихожей 2 м — не достаёт), пульсация слабее, тени мягкие —
    // сквозь стену не проходит. Свечение кольца и поверхности — эмиссия материалов, от лампы не зависит.
    private const float PortalLightRange = 1.2f;
    private const float PortalLightMin = 0.6f, PortalLightMax = 1.3f;

    private static void TamePortalLight(GameObject portal)
    {
        PortalEffect effect = portal != null ? portal.GetComponent<PortalEffect>() : null;
        if (effect == null || effect.glowLight == null) return;
        Light light = effect.glowLight;
        light.transform.localPosition = new Vector3(0f, 1.7f, -0.3f);   // перед поверхностью, со стороны прихожей
        light.range = PortalLightRange;
        light.intensity = PortalLightMax;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 1f;
        effect.minIntensity = PortalLightMin;
        effect.maxIntensity = PortalLightMax;
    }

    // ---------- Стены, пол, потолок ----------

    private static void BuildShell(Transform room)
    {
        Transform shell = Empty("Shell", room, Vector3.zero).transform;

        Box("Floor", shell, new Vector3(2f, -0.1f, 0f), new Vector3(15.4f, 0.2f, 9.4f), floorMaterial);
        Box("Ceiling", shell, new Vector3(2f, 3.1f, 0f), new Vector3(15.4f, 0.2f, 9.4f), ceilingMaterial);

        // Основная комната.
        Box("Wall_North", shell, new Vector3(0f, 1.5f, 4.1f), new Vector3(10.4f, 3f, 0.2f), wallMaterial);
        Box("Wall_South", shell, new Vector3(0f, 1.5f, -4.1f), new Vector3(10.4f, 3f, 0.2f), wallMaterial);
        Box("Wall_West", shell, new Vector3(-5.1f, 1.5f, 0f), new Vector3(0.2f, 3f, 8.4f), wallMaterial);

        // Восточная стена с дверным проёмом z ∈ [-0.5; 0.5], высота проёма 2.1.
        Box("Wall_East_A", shell, new Vector3(5.1f, 1.5f, -2.35f), new Vector3(0.2f, 3f, 3.7f), wallMaterial);
        Box("Wall_East_B", shell, new Vector3(5.1f, 1.5f, 2.35f), new Vector3(0.2f, 3f, 3.7f), wallMaterial);
        Box("Wall_East_Lintel", shell, new Vector3(5.1f, 2.55f, 0f), new Vector3(0.2f, 0.9f, 1.0f), wallMaterial);

        // Прихожая.
        Box("Hall_North", shell, new Vector3(7.2f, 1.5f, 2.1f), new Vector3(4.0f, 3f, 0.2f), wallMaterial);
        Box("Hall_South", shell, new Vector3(7.2f, 1.5f, -2.1f), new Vector3(4.0f, 3f, 0.2f), wallMaterial);
        Box("Hall_East", shell, new Vector3(9.3f, 1.5f, 0f), new Vector3(0.2f, 3f, 4.4f), wallMaterial);

        MakeStatic(shell.gameObject);
    }

    // ---------- Свет ----------

    private static void BuildCeilingLamps(Transform room, out Light[] lights, out Renderer[] renderers)
    {
        Material lampMaterial = Glow("CeilingLamp", C(255, 250, 235), new Color(1f, 0.95f, 0.8f));
        float[] xs = { -2.5f, 2.5f };
        lights = new Light[xs.Length];
        renderers = new Renderer[xs.Length];
        for (int i = 0; i < xs.Length; i++)
        {
            GameObject lamp = Cyl("CeilingLamp_" + i, room, new Vector3(xs[i], 2.96f, 0f), 0.7f, 0.08f, lampMaterial, ColNone);
            NoShadows(lamp);
            renderers[i] = lamp.GetComponent<Renderer>();
            lights[i] = PointLight("RoomLight_" + i, room, new Vector3(xs[i], 2.6f, 0f), new Color(1f, 0.96f, 0.88f), 1.3f, 10f);
            lights[i].shadows = LightShadows.Soft;
        }
    }

    // Выключатель на восточной стене рядом с дверью. Корень повёрнут так, что его ось Z смотрит в стену.
    private static void BuildLightSwitch(Transform room, Light[] lights, Renderer[] lampRenderers)
    {
        GameObject root = Empty("LightSwitch", room, new Vector3(4.985f, 1.35f, 1.1f));
        root.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);

        GameObject plate = Box("Plate", root.transform, Vector3.zero, new Vector3(0.18f, 0.24f, 0.03f), plastic);
        GameObject rockerPivot = Empty("RockerPivot", root.transform, new Vector3(0f, 0f, -0.02f));
        GameObject rocker = Box("Rocker", rockerPivot.transform, Vector3.zero, new Vector3(0.08f, 0.13f, 0.02f),
            Mat("SwitchRocker", C(200, 200, 195)), false);

        LightSwitch lightSwitch = root.AddComponent<LightSwitch>();
        lightSwitch.lights = lights;
        lightSwitch.lampRenderers = lampRenderers;
        lightSwitch.rocker = rockerPivot.transform;
        lightSwitch.highlightRenderers = new Renderer[] { plate.GetComponent<Renderer>(), rocker.GetComponent<Renderer>() };
        lightSwitch.ambientOn = new Color(0.42f, 0.42f, 0.45f);
        lightSwitch.ambientOff = new Color(0.05f, 0.05f, 0.07f);
    }

    // ---------- Мебель ----------

    // Стол: столешница и четыре ножки — один Rigidbody с несколькими Box-коллайдерами.
    // Наклон заморожен, поэтому стол скользит по полу, но не опрокидывается.
    private static void Table(Transform parent, string name, Vector3 position, float width, float depth)
    {
        const float height = 0.75f;
        GameObject root = Empty(name, parent, position);
        Transform t = root.transform;

        Box("Top", t, new Vector3(0f, height - 0.03f, 0f), new Vector3(width, 0.06f, depth), wood);
        float lx = width * 0.5f - 0.08f;
        float lz = depth * 0.5f - 0.08f;
        float legHeight = height - 0.06f;
        Box("Leg", t, new Vector3(lx, legHeight * 0.5f, lz), new Vector3(0.07f, legHeight, 0.07f), darkWood);
        Box("Leg", t, new Vector3(-lx, legHeight * 0.5f, lz), new Vector3(0.07f, legHeight, 0.07f), darkWood);
        Box("Leg", t, new Vector3(lx, legHeight * 0.5f, -lz), new Vector3(0.07f, legHeight, 0.07f), darkWood);
        Box("Leg", t, new Vector3(-lx, legHeight * 0.5f, -lz), new Vector3(0.07f, legHeight, 0.07f), darkWood);

        Rigidbody body = Body(root, 18f, 2f, 4f);
        body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
    }

    private static void Chair(Transform parent, Vector3 position, float rotationY)
    {
        GameObject root = Empty("Chair", parent, position);
        root.transform.localRotation = Quaternion.Euler(0f, rotationY, 0f);
        Transform t = root.transform;

        Box("Seat", t, new Vector3(0f, 0.45f, 0f), new Vector3(0.45f, 0.05f, 0.45f), wood);
        Box("Back", t, new Vector3(0f, 0.78f, -0.205f), new Vector3(0.45f, 0.6f, 0.04f), wood);
        float l = 0.19f;
        Box("Leg", t, new Vector3(l, 0.2125f, l), new Vector3(0.04f, 0.425f, 0.04f), darkWood);
        Box("Leg", t, new Vector3(-l, 0.2125f, l), new Vector3(0.04f, 0.425f, 0.04f), darkWood);
        Box("Leg", t, new Vector3(l, 0.2125f, -l), new Vector3(0.04f, 0.425f, 0.04f), darkWood);
        Box("Leg", t, new Vector3(-l, 0.2125f, -l), new Vector3(0.04f, 0.425f, 0.04f), darkWood);

        Rigidbody body = Body(root, 5f, 1.5f, 4f);
        body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
    }

    // Мелкий предмет: Rigidbody + Pickable. Для цилиндра — выпуклый MeshCollider.
    private static GameObject Item(Transform parent, PrimitiveType type, string itemName, Vector3 position,
        Vector3 scale, int materialIndex, float mass)
    {
        GameObject go;
        Material material = itemMaterials[materialIndex % itemMaterials.Length];
        if (type == PrimitiveType.Cylinder)
        {
            go = Cyl("Item_" + itemName, parent, position, scale.x, scale.y * 2f, material, ColConvex);
        }
        else if (type == PrimitiveType.Sphere)
        {
            go = Sph("Item_" + itemName, parent, position, scale.x, material);
        }
        else
        {
            go = Box("Item_" + itemName, parent, position, scale, material);
        }
        go.GetComponent<Collider>().sharedMaterial = itemPhysics;

        Rigidbody body = Body(go, mass, 0.05f, 0.4f);
        body.collisionDetectionMode = CollisionDetectionMode.Continuous; // мелкие предметы не пролетают сквозь стены при броске

        Pickable pickable = go.AddComponent<Pickable>();
        pickable.itemName = itemName;
        return go;
    }

    // Шкаф у северной стены, открытой стороной в комнату (к -Z). Корпус неподвижен,
    // две дверцы на петлях (DoorController), внутри — зона CabinetZone и предметы на полках.
    private static void Cabinet(Transform furniture, Transform items, string name, float centerX)
    {
        const float cz = 3.72f;      // центр шкафа по Z (глубина 0.5, задняя стенка у стены)
        const float width = 1.2f;
        const float height = 2.0f;
        const float depth = 0.5f;
        const float panel = 0.04f;

        GameObject root = Empty(name, furniture, new Vector3(centerX, 0f, cz));
        Transform t = root.transform;

        Box("Back", t, new Vector3(0f, height * 0.5f, depth * 0.5f - panel * 0.5f), new Vector3(width, height, panel), darkWood);
        Box("SideLeft", t, new Vector3(-width * 0.5f + panel * 0.5f, height * 0.5f, 0f), new Vector3(panel, height, depth), wood);
        Box("SideRight", t, new Vector3(width * 0.5f - panel * 0.5f, height * 0.5f, 0f), new Vector3(panel, height, depth), wood);
        Box("Top", t, new Vector3(0f, height - panel * 0.5f, 0f), new Vector3(width, panel, depth), wood);
        Box("Bottom", t, new Vector3(0f, panel * 0.5f, 0f), new Vector3(width, panel, depth), wood);
        float[] shelfY = { 0.7f, 1.35f };
        for (int i = 0; i < shelfY.Length; i++)
        {
            Box("Shelf", t, new Vector3(0f, shelfY[i], 0f), new Vector3(width - panel * 2f, 0.03f, depth - panel), wood);
        }
        MakeStatic(root);

        // Дверцы: петля — пустой объект на внешнем ребре, створка — дочерний куб.
        float doorWidth = width * 0.5f - 0.005f;
        float doorHeight = height - 0.04f;
        float hingeZ = -depth * 0.5f - 0.015f;
        DoorController left = CabinetDoor(furniture, name + "_DoorLeft", new Vector3(centerX - width * 0.5f, 0f, cz + hingeZ), doorWidth, doorHeight, 1f);
        DoorController right = CabinetDoor(furniture, name + "_DoorRight", new Vector3(centerX + width * 0.5f, 0f, cz + hingeZ), doorWidth, doorHeight, -1f);

        GameObject zoneObject = Empty(name + "_Zone", furniture, new Vector3(centerX, height * 0.5f, cz));
        CabinetZone zone = zoneObject.AddComponent<CabinetZone>();
        zone.doors = new DoorController[] { left, right };
        zone.size = new Vector3(width - panel * 2f, height - panel * 2f, depth - panel);

        // Предметы на дне и на полках.
        Item(items, PrimitiveType.Cube, "коробка", new Vector3(centerX - 0.25f, panel + 0.11f, cz), new Vector3(0.25f, 0.2f, 0.2f), 0, 0.5f);
        Item(items, PrimitiveType.Sphere, "мяч", new Vector3(centerX + 0.25f, panel + 0.1f, cz), new Vector3(0.18f, 0.18f, 0.18f), 2, 0.15f);
        Item(items, PrimitiveType.Cylinder, "банка", new Vector3(centerX - 0.3f, shelfY[0] + 0.09f, cz), new Vector3(0.1f, 0.07f, 0.1f), 3, 0.3f);
        Item(items, PrimitiveType.Cylinder, "банка", new Vector3(centerX, shelfY[0] + 0.09f, cz), new Vector3(0.1f, 0.07f, 0.1f), 1, 0.3f);
        Item(items, PrimitiveType.Cube, "книга", new Vector3(centerX + 0.3f, shelfY[0] + 0.13f, cz), new Vector3(0.05f, 0.22f, 0.16f), 5, 0.4f);
        Item(items, PrimitiveType.Cube, "шкатулка", new Vector3(centerX - 0.2f, shelfY[1] + 0.08f, cz), new Vector3(0.2f, 0.12f, 0.15f), 3, 0.4f);
        Item(items, PrimitiveType.Sphere, "шар", new Vector3(centerX + 0.25f, shelfY[1] + 0.08f, cz), new Vector3(0.12f, 0.12f, 0.12f), 0, 0.2f);
    }

    // side = +1 — левая створка (петля слева, открывается на +100°), -1 — правая.
    private static DoorController CabinetDoor(Transform parent, string name, Vector3 hingePosition,
        float doorWidth, float doorHeight, float side)
    {
        GameObject hinge = Empty(name, parent, hingePosition);
        Box("Panel", hinge.transform, new Vector3(side * doorWidth * 0.5f, doorHeight * 0.5f + 0.02f, 0f),
            new Vector3(doorWidth, doorHeight, 0.03f), wood);
        Box("Handle", hinge.transform, new Vector3(side * (doorWidth - 0.06f), 1.0f, -0.03f),
            new Vector3(0.03f, 0.16f, 0.03f), metal, false);
        KinematicBody(hinge);

        DoorController door = hinge.AddComponent<DoorController>();
        door.openAngle = 100f * side;
        door.hotkey = KeyCode.P;
        door.doorName = "дверца шкафа";
        door.smoothTime = 0.3f;
        return door;
    }

    // ---------- Входная дверь ----------

    private static void BuildEntranceDoor(Transform room)
    {
        // Петля на косяке z = -0.5, створка тянется к +Z и открывается внутрь комнаты (к -X).
        GameObject hinge = Empty("EntranceDoor", room, new Vector3(5.1f, 0f, -0.5f));
        Box("Panel", hinge.transform, new Vector3(0f, 1.05f, 0.5f), new Vector3(0.08f, 2.1f, 1.0f), darkWood);
        Box("HandleIn", hinge.transform, new Vector3(-0.07f, 1.05f, 0.88f), new Vector3(0.06f, 0.05f, 0.14f), metal, false);
        Box("HandleOut", hinge.transform, new Vector3(0.07f, 1.05f, 0.88f), new Vector3(0.06f, 0.05f, 0.14f), metal, false);
        KinematicBody(hinge);

        DoorController door = hinge.AddComponent<DoorController>();
        door.openAngle = -95f;
        door.hotkey = KeyCode.O;
        door.doorName = "входная дверь";
    }

    // ---------- Вентилятор ----------

    private static void BuildFan(Transform room)
    {
        // Собран «лицом» к +Z и повёрнут так, чтобы дуть вдоль -X — через стол с лёгкими предметами.
        GameObject root = Empty("Fan", room, new Vector3(3.7f, 0f, -2.2f));
        root.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        Transform t = root.transform;

        Cyl("Base", t, new Vector3(0f, 0.02f, 0f), 0.5f, 0.04f, metal, ColBox);
        Cyl("Pole", t, new Vector3(0f, 0.5f, 0f), 0.06f, 0.92f, metal, ColCapsule);
        Box("Motor", t, new Vector3(0f, 1.0f, 0f), new Vector3(0.18f, 0.18f, 0.22f), plastic);

        GameObject blades = Empty("Blades", t, new Vector3(0f, 1.0f, 0.14f));
        Material bladeMaterial = Mat("FanBlade", C(90, 150, 200));
        for (int i = 0; i < 3; i++)
        {
            Quaternion rotation = Quaternion.Euler(0f, 0f, 120f * i);
            GameObject blade = Box("Blade" + i, blades.transform, rotation * new Vector3(0f, 0.17f, 0f),
                new Vector3(0.09f, 0.3f, 0.012f), bladeMaterial, false);
            blade.transform.localRotation = rotation;
        }
        GameObject airOrigin = Empty("AirOrigin", t, new Vector3(0f, 1.0f, 0.2f));

        FanController fan = root.AddComponent<FanController>();
        fan.blades = blades.transform;
        fan.airOrigin = airOrigin.transform;
        fan.hotkey = KeyCode.F;
    }

    // ---------- Окно и жалюзи ----------

    private static void BuildWindowAndBlinds(Transform room)
    {
        Material sky = Glow("WindowSky", C(170, 210, 250), new Color(0.75f, 0.9f, 1.1f));
        Material frame = Mat("WindowFrame", C(245, 245, 245));
        Material slatMaterial = Mat("BlindSlat", C(215, 205, 185));

        // Окно на западной стене (внутренняя грань x = -5): светящаяся панель «неба» и рама.
        Transform window = Empty("Window", room, new Vector3(-4.98f, 1.6f, 0f)).transform;
        GameObject pane = Box("Sky", window, Vector3.zero, new Vector3(0.02f, 1.4f, 2.0f), sky, false);
        NoShadows(pane);
        Box("FrameTop", window, new Vector3(0.01f, 0.74f, 0f), new Vector3(0.06f, 0.08f, 2.16f), frame, false);
        Box("FrameBottom", window, new Vector3(0.03f, -0.74f, 0f), new Vector3(0.14f, 0.08f, 2.16f), frame, false);
        Box("FrameLeft", window, new Vector3(0.01f, 0f, -1.04f), new Vector3(0.06f, 1.4f, 0.08f), frame, false);
        Box("FrameRight", window, new Vector3(0.01f, 0f, 1.04f), new Vector3(0.06f, 1.4f, 0.08f), frame, false);

        // «Солнечный» свет из окна: его яркость меняет BlindsController.
        Light sun = SpotLight("WindowSun", room, new Vector3(-4.7f, 2.4f, 0f), new Vector3(38f, 90f, 0f),
            new Color(1f, 0.93f, 0.8f), 1.8f, 12f, 95f);

        // Жалюзи: корень у верхней кромки окна, повёрнут так, что рейки (вдоль локальной X) идут вдоль стены.
        GameObject blinds = Empty("Blinds", room, new Vector3(-4.9f, 2.3f, 0f));
        blinds.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        Box("Cornice", blinds.transform, new Vector3(0f, 0.04f, 0f), new Vector3(2.04f, 0.05f, 0.12f), frame, false);

        List<Transform> slats = new List<Transform>();
        for (int i = 0; i < 13; i++)
        {
            GameObject slat = Box("Slat" + i, blinds.transform, new Vector3(0f, -0.115f * i, 0f),
                new Vector3(1.98f, 0.006f, 0.105f), slatMaterial, false);
            slats.Add(slat.transform);
        }

        BlindsController controller = blinds.AddComponent<BlindsController>();
        controller.slats = slats.ToArray();
        controller.sunLight = sun;
        controller.tiltKey = KeyCode.B;
        controller.raiseKey = KeyCode.N;
    }
}
