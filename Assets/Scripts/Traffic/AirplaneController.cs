using UnityEngine;

// ПЗ 6–7, задание 2: самолёт заходит на посадку по кубической кривой Безье
// (start → control1 → control2 → touchdown), касается полосы, тормозит на пробеге,
// стоит, после чего исчезает и через паузу заходит снова.
public class AirplaneController : MonoBehaviour
{
    [Header("Кривая захода")]
    public Transform approachStart;
    public Transform control1;
    public Transform control2;
    public Transform touchdown;
    public Transform rollOutEnd;
    public GameObject visualsRoot;

    [Header("Скорости")]
    public float approachSpeed = 45f;
    public float landingSpeed = 30f;
    public float rollDeceleration = 4f;
    public float parkedTime = 6f;
    public float hiddenTime = 8f;
    public float rotationSmoothing = 3f;

    private enum Phase { Approach, Roll, Parked, Hidden }

    private Phase phase;
    private float t;
    private float curveLength = 1f;
    private float speed;
    private float timer;

    private void Start()
    {
        if (approachStart == null || control1 == null || control2 == null || touchdown == null || rollOutEnd == null)
        {
            Debug.LogWarning("AirplaneController: не назначены точки траектории.");
            enabled = false;
            return;
        }
        curveLength = EstimateLength();
        BeginApproach();
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        switch (phase)
        {
            case Phase.Approach:
            {
                // Скорость плавно падает от крейсерской к посадочной.
                speed = Mathf.Lerp(approachSpeed, landingSpeed, t);
                t += speed * dt / curveLength;
                if (t >= 1f)
                {
                    t = 1f;
                    phase = Phase.Roll;
                }
                Vector3 position = Bezier(t);
                Vector3 tangent = BezierTangent(t);
                transform.position = position;
                if (tangent.sqrMagnitude > 0.0001f)
                {
                    // Небольшой крен в сторону разворота делает движение живее.
                    Vector3 ahead = BezierTangent(Mathf.Min(1f, t + 0.05f));
                    float turn = Vector3.SignedAngle(tangent, ahead, Vector3.up);
                    Quaternion look = Quaternion.LookRotation(tangent.normalized, Vector3.up);
                    Quaternion bank = Quaternion.AngleAxis(Mathf.Clamp(-turn * 4f, -30f, 30f), Vector3.forward);
                    transform.rotation = Quaternion.Slerp(transform.rotation, look * bank, rotationSmoothing * dt);
                }
                break;
            }
            case Phase.Roll:
            {
                Vector3 toEnd = rollOutEnd.position - transform.position;
                float remaining = toEnd.magnitude;
                float allowed = Mathf.Sqrt(2f * rollDeceleration * Mathf.Max(0f, remaining));
                speed = Mathf.Min(speed, Mathf.Max(allowed, 0.5f));
                if (remaining < 0.3f)
                {
                    speed = 0f;
                    timer = parkedTime;
                    phase = Phase.Parked;
                    break;
                }
                Vector3 step = toEnd / remaining * Mathf.Min(speed * dt, remaining);
                transform.position += step;
                Quaternion level = Quaternion.LookRotation(toEnd / remaining, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, level, rotationSmoothing * dt);
                break;
            }
            case Phase.Parked:
            {
                timer -= dt;
                if (timer <= 0f)
                {
                    timer = hiddenTime;
                    phase = Phase.Hidden;
                    if (visualsRoot != null) visualsRoot.SetActive(false);
                }
                break;
            }
            case Phase.Hidden:
            {
                timer -= dt;
                if (timer <= 0f) BeginApproach();
                break;
            }
        }
    }

    private void BeginApproach()
    {
        t = 0f;
        speed = approachSpeed;
        phase = Phase.Approach;
        transform.position = Bezier(0f);
        Vector3 tangent = BezierTangent(0f);
        if (tangent.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
        if (visualsRoot != null) visualsRoot.SetActive(true);
    }

    private Vector3 Bezier(float k)
    {
        float u = 1f - k;
        return u * u * u * approachStart.position
             + 3f * u * u * k * control1.position
             + 3f * u * k * k * control2.position
             + k * k * k * touchdown.position;
    }

    private Vector3 BezierTangent(float k)
    {
        float u = 1f - k;
        return 3f * u * u * (control1.position - approachStart.position)
             + 6f * u * k * (control2.position - control1.position)
             + 3f * k * k * (touchdown.position - control2.position);
    }

    private float EstimateLength()
    {
        float length = 0f;
        Vector3 previous = Bezier(0f);
        for (int i = 1; i <= 24; i++)
        {
            Vector3 current = Bezier(i / 24f);
            length += Vector3.Distance(previous, current);
            previous = current;
        }
        return Mathf.Max(1f, length);
    }
}
