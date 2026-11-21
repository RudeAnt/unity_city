using System.Collections.Generic;
using UnityEngine;

// ПЗ 6–7, задание 2: люди на вокзале — платформа, посадка и высадка.
// 1) На платформе гуляет толпа (crowdCount человек из пула пешеходов) группами по 2–3: стоят у киоска, табло,
//    скамеек (PlatformPoint), через несколько секунд переходят к другой точке; точки выбираются случайно,
//    но детерминированно (свой генератор с seed), с перевесом в сторону свободных — не все к одной.
// 2) За queueLead секунд до прибытия часть групп идёт к линиям ожидания напротив будущих дверей (DoorQueue).
// 3) Когда голова подъезжающего поезда в activateDistance метрах от платформы, в каждом вагоне появляются
//    4–8 пассажиров на маркерах у дверей и в проходе (видны через окна). После открытия дверей они по одному,
//    с задержкой 0.3–1.5 с, идут по полу вагона к порогу, прыгают по дуге вниз на платформу (PedestrianAI.SetJump)
//    и идут к выходу, киоску, табло или скамейке.
// 4) Затем очередь подходит к краю, прыгает вверх на пол вагона, проходит 1.5–2 м внутрь и едет с вагоном;
//    в пул люди возвращаются, когда поезд отъехал на releaseDistance. Не успевшие до закрытия дверей
//    возвращаются к точкам интереса. В двери — по одному: следующий ждёт позади того, кто проходит (Yield).
// Перепад высот прыжка — по реальным высотам: пол вагона (TrainBuilder) и верх платформы (RailwayBuilder).
// Все люди вокзала держат избегание соседей включённым (PedestrianAI.SetStationZone).
// Пока выходят, заходят или стоят в очереди к свободному вагону — Busy (TrainController не закрывает двери),
// а люди в проёме держат проверку Physics.CheckBox у TrainDoors. Лимиты: людей в вагоне и всего в зоне вокзала.
public class StationPassengers : MonoBehaviour
{
    [SerializeField] private TrainController train;
    [SerializeField] private TrainDoors doors;
    [SerializeField] private ObjectPool pool;               // пул пешеходов города
    [SerializeField] private WaypointPath walk;             // маршрут по тротуару к вокзалу (Walk_Station)
    [SerializeField] private Transform[] passengerSpots;    // маркеры мест в вагонах (дочерние объекты вагонов)

    [Header("Маршруты")]
    [SerializeField] private Vector3[] rampRoute;           // от входа на маршруте walk по пандусу до платформы
    [SerializeField] private Vector3 joinPoint;             // точка маршрута walk, где ушедшие продолжают путь
    [SerializeField] private float platformY = 0.9f;
    [SerializeField] private float edgeZ = -123f;           // край платформы у вагонов
    [SerializeField] private float laneEastZ = -120.4f;     // проход вдоль платформы (перед скамьями и киоском)
    [SerializeField] private float laneWestZ = -121.95f;    // узкий проход перед зданием вокзала
    [SerializeField] private float westBoundaryX = -13.4f;  // западнее — здание, идём по laneWestZ
    [SerializeField] private float carFloor = 1.15f;        // пол вагона в осях вагона (начало — головка рельса), м
    [SerializeField] private float pathCorner = 0.35f;
    [SerializeField] private float doorPathCorner = 0.05f;  // скругление путей через дверь (дуга прыжка — по точным точкам)

    [Header("Порог и прыжок")]
    [SerializeField] private float sillX = -1.35f;          // точка порога поперёк вагона (стенка — у -1.45), м
    [SerializeField] private float landingInset = 0.4f;     // приземление на платформу — от края, м
    [SerializeField] private float takeoffInset = 0.3f;     // отталкивание с платформы — от края, м
    [SerializeField] private float clearDistance = 0.6f;    // приземлившийся отошёл на столько — дверь свободна, м

    [Header("Люди")]
    [SerializeField] private int crowdCount = 20;           // на платформе в начале
    [SerializeField] private int minCrowd = 15;             // меньше — подзываем пешеходов с тротуара
    [SerializeField] private int maxCrowd = 25;
    [SerializeField] private int maxInsidePerWagon = 9;
    [SerializeField] private int maxZone = 40;              // всего людей в зоне вокзала (платформа, вагоны, маршрут walk)
    [SerializeField] private int insidersMin = 4;
    [SerializeField] private int insidersMax = 8;
    [SerializeField] private int minOnWalk = 2;
    [SerializeField] private int maxOnWalk = 7;
    [SerializeField] private int seed = 2025;

    [Header("Время и расстояния")]
    [SerializeField] private float queueLead = 50f;         // за столько секунд до прибытия встают в очереди
    [SerializeField] private float queueShare = 0.45f;      // доля групп, которые идут к дверям
    [SerializeField] private float exitShare = 0.35f;       // доля вышедших, которые сразу уходят с вокзала
    [SerializeField] private float activateDistance = 35f;  // голова поезда до начала платформы, м — появляются пассажиры
    [SerializeField] private float platformHalf = 36f;      // от точки остановки до начала платформы, м
    [SerializeField] private float headAhead = 27.5f;       // голова состава от его центра, м
    [SerializeField] private float releaseDistance = 40f;   // поезд отъехал на столько — едущие возвращаются в пул
    [SerializeField] private float idleMin = 8f, idleMax = 18f;
    [SerializeField] private float groupStagger = 0.6f;     // разнос старта внутри группы, с
    [SerializeField] private float alightDelayMin = 0.3f, alightDelayMax = 1.5f;
    [SerializeField] private float doorPassage = 0.6f;      // на проход одного человека через дверь, с
    [SerializeField] private float boardGapMin = 0.3f, boardGapMax = 0.9f;
    [SerializeField] private float boardAfterAlight = 1f;
    [SerializeField] private float boardDepthMin = 1.5f, boardDepthMax = 2f;
    [SerializeField] private float doorZone = 2.5f;         // вышедший занимает проём, пока не отошёл от порога
    [SerializeField] private float catchRadius = 0.5f;

    private readonly List<StationPerson> people = new List<StationPerson>();
    private readonly List<StationGroup> groups = new List<StationGroup>();
    private readonly Dictionary<PedestrianAI, StationPerson> records = new Dictionary<PedestrianAI, StationPerson>();
    private readonly Dictionary<Transform, StationPerson> taken = new Dictionary<Transform, StationPerson>();
    private readonly HashSet<PedestrianAI> considered = new HashSet<PedestrianAI>();
    private readonly Collider[] hits = new Collider[16];
    private readonly List<Vector3> buffer = new List<Vector3>();
    private PlatformPoint[] interests;
    private PlatformPoint[] queues;
    private StationGroup[] lastAlightGroup;
    private StationPerson[] doorLeader;                     // последний, кто пошёл через эту дверь
    private float[] nextBoard;
    private System.Random random;
    private float joinDistance;
    private int onWalk;
    private bool initialized, stopActive, queuedThisCycle, insidersSpawned;
    private float consideredClock;

    public int ZoneCount { get { return people.Count + onWalk; } }

    public int CrowdCount
    {
        get
        {
            int n = 0;
            foreach (StationPerson p in people) if (OnPlatform(p)) n++;
            return n;
        }
    }

    // Путь к дверям занят: кто-то ещё выйдет, заходит, ждёт в очереди к вагону со свободными местами или стоит в проёме.
    public bool Busy
    {
        get
        {
            foreach (StationPerson p in people)
            {
                if (p.state == StationPersonState.Waiting && stopActive) return true;
                if (p.state == StationPersonState.Boarding) return true;
                if (p.state == StationPersonState.Queued && p.door >= 0 && Inside(Car(p.door)) < maxInsidePerWagon) return true;
                if (p.door >= 0 && p.started && (p.state == StationPersonState.Walking || p.state == StationPersonState.Exiting)
                    && p.ai.Distance < p.sillDistance + doorZone) return true;
            }
            return false;
        }
    }

    // Вызывается сборщиком сцены (CitySceneBuilder).
    public void Configure(TrainController newTrain, TrainDoors newDoors, ObjectPool newPool, WaypointPath newWalk,
        Transform[] newSpots, Vector3[] newRampRoute, Vector3 newJoinPoint, float newPlatformY, float newEdgeZ,
        float newPlatformHalf, float newHeadAhead, float newCarFloor)
    {
        carFloor = newCarFloor;
        train = newTrain;
        doors = newDoors;
        pool = newPool;
        walk = newWalk;
        passengerSpots = newSpots;
        rampRoute = newRampRoute;
        joinPoint = newJoinPoint;
        platformY = newPlatformY;
        edgeZ = newEdgeZ;
        platformHalf = newPlatformHalf;
        headAhead = newHeadAhead;
    }

    private void Update()
    {
        if (train == null || doors == null || pool == null || walk == null || rampRoute == null || rampRoute.Length < 2) return;
        if (!initialized) Initialize();   // первый Update — после Start всех спавнеров, пешеходы уже на маршрутах
        float now = Time.time;

        // Поезд подъезжает — пассажиры появляются в вагонах.
        if (train.IsArriving && !insidersSpawned &&
            train.DistanceToStop - (platformHalf + headAhead) <= activateDistance)
        {
            insidersSpawned = true;
            SpawnInsiders();
        }

        // Скоро поезд — часть групп встаёт в очереди.
        if (!queuedThisCycle && train.TimeToArrival <= queueLead)
        {
            queuedThisCycle = true;
            FormQueues();
        }

        // Стоянка: двери открыты — выход, затем вход; двери закрываются — не успевшие уходят.
        bool open = train.BoardingOpen;
        if (open && !stopActive) BeginStop(now);
        if (stopActive && open) ProcessDoors(now);
        if (stopActive && !open && !doors.IsOpen) EndStop();

        // Поезд тронулся: вошедшие едут с вагоном, отъехал — в пул.
        if (train.HasLeft)
        {
            for (int i = people.Count - 1; i >= 0; i--)
            {
                StationPerson p = people[i];
                if (p.state == StationPersonState.Boarding) { p.ai.Ride(p.spot); p.state = StationPersonState.Riding; }
                if (train.DepartedDistance > releaseDistance &&
                    (p.state == StationPersonState.Riding || p.state == StationPersonState.Waiting)) Release(p);
            }
            if (train.DepartedDistance > releaseDistance)
            {
                insidersSpawned = false;
                queuedThisCycle = false;
            }
        }

        UpdateGroups(now, Time.deltaTime);
        UpdatePeople(now);
        CatchFromWalk(now);
    }

    // ---------- Подготовка ----------

    private void Initialize()
    {
        initialized = true;
        random = new System.Random(seed);
        List<PlatformPoint> poi = new List<PlatformPoint>();
        List<PlatformPoint> door = new List<PlatformPoint>();
        foreach (PlatformPoint point in FindObjectsOfType<PlatformPoint>())
        {
            if (point.Slots == null || point.Slots.Length == 0) continue;
            (point.Type == PlatformPointType.DoorQueue ? door : poi).Add(point);
        }
        // Порядок не зависит от порядка объектов в сцене: точки — по координате x, очереди — по номеру двери.
        poi.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
        door.Sort((a, b) => QueueIndex(a).CompareTo(QueueIndex(b)));
        interests = poi.ToArray();
        queues = door.ToArray();
        int doorCount = doors.Doorways != null ? doors.Doorways.Length : 0;
        lastAlightGroup = new StationGroup[doorCount];
        doorLeader = new StationPerson[doorCount];
        nextBoard = new float[doorCount];

        joinDistance = NearestDistance(walk, joinPoint);
        foreach (PedestrianAI ai in FindObjectsOfType<PedestrianAI>())
        {
            if (ai.CurrentPath == walk) onWalk++;
        }

        // Толпа на платформе: группы по 2–3 у свободных точек, таймеры вразнобой.
        int left = crowdCount;
        while (left > 0 && ZoneCount < maxZone)
        {
            int size = Mathf.Min(left, random.Next(2, 4));
            PlatformPoint point = PickPoint(size, null);
            if (point == null) break;
            StationGroup group = new StationGroup { point = point, timer = Range(0f, idleMax) };
            groups.Add(group);
            foreach (Transform slot in FreeSlots(point, size))
            {
                StationPerson p = Spawn(slot.position, slot.rotation);
                if (p == null) break;
                Join(group, p);
                Occupy(p, point, slot);
                Go(p, slot.position - slot.forward * 0.3f, slot.position);
                p.ai.Redirect(p.path, p.path.Length);
                p.ai.Face(slot.forward);
                p.state = StationPersonState.Idle;
                left--;
            }
        }
    }

    private static int QueueIndex(PlatformPoint point)
    {
        int underscore = point.name.LastIndexOf('_');
        int index;
        return underscore >= 0 && int.TryParse(point.name.Substring(underscore + 1), out index) ? index : 0;
    }

    // ---------- Группы на платформе ----------

    private void UpdateGroups(float now, float dt)
    {
        for (int g = groups.Count - 1; g >= 0; g--)
        {
            StationGroup group = groups[g];
            if (group.members.Count == 0) { groups.RemoveAt(g); continue; }
            if (group.point != null && group.point.Type == PlatformPointType.DoorQueue)
            {
                if (group.leave) MoveGroup(group, PickPoint(group.members.Count, null), now);
                continue;
            }
            bool settled = true;
            foreach (StationPerson p in group.members) if (p.state != StationPersonState.Idle) settled = false;
            if (!settled) continue;
            group.timer -= dt;
            if (group.timer <= 0f) MoveGroup(group, PickPoint(group.members.Count, group.point), now);
        }
    }

    // Группа идёт к точке (интереса или очереди): каждому — свободный слот, старт с небольшим разносом.
    private void MoveGroup(StationGroup group, PlatformPoint point, float now)
    {
        if (point == null) { group.timer = Range(2f, 4f); return; }
        List<Transform> slots = FreeSlots(point, group.members.Count);
        if (slots.Count < group.members.Count) { group.timer = Range(2f, 4f); return; }
        float start = now;
        for (int i = 0; i < group.members.Count; i++)
        {
            StationPerson p = group.members[i];
            Occupy(p, point, slots[i]);
            p.door = point.Type == PlatformPointType.DoorQueue ? System.Array.IndexOf(queues, point) : -1;
            p.state = StationPersonState.Walking;
            p.started = false;
            p.sillDistance = -1000f;
            p.landDistance = -1f;
            p.leader = null;
            p.startTime = start;
            start += Range(0f, groupStagger);
        }
        group.point = point;
        group.leave = false;
        group.timer = Range(idleMin, idleMax);
    }

    // Случайная (по своему генератору) точка интереса с вероятностью, пропорциональной числу свободных слотов.
    private PlatformPoint PickPoint(int need, PlatformPoint exclude)
    {
        int total = 0;
        foreach (PlatformPoint point in interests)
        {
            int free = FreeCount(point);
            if (point != exclude && free >= need) total += free;
        }
        if (total == 0) return null;
        int pick = random.Next(total);
        foreach (PlatformPoint point in interests)
        {
            int free = FreeCount(point);
            if (point == exclude || free < need) continue;
            if (pick < free) return point;
            pick -= free;
        }
        return null;
    }

    // Часть групп с точек интереса уходит к очередям, двери — по кругу, только к очереди со свободными местами.
    private void FormQueues()
    {
        if (queues.Length == 0) return;
        int next = random.Next(queues.Length);
        foreach (StationGroup group in groups)
        {
            if (group.point == null || group.point.Type == PlatformPointType.DoorQueue) continue;
            if (random.NextDouble() > queueShare) continue;
            for (int k = 0; k < queues.Length; k++)
            {
                PlatformPoint queue = queues[(next + k) % queues.Length];
                if (FreeCount(queue) < group.members.Count) continue;
                MoveGroup(group, queue, Time.time);
                next = (next + k + 1) % queues.Length;
                break;
            }
        }
    }

    // ---------- Стоянка ----------

    // Двери открылись: каждому в вагоне — время выхода (по одному через свою дверь, с задержкой 0.3–1.5 с).
    private void BeginStop(float now)
    {
        stopActive = true;
        for (int d = 0; d < nextBoard.Length; d++)
        {
            List<StationPerson> waiting = new List<StationPerson>();
            foreach (StationPerson p in people) if (p.state == StationPersonState.Waiting && p.door == d) waiting.Add(p);
            Vector3 doorway = doors.Doorways[d].position;
            waiting.Sort((a, b) => (a.spot.position - doorway).sqrMagnitude.CompareTo((b.spot.position - doorway).sqrMagnitude));
            float t = now + Range(alightDelayMin, alightDelayMax);
            foreach (StationPerson p in waiting)
            {
                p.startTime = t;
                t += Range(alightDelayMin, alightDelayMax) + doorPassage;
            }
            nextBoard[d] = waiting.Count > 0 ? t + boardAfterAlight : now + boardAfterAlight;
            lastAlightGroup[d] = null;
            doorLeader[d] = null;
        }
    }

    private void ProcessDoors(float now)
    {
        for (int i = 0; i < people.Count; i++)
        {
            StationPerson p = people[i];
            if (p.state == StationPersonState.Waiting && now >= p.startTime) StartAlight(p);
        }
        for (int d = 0; d < nextBoard.Length; d++)
        {
            if (now < nextBoard[d] || d >= queues.Length) continue;
            bool stillLeaving = false;
            StationPerson first = null;
            int firstSlot = int.MaxValue;
            foreach (StationPerson p in people)
            {
                if (p.state == StationPersonState.Waiting && p.door == d) stillLeaving = true;
                if (p.state != StationPersonState.Queued || p.point != queues[d]) continue;
                int index = System.Array.IndexOf(queues[d].Slots, p.slot);
                if (index < firstSlot) { firstSlot = index; first = p; }
            }
            if (stillLeaving || first == null || Inside(Car(d)) >= maxInsidePerWagon) continue;
            StartBoard(first, d);
            nextBoard[d] = now + Range(boardGapMin, boardGapMax) + doorPassage;
        }
    }

    // Двери закрываются: кто не дошёл до порога — назад к точкам интереса; очереди расходятся.
    private void EndStop()
    {
        stopActive = false;
        for (int i = people.Count - 1; i >= 0; i--)
        {
            StationPerson p = people[i];
            if (p.state != StationPersonState.Boarding || p.ai.IsJumping || p.ai.Distance >= p.sillDistance) continue;
            p.spot = null;
            p.car = null;
            p.door = -1;
            StationGroup group = new StationGroup();
            groups.Add(group);
            Join(group, p);
            PlatformPoint point = PickPoint(1, null);
            if (point != null) MoveGroup(group, point, Time.time);
            else StartExit(p, Time.time);
        }
        foreach (StationGroup group in groups)
        {
            if (group.point != null && group.point.Type == PlatformPointType.DoorQueue) group.leave = true;
        }
    }

    // Пассажиры в вагонах: случайные маркеры каждого вагона, не больше лимитов вагона и зоны.
    private void SpawnInsiders()
    {
        if (passengerSpots == null) return;
        Dictionary<Transform, List<Transform>> byCar = new Dictionary<Transform, List<Transform>>();
        List<Transform> cars = new List<Transform>();
        foreach (Transform spot in passengerSpots)
        {
            if (spot == null || taken.ContainsKey(spot)) continue;
            if (!byCar.ContainsKey(spot.parent)) { byCar[spot.parent] = new List<Transform>(); cars.Add(spot.parent); }
            byCar[spot.parent].Add(spot);
        }
        foreach (Transform car in cars)
        {
            List<Transform> free = byCar[car];
            for (int i = free.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                Transform swap = free[i]; free[i] = free[j]; free[j] = swap;
            }
            int count = Mathf.Min(random.Next(insidersMin, insidersMax + 1), free.Count, maxInsidePerWagon - Inside(car));
            for (int i = 0; i < count && ZoneCount < maxZone; i++)
            {
                StationPerson p = Spawn(free[i].position, free[i].rotation);
                if (p == null) return;
                p.ai.Ride(free[i]);
                p.spot = free[i];
                p.car = car;
                p.door = NearestDoor(car, free[i].position);
                p.state = StationPersonState.Waiting;
                taken[free[i]] = p;
            }
        }
    }

    // Выход: от места к двери, через порог на платформу, дальше — к точке интереса (группой) или с вокзала.
    private void StartAlight(StationPerson p)
    {
        int d = p.door;
        Vector3 step;
        Vector3 sill;
        buffer.Clear();
        buffer.Add(p.ai.transform.position);
        InsidePoints(p.car, d, p.spot.position, out sill, out step);
        taken.Remove(p.spot);
        p.spot = null;
        p.car = null;

        bool exit = (random.NextDouble() < exitShare || CrowdCount >= maxCrowd) && onWalk + Exiting() < maxOnWalk;
        PlatformPoint point = null;
        Transform slot = null;
        StationGroup group = lastAlightGroup[d];
        if (!exit)
        {
            if (group != null && group.members.Count < 3 && group.point != null && FreeCount(group.point) > 0)
            {
                point = group.point;
            }
            else
            {
                group = null;
                point = PickPoint(1, null);
            }
            if (point != null) slot = FreeSlots(point, 1)[0];
            else exit = true;
        }

        if (exit)
        {
            ExitPoints(step);
            p.state = StationPersonState.Exiting;
        }
        else
        {
            AppendRoute(step, slot.position);
            if (group == null)
            {
                group = new StationGroup { point = point, timer = Range(idleMin, idleMax) };
                groups.Add(group);
                lastAlightGroup[d] = group;
            }
            Join(group, p);
            Occupy(p, point, slot);
            p.state = StationPersonState.Walking;
        }
        GoBuffer(p, doorPathCorner);
        // Прыжок: с порога (по полу вагона) вниз в точку приземления на платформе.
        p.sillDistance = NearestDistance(p.path, sill);
        p.landDistance = NearestDistance(p.path, step);
        p.ai.SetJump(Mathf.Max(0f, p.sillDistance - doorPathCorner), Mathf.Min(p.path.Length, p.landDistance + doorPathCorner));
        TakeDoor(p, d);
        p.started = true;
    }

    // Вход: от места в очереди к порогу и на 1.5–2 м внутрь вагона, там — свой якорь (дочерний объект вагона).
    private void StartBoard(StationPerson p, int d)
    {
        Transform doorway = doors.Doorways[d];
        Transform car = doorway.parent;
        Vector3 sill;
        Vector3 step;
        float floor = carFloor;
        float z = doorway.localPosition.z;
        if (p.anchor == null) p.anchor = new GameObject("RideAnchor").transform;
        p.anchor.SetParent(car, false);
        p.anchor.localPosition = new Vector3(sillX + Range(boardDepthMin, boardDepthMax), floor, z + Range(-0.45f, 0.45f));
        p.anchor.localRotation = Quaternion.Euler(0f, 90f + Range(-60f, 60f), 0f);

        Vector3 inside = car.TransformPoint(new Vector3(-0.6f, floor, z));
        sill = car.TransformPoint(new Vector3(sillX, floor, z));
        step = new Vector3(sill.x, platformY, edgeZ + takeoffInset);
        buffer.Clear();
        buffer.Add(p.ai.transform.position);   // из очереди — прямо к краю напротив двери
        buffer.Add(step);
        buffer.Add(sill);
        buffer.Add(inside);
        buffer.Add(p.anchor.position);

        Leave(p);
        p.spot = p.anchor;
        p.car = car;
        p.door = d;
        p.state = StationPersonState.Boarding;
        GoBuffer(p, doorPathCorner);
        // Прыжок: от края платформы вверх на пол вагона у порога. sillDistance — точка прыжка (дальше — успел).
        p.sillDistance = Mathf.Max(0f, NearestDistance(p.path, step) - doorPathCorner);
        p.landDistance = -1f;
        p.ai.SetJump(p.sillDistance, Mathf.Min(p.path.Length, NearestDistance(p.path, sill) + doorPathCorner));
        TakeDoor(p, d);
        p.started = true;
    }

    // Через дверь — по одному: новый проходящий уступает тому, кто пошёл перед ним и ещё не прошёл.
    private void TakeDoor(StationPerson p, int d)
    {
        StationPerson leader = doorLeader[d];
        p.leader = leader != null && leader != p && !Passed(leader) ? leader : null;
        p.ai.Yield(p.leader != null ? p.leader.ai : null);
        doorLeader[d] = p;
    }

    // Прошёл дверь: вошедший уже едет, вышедший приземлился и отошёл от места приземления (или ушёл с пути).
    private bool Passed(StationPerson p)
    {
        if (p.ai == null || !p.ai.isActiveAndEnabled || p.ai.CurrentPath != p.path) return true;
        if (p.state == StationPersonState.Riding) return true;
        if (p.state == StationPersonState.Boarding || p.ai.IsJumping) return false;
        if (p.landDistance < 0f) return true;
        return p.ai.Distance > p.landDistance + clearDistance;
    }

    // ---------- Люди ----------

    private void UpdatePeople(float now)
    {
        for (int i = people.Count - 1; i >= 0; i--)
        {
            StationPerson p = people[i];
            if (p.ai == null || !p.ai.gameObject.activeInHierarchy) { Forget(p); continue; }
            if (p.leader != null && Passed(p.leader))
            {
                p.leader = null;
                p.ai.Yield(null);
            }
            switch (p.state)
            {
                case StationPersonState.Walking:
                    if (!p.started && now >= p.startTime)
                    {
                        buffer.Clear();
                        buffer.Add(p.ai.transform.position);
                        AppendRoute(p.ai.transform.position, p.slot.position);
                        GoBuffer(p);
                        p.started = true;
                    }
                    else if (p.started && p.ai.AtPathEnd)
                    {
                        p.ai.Face(p.slot.forward);
                        bool queued = p.point != null && p.point.Type == PlatformPointType.DoorQueue;
                        p.state = queued ? StationPersonState.Queued : StationPersonState.Idle;
                        if (!queued) p.door = -1;
                    }
                    break;
                case StationPersonState.Exiting:
                    if (!p.started && now >= p.startTime)
                    {
                        buffer.Clear();
                        buffer.Add(p.ai.transform.position);
                        ExitPoints(p.ai.transform.position);
                        GoBuffer(p);
                        p.started = true;
                    }
                    else if (p.started && p.ai.AtPathEnd)
                    {
                        // Сошёл с платформы — дальше обычный пешеход маршрута walk.
                        p.ai.Redirect(walk, joinDistance);
                        p.ai.SetStationZone(false);
                        onWalk++;
                        Forget(p);
                    }
                    break;
                case StationPersonState.Boarding:
                    if (p.ai.AtPathEnd)
                    {
                        p.ai.Ride(p.spot);
                        p.state = StationPersonState.Riding;
                    }
                    break;
            }
        }
    }

    private void StartExit(StationPerson p, float now)
    {
        Leave(p);
        p.state = StationPersonState.Exiting;
        p.started = false;
        p.sillDistance = -1000f;
        p.landDistance = -1f;
        p.leader = null;
        p.startTime = now;
    }

    // Мало людей на платформе — пешеход маршрута walk у входа сворачивает на вокзал.
    private void CatchFromWalk(float now)
    {
        if (now > consideredClock) { considered.Clear(); consideredClock = now + 20f; }
        if (CrowdCount >= minCrowd || ZoneCount >= maxZone || onWalk <= minOnWalk) return;
        int count = Physics.OverlapSphereNonAlloc(rampRoute[0], catchRadius, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            PedestrianAI ai = hits[i].GetComponentInParent<PedestrianAI>();
            if (ai == null || ai.CurrentPath != walk || considered.Contains(ai)) continue;
            considered.Add(ai);
            PlatformPoint point = PickPoint(1, null);
            if (point == null) return;
            StationPerson p = Record(ai);
            people.Add(p);
            onWalk--;
            StationGroup group = new StationGroup { point = point, timer = Range(idleMin, idleMax) };
            groups.Add(group);
            Join(group, p);
            Transform slot = FreeSlots(point, 1)[0];
            Occupy(p, point, slot);
            buffer.Clear();
            for (int k = 0; k < rampRoute.Length; k++) buffer.Add(rampRoute[k]);
            AppendRoute(rampRoute[rampRoute.Length - 1], slot.position);
            GoBuffer(p);
            p.state = StationPersonState.Walking;
            p.started = true;
            p.door = -1;
            return;
        }
    }

    private bool OnPlatform(StationPerson p)
    {
        return p.state == StationPersonState.Idle || p.state == StationPersonState.Walking || p.state == StationPersonState.Queued;
    }

    private int Exiting()
    {
        int n = 0;
        foreach (StationPerson p in people) if (p.state == StationPersonState.Exiting) n++;
        return n;
    }

    // Сколько людей внутри вагона (едут, ждут выхода или уже заходят).
    private int Inside(Transform car)
    {
        int n = 0;
        foreach (StationPerson p in people)
        {
            if (p.car == car && (p.state == StationPersonState.Riding || p.state == StationPersonState.Waiting ||
                p.state == StationPersonState.Boarding)) n++;
        }
        return n;
    }

    private Transform Car(int door)
    {
        return doors.Doorways != null && door >= 0 && door < doors.Doorways.Length ? doors.Doorways[door].parent : null;
    }

    private int NearestDoor(Transform car, Vector3 position)
    {
        int best = 0;
        float bestSqr = float.MaxValue;
        for (int d = 0; d < doors.Doorways.Length; d++)
        {
            if (doors.Doorways[d].parent != car) continue;
            float sqr = (doors.Doorways[d].position - position).sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; best = d; }
        }
        return best;
    }

    // Пешеход из пула под управлением вокзала; аниматор вдали не считает кости (CullUpdateTransforms).
    private StationPerson Spawn(Vector3 position, Quaternion rotation)
    {
        if (ZoneCount >= maxZone) return null;
        GameObject go = pool.Get(position, rotation);
        PedestrianAI ai = go != null ? go.GetComponent<PedestrianAI>() : null;
        if (ai == null) return null;
        ai.Begin(null, 0f);
        StationPerson p = Record(ai);
        people.Add(p);
        return p;
    }

    private StationPerson Record(PedestrianAI ai)
    {
        StationPerson p;
        if (!records.TryGetValue(ai, out p))
        {
            p = new StationPerson { ai = ai };
            records[ai] = p;
        }
        p.state = StationPersonState.Idle;
        p.group = null;
        p.point = null;
        p.slot = null;
        p.spot = null;
        p.car = null;
        p.door = -1;
        p.started = false;
        p.sillDistance = -1000f;
        p.landDistance = -1f;
        p.leader = null;
        ai.SetStationZone(true);
        Animator animator = ai.GetComponentInChildren<Animator>();
        if (animator != null) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        return p;
    }

    // Вернуть в пул (уехал в вагоне).
    private void Release(StationPerson p)
    {
        Forget(p);
        ObjectPool.ReleaseObject(p.ai.gameObject);
    }

    // Убрать из-под управления вокзала: освободить слот и место, выйти из группы.
    private void Forget(StationPerson p)
    {
        Leave(p);
        if (p.spot != null && taken.ContainsKey(p.spot) && taken[p.spot] == p) taken.Remove(p.spot);
        p.spot = null;
        people.Remove(p);
    }

    private void Leave(StationPerson p)
    {
        if (p.slot != null && taken.ContainsKey(p.slot) && taken[p.slot] == p) taken.Remove(p.slot);
        p.slot = null;
        p.point = null;
        if (p.group != null) p.group.members.Remove(p);
        p.group = null;
    }

    private void Join(StationGroup group, StationPerson p)
    {
        if (p.group != null) p.group.members.Remove(p);
        p.group = group;
        group.members.Add(p);
    }

    private void Occupy(StationPerson p, PlatformPoint point, Transform slot)
    {
        if (p.slot != null && taken.ContainsKey(p.slot) && taken[p.slot] == p) taken.Remove(p.slot);
        p.point = point;
        p.slot = slot;
        taken[slot] = p;
    }

    private int FreeCount(PlatformPoint point)
    {
        int n = 0;
        foreach (Transform slot in point.Slots) if (!taken.ContainsKey(slot)) n++;
        return n;
    }

    private List<Transform> FreeSlots(PlatformPoint point, int count)
    {
        List<Transform> free = new List<Transform>();
        foreach (Transform slot in point.Slots)
        {
            if (free.Count >= count) break;
            if (!taken.ContainsKey(slot)) free.Add(slot);
        }
        return free;
    }

    // ---------- Маршруты ----------

    // Внутри вагона: от места через проход к двери и порогу, оттуда — прыжок в точку приземления на платформе
    // (точки дописываются в buffer; отрезок порог → платформа не проходится шагом, по нему — дуга прыжка).
    private void InsidePoints(Transform car, int d, Vector3 from, out Vector3 sill, out Vector3 step)
    {
        Transform doorway = doors.Doorways[d];
        float floor = carFloor;
        float z = doorway.localPosition.z;
        float sign = Mathf.Sign(z);
        Vector3 local = car.InverseTransformPoint(from);
        if (Mathf.Abs(local.z) < Mathf.Abs(z) - 1.2f) buffer.Add(car.TransformPoint(new Vector3(0f, floor, z - sign * 1f)));
        buffer.Add(car.TransformPoint(new Vector3(-0.6f, floor, z)));
        sill = car.TransformPoint(new Vector3(sillX, floor, z));
        step = new Vector3(sill.x, platformY, edgeZ + landingInset);
        buffer.Add(sill);
        buffer.Add(step);
    }

    // По платформе: к проходу, вдоль него (перед зданием — по узкому проходу), к цели.
    private void AppendRoute(Vector3 from, Vector3 to)
    {
        float laneFrom = Lane(from.x), laneTo = Lane(to.x);
        buffer.Add(new Vector3(from.x, platformY, laneFrom));
        if (!Mathf.Approximately(laneFrom, laneTo))
        {
            float x = westBoundaryX + 0.4f;
            buffer.Add(new Vector3(x, platformY, laneFrom));
            buffer.Add(new Vector3(x, platformY, laneTo));
        }
        buffer.Add(new Vector3(to.x, platformY, laneTo));
        buffer.Add(to);
    }

    // С платформы: к верху пандуса, вниз на тротуар, в точку маршрута walk.
    private void ExitPoints(Vector3 from)
    {
        AppendRoute(from, rampRoute[rampRoute.Length - 1]);
        for (int k = rampRoute.Length - 2; k >= 1; k--) buffer.Add(rampRoute[k]);
        buffer.Add(joinPoint);
    }

    private float Lane(float x)
    {
        return x < westBoundaryX ? laneWestZ : laneEastZ;
    }

    private void Go(StationPerson p, Vector3 a, Vector3 b)
    {
        buffer.Clear();
        buffer.Add(a);
        buffer.Add(b);
        GoBuffer(p);
    }

    // Точки из buffer (без повторов) — в собственный путь человека; путь перестраивается и назначается заново.
    private void GoBuffer(StationPerson p)
    {
        GoBuffer(p, pathCorner);
    }

    private void GoBuffer(StationPerson p, float corner)
    {
        if (p.path == null)
        {
            GameObject go = new GameObject("StationPath");
            go.transform.SetParent(transform.parent, false);
            p.path = go.AddComponent<WaypointPath>();
            p.path.loop = false;
        }
        p.path.cornerRadius = corner;
        List<Transform> points = new List<Transform>();
        Transform root = p.path.transform;
        Vector3 last = new Vector3(float.MaxValue, 0f, 0f);
        foreach (Vector3 point in buffer)
        {
            if ((point - last).sqrMagnitude < 0.0025f) continue;
            last = point;
            if (points.Count >= root.childCount) new GameObject("P").transform.SetParent(root, false);
            Transform t = root.GetChild(points.Count);
            t.position = point;
            points.Add(t);
        }
        if (points.Count == 1)
        {
            if (root.childCount < 2) new GameObject("P").transform.SetParent(root, false);
            Transform t = root.GetChild(1);
            t.position = points[0].position;
            points.Add(t);
        }
        p.path.points = points.ToArray();
        p.path.Build();
        p.ai.Redirect(p.path, 0f);
    }

    private float Range(float min, float max)
    {
        return min + (float)random.NextDouble() * (max - min);
    }

    // Расстояние по пути до ближайшей к точке позиции: перебор с шагом 0.25 м, затем уточнение с шагом 0.01 м.
    private static float NearestDistance(WaypointPath path, Vector3 point)
    {
        float best = 0f;
        float bestSqr = float.MaxValue;
        for (float s = 0f; s <= path.Length; s += 0.25f) Closer(path, point, s, ref best, ref bestSqr);
        float from = Mathf.Max(0f, best - 0.25f), to = Mathf.Min(path.Length, best + 0.25f);
        for (float s = from; s <= to; s += 0.01f) Closer(path, point, s, ref best, ref bestSqr);
        return best;
    }

    private static void Closer(WaypointPath path, Vector3 point, float s, ref float best, ref float bestSqr)
    {
        float d = (path.GetPoint(s) - point).sqrMagnitude;
        if (d < bestSqr)
        {
            bestSqr = d;
            best = s;
        }
    }
}
