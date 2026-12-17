using UnityEngine;

// Замкнутый зубчатый ремень (или цепь) вокруг двух шкивов в локальной плоскости XY.
// Звенья перемещаются по контуру пропорционально длине пути s (SetBeltTravel).
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class ToothedBeltVisual : MonoBehaviour
{
    [SerializeField] private Vector2 center1 = Vector2.zero;
    [SerializeField] private float radius1 = 0.06f;
    [SerializeField] private Vector2 center2 = new Vector2(0f, -0.58f);
    [SerializeField] private float radius2 = 0.05f;
    [SerializeField] private int linkCount = 30;
    [SerializeField] private float linkWidth = 0.036f;
    [SerializeField] private float linkThickness = 0.016f;
    [SerializeField] private float linkFill = 0.68f;

    private Mesh mesh;
    private Vector3[] verts;
    private Vector3[] normals;
    private float lastTravel = float.NaN;

    public float ContourLength
    {
        get
        {
            float d = Mathf.Max(Mathf.Abs(radius1 - radius2) + 1e-4f, Vector2.Distance(center1, center2));
            float phi = Mathf.Acos(Mathf.Clamp((radius1 - radius2) / d, -1f, 1f));
            float straight = Mathf.Sqrt(d * d - (radius1 - radius2) * (radius1 - radius2));
            return radius1 * (2f * Mathf.PI - 2f * phi) + radius2 * 2f * phi + 2f * straight;
        }
    }

    public void Configure(Vector2 c1, float r1, Vector2 c2, float r2, int links, float width, float thickness)
    {
        center1 = c1; radius1 = r1;
        center2 = c2; radius2 = r2;
        linkCount = links; linkWidth = width; linkThickness = thickness;
    }

    private void Awake()
    {
        int n = Mathf.Max(6, linkCount);
        verts = new Vector3[n * 24];
        normals = new Vector3[n * 24];
        int[] tris = new int[n * 36];
        for (int l = 0; l < n; l++)
        {
            for (int f = 0; f < 6; f++)
            {
                int v = l * 24 + f * 4;
                int t = l * 36 + f * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
        }
        mesh = new Mesh();
        mesh.name = "ToothedBelt (runtime)";
        mesh.MarkDynamic();
        SetBeltTravel(0f);
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    public void SetBeltTravel(float arcMeters)
    {
        if (verts == null || Mathf.Approximately(arcMeters, lastTravel)) return;
        lastTravel = arcMeters;

        int n = verts.Length / 24;
        float total = ContourLength;
        float pitch = total / n;
        float half = pitch * linkFill * 0.5f;
        float ht = linkThickness * 0.5f;
        float hw = linkWidth * 0.5f;

        for (int l = 0; l < n; l++)
        {
            Vector2 p, t;
            SampleContour(arcMeters + l * pitch, out p, out t);
            Vector3 a = new Vector3(t.x, t.y, 0f) * half;
            Vector3 o = new Vector3(t.y, -t.x, 0f) * ht;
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

    private void SampleContour(float s, out Vector2 point, out Vector2 tangent)
    {
        Vector2 delta = center2 - center1;
        float d = Mathf.Max(Mathf.Abs(radius1 - radius2) + 1e-4f, delta.magnitude);
        Vector2 u = delta / Mathf.Max(1e-5f, delta.magnitude);
        Vector2 n = new Vector2(-u.y, u.x);
        float phi = Mathf.Acos(Mathf.Clamp((radius1 - radius2) / d, -1f, 1f));
        float straight = Mathf.Sqrt(d * d - (radius1 - radius2) * (radius1 - radius2));
        float arc1 = radius1 * (2f * Mathf.PI - 2f * phi);
        float arc2 = radius2 * 2f * phi;
        s = Mathf.Repeat(s, arc1 + arc2 + 2f * straight);

        if (s < arc1)
        {
            float th = phi + s / radius1;
            point = center1 + radius1 * (Mathf.Cos(th) * u + Mathf.Sin(th) * n);
            tangent = -Mathf.Sin(th) * u + Mathf.Cos(th) * n;
            return;
        }
        s -= arc1;
        Vector2 dir = Mathf.Sin(phi) * u + Mathf.Cos(phi) * n;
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
        Vector2 back = -Mathf.Sin(phi) * u + Mathf.Cos(phi) * n;
        point = center2 + radius2 * (Mathf.Cos(phi) * u + Mathf.Sin(phi) * n) + back * s;
        tangent = back;
    }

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
