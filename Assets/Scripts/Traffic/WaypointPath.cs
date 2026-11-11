using System.Collections.Generic;
using UnityEngine;

// ПЗ 6–7: путь из контрольных точек (waypoints) для машин и пешеходов.
// Углы пути скругляются кривой Безье, после чего путь хранится как плотная ломаная.
// Объект движется «по расстоянию»: по числу s (метры от начала) путь выдаёт точку и направление.
// Поэтому повороты плавные и объект никогда не «кружит» вокруг точки.
public class WaypointPath : MonoBehaviour
{
    public Transform[] points;
    public bool loop = false;
    public float cornerRadius = 5f;
    [Range(2, 16)]
    public int cornerSegments = 8;
    public Color gizmoColor = Color.yellow;

    private readonly List<Vector3> samples = new List<Vector3>();
    private readonly List<float> cumulative = new List<float>();
    private readonly List<float> stopDistances = new List<float>();
    private readonly List<TrafficLight> stopSignals = new List<TrafficLight>();
    private float totalLength;
    private bool built;

    public float Length
    {
        get
        {
            EnsureBuilt();
            return totalLength;
        }
    }

    private void Awake()
    {
        Build();
    }

    public void EnsureBuilt()
    {
        if (!built) Build();
    }

    // Строит сглаженную ломаную и запоминает, на каком расстоянии стоят стоп-линии.
    public void Build()
    {
        samples.Clear();
        cumulative.Clear();
        stopDistances.Clear();
        stopSignals.Clear();
        totalLength = 0f;
        built = true;

        int n = points == null ? 0 : points.Length;
        if (n < 2) return;

        int[] controlSample = new int[n];

        for (int i = 0; i < n; i++)
        {
            Vector3 p = points[i].position;
            bool hasPrev = loop || i > 0;
            bool hasNext = loop || i < n - 1;
            bool rounded = false;

            if (hasPrev && hasNext && cornerRadius > 0.01f)
            {
                Vector3 toPrev = points[(i - 1 + n) % n].position - p;
                Vector3 toNext = points[(i + 1) % n].position - p;
                float lengthPrev = toPrev.magnitude;
                float lengthNext = toNext.magnitude;
                if (lengthPrev > 0.001f && lengthNext > 0.001f)
                {
                    float turnAngle = Vector3.Angle(-toPrev, toNext);
                    if (turnAngle > 5f)
                    {
                        float r = Mathf.Min(cornerRadius, Mathf.Min(lengthPrev, lengthNext) * 0.45f);
                        Vector3 a = p + toPrev / lengthPrev * r;
                        Vector3 b = p + toNext / lengthNext * r;
                        for (int k = 0; k <= cornerSegments; k++)
                        {
                            float t = k / (float)cornerSegments;
                            float u = 1f - t;
                            samples.Add(u * u * a + 2f * u * t * p + t * t * b);
                            if (k == cornerSegments / 2) controlSample[i] = samples.Count - 1;
                        }
                        rounded = true;
                    }
                }
            }

            if (!rounded)
            {
                samples.Add(p);
                controlSample[i] = samples.Count - 1;
            }
        }

        if (loop) samples.Add(samples[0]);

        cumulative.Add(0f);
        for (int j = 1; j < samples.Count; j++)
        {
            cumulative.Add(cumulative[j - 1] + Vector3.Distance(samples[j - 1], samples[j]));
        }
        totalLength = cumulative[cumulative.Count - 1];

        for (int i = 0; i < n; i++)
        {
            TrafficStop stop = points[i].GetComponent<TrafficStop>();
            if (stop != null && stop.signal != null)
            {
                stopDistances.Add(cumulative[controlSample[i]]);
                stopSignals.Add(stop.signal);
            }
        }
    }

    // Точка пути на расстоянии s от начала.
    public Vector3 GetPoint(float s)
    {
        EnsureBuilt();
        if (samples.Count == 0) return transform.position;
        if (samples.Count == 1 || totalLength <= 0f) return samples[0];

        s = loop ? Mathf.Repeat(s, totalLength) : Mathf.Clamp(s, 0f, totalLength);

        // Двоичный поиск отрезка, в который попадает s.
        int low = 0;
        int high = cumulative.Count - 1;
        while (high - low > 1)
        {
            int mid = (low + high) / 2;
            if (cumulative[mid] <= s) low = mid; else high = mid;
        }
        float segmentLength = cumulative[high] - cumulative[low];
        float k = segmentLength > 0.0001f ? (s - cumulative[low]) / segmentLength : 0f;
        return Vector3.Lerp(samples[low], samples[high], k);
    }

    // Направление движения на расстоянии s.
    public Vector3 GetDirection(float s)
    {
        EnsureBuilt();
        const float delta = 0.75f;
        Vector3 direction = GetPoint(s + delta) - GetPoint(s);
        if (direction.sqrMagnitude < 0.0001f) direction = GetPoint(s) - GetPoint(s - delta);
        if (direction.sqrMagnitude < 0.0001f) return transform.forward;
        return direction.normalized;
    }

    // Ближайшая впереди стоп-линия со светофором (не дальше lookAhead метров).
    public bool TryGetNextStop(float s, float lookAhead, out float distanceToStop, out TrafficLight signal)
    {
        EnsureBuilt();
        distanceToStop = float.MaxValue;
        signal = null;
        if (totalLength <= 0f) return false;
        if (loop) s = Mathf.Repeat(s, totalLength);

        for (int i = 0; i < stopDistances.Count; i++)
        {
            float d = stopDistances[i] - s;
            if (d < -1f)
            {
                if (!loop) continue;   // стоп-линия уже позади
                d += totalLength;      // на кольце она снова будет впереди
            }
            if (d <= lookAhead && d < distanceToStop)
            {
                distanceToStop = d;
                signal = stopSignals[i];
            }
        }
        return signal != null;
    }

    private void OnDrawGizmos()
    {
        if (points == null || points.Length < 2) return;
        Gizmos.color = gizmoColor;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i] == null) continue;
            Gizmos.DrawSphere(points[i].position, 0.35f);
            int next = i + 1;
            if (next >= points.Length)
            {
                if (!loop) break;
                next = 0;
            }
            if (points[next] != null) Gizmos.DrawLine(points[i].position, points[next].position);
        }
    }
}
