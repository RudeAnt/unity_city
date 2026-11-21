using UnityEngine;

// ПЗ 13–16 (цифровой двойник): низкополигональные детали стенда, которых нет среди примитивов Unity:
// тор (обод руля, кольца) и винтовая пружина подвески. Меш строится в коде при старте, как у GearVisual,
// поэтому в сцене не хранится. Ось детали — локальная Y; пружина идёт от y = 0 вниз до y = −length
// (MechanismChassisVisuals сжимает её масштабом по Y по ходу колеса).
[RequireComponent(typeof(MeshFilter))]
public class ProceduralPartMesh : MonoBehaviour
{
    public enum Shape { Torus, Helix }

    [SerializeField] private Shape shape = Shape.Torus;
    [SerializeField] private float radius = 0.15f;       // радиус оси тора / витка, м
    [SerializeField] private float tube = 0.015f;        // радиус сечения прутка, м
    [SerializeField] private float length = 0.3f;        // длина пружины, м
    [SerializeField] private float turns = 6f;           // число витков
    [SerializeField] private int segments = 16;          // делений по окружности (на виток)
    [SerializeField] private int sides = 5;              // граней сечения

    private Mesh mesh;

    public float Radius { get { return radius; } }
    public float Tube { get { return tube; } }

    // Габарит для проверки в редакторе (меш тогда ещё не построен).
    public Bounds LocalBounds
    {
        get
        {
            float r = radius + tube;
            if (shape == Shape.Torus) return new Bounds(Vector3.zero, new Vector3(2f * r, 2f * tube, 2f * r));
            return new Bounds(new Vector3(0f, -length * 0.5f, 0f), new Vector3(2f * r, length + 2f * tube, 2f * r));
        }
    }

    public void ConfigureTorus(float ringRadius, float tubeRadius, int segmentCount, int sideCount)
    {
        shape = Shape.Torus;
        radius = ringRadius;
        tube = tubeRadius;
        segments = segmentCount;
        sides = sideCount;
    }

    public void ConfigureHelix(float coilRadius, float wireRadius, float springLength, float coilTurns, int segmentsPerTurn)
    {
        shape = Shape.Helix;
        radius = coilRadius;
        tube = wireRadius;
        length = springLength;
        turns = coilTurns;
        segments = segmentsPerTurn;
        sides = 4;
    }

    private void Awake()
    {
        EnsureMesh();
    }

    public Mesh EnsureMesh()
    {
        if (mesh != null) return mesh;
        mesh = shape == Shape.Torus ? Torus() : Helix();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        return mesh;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    private Mesh Torus()
    {
        int n = Mathf.Max(6, segments);
        Vector3[] centers = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            centers[i] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
        }
        return Sweep(centers, "Torus (runtime)");
    }

    private Mesh Helix()
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(segments * turns));
        Vector3[] centers = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n;
            float a = t * turns * Mathf.PI * 2f;
            centers[i] = new Vector3(Mathf.Cos(a) * radius, -t * length, Mathf.Sin(a) * radius);
        }
        return Sweep(centers, "Spring (runtime)");
    }

    // Труба вдоль ломаной: на каждой точке — кольцо из sides вершин в плоскости, перпендикулярной ходу.
    private Mesh Sweep(Vector3[] centers, string meshName)
    {
        int rings = centers.Length;
        int s = Mathf.Max(3, sides);
        Vector3[] verts = new Vector3[rings * s];
        for (int i = 0; i < rings; i++)
        {
            Vector3 prev = centers[Mathf.Max(0, i - 1)], next = centers[Mathf.Min(rings - 1, i + 1)];
            Vector3 along = (next - prev).normalized;
            Vector3 outward = new Vector3(centers[i].x, 0f, centers[i].z).normalized;
            Vector3 side = Vector3.Cross(along, outward).normalized;
            outward = Vector3.Cross(side, along).normalized;
            for (int k = 0; k < s; k++)
            {
                float a = k * Mathf.PI * 2f / s;
                verts[i * s + k] = centers[i] + (outward * Mathf.Cos(a) + side * Mathf.Sin(a)) * tube;
            }
        }
        int[] tris = new int[(rings - 1) * s * 6];
        int t = 0;
        for (int i = 0; i < rings - 1; i++)
        {
            for (int k = 0; k < s; k++)
            {
                int a = i * s + k, b = i * s + (k + 1) % s, c = a + s, d = b + s;
                tris[t++] = a; tris[t++] = b; tris[t++] = c;   // нормаль cross(b − a, c − a) — наружу
                tris[t++] = b; tris[t++] = d; tris[t++] = c;
            }
        }
        Mesh m = new Mesh();
        m.name = meshName;
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
