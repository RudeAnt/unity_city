using System.Collections.Generic;
using UnityEngine;

// ПЗ 6–7, задание 2: посадка и высадка на вокзале. Пока поезд стоит с открытыми дверями:
// 1) высадка по расписанию (не по физике): из пула пешеходов у порогов дверей по очереди появляются
//    пассажиры и идут по платформе к выходу, спускаются на тротуар и дальше гуляют по маршруту Walk_Station;
// 2) после высадки — посадка: часть пешеходов, дошедших по Walk_Station до входа на вокзал, сворачивает
//    на платформу, идёт к своей двери и на пороге возвращается в пул (внутри вагона людей не рисуем).
// Число людей на платформе ограничено, на маршруте вокзала всегда остаётся несколько пешеходов.
// Пока кто-то идёт к двери или стоит у порога, Busy = true — TrainController не закрывает двери.
// Если двери всё же закрываются по таймеру, не успевшие разворачиваются и уходят с платформы.
public class StationPassengers : MonoBehaviour
{
    [SerializeField] private TrainController train;
    [SerializeField] private TrainDoors doors;
    [SerializeField] private ObjectPool pool;               // пул пешеходов города
    [SerializeField] private WaypointPath walk;             // маршрут по тротуару к вокзалу (Walk_Station)

    [Header("Маршрут по платформе")]
    [SerializeField] private Vector3[] boardRoute;          // от входа (на маршруте walk) до начала прохода вдоль вагонов
    [SerializeField] private Vector3 joinPoint;             // точка маршрута walk, где вышедшие продолжают путь
    [SerializeField] private float edgeZ = -123f;           // порог двери — край платформы
    [SerializeField] private float cornerRadius = 0.6f;

    [Header("Люди")]
    [SerializeField] private int maxOnPlatform = 8;         // одновременно на платформе (входящие + выходящие)
    [SerializeField] private int[] alightSchedule = { 3, 2, 4, 1, 3 };   // сколько выходит на каждой остановке
    [SerializeField] private float alightInterval = 1.4f;   // между выходами, с
    [SerializeField] private float boardDelay = 1.5f;       // посадка начинается через столько после последнего вышедшего, с
    [SerializeField] private float boardChance = 0.7f;      // доля проходящих мимо входа, кто садится
    [SerializeField] private float catchRadius = 0.5f;      // радиус «входа» на маршруте walk, м
    [SerializeField] private int minOnWalk = 2;             // столько пешеходов всегда остаётся на маршруте
    [SerializeField] private int maxOnWalk = 7;             // больше на маршрут не выпускаем
    [SerializeField] private float doorZone = 3f;           // вышедший занимает путь у двери первые столько метров

    private WaypointPath[] boardPaths;
    private WaypointPath[] exitPaths;
    private readonly List<PedestrianAI> boarders = new List<PedestrianAI>();
    private readonly List<PedestrianAI> leavers = new List<PedestrianAI>();
    private readonly HashSet<PedestrianAI> considered = new HashSet<PedestrianAI>();
    private readonly Collider[] hits = new Collider[16];
    private float joinDistance;
    private int onWalk = -1;
    private int stopIndex;
    private int toAlight;
    private float alightClock;
    private float boardAfter;
    private int nextDoor;
    private bool stopActive;

    public int OnPlatform { get { return boarders.Count + leavers.Count; } }

    // Путь к дверям занят: ещё выходят, кто-то идёт садиться или только что вышел и стоит у порога.
    public bool Busy
    {
        get
        {
            if (toAlight > 0 || boarders.Count > 0) return true;
            for (int i = 0; i < leavers.Count; i++)
            {
                if (leavers[i] != null && leavers[i].CurrentPath != walk && leavers[i].Distance < doorZone) return true;
            }
            return false;
        }
    }

    // Вызывается сборщиком сцены (CitySceneBuilder).
    public void Configure(TrainController newTrain, TrainDoors newDoors, ObjectPool newPool, WaypointPath newWalk,
        Vector3[] newBoardRoute, Vector3 newJoinPoint, float newEdgeZ)
    {
        train = newTrain;
        doors = newDoors;
        pool = newPool;
        walk = newWalk;
        boardRoute = newBoardRoute;
        joinPoint = newJoinPoint;
        edgeZ = newEdgeZ;
    }

    private void Update()
    {
        if (train == null || doors == null || pool == null || walk == null || boardRoute == null || boardRoute.Length == 0) return;

        bool open = train.BoardingOpen;
        if (open && !stopActive) BeginStop();
        if (!open && !doors.IsOpen) stopActive = false;

        if (open) Alight(Time.deltaTime);
        if (open && toAlight == 0 && Time.time >= boardAfter) CatchBoarders();
        UpdateBoarders();
        UpdateLeavers();
    }

    // Начало стоянки: пути строятся один раз (поезд встаёт в одно и то же место), берётся число выходящих.
    private void BeginStop()
    {
        stopActive = true;
        if (boardPaths == null) BuildPaths();
        if (onWalk < 0)
        {
            onWalk = 0;
            foreach (PedestrianAI ai in FindObjectsOfType<PedestrianAI>())
            {
                if (ai.CurrentPath == walk) onWalk++;
            }
        }
        toAlight = alightSchedule != null && alightSchedule.Length > 0 ? alightSchedule[stopIndex % alightSchedule.Length] : 0;
        stopIndex++;
        alightClock = 0.4f;
        boardAfter = Time.time + boardDelay;
        considered.Clear();
    }

    // Для каждой двери: путь посадки (вход → проход вдоль вагонов → порог) и обратный путь высадки (порог → … → joinPoint).
    private void BuildPaths()
    {
        Transform[] doorways = doors.Doorways;
        int n = doorways != null ? doorways.Length : 0;
        boardPaths = new WaypointPath[n];
        exitPaths = new WaypointPath[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 lane = boardRoute[boardRoute.Length - 1];
            Vector3 aisle = new Vector3(doorways[i].position.x, lane.y, lane.z);
            Vector3 threshold = new Vector3(doorways[i].position.x, lane.y, edgeZ);
            List<Vector3> board = new List<Vector3>(boardRoute) { aisle, threshold };
            List<Vector3> exit = new List<Vector3> { threshold, aisle };
            for (int k = boardRoute.Length - 1; k >= 1; k--) exit.Add(boardRoute[k]);
            exit.Add(joinPoint);
            boardPaths[i] = MakePath("Board_" + i, board);
            exitPaths[i] = MakePath("Exit_" + i, exit);
        }
        joinDistance = NearestDistance(walk, joinPoint);
    }

    private WaypointPath MakePath(string name, List<Vector3> points)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform.parent, false);
        WaypointPath path = go.AddComponent<WaypointPath>();
        path.points = new Transform[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            Transform t = new GameObject("P" + i).transform;
            t.SetParent(go.transform, false);
            t.position = points[i];
            path.points[i] = t;
        }
        path.loop = false;
        path.cornerRadius = cornerRadius;
        path.Build();
        return path;
    }

    // Высадка: по одному пассажиру через alightInterval, двери — по кругу.
    private void Alight(float dt)
    {
        if (toAlight <= 0 || exitPaths.Length == 0) return;
        alightClock -= dt;
        if (alightClock > 0f) return;
        if (onWalk + leavers.Count >= maxOnWalk) { toAlight = 0; return; }   // на маршруте и так людно
        if (OnPlatform >= maxOnPlatform) return;                               // ждём, пока платформа освободится

        int door = nextDoor++ % exitPaths.Length;
        WaypointPath path = exitPaths[door];
        GameObject go = pool.Get(path.GetPoint(0f), Quaternion.LookRotation(path.GetDirection(0f)));
        PedestrianAI ai = go != null ? go.GetComponent<PedestrianAI>() : null;
        if (ai != null)
        {
            ai.Begin(path, 0f);
            leavers.Add(ai);
        }
        toAlight--;
        alightClock = alightInterval;
        if (toAlight == 0) boardAfter = Time.time + boardDelay;
    }

    // Посадка: пешеход маршрута walk у входа на вокзал (один раз за стоянку) сворачивает к двери.
    private void CatchBoarders()
    {
        if (boardPaths.Length == 0) return;
        Vector3 entrance = boardRoute[0];
        int count = Physics.OverlapSphereNonAlloc(entrance, catchRadius, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            PedestrianAI ai = hits[i].GetComponentInParent<PedestrianAI>();
            if (ai == null || ai.CurrentPath != walk || considered.Contains(ai)) continue;
            considered.Add(ai);
            if (onWalk <= minOnWalk || OnPlatform >= maxOnPlatform || Random.value > boardChance) continue;
            int door = nextDoor++ % boardPaths.Length;
            ai.Redirect(boardPaths[door], 0f);
            boarders.Add(ai);
            onWalk--;
        }
    }

    // Дошёл до порога — в пул. Двери закрываются, а он не успел — разворачивается на путь высадки.
    private void UpdateBoarders()
    {
        bool closing = !train.BoardingOpen && !doors.IsOpen;
        for (int i = boarders.Count - 1; i >= 0; i--)
        {
            PedestrianAI ai = boarders[i];
            if (ai == null || !ai.isActiveAndEnabled) { boarders.RemoveAt(i); continue; }
            if (ai.AtPathEnd && !closing)
            {
                ObjectPool.ReleaseObject(ai.gameObject);
                boarders.RemoveAt(i);
            }
            else if (closing)
            {
                int door = System.Array.IndexOf(boardPaths, ai.CurrentPath);
                WaypointPath exit = exitPaths[Mathf.Max(0, door)];
                ai.Redirect(exit, NearestDistance(exit, ai.transform.position));
                boarders.RemoveAt(i);
                leavers.Add(ai);
            }
        }
    }

    // Вышедший дошёл до тротуара — продолжает путь по маршруту walk.
    private void UpdateLeavers()
    {
        for (int i = leavers.Count - 1; i >= 0; i--)
        {
            PedestrianAI ai = leavers[i];
            if (ai == null || !ai.isActiveAndEnabled) { leavers.RemoveAt(i); continue; }
            if (ai.AtPathEnd)
            {
                ai.Redirect(walk, joinDistance);
                leavers.RemoveAt(i);
                onWalk++;
            }
        }
    }

    // Расстояние по пути до ближайшей к точке позиции (перебор с шагом 0.25 м).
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
