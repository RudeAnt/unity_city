using System.Collections.Generic;
using UnityEngine;

// ПЗ 13–16 (цифровой двойник): езда «полупрозрачной машины». Кинематика без WheelCollider:
// кинематический Rigidbody, MovePosition / MoveRotation в FixedUpdate. Скорости берутся из MechanismModel:
// vЛ = ωЛ·R·k, vП = ωП·R·k, скорость машины v = (vЛ + vП) / 2, рыскание ψ' = (vП − vЛ) / B
// (против часовой стрелки сверху; в Unity положительный поворот вокруг Y — по часовой, поэтому знак обратный).
// k — масштаб оборотов: на высшей передаче при максимальных оборотах машина едет ровно maxSpeedKmh.
// Перед шагом — BoxCast по габариту кузова (низ габарита поднят на высоту бордюра): упёрлись — стоп.
// Высота и наклон — по Raycast вниз под четырьмя колёсами (Terrain, тротуар, стенд), плавно;
// на Terrain площадки высота берётся без колеи (DeformableTerrain.SampleGround).
// Физическое вождение (по умолчанию): езду ведёт MechanismVehiclePhysics (WheelCollider, настоящие
// столкновения), этот компонент только включает её и отдаёт скорость. Кинематика выше — запасной режим
// useKinematicFallback (клавиша K у контроллера): BoxCast-стопы и посадка по лучам работают только в нём.
[RequireComponent(typeof(Rigidbody))]
public class MechanismDrive : MonoBehaviour
{
    [SerializeField] private MechanismModel model;
    [SerializeField] private MechanismVehiclePhysics physics;
    [SerializeField] private bool useKinematicFallback = false;   // true — прежнее кинематическое вождение

    [Header("Скорость")]
    [SerializeField] private float maxSpeedKmh = 60f;      // предел скорости вперёд

    [Header("Столкновения (габарит в локальных координатах машины)")]
    [SerializeField] private Vector3 hullCenter = new Vector3(0f, 0.815f, 0.1f);
    [SerializeField] private Vector3 hullHalfExtents = new Vector3(0.83f, 0.565f, 1.86f);   // низ габарита — 0.25 м над землёй (бордюр не мешает)
    [SerializeField] private float skin = 0.05f;            // зазор до препятствия, м
    [SerializeField] private float walkableNormalY = 0.7f;  // поверхности положе этого — не препятствие, а дорога
    [SerializeField] private LayerMask obstacleMask = ~0;
    [SerializeField] private bool ignoreLooseMaterial = true;   // песок и камни (слои Granule/Debris) не останавливают

    [Header("Земля под колёсами")]
    [SerializeField] private float probeHeight = 0.8f;      // откуда (над пятном контакта) пускаем луч вниз, м
    [SerializeField] private float probeDepth = 3f;         // насколько ниже ищем землю, м
    [SerializeField] private float groundSharpness = 10f;   // как быстро кузов догоняет высоту и наклон, 1/с
    [SerializeField] private float maxTiltDegrees = 25f;

    private Rigidbody body;
    private bool driving;
    private float yaw;
    private Vector3 groundUp = Vector3.up;
    private float speedScale = 1f;
    private readonly HashSet<Collider> startOverlaps = new HashSet<Collider>();

    private float kinSpeed, kinLeft, kinRight, kinYaw;   // значения кинематического режима
    private bool PhysicsActive { get { return physics != null && physics.Active; } }
    public float Speed { get { return PhysicsActive ? physics.Speed : kinSpeed; } private set { kinSpeed = value; } }   // м/с, «−» — назад
    public float LeftSpeed { get { return PhysicsActive && model != null ? model.wheelOmegaLeft * model.WheelRadius : kinLeft; } private set { kinLeft = value; } }   // vЛ, м/с
    public float RightSpeed { get { return PhysicsActive && model != null ? model.wheelOmegaRight * model.WheelRadius : kinRight; } private set { kinRight = value; } }
    public float YawRate { get { return PhysicsActive ? physics.YawRate : kinYaw; } private set { kinYaw = value; } }   // ψ', °/с (против часовой сверху — «+»)
    public bool KinematicFallback { get { return useKinematicFallback || physics == null; } }
    public MechanismVehiclePhysics VehiclePhysics { get { return physics; } }
    public bool Blocked { get; private set; }
    public bool IsDriving { get { return driving; } }
    public float MaxSpeed { get { return maxSpeedKmh / 3.6f; } }
    public float SpeedScale { get { return PhysicsActive ? 1f : speedScale; } }

    public void Configure(MechanismModel m, MechanismVehiclePhysics p)
    {
        model = m;
        physics = p;
    }

    // Клавиша K: переключить физика ↔ кинематика на лету (если машина уже едет — сразу).
    public void SetKinematicFallback(bool on)
    {
        useKinematicFallback = on;
        if (driving) SetDriving(true);
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        if (ignoreLooseMaterial && PhysicsLayers.LooseMask != ~0) obstacleMask &= ~PhysicsLayers.LooseMask;
        obstacleMask &= ~(1 << 2);   // Ignore Raycast
        if (model != null)
        {
            float top = model.TopWheelOmega * model.WheelRadius;
            speedScale = top > 0.01f ? MaxSpeed / top : 1f;
        }
    }

    // Включает / выключает езду (выключенной машиной управляет MechanismStandMount — стенд).
    public void SetDriving(bool on)
    {
        driving = on;
        bool usePhysics = on && !KinematicFallback;
        if (physics != null && (usePhysics || physics.Active))
        {
            if (usePhysics && !physics.Active && model != null) model.useSlowMotion = false;   // колёса крутятся как на самом деле
            physics.SetActive(usePhysics);
        }
        if (!on) return;
        yaw = body.rotation.eulerAngles.y;
        groundUp = body.rotation * Vector3.up;
    }

    // Мгновенно поставить машину (заезд на стенд).
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        body.position = position;
        body.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        if (!body.isKinematic)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        yaw = rotation.eulerAngles.y;
        groundUp = rotation * Vector3.up;
    }

    private void FixedUpdate()
    {
        if (model == null) return;
        if (PhysicsActive)
        {
            Blocked = false;   // столкновения — настоящие, через физику
            return;
        }

        // Скорости колёс → скорость машины и рыскание (дифференциал уже развёл ωЛ и ωП по рулю).
        float R = model.WheelRadius * speedScale;
        LeftSpeed = model.wheelOmegaLeft * R;
        RightSpeed = model.wheelOmegaRight * R;
        float v = Mathf.Clamp((LeftSpeed + RightSpeed) * 0.5f, -MaxSpeed, MaxSpeed);
        float yawRate = (RightSpeed - LeftSpeed) / Mathf.Max(0.1f, model.Track);   // рад/с, против часовой
        if (!driving)
        {
            Speed = 0f;
            YawRate = 0f;
            Blocked = false;
            return;
        }
        Speed = v;
        YawRate = yawRate * Mathf.Rad2Deg;

        float dt = Time.fixedDeltaTime;
        Vector3 position = body.position;
        Quaternion rotation = body.rotation;
        Blocked = false;

        // Перемещение вдоль текущего направления (с учётом наклона), BoxCast по габариту.
        float distance = v * dt;
        Vector3 direction = rotation * Vector3.forward * Mathf.Sign(distance);
        float free = CastFree(position, rotation, direction, Mathf.Abs(distance));
        if (free < Mathf.Abs(distance) - 0.0001f) Blocked = true;
        Vector3 newPosition = position + direction * free;

        float newYaw = yaw - YawRate * dt;   // Unity: + вокруг Y — по часовой стрелке
        bool moved = free > 0.00001f || Mathf.Abs(newYaw - yaw) > 0.00001f;

        bool groundChanged = FollowGround(ref newPosition, newYaw, dt);
        Quaternion newRotation = Tilted(newYaw);

        // Поворот (или подъём по склону) не должен вдавить кузов в стену: сначала без поворота, затем — стоять.
        CollectOverlaps(position, rotation);
        if (OverlapsNew(newPosition, newRotation))
        {
            Blocked = true;
            newYaw = yaw;
            newRotation = Tilted(newYaw);
            if (OverlapsNew(newPosition, newRotation))
            {
                newPosition = position;
                newRotation = rotation;
                moved = false;
                groundChanged = false;
            }
        }
        if (Blocked) model.StopWheels();
        if (!moved && !groundChanged) return;

        yaw = newYaw;
        body.MovePosition(newPosition);
        body.MoveRotation(newRotation);
    }

    private Quaternion Tilted(float heading)
    {
        return Quaternion.FromToRotation(Vector3.up, groundUp) * Quaternion.Euler(0f, heading, 0f);
    }

    // Сколько можно проехать до препятствия (с зазором skin).
    private float CastFree(Vector3 position, Quaternion rotation, Vector3 direction, float distance)
    {
        if (distance <= 0f) return 0f;
        Vector3 center = position + rotation * hullCenter;
        RaycastHit[] hits = Physics.BoxCastAll(center, hullHalfExtents, direction, rotation, distance + skin,
            obstacleMask, QueryTriggerInteraction.Ignore);
        float free = distance;
        for (int i = 0; i < hits.Length; i++)
        {
            if (!IsObstacle(hits[i].collider)) continue;
            if (hits[i].distance <= 0f && hits[i].point == Vector3.zero) continue;   // пересекались уже на старте
            if (hits[i].normal.y > walkableNormalY) continue;                       // пологая поверхность — дорога
            free = Mathf.Min(free, Mathf.Max(0f, hits[i].distance - skin));
        }
        return free;
    }

    private bool IsObstacle(Collider c)
    {
        if (c == null || c is TerrainCollider) return false;
        if (c.attachedRigidbody == body || c.transform.IsChildOf(transform)) return false;
        return true;
    }

    private void CollectOverlaps(Vector3 position, Quaternion rotation)
    {
        startOverlaps.Clear();
        Collider[] found = Physics.OverlapBox(position + rotation * hullCenter, hullHalfExtents, rotation,
            obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < found.Length; i++) startOverlaps.Add(found[i]);
    }

    // Есть ли в новой позе пересечение с тем, с чем не пересекались в старой.
    private bool OverlapsNew(Vector3 position, Quaternion rotation)
    {
        Collider[] found = Physics.OverlapBox(position + rotation * hullCenter, hullHalfExtents, rotation,
            obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < found.Length; i++)
        {
            if (IsObstacle(found[i]) && !startOverlaps.Contains(found[i])) return true;
        }
        return false;
    }

    // Высота и нормаль по четырём пятнам контакта колёс; возвращает true, если кузов заметно сдвинулся.
    private bool FollowGround(ref Vector3 position, float heading, float dt)
    {
        if (model == null) return false;
        Quaternion yawRotation = Quaternion.Euler(0f, heading, 0f);
        Vector3 forward = yawRotation * Vector3.forward;
        Vector3 right = yawRotation * Vector3.right;
        float halfBase = model.Wheelbase * 0.5f;
        float halfTrack = model.Track * 0.5f;
        Vector3 flat = position;

        float fl, fr, rl, rr;
        int found = 0;
        found += Probe(flat + forward * halfBase - right * halfTrack, position.y, out fl);
        found += Probe(flat + forward * halfBase + right * halfTrack, position.y, out fr);
        found += Probe(flat - forward * halfBase - right * halfTrack, position.y, out rl);
        found += Probe(flat - forward * halfBase + right * halfTrack, position.y, out rr);
        if (found == 0) return false;

        float front = (fl + fr) * 0.5f, back = (rl + rr) * 0.5f;
        float left = (fl + rl) * 0.5f, rightH = (fr + rr) * 0.5f;
        Vector3 along = forward * (2f * halfBase) + Vector3.up * (front - back);
        Vector3 across = right * (2f * halfTrack) + Vector3.up * (rightH - left);
        Vector3 targetUp = Vector3.Cross(along, across).normalized;
        if (targetUp.y < 0f) targetUp = -targetUp;
        float tilt = Vector3.Angle(Vector3.up, targetUp);
        if (tilt > maxTiltDegrees) targetUp = Vector3.Slerp(Vector3.up, targetUp, maxTiltDegrees / tilt);
        float targetY = (fl + fr + rl + rr) * 0.25f;

        float k = 1f - Mathf.Exp(-groundSharpness * dt);
        float newY = Mathf.Lerp(position.y, targetY, k);
        Vector3 newUp = Vector3.Slerp(groundUp, targetUp, k).normalized;
        bool changed = Mathf.Abs(newY - position.y) > 0.0005f || Vector3.Angle(newUp, groundUp) > 0.02f;
        position.y = newY;
        groundUp = newUp;
        return changed;
    }

    // Луч вниз над пятном контакта; свои коллайдеры и песок пропускаем. Нет земли — остаётся текущая высота.
    private int Probe(Vector3 point, float fallback, out float height)
    {
        height = fallback;
        Vector3 origin = new Vector3(point.x, fallback + probeHeight, point.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, probeHeight + probeDepth, obstacleMask,
            QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.attachedRigidbody == body || c.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                height = hits[i].point.y;
                // На рельефе площадки — высота без колеи (DeformableTerrain): в свой след машина не проседает.
                if (c is TerrainCollider) height = DeformableTerrain.SampleGround(hits[i].point, height);
            }
        }
        return best < float.MaxValue ? 1 : 0;
    }
}
