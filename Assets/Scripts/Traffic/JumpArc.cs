using UnityEngine;

// ПЗ 6–7: высота прыжка пешехода по параболе (выход из вагона на платформу и вход с платформы).
// y(t) = y0 + b·t + a·t², t ∈ [0, 1]: y(0) = y0, y(1) = y1, вершина — ровно peak (выше обеих точек).
public static class JumpArc
{
    public static float Height(float y0, float y1, float peak, float t)
    {
        float k = Mathf.Max(peak - y0, 0.001f);
        float m = y1 - y0;
        float b = 2f * (k + Mathf.Sqrt(Mathf.Max(0f, k * (k - m))));
        float a = m - b;
        return y0 + b * t + a * t * t;
    }
}
