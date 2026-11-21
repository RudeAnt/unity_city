using UnityEngine;

// ПЗ 13–16 (цифровой двойник): зубчатое колесо для стенда-механизма. Меш генерируется в коде при старте
// (ось — локальная Y, зубья по окружности, плоское затенение), поэтому в сцене не хранится и внешних
// ассетов нет. Поворачивает колесо родительский объект (показ механизма), сам компонент только строит меш.
// topScale < 1 сужает верхний торец (+Y) — так получаются конические шестерни главной пары и дифференциала.
[RequireComponent(typeof(MeshFilter))]
public class GearVisual : MonoBehaviour
{
    [SerializeField] private int teeth = 16;
    [SerializeField] private float radius = 0.05f;          // делительный радиус, м
    [SerializeField] private float toothDepth = 0.008f;     // высота зуба, м
    [SerializeField] private float thickness = 0.03f;       // толщина колеса вдоль оси, м
    [SerializeField] private float topScale = 1f;           // радиус верхнего торца относительно нижнего (конус)

    private Mesh mesh;

    // Для проверки габаритов в редакторе (меш тогда ещё не построен).
    public float OuterRadius { get { return radius + toothDepth * 0.5f; } }
    public float Thickness { get { return thickness; } }

    public void Configure(int teethCount, float pitchRadius, float depth, float width, float coneTop = 1f)
    {
        teeth = teethCount;
        radius = pitchRadius;
        toothDepth = depth;
        thickness = width;
        topScale = coneTop;
    }

    private void Awake()
    {
        EnsureMesh();
    }

    // Построить меш сейчас (MechanismMeshMerge объединяет шестерни раньше, чем до них дойдёт Awake).
    public Mesh EnsureMesh()
    {
        if (mesh != null) return mesh;
        mesh = Build(Mathf.Max(4, teeth), radius, toothDepth, thickness, topScale);
        GetComponent<MeshFilter>().sharedMesh = mesh;
        return mesh;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    // Профиль: на каждый зуб 4 точки — впадина, вершина, вершина, впадина. Крышки — веером от центра.
    private static Mesh Build(int n, float r, float depth, float width, float coneTop)
    {
        int count = n * 4;
        Vector3[] profile = new Vector3[count];
        float rootR = Mathf.Max(0.001f, r - depth * 0.5f);
        float tipR = r + depth * 0.5f;
        for (int k = 0; k < count; k++)
        {
            float a = k * Mathf.PI * 2f / count;
            int phase = k % 4;
            float rr = phase == 1 || phase == 2 ? tipR : rootR;
            profile[k] = new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
        }

        float h = width * 0.5f;
        Vector3[] verts = new Vector3[count * 12];
        int[] tris = new int[count * 12];
        int v = 0;
        Vector3 top = new Vector3(0f, h, 0f), bottom = new Vector3(0f, -h, 0f);
        for (int k = 0; k < count; k++)
        {
            Vector3 p0 = profile[k], p1 = profile[(k + 1) % count];
            Vector3 p0t = p0 * coneTop + top, p1t = p1 * coneTop + top, p0b = p0 + bottom, p1b = p1 + bottom;
            v = Tri(verts, tris, v, top, p1t, p0t);         // верхняя крышка (нормаль +Y)
            v = Tri(verts, tris, v, bottom, p0b, p1b);      // нижняя крышка
            v = Tri(verts, tris, v, p0b, p0t, p1t);         // боковая грань наружу
            v = Tri(verts, tris, v, p0b, p1t, p1b);
        }

        Mesh m = new Mesh();
        m.name = "Gear" + n + " (runtime)";
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static int Tri(Vector3[] verts, int[] tris, int v, Vector3 a, Vector3 b, Vector3 c)
    {
        verts[v] = a; verts[v + 1] = b; verts[v + 2] = c;
        tris[v] = v; tris[v + 1] = v + 1; tris[v + 2] = v + 2;
        return v + 3;
    }
}
