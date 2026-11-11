using UnityEngine;

// ПЗ 6–7: автомобиль. Едет по WaypointPath, плавно разгоняется и тормозит,
// сбрасывает скорость в поворотах, останавливается у стоп-линии на красный
// и перед препятствием (другая машина, пешеход, игрок), которое находит лучом SphereCast.
public class CarAI : MonoBehaviour
{
    [Header("Скорость, м/с")]
    public float maxSpeed = 10f;
    public float cornerSpeed = 4.5f;
    public float acceleration = 3f;
    public float braking = 9f;
    public float comfortDeceleration = 3f;

    [Header("Датчик препятствий")]
    public float sensorHeight = 0.7f;
    public float sensorForwardOffset = 1.8f;
    public float sensorRadius = 0.8f;
    public float safeGap = 2.2f;
    public float senseInterval = 0.1f;
    public float stuckTimeout = 12f;

    [Header("Повороты")]
    public float cornerLookAhead = 7f;
    public float turnSmoothing = 10f;

    private static readonly RaycastHit[] hitBuffer = new RaycastHit[12];

    private WaypointPath path;
    private CarSpawner owner;
    private float distance;
    private float speed;
    private float obstacleDistance = float.MaxValue;
    private float nextSenseTime;
    private float blockedTime;
    private float ignoreObstaclesUntil;

    public float Speed { get { return speed; } }
    public float DistanceOnPath { get { return distance; } }

    // Ставит машину на путь. Вызывается спавнером при каждом выходе из пула.
    public void Begin(WaypointPath newPath, float startDistance, CarSpawner spawner)
    {
        path = newPath;
        owner = spawner;
        distance = startDistance;
        speed = 0f;
        obstacleDistance = float.MaxValue;
        blockedTime = 0f;
        ignoreObstaclesUntil = 0f;
        nextSenseTime = Time.time + Random.Range(0f, senseInterval);
        if (path != null)
        {
            transform.SetPositionAndRotation(path.GetPoint(distance),
                Quaternion.LookRotation(path.GetDirection(distance), Vector3.up));
        }
    }

    private void Update()
    {
        if (path == null || path.Length <= 0f) return;
        float dt = Time.deltaTime;

        if (Time.time >= nextSenseTime)
        {
            nextSenseTime = Time.time + senseInterval;
            obstacleDistance = SenseObstacle();
        }

        float desired = maxSpeed;

        // 1. Впереди поворот — снижаем скорость.
        Vector3 directionNow = path.GetDirection(distance);
        Vector3 directionAhead = path.GetDirection(distance + cornerLookAhead);
        if (Vector3.Angle(directionNow, directionAhead) > 12f) desired = Mathf.Min(desired, cornerSpeed);

        // 2. Светофор: тормозим так, чтобы встать точно на стоп-линии.
        float stopDistance;
        TrafficLight signal;
        if (path.TryGetNextStop(distance, 45f, out stopDistance, out signal) && signal.MustStop(stopDistance))
        {
            desired = Mathf.Min(desired, SafeSpeed(stopDistance));
        }

        // 3. Препятствие впереди.
        bool blocked = false;
        if (obstacleDistance < float.MaxValue && Time.time >= ignoreObstaclesUntil)
        {
            float limit = SafeSpeed(obstacleDistance - safeGap);
            if (limit < desired) desired = limit;
            blocked = limit <= 0.01f;
        }

        // Защита от вечной пробки: если стоим слишком долго, медленно проезжаем.
        if (blocked && speed < 0.05f) blockedTime += dt; else blockedTime = 0f;
        if (blockedTime > stuckTimeout)
        {
            ignoreObstaclesUntil = Time.time + 3f;
            blockedTime = 0f;
        }

        float rate = desired < speed ? braking : acceleration;
        speed = Mathf.MoveTowards(speed, desired, rate * dt);
        distance += speed * dt;

        if (path.loop)
        {
            distance = Mathf.Repeat(distance, path.Length);
        }
        else if (distance >= path.Length - 0.05f)
        {
            Finish();
            return;
        }

        transform.position = path.GetPoint(distance);
        Quaternion targetRotation = Quaternion.LookRotation(path.GetDirection(distance), Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, turnSmoothing * dt);
    }

    // Скорость, с которой ещё можно остановиться за d метров при комфортном замедлении: v = sqrt(2·a·d).
    private float SafeSpeed(float d)
    {
        if (d <= 0.3f) return 0f;
        return Mathf.Sqrt(2f * comfortDeceleration * d);
    }

    // Расстояние до ближайшего препятствия с меткой TrafficObstacle или float.MaxValue.
    private float SenseObstacle()
    {
        Vector3 origin = transform.position + Vector3.up * sensorHeight + transform.forward * sensorForwardOffset;
        float range = Mathf.Clamp(speed * 1.4f + 4f, 4f, 16f);
        int count = Physics.SphereCastNonAlloc(origin, sensorRadius, transform.forward, hitBuffer, range,
            ~0, QueryTriggerInteraction.Ignore);

        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider col = hitBuffer[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform)) continue; // собственный коллайдер
            if (col.GetComponentInParent<TrafficObstacle>() == null) continue;
            if (hitBuffer[i].distance < nearest) nearest = hitBuffer[i].distance;
        }
        return nearest;
    }

    private void Finish()
    {
        path = null;
        if (owner != null) owner.Despawn(this);
        else ObjectPool.ReleaseObject(gameObject);
    }
}
