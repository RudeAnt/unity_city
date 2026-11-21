using UnityEngine;
using static BuildKit;

// Editor-инструмент, ПЗ 6–7 (задание 2): железная дорога у вокзала. Ось пути — WaypointPath: прямой участок
// вдоль платформы (z = TrackZ) и по краям плавные изгибы на юг, за город. Вдоль оси строятся меши: щебёночная
// призма (трапеция), шпалы через 0.6 м и два рельса с подошвой — кусками по 60 м (один рендерер на кусок).
// На платформе: жёлтая линия безопасности у края, навес на стойках с балками и лампами, скамьи.
public static class RailwayBuilder
{
    public const float TrackZ = -125f;        // ось пути у платформы
    public const float RailTop = 0.56f;       // высота головки рельса над землёй
    public const float Gauge = 1.52f;         // расстояние между осями рельсов, м
    public const float PlatformTop = 0.9f;
    public const float PlatformEdgeZ = TrackZ + 2f;

    private const float BallastTop = 0.28f, BallastTopHalf = 1.45f, BallastBottomHalf = 2.0f;
    private const float SleeperStep = 0.6f, SleeperY0 = 0.26f, SleeperY1 = 0.42f;
    private const float ChunkLength = 60f, Step = 1f;

    // Контрольные точки оси: изгибы начинаются за 150 м от вокзала, концы пути — у края земли (x = ±352).
    private static readonly Vector2[] Points =
    {
        new Vector2(-352f, -170f), new Vector2(-240f, -170f), new Vector2(-150f, TrackZ),
        new Vector2(150f, TrackZ), new Vector2(240f, -170f), new Vector2(352f, -170f),
    };

    public static WaypointPath Track { get; private set; }

    public static void BuildTrack(Transform parent)
    {
        Material gravel = Mat("Gravel", C(110, 105, 100));
        Material sleeper = Mat("Sleeper", C(105, 85, 65));
        Material rail = Mat("RailSteel", C(125, 120, 115));
        rail.SetFloat("_Metallic", 0.6f);
        rail.SetFloat("_Glossiness", 0.45f);

        Transform root = Empty("Railway", parent, Vector3.zero).transform;
        GameObject pathObject = Empty("TrackPath", root, Vector3.zero);
        WaypointPath path = pathObject.AddComponent<WaypointPath>();
        path.points = new Transform[Points.Length];
        for (int i = 0; i < Points.Length; i++)
        {
            path.points[i] = Empty("P" + i, pathObject.transform, new Vector3(Points[i].x, RailTop, Points[i].y)).transform;
        }
        path.cornerRadius = 44f;
        path.cornerSegments = 16;
        path.gizmoColor = new Color(0.9f, 0.5f, 0.2f);
        path.Build();
        Track = path;

        Material[] materials = { gravel, sleeper, rail };
        int chunk = 0;
        for (float s0 = 0f; s0 < path.Length; s0 += ChunkLength, chunk++)
        {
            float s1 = Mathf.Min(path.Length, s0 + ChunkLength);
            MeshBatch batch = new MeshBatch(3);
            Ballast(batch, path, s0, s1);
            for (float s = s0 + SleeperStep * 0.5f; s < s1; s += SleeperStep) Sleeper(batch, path, s);
            Rail(batch, path, s0, s1, -Gauge * 0.5f);
            Rail(batch, path, s0, s1, Gauge * 0.5f);
            batch.Bake("Track_" + chunk, root, materials);
        }
    }

    // Точка профиля: x — поперёк пути (вправо по ходу), y — над землёй.
    private static Vector3 At(WaypointPath path, float s, float x, float y)
    {
        Vector3 p = path.GetPoint(s);
        Vector3 right = Vector3.Cross(Vector3.up, path.GetDirection(s)).normalized;
        return new Vector3(p.x, 0f, p.z) + right * x + Vector3.up * y;
    }

    private static Vector3 Right(WaypointPath path, float s)
    {
        return Vector3.Cross(Vector3.up, path.GetDirection(s)).normalized;
    }

    // Протягивает отрезок профиля (x0, y0)–(x1, y1) вдоль пути полосой; normal — нормаль в плоскости профиля.
    private static void Strip(MeshBatch batch, int sub, WaypointPath path, float s0, float s1,
        float x0, float y0, float x1, float y1, Vector2 normal)
    {
        float width = new Vector2(x1 - x0, y1 - y0).magnitude;
        for (float a = s0; a < s1 - 0.001f; a += Step)
        {
            float b = Mathf.Min(s1, a + Step);
            Vector3 hint = Right(path, a) * normal.x + Vector3.up * normal.y;
            batch.Quad(sub, At(path, a, x0, y0), At(path, a, x1, y1), At(path, b, x1, y1), At(path, b, x0, y0),
                new Vector2(a * 0.5f, 0f), new Vector2(a * 0.5f, width), new Vector2(b * 0.5f, width), new Vector2(b * 0.5f, 0f), hint);
        }
    }

    // Щебёночная призма: верх и два откоса.
    private static void Ballast(MeshBatch batch, WaypointPath path, float s0, float s1)
    {
        Strip(batch, 0, path, s0, s1, -BallastTopHalf, BallastTop, BallastTopHalf, BallastTop, Vector2.up);
        Strip(batch, 0, path, s0, s1, -BallastBottomHalf, 0f, -BallastTopHalf, BallastTop, new Vector2(-1f, 2f).normalized);
        Strip(batch, 0, path, s0, s1, BallastTopHalf, BallastTop, BallastBottomHalf, 0f, new Vector2(1f, 2f).normalized);
    }

    // Шпала 2.6 × 0.16 × 0.24 м поперёк пути, слегка утоплена в щебень.
    private static void Sleeper(MeshBatch batch, WaypointPath path, float s)
    {
        Vector3 p = path.GetPoint(s);
        Matrix4x4 m = Matrix4x4.TRS(new Vector3(p.x, (SleeperY0 + SleeperY1) * 0.5f, p.z),
            Quaternion.LookRotation(path.GetDirection(s), Vector3.up), Vector3.one);
        batch.Box(1, m, Vector3.zero, new Vector3(2.6f, SleeperY1 - SleeperY0, 0.24f), 1f);
    }

    // Рельс: подошва 0.14 × 0.025 м и шейка с головкой 0.07 × 0.115 м, верх — RailTop.
    private static void Rail(MeshBatch batch, WaypointPath path, float s0, float s1, float x)
    {
        float foot = SleeperY1 + 0.025f;
        Strip(batch, 2, path, s0, s1, x - 0.07f, foot, x + 0.07f, foot, Vector2.up);
        Strip(batch, 2, path, s0, s1, x - 0.07f, SleeperY1, x - 0.07f, foot, Vector2.left);
        Strip(batch, 2, path, s0, s1, x + 0.07f, foot, x + 0.07f, SleeperY1, Vector2.right);
        Strip(batch, 2, path, s0, s1, x - 0.035f, RailTop, x + 0.035f, RailTop, Vector2.up);
        Strip(batch, 2, path, s0, s1, x - 0.035f, foot, x - 0.035f, RailTop, Vector2.left);
        Strip(batch, 2, path, s0, s1, x + 0.035f, RailTop, x + 0.035f, foot, Vector2.right);
    }

    // Платформа: линия безопасности, светлый край, навес с балками и лампами, скамьи под навесом.
    public static void BuildPlatform(Transform station, Material metal)
    {
        Material yellow = Mat("SafetyYellow", C(240, 200, 40));
        Material edge = Mat("PlatformEdge", C(205, 205, 200));
        Material roof = Mat("CanopyRoof", C(70, 90, 105));
        Material fascia = Mat("CanopyFascia", C(200, 200, 195));
        Material lamp = Glow("CanopyLamp", C(255, 245, 225), new Color(1f, 0.92f, 0.75f));
        Material wood = Mat("BenchWood", C(140, 100, 65));   // тот же материал, что у скамеек площади

        Transform root = Empty("PlatformDetails", station, Vector3.zero).transform;
        float y = PlatformTop + 0.006f;
        Box("PlatformEdge", root, new Vector3(0f, y, PlatformEdgeZ + 0.2f), new Vector3(72f, 0.012f, 0.4f), edge, false);
        Box("SafetyLine", root, new Vector3(0f, y + 0.001f, PlatformEdgeZ + 0.65f), new Vector3(72f, 0.012f, 0.2f), yellow, false);

        // Навес: x −6.5…34.5, стойки в ряд у задней стороны (z = TrackZ + 6.8), крыша с уклоном назад.
        Transform canopy = Empty("Canopy", root, Vector3.zero).transform;
        const float cx = 14f, length = 41f, top = 4.25f;
        float postZ = TrackZ + 6.8f;
        GameObject slab = Box("CanopyRoof", canopy, new Vector3(cx, top + 0.15f, TrackZ + 5f), new Vector3(length, 0.12f, 5.8f), roof, false);
        slab.transform.localRotation = Quaternion.Euler(-3f, 0f, 0f);
        Box("CanopyFasciaFront", canopy, new Vector3(cx, top + 0.15f, TrackZ + 2.15f), new Vector3(length + 0.2f, 0.5f, 0.1f), fascia, false);
        Box("CanopyFasciaBack", canopy, new Vector3(cx, top + 0.4f, TrackZ + 7.85f), new Vector3(length + 0.2f, 0.4f, 0.1f), fascia, false);
        Box("CanopyBeam", canopy, new Vector3(cx, top - 0.05f, postZ), new Vector3(length, 0.3f, 0.25f), metal, false);
        for (int i = 0; i < 4; i++)
        {
            float x = -3f + i * 11f;
            Cyl("CanopyPost", canopy, new Vector3(x, 2.5f, postZ), 0.25f, 3.3f, metal, ColCapsule);
            Box("CanopyRib", canopy, new Vector3(x, top + 0.02f, TrackZ + 5f), new Vector3(0.18f, 0.26f, 5.6f), metal, false);
            Box("CanopyLamp", canopy, new Vector3(x + 5.5f, top - 0.04f, TrackZ + 4.2f), new Vector3(1.4f, 0.06f, 0.22f), lamp, false);
        }

        // Скамьи между стойками, лицом к пути.
        for (int i = 0; i < 3; i++)
        {
            Bench(root, new Vector3(2.5f + i * 11f, PlatformTop, TrackZ + 6.75f), wood, metal);
        }
    }

    private static void Bench(Transform parent, Vector3 position, Material wood, Material metal)
    {
        Transform bench = Empty("Bench", parent, position).transform;
        Box("Seat", bench, new Vector3(0f, 0.45f, 0f), new Vector3(2f, 0.06f, 0.45f), wood);
        GameObject back = Box("Back", bench, new Vector3(0f, 0.78f, 0.24f), new Vector3(2f, 0.4f, 0.05f), wood, false);
        back.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);   // спинка отклонена назад, от пути
        Box("LegL", bench, new Vector3(-0.85f, 0.22f, 0.02f), new Vector3(0.06f, 0.44f, 0.45f), metal, false);
        Box("LegR", bench, new Vector3(0.85f, 0.22f, 0.02f), new Vector3(0.06f, 0.44f, 0.45f), metal, false);
    }
}
