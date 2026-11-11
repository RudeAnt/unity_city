using UnityEngine;

// ПЗ 6–7, задание 2: поезд. Цикл: подъезжает к станции, плавно тормозит и встаёт точно у платформы,
// стоит, плавно разгоняется и уезжает, затем через паузу приезжает снова.
// Торможение считается по формуле v = sqrt(2·a·s): скорость падает до нуля ровно в точке остановки.
public class TrainController : MonoBehaviour
{
    public Transform stationStop;         // точка, где должен встать центр поезда
    public GameObject visualsRoot;        // всё видимое (прячется, пока поезд «далеко»)

    [Header("Движение")]
    public float cruiseSpeed = 22f;
    public float acceleration = 1.6f;
    public float deceleration = 1.8f;
    public float approachDistance = 260f;
    public float departDistance = 260f;

    [Header("Паузы, с")]
    public float dwellTime = 8f;
    public float awayTime = 8f;

    private enum Phase { Arriving, Dwell, Departing, Away }

    private Phase phase;
    private Vector3 stopPosition;
    private Vector3 direction;
    private float offset;   // положение вдоль пути относительно станции, м (отрицательное — ещё не доехал)
    private float speed;
    private float timer;

    public float CurrentSpeed { get { return speed; } }

    private void Start()
    {
        stopPosition = stationStop != null ? stationStop.position : transform.position;
        direction = transform.forward;
        BeginArrival();
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        switch (phase)
        {
            case Phase.Arriving:
            {
                float remaining = -offset;
                float allowed = Mathf.Sqrt(2f * deceleration * Mathf.Max(0f, remaining));
                float target = Mathf.Min(cruiseSpeed, allowed);
                // Подползаем на малой скорости, чтобы не «залипнуть» в сантиметре от точки.
                speed = Mathf.MoveTowards(speed, Mathf.Max(target, 0.4f), deceleration * 2f * dt);
                offset += speed * dt;
                if (offset >= 0f)
                {
                    offset = 0f;
                    speed = 0f;
                    timer = dwellTime;
                    phase = Phase.Dwell;
                }
                break;
            }
            case Phase.Dwell:
            {
                timer -= dt;
                if (timer <= 0f) phase = Phase.Departing;
                break;
            }
            case Phase.Departing:
            {
                speed = Mathf.MoveTowards(speed, cruiseSpeed, acceleration * dt);
                offset += speed * dt;
                if (offset >= departDistance)
                {
                    timer = awayTime;
                    phase = Phase.Away;
                    if (visualsRoot != null) visualsRoot.SetActive(false);
                }
                break;
            }
            case Phase.Away:
            {
                timer -= dt;
                if (timer <= 0f) BeginArrival();
                break;
            }
        }

        transform.position = stopPosition + direction * offset;
    }

    private void BeginArrival()
    {
        offset = -approachDistance;
        speed = cruiseSpeed;
        phase = Phase.Arriving;
        if (visualsRoot != null) visualsRoot.SetActive(true);
        transform.position = stopPosition + direction * offset;
    }
}
