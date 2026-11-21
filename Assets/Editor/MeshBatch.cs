using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Editor-инструмент, ПЗ 4–5 (производительность города): собирает много мелких граней (плитка, бордюры,
// разметка, фонари, знаки) в один меш с подмешами по материалам — вместо сотен отдельных объектов
// получается один рендерер на участок. Грани задаются в мировых координатах (или через матрицу),
// ориентация треугольников выбирается по подсказке нормали, UV — в метрах с заданным масштабом.
public class MeshBatch
{
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<int>[] triangles;

    public MeshBatch(int submeshCount)
    {
        triangles = new List<int>[submeshCount];
        for (int i = 0; i < submeshCount; i++) triangles[i] = new List<int>();
    }

    public int VertexCount { get { return vertices.Count; } }

    public bool IsEmpty
    {
        get
        {
            foreach (List<int> list in triangles) if (list.Count > 0) return false;
            return true;
        }
    }

    // Четырёхугольник a-b-c-d; порядок обхода разворачивается так, чтобы нормаль смотрела в сторону normalHint.
    public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 normalHint)
    {
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normalHint) < 0f;
        List<int> t = triangles[sub];
        if (!flip) { t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3); }
        else { t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2); }
    }

    public void Triangle(int sub, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 normalHint)
    {
        int i = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c);
        uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
        bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normalHint) < 0f;
        List<int> t = triangles[sub];
        if (!flip) { t.Add(i); t.Add(i + 1); t.Add(i + 2); }
        else { t.Add(i); t.Add(i + 2); t.Add(i + 1); }
    }

    // Горизонтальный прямоугольник (верх плиты, линия разметки); UV = мировые XZ / uvScale.
    public void TopRect(int sub, float x0, float x1, float z0, float z1, float y, float uvScale)
    {
        if (x1 - x0 < 0.0005f || z1 - z0 < 0.0005f) return;
        Quad(sub, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0),
            new Vector2(x0, z0) / uvScale, new Vector2(x0, z1) / uvScale, new Vector2(x1, z1) / uvScale, new Vector2(x1, z0) / uvScale, Vector3.up);
    }

    // Вертикальная грань над отрезком p–q (точки на земле) от y0 до y1; u — по длине (uScale м), v — по высоте (vScale м).
    public void Wall(int sub, Vector3 p, Vector3 q, float y0, float y1, Vector3 outward, float uScale, float vScale, float uOffset = 0f)
    {
        float length = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(q.x, 0f, q.z));
        if (length < 0.0005f || y1 - y0 < 0.0005f) return;
        float u0 = uOffset / uScale, u1 = (uOffset + length) / uScale;
        Quad(sub, new Vector3(p.x, y0, p.z), new Vector3(p.x, y1, p.z), new Vector3(q.x, y1, q.z), new Vector3(q.x, y0, q.z),
            new Vector2(u0, y0 / vScale), new Vector2(u0, y1 / vScale), new Vector2(u1, y1 / vScale), new Vector2(u1, y0 / vScale), outward);
    }

    // Прямоугольный брус: центр и размер в локальных осях матрицы m (для фонарей, знаков, урн).
    public void Box(int sub, Matrix4x4 m, Vector3 center, Vector3 size, float uvScale = 1f)
    {
        Vector3 h = size * 0.5f;
        Vector3[] c = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            Vector3 local = center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            c[i] = m.MultiplyPoint3x4(local);
        }
        Vector3 ax = m.MultiplyVector(Vector3.right), ay = m.MultiplyVector(Vector3.up), az = m.MultiplyVector(Vector3.forward);
        Face(sub, c[0], c[2], c[6], c[4], -ax, size.y, size.z, uvScale);
        Face(sub, c[1], c[3], c[7], c[5], ax, size.y, size.z, uvScale);
        Face(sub, c[0], c[1], c[5], c[4], -ay, size.x, size.z, uvScale);
        Face(sub, c[2], c[3], c[7], c[6], ay, size.x, size.z, uvScale);
        Face(sub, c[0], c[1], c[3], c[2], -az, size.x, size.y, uvScale);
        Face(sub, c[4], c[5], c[7], c[6], az, size.x, size.y, uvScale);
    }

    private void Face(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float w, float h, float uvScale)
    {
        Quad(sub, a, b, c, d, Vector2.zero, new Vector2(w, 0f) / uvScale, new Vector2(w, h) / uvScale, new Vector2(0f, h) / uvScale, normal);
    }

    // Призма (цилиндр с гранями) с осью Y: основание в точке baseCenter (локально к m), крышки по желанию.
    public void Prism(int sub, Matrix4x4 m, Vector3 baseCenter, float radius, float height, int sides, bool caps = true)
    {
        Vector3 top = baseCenter + Vector3.up * height;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius;
            Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius;
            Vector3 outward = m.MultiplyVector(new Vector3(Mathf.Cos((a0 + a1) * 0.5f), 0f, Mathf.Sin((a0 + a1) * 0.5f)));
            float u0 = i / (float)sides, u1 = (i + 1) / (float)sides;
            Quad(sub, m.MultiplyPoint3x4(baseCenter + d0), m.MultiplyPoint3x4(top + d0), m.MultiplyPoint3x4(top + d1), m.MultiplyPoint3x4(baseCenter + d1),
                new Vector2(u0, 0f), new Vector2(u0, height), new Vector2(u1, height), new Vector2(u1, 0f), outward);
            if (!caps) continue;
            Triangle(sub, m.MultiplyPoint3x4(top), m.MultiplyPoint3x4(top + d0), m.MultiplyPoint3x4(top + d1),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f) + new Vector2(d0.x, d0.z), new Vector2(0.5f, 0.5f) + new Vector2(d1.x, d1.z), m.MultiplyVector(Vector3.up));
            Triangle(sub, m.MultiplyPoint3x4(baseCenter), m.MultiplyPoint3x4(baseCenter + d0), m.MultiplyPoint3x4(baseCenter + d1),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f) + new Vector2(d0.x, d0.z), new Vector2(0.5f, 0.5f) + new Vector2(d1.x, d1.z), m.MultiplyVector(Vector3.down));
        }
    }

    // Меш из накопленных граней; пустые подмеши выбрасываются, materials сокращается вместе с ними.
    public Mesh ToMesh(string name, Material[] materials, out Material[] used)
    {
        Mesh mesh = new Mesh { name = name };
        if (vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        List<Material> kept = new List<Material>();
        List<List<int>> subs = new List<List<int>>();
        for (int i = 0; i < triangles.Length; i++)
        {
            if (triangles[i].Count == 0) continue;
            subs.Add(triangles[i]);
            kept.Add(materials[i]);
        }
        mesh.subMeshCount = subs.Count;
        for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        used = kept.ToArray();
        return mesh;
    }

    // Объект с MeshFilter + MeshRenderer без коллайдера (меш хранится в сцене).
    public GameObject Bake(string name, Transform parent, Material[] materials)
    {
        if (IsEmpty) return null;
        Material[] used;
        Mesh mesh = ToMesh(name, materials, out used);
        GameObject go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = used;
        return go;
    }
}
