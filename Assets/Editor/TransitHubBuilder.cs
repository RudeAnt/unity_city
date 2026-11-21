using System.Collections.Generic;
using UnityEngine;
using static BuildKit;

// Editor-инструмент, ПЗ 6–7 (задание 2): подъезды к вокзалу и аэродрому. Дорога x = +40 за перекрёстком (40; −40)
// продолжается на юг к привокзальной площади: асфальт перед платформой с парковкой (15 мест), разворотом
// у здания вокзала и тротуарами с бордюрами вдоль подъезда и платформы. Аэродром устроен так же, но повёрнут
// на 180° вокруг центра города: дорога x = −40 за перекрёстком (−40; 40) ведёт к площади у терминала, за ним
// забор лётного поля с воротами. Указатели (столб, синяя табличка, пиктограмма) стоят у перекрёстков и у парковки.
// Координаты задаются для вокзала (sign = +1); для аэродрома sign = −1 переворачивает x и z.
public static class TransitHubBuilder
{
    public const float ForecourtX0 = -28f, ForecourtX1 = 46f;      // площадь перед вокзалом (для sign = +1)
    public const float ForecourtZ0 = -112f, ForecourtZ1 = -100f;
    public const float InLaneZ = -106.75f, OutLaneZ = -110.25f;     // полоса «к вокзалу» (на запад) и «обратно»
    public const float ParkingX0 = -8f, ParkingDepth = 5f, BayWidth = 2.5f;
    public const int Bays = 15;
    public const float EntranceX = 0f;                              // вход: пандус платформы / двери терминала
    public const float FrontWalkZ = -113.15f;                       // середина плиточной части тротуара у входа

    private static readonly string[] ParkedCars = { "sedan", "suv", "hatchback-sports", "taxi", "sedan", "suv" };
    private static readonly int[] ParkedBays = { 1, 3, 4, 8, 11, 13 };

    // Перевод координаты вокзала в мировую (для аэродрома — поворот на 180°).
    public static Vector3 P(int sign, float x, float y, float z) { return new Vector3(sign * x, y, sign * z); }

    // Точки, у которых не ставятся фонари и урны кварталов (указатели).
    public static List<Vector3> SignPoints()
    {
        List<Vector3> points = new List<Vector3>();
        foreach (int sign in new[] { 1, -1 })
        {
            points.Add(P(sign, 33.5f, 0f, -20.5f));
            points.Add(P(sign, 20.5f, 0f, -46.5f));
            points.Add(P(sign, 31f, 0f, -99.5f));
        }
        return points;
    }

    public static void Build(int sign, Transform parent, Material asphalt, Material line)
    {
        string label = sign > 0 ? "Station" : "Airport";
        Transform root = Empty(label + "Access", parent, Vector3.zero).transform;

        // Асфальт площади (без коллайдера: колёса и игрок стоят на земле y = 0, как на остальных дорогах).
        Rect r = Area(sign, ForecourtX0, ForecourtX1, ForecourtZ0, ForecourtZ1);
        Box("Forecourt", root, new Vector3(r.center.x, 0.01f, r.center.y), new Vector3(r.width, 0.04f, r.height), asphalt, false);

        BuildSidewalks(sign, root);
        BuildMarkings(sign, root, line);
        BuildParkedCars(sign, root);
        BuildSigns(sign, root);
        if (sign < 0) BuildTerminal(root);
    }

    private static Rect Area(int sign, float x0, float x1, float z0, float z1)
    {
        float ax = sign * x0, bx = sign * x1, az = sign * z0, bz = sign * z1;
        return Rect.MinMaxRect(Mathf.Min(ax, bx), Mathf.Min(az, bz), Mathf.Max(ax, bx), Mathf.Max(az, bz));
    }

    // Плита для вокзала; для аэродрома прямоугольник и стороны поворачиваются на 180° (юг ↔ север, запад ↔ восток).
    private static SidewalkSlab Slab(int sign, string name, float x0, float x1, float z0, float z1)
    {
        Rect r = Area(sign, x0, x1, z0, z1);
        return new SidewalkSlab(name, r.xMin, r.xMax, r.yMin, r.yMax) { band = 3f, interior = SidewalkSlab.Tiles };
    }

    private static int Side(int sign, int side) { return sign > 0 ? side : (side + 2) % 4; }

    private static Vector2 Range(int sign, float a, float b) { return sign > 0 ? new Vector2(a, b) : new Vector2(-b, -a); }

    private static void BuildSidewalks(int sign, Transform root)
    {
        // Вдоль подъезда с востока: x 46…49 от квартала до угла у платформы.
        SidewalkSlab side = Slab(sign, "AccessSide", 46f, 49f, -114f, -100f);
        AddRoad(side, sign, 3, -112.3f, -100f);
        side.Edge(Side(sign, 1)).Edge(Side(sign, 0));
        // Перед входом: z −114…−112, от западной полосы до подъезда.
        SidewalkSlab front = Slab(sign, "Front", -31f, 46f, -114f, -112f);
        AddRoad(front, sign, 2, -28.3f, 46f);
        front.Edge(Side(sign, 0)).Edge(Side(sign, 3));
        // Западный край площади (у разворота).
        SidewalkSlab west = Slab(sign, "West", -31f, -28f, -112f, -100f);
        AddRoad(west, sign, 1, -112.3f, -100f);
        west.Edge(Side(sign, 3));

        List<Vector3> keepOut = SignPoints();
        keepOut.Add(P(sign, EntranceX, 0f, FrontWalkZ));   // у входа — без фонаря
        foreach (SidewalkSlab slab in new[] { side, front, west })
        {
            Transform t = Empty(slab.name, root, Vector3.zero).transform;
            SidewalkBuilder.Build(slab, t);
            SidewalkBuilder.Furniture(slab, t, 15f, keepOut, 2.5f);
        }
    }

    private static void AddRoad(SidewalkSlab slab, int sign, int side, float a, float b)
    {
        Vector2 range = Range(sign, a, b);
        slab.Road(Side(sign, side), range.x, range.y);
    }

    // Разметка: разделительная полос площади, кромка у тротуара, места парковки, осевая подъезда.
    private static void BuildMarkings(int sign, Transform root, Material line)
    {
        MeshBatch b = new MeshBatch(1);
        float mid = (InLaneZ + OutLaneZ) * 0.5f;
        DashedX(b, sign, ParkingX0, 31f, mid);
        LineX(b, sign, -24f, 34f, ForecourtZ0 + 0.4f);
        LineZ(b, sign, ForecourtZ0 + 0.4f, ForecourtZ1, ForecourtX1 - 0.4f);
        float bayFront = ForecourtZ1 - ParkingDepth;
        LineX(b, sign, ParkingX0, ParkingX0 + Bays * BayWidth, bayFront, 0.12f);
        for (int k = 0; k <= Bays; k++) LineZ(b, sign, bayFront, ForecourtZ1 - 0.3f, ParkingX0 + k * BayWidth, 0.12f);
        // Осевая подъезда продолжает осевую дороги x = 40 до площади.
        for (float z = ForecourtZ1 - 1f; z > ForecourtZ1 - 5f; z -= 8f) LineZ(b, sign, z - 3f, z, 40f);
        b.Bake("Markings", root, new[] { line });
    }

    private static void LineX(MeshBatch b, int sign, float x0, float x1, float z, float width = RoadMarkings.LineWidth)
    {
        RoadMarkings.LineX(b, sign * x0, sign * x1, sign * z, width);
    }

    private static void LineZ(MeshBatch b, int sign, float z0, float z1, float x, float width = RoadMarkings.LineWidth)
    {
        RoadMarkings.LineZ(b, sign * z0, sign * z1, sign * x, width);
    }

    private static void DashedX(MeshBatch b, int sign, float x0, float x1, float z)
    {
        Vector2 range = Range(sign, x0, x1);
        RoadMarkings.Dashed(b, false, range.x, range.y, sign * z, RoadMarkings.LineWidth, 2f, 3f);
    }

    // Несколько машин на парковке (модели Kenney, BoxCollider по габаритам) — носом к тротуару.
    private static void BuildParkedCars(int sign, Transform root)
    {
        Transform parking = Empty("ParkedCars", root, Vector3.zero).transform;
        for (int i = 0; i < ParkedBays.Length; i++)
        {
            string path = "kenney_car-kit/Models/FBX format/" + ParkedCars[i] + ".fbx";
            Vector3 size = ModelSize(path);
            if (size.z < 0.01f) continue;
            float x = ParkingX0 + (ParkedBays[i] + 0.5f) * BayWidth;
            Bounds bounds;
            GameObject car = Model(path, "ParkedCar", parking, P(sign, x, 0f, -102.8f), 4.2f / Mathf.Max(size.z, size.x), out bounds);
            if (car == null) continue;
            car.transform.rotation = Quaternion.Euler(0f, sign > 0 ? 0f : 180f, 0f);
            BoxCollider col = car.AddComponent<BoxCollider>();
            col.center = bounds.center;
            col.size = bounds.size;
        }
    }

    // Указатели: «прямо» — у правого края полосы перед перекрёстком на пути к цели, «направо» — для поворота
    // с поперечной дороги, «P» — у въезда на площадь. Табличка смотрит на подъезжающих.
    private static void BuildSigns(int sign, Transform root)
    {
        float turn = sign > 0 ? 0f : 180f;
        float h = SidewalkSlab.Height;
        List<Vector3> points = SignPoints();
        int o = sign > 0 ? 0 : 3;
        SidewalkBuilder.Instance(sign > 0 ? StreetPrefabs.SignStationAhead : StreetPrefabs.SignAirportAhead, root,
            points[o] + Vector3.up * h, Quaternion.Euler(0f, turn, 0f)).name = "Sign_" + (sign > 0 ? "Station" : "Airport") + "_Ahead";
        SidewalkBuilder.Instance(sign > 0 ? StreetPrefabs.SignStationRight : StreetPrefabs.SignAirportRight, root,
            points[o + 1] + Vector3.up * h, Quaternion.Euler(0f, turn - 90f, 0f)).name = "Sign_" + (sign > 0 ? "Station" : "Airport") + "_Right";
        SidewalkBuilder.Instance(StreetPrefabs.SignParking, root,
            points[o + 2] + Vector3.up * h, Quaternion.Euler(0f, turn + 90f, 0f)).name = "Sign_" + (sign > 0 ? "Station" : "Airport") + "_Parking";
    }

    // Терминал аэропорта за тротуаром у входа, навес над дверями, забор лётного поля с воротами и будкой охраны.
    private static void BuildTerminal(Transform root)
    {
        Transform t = Empty("Terminal", root, Vector3.zero).transform;
        Material wall = Mat("TerminalWall", C(205, 210, 215));
        Material glass = Mat("WindowBand", C(60, 85, 110));
        Material metal = Mat("Metal", C(90, 95, 100));
        Material door = Mat("TerminalDoor", C(35, 45, 55));
        const float front = 114f;
        Box("TerminalBuilding", t, new Vector3(0f, 4f, front + 5.5f), new Vector3(28f, 8f, 11f), wall);
        Box("TerminalGlass", t, new Vector3(0f, 4.2f, front + 5.5f), new Vector3(28.08f, 2.4f, 11.08f), glass, false);
        Box("TerminalRoof", t, new Vector3(0f, 8.2f, front + 5.5f), new Vector3(29f, 0.4f, 12f), metal, false);
        Box("TerminalCanopy", t, new Vector3(0f, 3.4f, front - 1.2f), new Vector3(10f, 0.2f, 2.4f), metal, false);
        Box("TerminalDoors", t, new Vector3(0f, 1.45f, front - 0.03f), new Vector3(4f, 2.6f, 0.08f), door, false);

        // Забор лётного поля (z = 128) с проёмом ворот x 16…24: столбы, две жерди и сетка — один меш на всё.
        Material fence = Mat("AirfieldFence", C(150, 155, 160));
        const float fenceZ = 128f, gate0 = 16f, gate1 = 24f, west = -160f, east = 160f;
        MeshBatch b = new MeshBatch(1);
        Matrix4x4 m = Matrix4x4.identity;
        foreach (Vector2 run in new[] { new Vector2(west, gate0), new Vector2(gate1, east) })
        {
            for (float x = run.x; x <= run.y + 0.01f; x += 4f) b.Box(0, m, new Vector3(x, 1f, fenceZ), new Vector3(0.08f, 2f, 0.08f));
            float cx = (run.x + run.y) * 0.5f, len = run.y - run.x;
            b.Box(0, m, new Vector3(cx, 1.95f, fenceZ), new Vector3(len, 0.06f, 0.06f));
            b.Box(0, m, new Vector3(cx, 0.35f, fenceZ), new Vector3(len, 0.06f, 0.06f));
            b.Box(0, m, new Vector3(cx, 1.15f, fenceZ), new Vector3(len, 1.5f, 0.02f));
            GameObject col = Empty("FenceCollider", t, new Vector3(cx, 1f, fenceZ));
            col.AddComponent<BoxCollider>().size = new Vector3(len, 2f, 0.2f);
        }
        b.Bake("AirfieldFence", t, new[] { fence });

        Material stripe = Mat("GateStripe", C(230, 200, 60));
        Box("GatePostW", t, new Vector3(gate0, 1.2f, fenceZ), new Vector3(0.3f, 2.4f, 0.3f), stripe);
        Box("GatePostE", t, new Vector3(gate1, 1.2f, fenceZ), new Vector3(0.3f, 2.4f, 0.3f), stripe);
        Box("GateLeafW", t, new Vector3((gate0 * 3f + gate1) * 0.25f, 1.05f, fenceZ), new Vector3(3.8f, 1.8f, 0.08f), metal);
        Box("GateLeafE", t, new Vector3((gate0 + gate1 * 3f) * 0.25f, 1.05f, fenceZ), new Vector3(3.8f, 1.8f, 0.08f), metal);
        Box("GuardBooth", t, new Vector3(gate1 + 3f, 1.25f, fenceZ - 2.5f), new Vector3(2f, 2.5f, 2f), wall);
        Box("GuardBoothWindow", t, new Vector3(gate1 + 3f, 1.6f, fenceZ - 2.5f), new Vector3(2.04f, 0.7f, 2.04f), glass, false);
        // Служебная площадка между тротуаром и воротами.
        Material asphalt = Mat("Asphalt", C(55, 57, 62));
        Box("GateApron", t, new Vector3((gate0 + gate1) * 0.5f, 0.01f, (front + fenceZ) * 0.5f), new Vector3(gate1 - gate0 + 2f, 0.04f, fenceZ - front), asphalt, false);
    }
}
