using UnityEngine;

// Процедурные меши для биомеханического робота: зубчатые шестерни, винтовые пружины,
// веретенообразные мышечные волокна и силовые кольца карданов.
public static class RobotMeshGenerator
{
    // Зубчатое колесо (ось — локальная Y). coneTop < 1 задаёт коническую шестерню.
    public static Mesh CreateGearMesh(int teeth, float radius, float width, float toothDepth, float coneTop = 1f)
    {
        int n = Mathf.Max(6, teeth);
        int count = n * 4;
        Vector3[] profile = new Vector3[count];
        float rootR = Mathf.Max(0.002f, radius - toothDepth * 0.5f);
        float tipR = radius + toothDepth * 0.5f;
        for (int k = 0; k < count; k++)
        {
            float a = k * Mathf.PI * 2f / count;
            int phase = k % 4;
            float rr = (phase == 1 || phase == 2) ? tipR : rootR;
            profile[k] = new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
        }

        float h = width * 0.5f;
        Vector3[] verts = new Vector3[count * 12];
        int[] tris = new int[count * 12];
        int v = 0;
        Vector3 top = new Vector3(0f, h, 0f);
        Vector3 bottom = new Vector3(0f, -h, 0f);

        for (int k = 0; k < count; k++)
        {
            Vector3 p0 = profile[k];
            Vector3 p1 = profile[(k + 1) % count];
            Vector3 p0t = p0 * coneTop + top;
            Vector3 p1t = p1 * coneTop + top;
            Vector3 p0b = p0 + bottom;
            Vector3 p1b = p1 + bottom;

            v = Tri(verts, tris, v, top, p1t, p0t);
            v = Tri(verts, tris, v, bottom, p0b, p1b);
            v = Tri(verts, tris, v, p0b, p0t, p1t);
            v = Tri(verts, tris, v, p0b, p1t, p1b);
        }

        Mesh m = new Mesh();
        m.name = "RobotGear_" + n;
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // Винтовая пружина вдоль локальной -Y от 0 до -length.
    public static Mesh CreateHelixSpringMesh(float coilRadius, float wireRadius, float length, float turns, int segPerTurn = 14, int sides = 5)
    {
        int n = Mathf.Max(10, Mathf.RoundToInt(segPerTurn * turns));
        Vector3[] centers = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n;
            float a = t * turns * Mathf.PI * 2f;
            centers[i] = new Vector3(Mathf.Cos(a) * coilRadius, -t * length, Mathf.Sin(a) * coilRadius);
        }
        return SweepTube(centers, wireRadius, sides, "RobotSpring");
    }

    // Тор (силовые кольца гироскопа, хомуты).
    public static Mesh CreateRingMesh(float radius, float tube, int segments = 24, int sides = 6)
    {
        int n = Mathf.Max(8, segments);
        Vector3[] centers = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            centers[i] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
        }
        return SweepTube(centers, tube, sides, "RobotRing");
    }

    // Единичная веретенообразная мышца вдоль +Y (y от 0 до 1, базовый радиус 1 в центре), с лёгким рельефом волокон.
    public static Mesh CreateMuscleBellyMesh(int rings = 14, int sides = 12)
    {
        int rCount = Mathf.Max(6, rings);
        int sCount = Mathf.Max(6, sides);
        Vector3[] verts = new Vector3[(rCount + 1) * sCount];
        int[] tris = new int[rCount * sCount * 6];

        for (int i = 0; i <= rCount; i++)
        {
            float t = (float)i / rCount;
            // Плавный профиль: суженные шейки у сухожилий и утолщённое брюшко в середине
            float belly = Mathf.Sin(Mathf.Pow(t, 0.9f) * Mathf.PI);
            float profile = 0.22f + 0.78f * Mathf.Pow(Mathf.Max(0f, belly), 0.75f);
            for (int k = 0; k < sCount; k++)
            {
                float a = k * Mathf.PI * 2f / sCount;
                float braid = 1f + 0.08f * Mathf.Sin(k * 2f + t * Mathf.PI * 4f);
                float r = profile * braid;
                verts[i * sCount + k] = new Vector3(Mathf.Cos(a) * r, t, Mathf.Sin(a) * r);
            }
        }

        int ti = 0;
        for (int i = 0; i < rCount; i++)
        {
            for (int k = 0; k < sCount; k++)
            {
                int kn = (k + 1) % sCount;
                int a = i * sCount + k;
                int b = i * sCount + kn;
                int c = (i + 1) * sCount + kn;
                int d = (i + 1) * sCount + k;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = a; tris[ti++] = d; tris[ti++] = c;
            }
        }

        Mesh m = new Mesh();
        m.name = "RobotMuscleBelly";
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static Mesh SweepTube(Vector3[] centers, float tubeRadius, int sides, string meshName)
    {
        int rings = centers.Length;
        int s = Mathf.Max(3, sides);
        Vector3[] verts = new Vector3[rings * s];
        for (int i = 0; i < rings; i++)
        {
            Vector3 prev = centers[Mathf.Max(0, i - 1)];
            Vector3 next = centers[Mathf.Min(rings - 1, i + 1)];
            Vector3 along = (next - prev).normalized;
            Vector3 outward = new Vector3(centers[i].x, 0f, centers[i].z);
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.right;
            Vector3 side = Vector3.Cross(along, outward).normalized;
            outward = Vector3.Cross(side, along).normalized;

            for (int k = 0; k < s; k++)
            {
                float a = k * Mathf.PI * 2f / s;
                verts[i * s + k] = centers[i] + (outward * Mathf.Cos(a) + side * Mathf.Sin(a)) * tubeRadius;
            }
        }

        int[] tris = new int[(rings - 1) * s * 6];
        int t = 0;
        for (int i = 0; i < rings - 1; i++)
        {
            for (int k = 0; k < s; k++)
            {
                int kn = (k + 1) % s;
                int a = i * s + k, b = i * s + kn, c = (i + 1) * s + kn, d = (i + 1) * s + k;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = a; tris[t++] = d; tris[t++] = c;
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

    private static int Tri(Vector3[] verts, int[] tris, int v, Vector3 a, Vector3 b, Vector3 c)
    {
        verts[v] = a; verts[v + 1] = b; verts[v + 2] = c;
        tris[v] = v; tris[v + 1] = v + 1; tris[v + 2] = v + 2;
        return v + 3;
    }
}
