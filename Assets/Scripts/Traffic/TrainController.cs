using UnityEngine;

// ПЗ 6–7, задание 2: поезд. Цикл: подъезжает к станции, плавно тормозит и встаёт точно у платформы,
// стоит, плавно разгоняется и уезжает, затем через паузу приезжает снова.
// Торможение считается по формуле v = sqrt(2·a·s): скорость падает до нуля ровно в точке остановки.
// Состав идёт по пути (WaypointPath) с изгибами: каждый вагон стоит на расстоянии «пройдено − смещение вагона»,
// его центр и поворот считаются по двум тележкам (хорда пути), поэтому на кривой вагоны поворачиваются
// по одному, как у настоящего поезда. Колёсные пары крутятся со скоростью v / r.
// Двери (TrainDoors): после полной остановки открываются, за warningTime до конца стоянки мигает огонёк,
// по таймеру двери закрываются (даже если кто-то не успел), и поезд трогается только при свободных проёмах.
// Посадка и высадка (StationPassengers): пока путь к дверям занят, отсчёт стоянки замирает перед огоньком,
// но не дольше maxPassengerWait — потом двери всё равно закрываются.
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

    [Header("Состав на пути")]
    [SerializeField] private WaypointPath track;          // ось пути; без него поезд едет по прямой transform.forward
    [SerializeField] private Transform[] cars;            // локомотив и вагоны (начало координат — середина вагона на головке рельса)
    [SerializeField] private float[] carOffsets;          // отставание середины вагона от центра поезда вдоль пути, м (локомотив — отрицательное)
    [SerializeField] private float bogieHalfBase = 4.2f;  // половина базы вагона (от середины до шкворня тележки), м
    [SerializeField] private Transform[] wheelsets;       // колёсные пары (ось вращения — локальная X)
    [SerializeField] private float wheelRadius = 0.46f;   // радиус колеса по кругу катания, м

    [Header("Двери")]
    [SerializeField] private TrainDoors doors;
    [SerializeField] private float warningTime = 2f;      // огонёк мигает за столько секунд до закрытия, с
    [SerializeField] private StationPassengers passengers;
    [SerializeField] private float maxPassengerWait = 15f; // дольше пассажиров не ждём, с

    private enum Phase { Arriving, Dwell, Closing, Holding, Departing, Away }

    private Phase phase;
    private Vector3 stopPosition;
    private Vector3 direction;
    private float offset;   // положение вдоль пути относительно станции, м (отрицательное — ещё не доехал)
    private float speed;
    private float timer;
    private float stopDistance;   // расстояние по пути до точки остановки, м
    private float wheelAngle;
    private float passengerWait;

    // Можно выходить и заходить: стоим, двери открыты полностью, огонёк ещё не мигает.
    public bool BoardingOpen
    {
        get { return phase == Phase.Dwell && timer > warningTime && (doors == null || doors.IsOpen); }
    }

    public bool IsArriving { get { return phase == Phase.Arriving; } }
    public bool HasLeft { get { return phase == Phase.Departing || phase == Phase.Away; } }
    public float DistanceToStop { get { return phase == Phase.Arriving ? -offset : 0f; } }   // м по пути до остановки
    public float DepartedDistance { get { return phase == Phase.Departing ? offset : phase == Phase.Away ? departDistance : 0f; } }

    // Оценка времени до остановки у платформы, с (для очередей на платформе); пока поезд стоит или уезжает — бесконечность.
    public float TimeToArrival
    {
        get
        {
            if (phase == Phase.Away) return timer + ApproachTime(approachDistance);
            if (phase == Phase.Arriving) return ApproachTime(-offset);
            return float.MaxValue;
        }
    }

    // Время на distance метров: на крейсерской скорости до начала торможения, затем равнозамедленно до нуля.
    private float ApproachTime(float distance)
    {
        float v = Mathf.Max(0.5f, phase == Phase.Arriving ? Mathf.Max(speed, 0.5f) : cruiseSpeed);
        float braking = v * v / (2f * deceleration);
        if (distance <= braking) return Mathf.Sqrt(2f * Mathf.Max(0f, distance) / deceleration);
        return (distance - braking) / v + v / deceleration;
    }

    public void SetPassengers(StationPassengers newPassengers)
    {
        passengers = newPassengers;
    }

    public float CurrentSpeed { get { return speed; } }

    // Вызывается сборщиком сцены (TrainBuilder): путь, вагоны с их смещениями, колёсные пары и двери.
    public void Configure(WaypointPath newTrack, Transform[] newCars, float[] newOffsets, float newBogieHalfBase,
        Transform[] newWheelsets, float newWheelRadius, TrainDoors newDoors)
    {
        doors = newDoors;
        track = newTrack;
        cars = newCars;
        carOffsets = newOffsets;
        bogieHalfBase = newBogieHalfBase;
        wheelsets = newWheelsets;
        wheelRadius = newWheelRadius;
    }

    private void Start()
    {
        stopPosition = stationStop != null ? stationStop.position : transform.position;
        direction = transform.forward;
        if (track != null) stopDistance = NearestDistance(track, stopPosition);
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
                    passengerWait = 0f;
                    phase = Phase.Dwell;
                }
                break;
            }
            case Phase.Dwell:
            {
                // Двери открыты (или открываются); перед закрытием мигает огонёк.
                // Путь к дверям занят — время стоянки замирает на пороге предупреждения (не дольше maxPassengerWait).
                bool wait = passengers != null && passengers.Busy && passengerWait < maxPassengerWait;
                if (wait && timer - dt <= warningTime) passengerWait += dt;
                else timer -= dt;
                if (doors != null) doors.Step(true, timer <= warningTime, dt);
                if (timer <= 0f) phase = doors != null ? Phase.Closing : Phase.Departing;
                break;
            }
            case Phase.Closing:
            {
                // Закрываются по таймеру, кто бы ни стоял в проёме.
                doors.Step(false, true, dt);
                if (doors.IsClosed) phase = Phase.Holding;
                break;
            }
            case Phase.Holding:
            {
                // Двери закрыты, но перед проёмом кто-то стоит — ждём; иначе трогаемся.
                bool blocked = doors.DoorwayBlocked();
                doors.Step(false, blocked, dt);
                if (!blocked) phase = Phase.Departing;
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

        ApplyPosition();
        SpinWheels(dt);
    }

    private void BeginArrival()
    {
        offset = -approachDistance;
        speed = cruiseSpeed;
        phase = Phase.Arriving;
        if (visualsRoot != null) visualsRoot.SetActive(true);
        ApplyPosition();
    }

    // Без пути — весь поезд сдвигается по прямой; с путём — каждый вагон ставится на хорду между своими тележками.
    private void ApplyPosition()
    {
        if (track == null || cars == null)
        {
            transform.position = stopPosition + direction * offset;
            return;
        }
        float center = stopDistance + offset;
        for (int i = 0; i < cars.Length; i++)
        {
            if (cars[i] == null) continue;
            float s = center - (carOffsets != null && i < carOffsets.Length ? carOffsets[i] : 0f);
            Vector3 front = track.GetPoint(s + bogieHalfBase);
            Vector3 rear = track.GetPoint(s - bogieHalfBase);
            Vector3 forward = front - rear;
            Quaternion rotation = forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward, Vector3.up) : cars[i].rotation;
            cars[i].SetPositionAndRotation((front + rear) * 0.5f, rotation);
        }
    }

    // Угол поворота колёс: путь / радиус (рад), колёсная пара вращается вокруг своей оси X.
    private void SpinWheels(float dt)
    {
        if (wheelsets == null || wheelsets.Length == 0 || speed <= 0f) return;
        wheelAngle = Mathf.Repeat(wheelAngle + speed * dt / Mathf.Max(0.05f, wheelRadius) * Mathf.Rad2Deg, 360f);
        Quaternion spin = Quaternion.Euler(wheelAngle, 0f, 0f);
        for (int i = 0; i < wheelsets.Length; i++)
        {
            if (wheelsets[i] != null) wheelsets[i].localRotation = spin;
        }
    }

    // Расстояние по пути до ближайшей к точке позиции (перебор с шагом 0.25 м — один раз при старте).
    private static float NearestDistance(WaypointPath path, Vector3 point)
    {
        float best = 0f;
        float bestSqr = float.MaxValue;
        for (float s = 0f; s <= path.Length; s += 0.25f)
        {
            float d = (path.GetPoint(s) - point).sqrMagnitude;
            if (d < bestSqr)
            {
                bestSqr = d;
                best = s;
            }
        }
        return best;
    }
}
