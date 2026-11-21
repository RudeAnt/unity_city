using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static BuildKit;

// Editor-инструмент, ПЗ 4–5: строит приподнятую плиту тротуара по описанию SidewalkSlab.
// Физика: плита из BoxCollider (внутренняя Pad и полосы Sidewalk_* шириной 2 м вдоль сторон с переходами),
// скругления углов — выпуклые MeshCollider «CurbCorner», пандусы — наклонные BoxCollider «CurbRamp»
// (низ пандуса на уровне земли). Невидимые фаски по внешним граням потом ставит CurbChamferBuilder.
// Вид: один меш на плиту (подмеши — плитка, бордюрный камень, газон/брусчатка, тактильная плитка пандусов),
// поверх — фонари и урны из префабов StreetPrefabs через равные интервалы.
public static class SidewalkBuilder
{
    private const float LowY = 0.035f;        // нижний край пандуса — вровень с асфальтом (0.03)
    private const float RoadY = 0.03f;        // верх асфальта дорог
    private const int ArcSegments = 8;        // сегментов на четверть окружности скругления
    private const float FurnitureDepth = 0.5f; // фонари и урны — у бордюра, в 0.5 м от края дороги

    public const string CornerName = "CurbCorner";
    public const string RampName = "CurbRamp";

    private static Material[] materials;

    // Материалы подмешей в порядке SidewalkSlab.Tiles, Curb, Lawn, Plaza, Ramp, Asphalt.
    public static void CreateMaterials()
    {
        materials = new[]
        {
            StreetTextures.Sidewalk(), StreetTextures.Curb(), Mat("Lawn", C(98, 146, 74)),
            StreetTextures.Plaza(), StreetTextures.Tactile(), Mat("Asphalt", C(55, 57, 62))
        };
    }

    public static void Build(SidewalkSlab s, Transform parent)
    {
        Colliders(s, parent);
        MeshBatch batch = new MeshBatch(6);
        Surface(s, batch);
        Walls(s, batch);
        Corners(s, batch);
        Ramps(s, batch);
        batch.Bake("Surface", parent, materials);
    }

    // ---------- Коллайдеры ----------

    private static void Colliders(SidewalkSlab s, Transform parent)
    {
        float r = SidewalkSlab.RampDepth;
        bool[] strip = new bool[4];
        for (int side = 0; side < 4; side++)
        {
            strip[side] = s.notches[side].Count > 0 || s.rounded[SidewalkSlab.StartCorner(side)] || s.rounded[SidewalkSlab.EndCorner(side)];
        }
        float inS = strip[0] ? r : 0f, inE = strip[1] ? r : 0f, inN = strip[2] ? r : 0f, inW = strip[3] ? r : 0f;
        BoxCol(parent, s.padName, s.x0 + inW, s.x1 - inE, s.z0 + inS, s.z1 - inN);

        // Полосы вдоль сторон: юг и север забирают нескруглённые углы, запад и восток идут между ними.
        if (strip[0]) StripAlong(s, parent, 0, s.x0 + (s.rounded[0] ? r : 0f), s.x1 - (s.rounded[1] ? r : 0f));
        if (strip[2]) StripAlong(s, parent, 2, s.x0 + (s.rounded[3] ? r : 0f), s.x1 - (s.rounded[2] ? r : 0f));
        if (strip[3]) StripAlong(s, parent, 3, s.z0 + (s.rounded[0] ? r : inS), s.z1 - (s.rounded[3] ? r : inN));
        if (strip[1]) StripAlong(s, parent, 1, s.z0 + (s.rounded[1] ? r : inS), s.z1 - (s.rounded[2] ? r : inN));

        for (int corner = 0; corner < 4; corner++)
        {
            if (s.rounded[corner]) CornerCollider(s, parent, corner);
        }
    }

    // Полоса глубиной RampDepth от a до b вдоль стороны, разрезанная пандусами.
    private static void StripAlong(SidewalkSlab s, Transform parent, int side, float a, float b)
    {
        List<Vector2> cuts = new List<Vector2>(s.notches[side]);
        cuts.Sort((p, q) => p.x.CompareTo(q.x));
        float cursor = a;
        int k = 0;
        foreach (Vector2 notch in cuts)
        {
            StripBox(s, parent, side, cursor, Mathf.Min(notch.x, b), k++);
            RampCollider(s, parent, side, notch.x, notch.y);
            cursor = Mathf.Max(cursor, notch.y);
        }
        StripBox(s, parent, side, cursor, b, k);
    }

    private static void StripBox(SidewalkSlab s, Transform parent, int side, float a, float b, int index)
    {
        if (b - a < 0.01f) return;
        Vector3 p = s.Point(side, a, 0f), q = s.Point(side, b, SidewalkSlab.RampDepth);
        BoxCol(parent, "Sidewalk_" + s.name + "_" + "SENW"[side] + index,
            Mathf.Min(p.x, q.x), Mathf.Max(p.x, q.x), Mathf.Min(p.z, q.z), Mathf.Max(p.z, q.z));
    }

    // BoxCollider без рендерера от земли до верха бордюра.
    private static void BoxCol(Transform parent, string name, float xa, float xb, float za, float zb)
    {
        if (xb - xa < 0.01f || zb - za < 0.01f) return;
        GameObject go = Empty(name, parent, new Vector3((xa + xb) * 0.5f, SidewalkSlab.Height * 0.5f, (za + zb) * 0.5f));
        go.AddComponent<BoxCollider>().size = new Vector3(xb - xa, SidewalkSlab.Height, zb - za);
    }

    // Пандус: верхняя грань от (глубина RampDepth, верх плиты) до края дороги на уровне земли и на 0.1 м дальше.
    private static void RampCollider(SidewalkSlab s, Transform parent, int side, float a, float b)
    {
        float r = SidewalkSlab.RampDepth, h = SidewalkSlab.Height;
        const float thickness = 0.3f, overshoot = 0.1f;
        Vector3 outward = SidewalkSlab.Outward(side);
        Vector3 down = (outward * r - Vector3.up * h).normalized;
        Vector3 normal = (outward * h + Vector3.up * r).normalized;
        float length = (r + overshoot) * Mathf.Sqrt(r * r + h * h) / r;
        Vector3 top = s.Point(side, (a + b) * 0.5f, r) + Vector3.up * h;
        GameObject go = new GameObject(RampName);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(top + down * (length * 0.5f) - normal * (thickness * 0.5f), Quaternion.LookRotation(down, normal));
        go.AddComponent<BoxCollider>().size = new Vector3(b - a, thickness, length);
    }

    // Скругление: выпуклая призма «центр + дуга радиуса CornerRadius» высотой с бордюр.
    private static void CornerCollider(SidewalkSlab s, Transform parent, int corner)
    {
        Vector3 c = s.CornerCenter(corner);
        List<Vector3> v = new List<Vector3>();
        List<int> t = new List<int>();
        int n = ArcSegments + 2;   // центр и ArcSegments + 1 точек дуги
        for (int level = 0; level < 2; level++)
        {
            float y = level == 0 ? 0f : SidewalkSlab.Height;
            v.Add(new Vector3(0f, y, 0f));
            for (int i = 0; i <= ArcSegments; i++) v.Add(Arc(corner, i, SidewalkSlab.CornerRadius) + Vector3.up * y);
        }
        for (int i = 1; i < n - 1; i++)
        {
            t.Add(0); t.Add(i + 1); t.Add(i);               // низ
            t.Add(n); t.Add(n + i); t.Add(n + i + 1);       // верх
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            t.Add(i); t.Add(j); t.Add(n + j);
            t.Add(i); t.Add(n + j); t.Add(n + i);
        }
        Mesh mesh = new Mesh { name = CornerName };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        GameObject go = Empty(CornerName, parent, c);
        MeshCollider col = go.AddComponent<MeshCollider>();
        col.sharedMesh = mesh;
        col.convex = true;
    }

    // Точка дуги скругления относительно центра угла.
    private static Vector3 Arc(int corner, int i, float radius)
    {
        float angle = (SidewalkSlab.CornerStartAngle(corner) + 90f * i / ArcSegments) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
    }

    // ---------- Вид ----------

    // Верх плиты: сетка по всем границам зон, каждая ячейка — бордюр, плитка или покрытие квартала.
    private static void Surface(SidewalkSlab s, MeshBatch batch)
    {
        List<float> xs = new List<float> { s.x0, s.x1 }, zs = new List<float> { s.z0, s.z1 };
        float[] depths = { SidewalkSlab.CurbWidth, SidewalkSlab.RampDepth, SidewalkSlab.CornerRadius, s.band };
        foreach (float d in depths)
        {
            xs.Add(s.x0 + d); xs.Add(s.x1 - d);
            zs.Add(s.z0 + d); zs.Add(s.z1 - d);
        }
        for (int side = 0; side < 4; side++)
        {
            List<float> target = side % 2 == 0 ? xs : zs;
            foreach (List<Vector2>[] lists in new[] { s.road, s.edge, s.notches })
            {
                foreach (Vector2 seg in lists[side]) { target.Add(seg.x); target.Add(seg.y); }
            }
        }
        xs = Breaks(xs, s.x0, s.x1);
        zs = Breaks(zs, s.z0, s.z1);
        float h = SidewalkSlab.Height;
        for (int i = 0; i + 1 < xs.Count; i++)
        {
            for (int j = 0; j + 1 < zs.Count; j++)
            {
                float cx = (xs[i] + xs[i + 1]) * 0.5f, cz = (zs[j] + zs[j + 1]) * 0.5f;
                int curbSide;
                int kind = Classify(s, cx, cz, out curbSide);
                if (kind < 0) continue;
                if (kind == SidewalkSlab.Curb) CurbTop(batch, xs[i], xs[i + 1], zs[j], zs[j + 1], h, curbSide % 2 == 1);
                else batch.TopRect(kind, xs[i], xs[i + 1], zs[j], zs[j + 1], h, kind == SidewalkSlab.Lawn ? 4f : StreetTextures.TileRepeat);
            }
        }
    }

    private static List<float> Breaks(List<float> values, float min, float max)
    {
        values.Sort();
        List<float> result = new List<float>();
        foreach (float v in values)
        {
            float c = Mathf.Clamp(v, min, max);
            if (result.Count == 0 || c - result[result.Count - 1] > 0.002f) result.Add(c);
        }
        return result;
    }

    // −1 — ячейку рисует скругление или пандус; иначе номер подмеша. curbSide — сторона, чей это бордюр.
    private static int Classify(SidewalkSlab s, float x, float z, out int curbSide)
    {
        curbSide = -1;
        float r = SidewalkSlab.CornerRadius;
        if (s.rounded[0] && x < s.x0 + r && z < s.z0 + r) return -1;
        if (s.rounded[1] && x > s.x1 - r && z < s.z0 + r) return -1;
        if (s.rounded[2] && x > s.x1 - r && z > s.z1 - r) return -1;
        if (s.rounded[3] && x < s.x0 + r && z > s.z1 - r) return -1;
        for (int side = 0; side < 4; side++)
        {
            float along = s.Along(side, x, z), depth = s.Depth(side, x, z);
            if (depth < SidewalkSlab.RampDepth && Inside(s.notches[side], along)) return -1;
        }
        for (int side = 0; side < 4; side++)
        {
            float along = s.Along(side, x, z), depth = s.Depth(side, x, z);
            if (depth < SidewalkSlab.CurbWidth && (Inside(s.road[side], along) || Inside(s.edge[side], along)))
            {
                curbSide = side;
                return SidewalkSlab.Curb;
            }
        }
        for (int side = 0; side < 4; side++)
        {
            if (s.Depth(side, x, z) < s.band && Inside(s.road[side], s.Along(side, x, z))) return SidewalkSlab.Tiles;
        }
        return s.interior;
    }

    private static bool Inside(List<Vector2> segments, float along)
    {
        foreach (Vector2 seg in segments) if (along >= seg.x && along <= seg.y) return true;
        return false;
    }

    // Верх бордюрного камня: стыки камней (u) идут поперёк бордюра, поэтому у восточной и западной сторон UV повёрнуты.
    private static void CurbTop(MeshBatch batch, float x0, float x1, float z0, float z1, float y, bool alongZ)
    {
        float k = 1f / StreetTextures.CurbRepeat;
        Vector2 Uv(float x, float z) { return alongZ ? new Vector2(z * k, x * k) : new Vector2(x * k, z * k); }
        batch.Quad(SidewalkSlab.Curb, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
            Uv(x0, z0), Uv(x0, z1), Uv(x1, z1), Uv(x1, z0), Vector3.up);
    }

    // Внешние вертикальные грани бордюра — по участкам «дорога» и «край», кроме скруглений и пандусов.
    private static void Walls(SidewalkSlab s, MeshBatch batch)
    {
        float r = SidewalkSlab.CornerRadius;
        for (int side = 0; side < 4; side++)
        {
            List<Vector2> parts = new List<Vector2>(s.road[side]);
            parts.AddRange(s.edge[side]);
            List<Vector2> cuts = new List<Vector2>(s.notches[side]);
            if (s.rounded[SidewalkSlab.StartCorner(side)]) cuts.Add(new Vector2(s.From(side) - 1f, s.From(side) + r));
            if (s.rounded[SidewalkSlab.EndCorner(side)]) cuts.Add(new Vector2(s.To(side) - r, s.To(side) + 1f));
            foreach (Vector2 part in parts)
            {
                foreach (Vector2 piece in Subtract(new Vector2(Mathf.Max(part.x, s.From(side)), Mathf.Min(part.y, s.To(side))), cuts))
                {
                    batch.Wall(SidewalkSlab.Curb, s.Point(side, piece.x, 0f), s.Point(side, piece.y, 0f), 0f, SidewalkSlab.Height,
                        SidewalkSlab.Outward(side), StreetTextures.CurbRepeat, 1f, piece.x);
                }
            }
        }
    }

    private static List<Vector2> Subtract(Vector2 range, List<Vector2> cuts)
    {
        List<Vector2> result = new List<Vector2> { range };
        foreach (Vector2 cut in cuts)
        {
            List<Vector2> next = new List<Vector2>();
            foreach (Vector2 r in result)
            {
                if (cut.y <= r.x || cut.x >= r.y) { next.Add(r); continue; }
                if (cut.x > r.x) next.Add(new Vector2(r.x, cut.x));
                if (cut.y < r.y) next.Add(new Vector2(cut.y, r.y));
            }
            result = next;
        }
        result.RemoveAll(r => r.y - r.x < 0.002f);
        return result;
    }

    // Скругление: кольцо бордюрного камня, его внешняя грань и веер плитки внутри; снаружи дуги до вершины
    // прямоугольника плиты — асфальт на уровне дороги (иначе там видна земля между дорогами).
    private static void Corners(SidewalkSlab s, MeshBatch batch)
    {
        float h = SidewalkSlab.Height, outer = SidewalkSlab.CornerRadius, inner = outer - SidewalkSlab.CurbWidth;
        float step = outer * Mathf.PI * 0.5f / ArcSegments;
        for (int corner = 0; corner < 4; corner++)
        {
            if (!s.rounded[corner]) continue;
            Vector3 c = s.CornerCenter(corner) + Vector3.up * h;
            for (int i = 0; i < ArcSegments; i++)
            {
                Vector3 oa = c + Arc(corner, i, outer), ob = c + Arc(corner, i + 1, outer);
                Vector3 ia = c + Arc(corner, i, inner), ib = c + Arc(corner, i + 1, inner);
                float u0 = i * step, u1 = (i + 1) * step;
                batch.Quad(SidewalkSlab.Curb, ia, oa, ob, ib, new Vector2(u0, 0f), new Vector2(u0, 0.3f), new Vector2(u1, 0.3f), new Vector2(u1, 0f), Vector3.up);
                Vector3 mid = (Arc(corner, i, 1f) + Arc(corner, i + 1, 1f)).normalized;
                batch.Wall(SidewalkSlab.Curb, oa - Vector3.up * h, ob - Vector3.up * h, 0f, h, mid, StreetTextures.CurbRepeat, 1f, u0);
                float k = 1f / StreetTextures.TileRepeat;
                batch.Triangle(SidewalkSlab.Tiles, c, ia, ib, new Vector2(c.x, c.z) * k, new Vector2(ia.x, ia.z) * k, new Vector2(ib.x, ib.z) * k, Vector3.up);
                Vector3 o = s.CornerPoint(corner) + Vector3.up * RoadY, fa = oa + Vector3.up * (RoadY - h), fb = ob + Vector3.up * (RoadY - h);
                batch.Triangle(SidewalkSlab.Asphalt, o, fa, fb, Xz(o) * 0.25f, Xz(fa) * 0.25f, Xz(fb) * 0.25f, Vector3.up);
            }
        }
    }

    // Пандус у перехода: наклонная тактильная плитка от края дороги до плиты и треугольные боковины бордюра.
    private static void Ramps(SidewalkSlab s, MeshBatch batch)
    {
        float h = SidewalkSlab.Height, r = SidewalkSlab.RampDepth;
        float k = 1f / StreetTextures.TactileRepeat;
        for (int side = 0; side < 4; side++)
        {
            Vector3 along = side % 2 == 0 ? Vector3.right : Vector3.forward;
            foreach (Vector2 n in s.notches[side])
            {
                Vector3 a0 = s.Point(side, n.x, 0f) + Vector3.up * LowY, b0 = s.Point(side, n.y, 0f) + Vector3.up * LowY;
                Vector3 a1 = s.Point(side, n.x, r) + Vector3.up * h, b1 = s.Point(side, n.y, r) + Vector3.up * h;
                batch.Quad(SidewalkSlab.Ramp, a0, b0, b1, a1, Xz(a0) * k, Xz(b0) * k, Xz(b1) * k, Xz(a1) * k, Vector3.up);
                Vector3 aTop = s.Point(side, n.x, 0f) + Vector3.up * h, bTop = s.Point(side, n.y, 0f) + Vector3.up * h;
                batch.Triangle(SidewalkSlab.Curb, a0, aTop, a1, new Vector2(0f, LowY), new Vector2(0f, h), new Vector2(r, h), along);
                batch.Triangle(SidewalkSlab.Curb, b0, bTop, b1, new Vector2(0f, LowY), new Vector2(0f, h), new Vector2(r, h), -along);
                batch.Wall(SidewalkSlab.Curb, s.Point(side, n.x, 0f), s.Point(side, n.y, 0f), 0f, LowY, SidewalkSlab.Outward(side), StreetTextures.CurbRepeat, 1f);
            }
        }
    }

    private static Vector2 Xz(Vector3 v) { return new Vector2(v.x, v.z); }

    // ---------- Фонари и урны ----------

    // Вдоль каждого участка «дорога»: фонари через ~spacing м (отступ 9 м от скруглённых углов, 3 м от прочих концов),
    // урна посередине каждого второго промежутка. Точки ближе keepOutRadius к keepOut пропускаются.
    public static void Furniture(SidewalkSlab s, Transform parent, float spacing, List<Vector3> keepOut, float keepOutRadius)
    {
        for (int side = 0; side < 4; side++)
        {
            Quaternion facing = Quaternion.LookRotation(SidewalkSlab.Outward(side));
            foreach (Vector2 seg in s.road[side])
            {
                float a = Mathf.Max(seg.x, s.From(side)), b = Mathf.Min(seg.y, s.To(side));
                bool startCorner = a <= s.From(side) + 0.01f && s.rounded[SidewalkSlab.StartCorner(side)];
                bool endCorner = b >= s.To(side) - 0.01f && s.rounded[SidewalkSlab.EndCorner(side)];
                a += startCorner ? 9f : 3f;
                b -= endCorner ? 9f : 3f;
                if (b - a < 0f) continue;
                int count = Mathf.Max(1, Mathf.RoundToInt((b - a) / spacing) + 1);
                for (int i = 0; i < count; i++)
                {
                    float t = count == 1 ? (a + b) * 0.5f : a + (b - a) * i / (count - 1);
                    if (!NearNotch(s, side, t)) Place(StreetPrefabs.Lamp, parent, s.Point(side, t, FurnitureDepth), facing, keepOut, keepOutRadius);
                    if (i % 2 == 0 && i + 1 < count)
                    {
                        float m = a + (b - a) * (i + 0.5f) / (count - 1);
                        if (!NearNotch(s, side, m)) Place(StreetPrefabs.Bin, parent, s.Point(side, m, FurnitureDepth), facing, keepOut, keepOutRadius);
                    }
                }
            }
        }
    }

    private static bool NearNotch(SidewalkSlab s, int side, float along)
    {
        foreach (Vector2 n in s.notches[side]) if (along > n.x - 1.5f && along < n.y + 1.5f) return true;
        return false;
    }

    private static void Place(GameObject prefab, Transform parent, Vector3 ground, Quaternion rotation, List<Vector3> keepOut, float radius)
    {
        if (keepOut != null)
        {
            foreach (Vector3 p in keepOut)
            {
                if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(ground.x, ground.z)) < radius) return;
            }
        }
        Instance(prefab, parent, ground + Vector3.up * SidewalkSlab.Height, rotation);
    }

    // Экземпляр префаба (связь с префабом сохраняется) под parent.
    public static GameObject Instance(GameObject prefab, Transform parent, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return null;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.SetPositionAndRotation(position, rotation);
        return go;
    }
}
