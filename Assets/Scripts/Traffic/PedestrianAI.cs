using UnityEngine;

// ПЗ 6–7: пешеход. Идёт по тротуару вдоль WaypointPath, перед переходом ждёт, пока «его» сигнал не станет
// зелёным. Модель — анимированный персонаж Kenney: Animator с состояниями Idle/Walk/Jump (параметр Speed),
// скорость проигрывания шага подгоняется под реальную скорость, чтобы ноги не скользили. Скин и рост (±8 %)
// выбираются детерминированно по номеру спавна.
// Для вокзала (StationPassengers): на незамкнутом пути пешеход плавно останавливается в конце (Idle) и может
// развернуться в заданную сторону (Face); в вагоне он «едет» за якорем (Ride) и сам не ходит; на пороге
// вагона прыгает по параболе вниз на платформу или вверх на пол вагона (SetJump), после приземления —
// короткая пауза; уступает проход тому, кто идёт в дверь первым (Yield).
// Локальное избегание (движение кинематическое, физика не толкает): раз в checkInterval соседи ищутся
// Physics.OverlapSphereNonAlloc в общий буфер; от тех, кто ближе repelRadius, человек отходит боковым
// сдвигом от оси пути, перед стоящим по пути — тормозит, простоял stuckTime — шагает в сторону; после
// сдвига капсулы раздвигаются мягко, если центры ближе суммы радиусов. Избегание включено в зоне вокзала
// (SetStationZone) и там, где в круге densityRadius больше densityThreshold человек; число запросов
// к физике за кадр ограничено.
public class PedestrianAI : MonoBehaviour
{
    public float walkSpeed = 1.4f;
    public float speedVariation = 0.3f;
    public float acceleration = 3f;
    public float turnSmoothing = 6f;

    [Header("Модель и анимация")]
    [SerializeField] private Animator animator;
    [SerializeField] private Renderer skinRenderer;
    [SerializeField] private Material[] skins;
    [SerializeField] private float heightVariation = 0.08f;   // разброс роста, доля
    [SerializeField] private float strideSpeed = 1.75f;       // скорость, м/с, при которой клип шага идёт без скольжения (рост 1.0)
    [SerializeField] private float minWalkRate = 0.35f;       // пределы скорости проигрывания шага
    [SerializeField] private float maxWalkRate = 1.4f;
    [SerializeField] private bool hasJumpClip;                // в контроллере есть состояние Jump
    [SerializeField] private float jumpClipLength = 1f;       // длина клипа прыжка, с

    [Header("Тело")]
    [SerializeField] private float bodyRadius = 0.25f;        // половина ширины плеч, м
    [SerializeField] private float bodyHeight = 1.75f;        // рост без разброса, м

    [Header("Избегание соседей")]
    [SerializeField] private float checkInterval = 0.12f;     // как часто искать соседей, с
    [SerializeField] private float neighbourRadius = 1.2f;    // радиус поиска соседей, м
    [SerializeField] private float repelRadius = 0.7f;        // ближе — отталкивание
    [SerializeField] private float repelStrength = 1.2f;      // скорость бокового сдвига при касании, м/с
    [SerializeField] private float maxOffset = 0.45f;         // наибольший сдвиг от оси пути, м
    [SerializeField] private float returnSpeed = 0.3f;        // возврат на ось пути, м/с
    [SerializeField] private float blockRadius = 1f;          // стоящий по пути ближе — тормозим
    [SerializeField] private float blockAngle = 35f;          // «по пути» — в пределах угла от направления, °
    [SerializeField] private float stuckTime = 2f;            // столько стоим перед кем-то — шаг в сторону, с
    [SerializeField] private float sideStep = 0.6f;           // шаг в сторону, м
    [SerializeField] private float sideStepTime = 1.2f;       // сколько держим шаг в сторону, с
    [SerializeField] private float separationRate = 8f;       // мягкое раздвигание пересёкшихся капсул, доля за секунду
    [SerializeField] private float levelTolerance = 0.5f;     // соседи с большим перепадом высоты (вагон/платформа) не мешают, м
    [SerializeField] private float maxRideOffset = 0.35f;     // в вагоне сдвиг от своего места не больше, м
    [SerializeField] private float yieldGap = 0.5f;           // уступая проход, ждём на столько позади, м
    [SerializeField] private float densityInterval = 0.5f;    // как часто проверять плотность вне вокзала, с
    [SerializeField] private float densityRadius = 5f;
    [SerializeField] private int densityThreshold = 3;        // больше людей в круге — включаем избегание
    [SerializeField] private int maxQueriesPerFrame = 24;     // запросов к физике за кадр на всех пешеходов

    [Header("Прыжок через порог вагона")]
    [SerializeField] private float jumpDuration = 0.45f;      // с
    [SerializeField] private float jumpHeight = 0.25f;        // над самой высокой точкой (порог или платформа), м
    [SerializeField] private float landPause = 0.2f;          // постоять после приземления, с
    [SerializeField] private float jumpApproachSpeed = 0.7f;  // подход к краю, м/с

    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int WalkRateId = Animator.StringToHash("WalkRate");
    private static readonly int JumpId = Animator.StringToHash("Jump");
    private static readonly int JumpRateId = Animator.StringToHash("JumpRate");
    private static readonly Collider[] Hits = new Collider[32];   // общий буфер запросов (без аллокаций)
    private static int spawnCounter;
    private static int queryFrame = -1;
    private static int queryCount;

    private WaypointPath path;
    private float distance;
    private float speed;
    private float personalSpeed;
    private float heightScale = 1f;
    private int number;
    private Transform ride;                 // якорь в вагоне (null — идёт сам)
    private Quaternion rideRotation;        // поворот относительно якоря
    private Vector3 rideOffset;             // сдвиг от якоря в осях вагона (избегание в вагоне)
    private Vector3 facing;                 // куда повернуться, стоя в конце пути (zero — не поворачиваться)

    private readonly PedestrianAI[] neighbours = new PedestrianAI[8];
    private int neighbourCount;
    private bool stationZone, crowded;
    private float checkClock, densityClock;
    private Vector3 offset;                 // боковой сдвиг от оси пути
    private float stuckClock, sideClock;
    private Vector3 sideDirection;
    private int sideCount;
    private PedestrianAI yieldLeader;

    private float jumpAt = -1f, jumpTo;     // прыжок с расстояния jumpAt на jumpTo по пути (-1 — нет)
    private bool jumping;
    private float jumpClock, pauseClock, jumpPeak;
    private Vector3 jumpFrom, jumpTarget;

    public WaypointPath CurrentPath { get { return path; } }
    public float Distance { get { return distance; } }
    public bool AtPathEnd { get { return ride == null && !jumping && path != null && !path.loop && distance >= path.Length - 0.05f; } }
    public bool IsRiding { get { return ride != null; } }
    public bool IsJumping { get { return jumping || pauseClock > 0f; } }
    public float Speed { get { return speed; } }
    public float Radius { get { return bodyRadius * heightScale; } }
    public bool AvoidanceActive { get { return (stationZone || crowded) && !jumping; } }

    private void Awake()
    {
        // Капсула по росту и ширине плеч, кинематическое тело, маркер для поиска соседей.
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule == null) capsule = gameObject.AddComponent<CapsuleCollider>();
        capsule.isTrigger = false;
        capsule.radius = bodyRadius;
        capsule.height = bodyHeight;
        capsule.center = new Vector3(0f, bodyHeight * 0.5f, 0f);
        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        PedestrianBody marker = GetComponent<PedestrianBody>();
        if (marker == null) marker = gameObject.AddComponent<PedestrianBody>();
        marker.Bind(this);
    }

    private void OnDisable()
    {
        neighbourCount = 0;
        yieldLeader = null;
    }

    // Перевод на другой путь без смены скина, роста и скорости (посадка и высадка на вокзале, StationPassengers).
    public void Redirect(WaypointPath newPath, float startDistance)
    {
        path = newPath;
        distance = startDistance;
        ride = null;
        facing = Vector3.zero;
        offset = Vector3.zero;
        yieldLeader = null;
        ClearJump();
    }

    // Повернуться в эту сторону, когда остановится в конце пути.
    public void Face(Vector3 direction)
    {
        direction.y = 0f;
        facing = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
    }

    // Стоять в вагоне: позиция и поворот следуют за якорем (дочерний объект вагона).
    public void Ride(Transform anchor)
    {
        ride = anchor;
        speed = 0f;
        rideOffset = Vector3.zero;
        offset = Vector3.zero;
        yieldLeader = null;
        ClearJump();
        if (anchor != null)
        {
            transform.position = anchor.position;
            rideRotation = Quaternion.Inverse(anchor.rotation) * transform.rotation;
        }
    }

    // Зона вокзала: избегание включено всегда (иначе — только при плотной толпе).
    public void SetStationZone(bool inZone)
    {
        stationZone = inZone;
    }

    // Пропустить вперёд leader (null — никого не ждать): не подходить ближе yieldGap, пока он впереди.
    public void Yield(PedestrianAI leader)
    {
        yieldLeader = leader != this ? leader : null;
    }

    // На текущем пути: дойдя до from, прыгнуть по дуге в точку пути to и идти дальше от неё.
    public void SetJump(float from, float to)
    {
        jumpAt = from;
        jumpTo = to;
    }

    // Вызывается сборщиком префаба (PrefabFactory): ссылки на аниматор, рендерер, скины и измеренную скорость шага.
    public void Configure(Animator newAnimator, Renderer newRenderer, Material[] newSkins, float newStrideSpeed)
    {
        animator = newAnimator;
        skinRenderer = newRenderer;
        skins = newSkins;
        strideSpeed = newStrideSpeed;
    }

    // Вызывается сборщиком префаба (PrefabFactory): есть ли клип прыжка и его длина.
    public void ConfigureJump(bool hasClip, float clipLength)
    {
        hasJumpClip = hasClip;
        jumpClipLength = clipLength;
    }

    // Счётчик спавнов сбрасывается при запуске, чтобы раскладка скинов и роста была одинаковой от запуска к запуску.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSpawnCounter()
    {
        spawnCounter = 0;
        queryFrame = -1;
        queryCount = 0;
    }

    public void Begin(WaypointPath newPath, float startDistance)
    {
        path = newPath;
        distance = startDistance;
        speed = 0f;
        ride = null;
        facing = Vector3.zero;
        offset = Vector3.zero;
        stationZone = false;
        crowded = false;
        neighbourCount = 0;
        yieldLeader = null;
        stuckClock = 0f;
        sideClock = 0f;
        ClearJump();
        personalSpeed = walkSpeed + Random.Range(-speedVariation, speedVariation);
        number = spawnCounter++;
        ApplyLook(number);
        // Проверки соседей у разных людей — в разные кадры.
        checkClock = Mathf.Repeat(number * 0.37f, 1f) * checkInterval;
        densityClock = Mathf.Repeat(number * 0.61f, 1f) * densityInterval;
        if (path != null)
        {
            transform.SetPositionAndRotation(path.GetPoint(distance),
                Quaternion.LookRotation(path.GetDirection(distance), Vector3.up));
        }
    }

    // Скин — по кругу, рост — по золотому сечению от номера спавна (равномерно в пределах ±heightVariation).
    private void ApplyLook(int look)
    {
        if (skinRenderer != null && skins != null && skins.Length > 0)
        {
            skinRenderer.sharedMaterial = skins[look % skins.Length];
        }
        float t = Mathf.Repeat(look * 0.618034f + 0.5f, 1f) * 2f - 1f;
        heightScale = 1f + heightVariation * t;
        transform.localScale = Vector3.one * heightScale;
        if (animator != null)
        {
            animator.SetFloat(SpeedId, 0f);
            animator.Play(0, 0, Mathf.Repeat(look * 0.37f, 1f));   // разная фаза Idle у соседей
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (jumping) { UpdateJump(dt); return; }
        if (pauseClock > 0f)
        {
            pauseClock -= dt;
            if (animator != null) animator.SetFloat(SpeedId, 0f);
            return;
        }
        if (ride == null && (path == null || path.Length <= 0f)) return;

        if (!stationZone) UpdateDensity(dt);
        bool avoid = AvoidanceActive;
        if (avoid) UpdateNeighbours(dt);
        else neighbourCount = 0;

        if (ride != null) { UpdateRide(dt, avoid); return; }

        float desired = personalSpeed;

        // Незамкнутый путь: плавная остановка в конце.
        if (!path.loop)
        {
            float remaining = path.Length - distance;
            desired = remaining <= 0.02f ? 0f : Mathf.Min(desired, Mathf.Max(0.35f, remaining * 2f));
        }

        // Ждём у перехода, пока сигнал не зелёный.
        float stopDistance;
        TrafficLight signal;
        if (path.TryGetNextStop(distance, 3f, out stopDistance, out signal) &&
            signal.State != TrafficLightState.Green)
        {
            desired = stopDistance <= 0.25f ? 0f : Mathf.Min(desired, stopDistance * 2f);
        }

        // К краю перед прыжком — не спеша.
        if (jumpAt >= 0f) desired = Mathf.Min(desired, Mathf.Max(jumpApproachSpeed, (jumpAt - distance) * 2f));

        Vector3 pathDirection = path.GetDirection(distance);
        if (avoid) desired = AvoidSpeed(desired, pathDirection, dt);
        if (yieldLeader != null) desired = YieldSpeed(desired, pathDirection);

        speed = Mathf.MoveTowards(speed, desired, acceleration * dt);
        float next = distance + speed * dt;
        if (jumpAt >= 0f && next >= jumpAt)
        {
            distance = jumpAt;
            StartJump();
            return;
        }
        distance = next;
        if (path.loop) distance = Mathf.Repeat(distance, path.Length);
        else distance = Mathf.Min(distance, path.Length);

        Vector3 position = path.GetPoint(distance);
        if (avoid)
        {
            UpdateOffset(dt);
            position = Separate(position + offset, dt);
        }
        else
        {
            offset = Vector3.MoveTowards(offset, Vector3.zero, returnSpeed * dt);
            position += offset;
        }
        transform.position = position;

        Vector3 heading = speed < 0.05f && facing != Vector3.zero ? facing : path.GetDirection(distance);
        Quaternion targetRotation = Quaternion.LookRotation(heading, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, turnSmoothing * dt);

        if (animator != null)
        {
            // Шаг длиннее у высокого человека: скорость клипа делим на рост.
            float rate = speed / Mathf.Max(0.01f, strideSpeed * heightScale);
            animator.SetFloat(SpeedId, speed);
            animator.SetFloat(WalkRateId, Mathf.Clamp(rate, minWalkRate, maxWalkRate));
        }
    }

    // ---------- Соседи ----------

    // Общий на всех лимит запросов к физике за кадр; не хватило — проверка переносится на следующий кадр.
    private bool TakeQuery()
    {
        if (queryFrame != Time.frameCount) { queryFrame = Time.frameCount; queryCount = 0; }
        if (queryCount >= maxQueriesPerFrame) return false;
        queryCount++;
        return true;
    }

    private Vector3 Chest { get { return transform.position + Vector3.up * (bodyHeight * 0.5f * heightScale); } }

    // Вне вокзала избегание включается только в плотной толпе.
    private void UpdateDensity(float dt)
    {
        densityClock -= dt;
        if (densityClock > 0f || !TakeQuery()) return;
        densityClock = densityInterval;
        int count = Physics.OverlapSphereNonAlloc(Chest, densityRadius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        int people = 1;
        for (int i = 0; i < count; i++)
        {
            PedestrianBody body;
            if (Hits[i].TryGetComponent(out body) && body.Owner != null && body.Owner != this) people++;
        }
        crowded = people > densityThreshold;
    }

    private void UpdateNeighbours(float dt)
    {
        checkClock -= dt;
        if (checkClock > 0f || !TakeQuery()) return;
        checkClock = checkInterval;
        int count = Physics.OverlapSphereNonAlloc(Chest, neighbourRadius, Hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        neighbourCount = 0;
        for (int i = 0; i < count && neighbourCount < neighbours.Length; i++)
        {
            PedestrianBody body;
            if (Hits[i].TryGetComponent(out body) && body.Owner != null && body.Owner != this) neighbours[neighbourCount++] = body.Owner;
        }
    }

    // Сосед на том же уровне (не в вагоне, когда мы на платформе) и ещё в игре: горизонтальный вектор к нему.
    private bool ToNeighbour(int i, Vector3 from, out Vector3 to, out PedestrianAI other)
    {
        other = neighbours[i];
        to = Vector3.zero;
        if (other == null || !other.isActiveAndEnabled) return false;
        to = other.transform.position - from;
        if (Mathf.Abs(to.y) > levelTolerance) return false;
        to.y = 0f;
        return true;
    }

    // Отталкивание: сумма векторов от соседей ближе repelRadius, сила затухает с расстоянием.
    private Vector3 Repulsion(Vector3 from)
    {
        Vector3 push = Vector3.zero;
        for (int i = 0; i < neighbourCount; i++)
        {
            Vector3 to;
            PedestrianAI other;
            if (!ToNeighbour(i, from, out to, out other)) continue;
            float d = to.magnitude;
            if (d < repelRadius) push -= (d > 0.001f ? to / d : Fallback()) * (1f - d / repelRadius);
        }
        return push;
    }

    // Торможение перед стоящим по пути; простоял stuckTime — шаг в сторону (сторона — по номеру спавна).
    private float AvoidSpeed(float desired, Vector3 direction, float dt)
    {
        if (sideClock > 0f) return desired;   // уже обходим
        float limit = desired;
        bool blocked = false;
        float cos = Mathf.Cos(blockAngle * Mathf.Deg2Rad);
        Vector3 from = transform.position;
        for (int i = 0; i < neighbourCount; i++)
        {
            Vector3 to;
            PedestrianAI other;
            if (!ToNeighbour(i, from, out to, out other)) continue;
            float d = to.magnitude;
            if (d >= blockRadius || d < 0.001f || Vector3.Dot(direction, to / d) < cos) continue;
            float contact = Radius + other.Radius;
            if (other.speed < 0.3f)
            {
                limit = Mathf.Min(limit, desired * Mathf.Clamp01((d - contact) / Mathf.Max(0.05f, blockRadius - contact)));
                blocked = true;
            }
            else if (d < contact + 0.3f)
            {
                limit = Mathf.Min(limit, other.speed);   // идём следом — не быстрее идущего впереди
            }
        }
        if (blocked && limit < 0.1f && desired > 0.1f) stuckClock += dt;
        else stuckClock = 0f;
        if (stuckClock > stuckTime)
        {
            stuckClock = 0f;
            sideCount++;
            float sign = ((number * 7 + sideCount * 3) & 1) == 0 ? 1f : -1f;
            sideDirection = Vector3.Cross(Vector3.up, direction).normalized * sign;
            sideClock = sideStepTime;
        }
        return limit;
    }

    // Уступаем проход: тот, кого ждём, впереди — держимся yieldGap позади него.
    private float YieldSpeed(float desired, Vector3 direction)
    {
        if (!yieldLeader.isActiveAndEnabled) { yieldLeader = null; return desired; }
        Vector3 to = yieldLeader.transform.position - transform.position;
        to.y = 0f;
        float d = to.magnitude;
        if (d < 0.001f || Vector3.Dot(direction, to / d) < 0.5f) return desired;
        float gap = d - Radius - yieldLeader.Radius;
        return Mathf.Min(desired, Mathf.Max(0f, gap - yieldGap) * 2f);
    }

    // Боковой сдвиг от оси пути: отталкивание, шаг в сторону, иначе — медленный возврат на ось.
    private void UpdateOffset(float dt)
    {
        Vector3 push = Repulsion(transform.position);
        Vector3 velocity = push * repelStrength;
        if (sideClock > 0f)
        {
            sideClock -= dt;
            velocity += (sideDirection * sideStep - offset) * 3f;
        }
        offset += velocity * dt;
        if (push.sqrMagnitude < 0.0001f && sideClock <= 0f) offset = Vector3.MoveTowards(offset, Vector3.zero, returnSpeed * dt);
        offset.y = 0f;
        offset = Vector3.ClampMagnitude(offset, Mathf.Max(maxOffset, sideStep));
    }

    // Капсулы не пересекаются: центры ближе суммы радиусов — мягко раздвигаем (пополам, если сосед тоже уступает).
    private Vector3 Separate(Vector3 position, float dt)
    {
        float rate = Mathf.Min(1f, separationRate * dt);
        for (int i = 0; i < neighbourCount; i++)
        {
            Vector3 to;
            PedestrianAI other;
            if (!ToNeighbour(i, position, out to, out other)) continue;
            float d = to.magnitude;
            float contact = Radius + other.Radius;
            if (d >= contact) continue;
            float share = other.AvoidanceActive && !other.IsRiding ? 0.5f : 1f;
            Vector3 fix = -(d > 0.001f ? to / d : Fallback()) * (contact - d) * share * rate;
            position += fix;
            offset += fix;
        }
        return position;
    }

    // Направление «наугад» для совпавших центров — детерминированно по номеру спавна.
    private Vector3 Fallback()
    {
        return Quaternion.Euler(0f, number * 137.5f, 0f) * Vector3.forward;
    }

    // В вагоне: стоим у якоря, расходимся с соседями в пределах maxRideOffset (сдвиг — в осях вагона).
    private void UpdateRide(float dt, bool avoid)
    {
        Transform frame = ride.parent != null ? ride.parent : ride;
        Vector3 position = ride.position + frame.rotation * rideOffset;
        if (avoid)
        {
            Vector3 world = Repulsion(position) * repelStrength * dt;
            Vector3 separated = Separate(position, dt);
            world += separated - position;
            rideOffset += Quaternion.Inverse(frame.rotation) * world;
            rideOffset.y = 0f;
            rideOffset = Vector3.ClampMagnitude(rideOffset, maxRideOffset);
            offset = Vector3.zero;
            position = ride.position + frame.rotation * rideOffset;
        }
        transform.SetPositionAndRotation(position, ride.rotation * rideRotation);
        if (animator != null) animator.SetFloat(SpeedId, 0f);
    }

    // ---------- Прыжок ----------

    private void ClearJump()
    {
        jumpAt = -1f;
        jumping = false;
        pauseClock = 0f;
    }

    // Старт с текущего места, приземление в точку пути jumpTo; вершина дуги — на jumpHeight выше высокой точки.
    private void StartJump()
    {
        jumping = true;
        jumpClock = 0f;
        speed = 0f;
        offset = Vector3.zero;
        sideClock = 0f;
        jumpFrom = transform.position;
        jumpTarget = path.GetPoint(jumpTo);
        jumpPeak = Mathf.Max(jumpFrom.y, jumpTarget.y) + jumpHeight;
        if (animator != null)
        {
            animator.SetFloat(SpeedId, 0f);
            if (hasJumpClip)
            {
                animator.SetFloat(JumpRateId, jumpClipLength / Mathf.Max(0.05f, jumpDuration));
                animator.SetTrigger(JumpId);
            }
        }
    }

    private void UpdateJump(float dt)
    {
        jumpClock += dt;
        float t = Mathf.Clamp01(jumpClock / Mathf.Max(0.05f, jumpDuration));
        Vector3 position = Vector3.Lerp(jumpFrom, jumpTarget, t);
        position.y = JumpArc.Height(jumpFrom.y, jumpTarget.y, jumpPeak, t);
        Vector3 flat = jumpTarget - jumpFrom;
        flat.y = 0f;
        Quaternion rotation = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat, Vector3.up) : transform.rotation;
        transform.SetPositionAndRotation(position, Quaternion.Slerp(transform.rotation, rotation, turnSmoothing * dt));
        if (t < 1f) return;
        jumping = false;
        distance = jumpTo;
        jumpAt = -1f;
        pauseClock = landPause;
        speed = 0f;
    }
}
