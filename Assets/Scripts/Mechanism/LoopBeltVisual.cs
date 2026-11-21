using UnityEngine;

// ПЗ 13–16 (цифровой двойник): цепь ГРМ и ремень вентилятора — замкнутый контур вокруг двух звёздочек/шкивов
// в локальной плоскости XY (открытая передача: две дуги и две касательные). Все звенья — один меш, вершины
// которого MechanismVisuals двигает вызовом SetTravel(s) (s — путь цепи, м, его считает MechanismModel),
// поэтому на всю цепь — один рендерер и ни одного Update. Длина контура:
// L = r1·(2π − 2φ) + r2·2φ + 2·√(d² − (r1 − r2)²), cos φ = (r1 − r2) / d.
[RequireComponent(typeof(MeshFilter))]
public class LoopBeltVisual : MonoBehaviour
{
    [SerializeField] private Vector2 center1;            // ведущая (коленвал)
    [SerializeField] private float radius1 = 0.03f;
    [SerializeField] private Vector2 center2;            // ведомая (распредвал / вентилятор)
    [SerializeField] private float radius2 = 0.06f;
    [SerializeField] private int links = 40;             // число звеньев (зубьев ремня)
    [SerializeField] private float linkFill = 0.7f;      // доля шага, занятая звеном
    [SerializeField] private float thickness = 0.008f;   // толщина звена поперёк хода, м
    [SerializeField] private float width = 0.014f;       // ширина вдоль оси валов, м

    private Mesh mesh;
    private Vector3[] verts;
    private Vector3[] normals;
    private float lastTravel = float.NaN;

    public void Configure(Vector2 c1, float r1, Vector2 c2, float r2, int linkCount, float fill, float linkThickness, float linkWidth)
    {
        center1 = c1; radius1 = r1; center2 = c2; radius2 = r2;
        links = linkCount; linkFill = fill; thickness = linkThickness; width = linkWidth;
    }

    public float Length { get { return LoopLength(center1, radius1, center2, radius2); } }

    public static float LoopLength(Vector2 c1, float r1, Vector2 c2, float r2)
    {
        float d = Mathf.Max(Mathf.Abs(r1 - r2) + 1e-4f, (c2 - c1).magnitude);
        float phi = Mathf.Acos(Mathf.Clamp((r1 - r2) / d, -1f, 1f));
        return r1 * (2f * Mathf.PI - 2f * phi) + r2 * 2f * phi + 2f * Mathf.Sqrt(d * d - (r1 - r2) * (r1 - r2));
    }

    // Габарит для проверки в редакторе.
    public Bounds LocalBounds
    {
        get
        {
            float e1 = radius1 + thickness * 0.5f, e2 = radius2 + thickness * 0.5f;
            Bounds b = new Bounds(new Vector3(center1.x, center1.y, 0f), new Vector3(2f * e1, 2f * e1, width));
            b.Encapsulate(new Bounds(new Vector3(center2.x, center2.y, 0f), new Vector3(2f * e2, 2f * e2, width)));
            return b;
        }
    }

    private void Awake()
    {
        int n = Mathf.Max(3, links);
        verts = new Vector3[n * 24];
        normals = new Vector3[n * 24];
        int[] tris = new int[n * 36];
        for (int l = 0; l < n; l++)
        {
            for (int f = 0; f < 6; f++)
            {
                int v = l * 24 + f * 4, t = l * 36 + f * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
        }
        mesh = new Mesh();
        mesh.name = "Belt (runtime)";
        mesh.MarkDynamic();
        SetTravel(0f);
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    // Точка контура и направление хода (против часовой стрелки, если смотреть с +Z) при пути s.
    private void Sample(float s, out Vector2 point, out Vector2 tangent)
    {
        Vector2 delta = center2 - center1;
        float d = Mathf.Max(Mathf.Abs(radius1 - radius2) + 1e-4f, delta.magnitude);
        Vector2 u = delta / Mathf.Max(1e-5f, delta.magnitude);
        Vector2 n = new Vector2(-u.y, u.x);
        float phi = Mathf.Acos(Mathf.Clamp((radius1 - radius2) / d, -1f, 1f));
        float straight = Mathf.Sqrt(d * d - (radius1 - radius2) * (radius1 - radius2));
        float arc1 = radius1 * (2f * Mathf.PI - 2f * phi), arc2 = radius2 * 2f * phi;
        s = Mathf.Repeat(s, arc1 + arc2 + 2f * straight);

        if (s < arc1)
        {
            float th = phi + s / radius1;
            point = center1 + radius1 * (Mathf.Cos(th) * u + Mathf.Sin(th) * n);
            tangent = -Mathf.Sin(th) * u + Mathf.Cos(th) * n;
            return;
        }
        s -= arc1;
        Vector2 dir = Mathf.Sin(phi) * u + Mathf.Cos(phi) * n;   // направление нижней касательной (θ = −φ)
        if (s < straight)
        {
            point = center1 + radius1 * (Mathf.Cos(-phi) * u + Mathf.Sin(-phi) * n) + dir * s;
            tangent = dir;
            return;
        }
        s -= straight;
        if (s < arc2)
        {
            float th = -phi + s / radius2;
            point = center2 + radius2 * (Mathf.Cos(th) * u + Mathf.Sin(th) * n);
            tangent = -Mathf.Sin(th) * u + Mathf.Cos(th) * n;
            return;
        }
        s -= arc2;
        Vector2 back = -Mathf.Sin(phi) * u + Mathf.Cos(phi) * n;   // верхняя касательная, от второго шкива к первому
        point = center2 + radius2 * (Mathf.Cos(phi) * u + Mathf.Sin(phi) * n) + back * s;
        tangent = back;
    }

    // Расставить звенья: звено k — на пути s + k·L/N; шаг постоянный, поэтому цепь бежит без рывка.
    public void SetTravel(float s)
    {
        if (verts == null || Mathf.Approximately(s, lastTravel)) return;
        lastTravel = s;
        int n = verts.Length / 24;
        float pitch = Length / n;
        float half = pitch * linkFill * 0.5f, ht = thickness * 0.5f, hw = width * 0.5f;
        for (int l = 0; l < n; l++)
        {
            Vector2 p, t;
            Sample(s + l * pitch, out p, out t);
            Vector3 a = new Vector3(t.x, t.y, 0f) * half;
            Vector3 o = new Vector3(t.y, -t.x, 0f) * ht;   // наружу (справа по ходу против часовой)
            Vector3 w = new Vector3(0f, 0f, hw);
            Vector3 c = new Vector3(p.x, p.y, 0f);
            int v = l * 24;
            v = Face(v, c + o, a, w, o.normalized);
            v = Face(v, c - o, -a, w, -o.normalized);
            v = Face(v, c + a, -o, w, a.normalized);
            v = Face(v, c - a, o, w, -a.normalized);
            v = Face(v, c + w, a, -o, Vector3.forward);
            Face(v, c - w, a, o, Vector3.back);
        }
        mesh.vertices = verts;
        mesh.normals = normals;
    }

    // Грань с центром c, полуосями e1, e2 и нормалью normal (порядок вершин — по часовой со стороны нормали).
    private int Face(int v, Vector3 c, Vector3 e1, Vector3 e2, Vector3 normal)
    {
        Vector3 p0 = c - e1 - e2, p1 = c - e1 + e2, p2 = c + e1 + e2, p3 = c + e1 - e2;
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) < 0f)
        {
            Vector3 tmp = p1; p1 = p3; p3 = tmp;
        }
        verts[v] = p0; verts[v + 1] = p1; verts[v + 2] = p2; verts[v + 3] = p3;
        for (int k = 0; k < 4; k++) normals[v + k] = normal;
        return v + 4;
    }
}
