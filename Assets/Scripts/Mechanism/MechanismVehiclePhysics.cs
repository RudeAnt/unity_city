using UnityEngine;

// ПЗ 13–16 (цифровой двойник), физическое вождение стенда-машины: Rigidbody ~1200 кг с низким центром масс,
// коллайдер кузова и четыре WheelCollider (радиус и положение — из модели и сборщика). Каждый FixedUpdate:
//  • с колёс читаются настоящие обороты (WheelCollider.rpm) → MechanismModel.StepPhysics считает двигатель,
//    сцепление, КПП, главную пару и дифференциал и возвращает момент на задние колёса (motorTorque);
//  • передние колёса поворачиваются на углы рейки с Аккерманом (steerAngleLeft/Right модели);
//  • тормоза: педаль — все колёса, ручник — блокирует задние (на оси остаются боковые силы, чуть слабее);
//  • шины: свои WheelFrictionCurve с пиком и спадом, у задних боковое сцепление ниже передних;
//    множитель поверхности по коллайдеру под колесом (WheelHit.collider): TerrainCollider — рыхлый грунт
//    (~0.65 и ещё меньше при проскальзывании), всё остальное — дорога, тротуар, плиты (1.0);
//  • сопротивление воздуха и качению; устойчивость: противоперекатные штанги (сила по разнице хода пружин на оси), прижим ∝ v², предел
//    угловой скорости, помощник заноса driftAssist (контрруль и гашение рыскания только при скольжении);
//  • стоянка: без газа на месте колёса держит лёгкий тормоз — машина не дрожит и не ползёт.
// Пружины и демпферы подбираются под подрессоренную массу на колесо и частоту подвески:
// k = m·(2πf)², c = 2ζ·√(k·m). Time.fixedDeltaTime не меняется — только ConfigureVehicleSubsteps.
// Включает/выключает физику MechanismDrive (кинематический запасной режим K и стенд — без неё).
// Бордюры и низкие препятствия (10–30 см): ход подвески 0.6 м при прежних пружине и демпфере (прогиб и частота
// те же; колесо уходит вверх на ~0.28 м), кузовной коллайдер поднят и скошен спереди и сзади (сборщик),
// материал кузова без отскока, ContinuousDynamic. Стабилизаторы считают ход в метрах относительно прежних
// 0.15 м (сила на метр та же) с прежним пределом; пока кузов касается низкого препятствия или колесо сжато
// сильнее bumpCompression, стабилизаторы ослабляются, а прижим снимается — машина поднимается, а не отскакивает.
[RequireComponent(typeof(Rigidbody))]
public class MechanismVehiclePhysics : MonoBehaviour
{
    [SerializeField] private MechanismModel model;
    [SerializeField] private WheelCollider[] wheels = new WheelCollider[4];   // ПЛ, ПП, ЗЛ, ЗП
    [SerializeField] private Vector3[] wheelCenters = new Vector3[4];        // центры колёс в покое (координаты машины)

    [Header("Кузов")]
    [SerializeField] private float mass = 1200f;
    [SerializeField] private Vector3 centerOfMass = new Vector3(0f, 0.64f, 0.12f);   // ≈0.32 м над осями колёс
    [SerializeField] private float maxAngularVelocity = 5f;   // рад/с
    [SerializeField] private float downforce = 1.2f;          // прижим, Н на (м/с)²
    [SerializeField] private float airDrag = 0.9f;            // сопротивление воздуха ½·ρ·Cx·S, Н на (м/с)²
    [SerializeField] private float rollingResistance = 0.015f; // сопротивление качению, доля веса

    [Header("Подвеска")]
    [SerializeField] private float sprungMass = 300f;         // подрессоренная масса на колесо, кг
    [SerializeField] private float frequency = 3.5f;          // собственная частота подвески, Гц
    [SerializeField] private float dampingRatio = 0.5f;       // ζ (0.5 — подвеска без раскачки на кочках колеи)
    [SerializeField] private float suspensionDistance = 0.6f;     // ход: из покоя вверх ≈0.28 м (бордюр без удара в упор)
    [SerializeField] private float targetPosition = 0.5f;
    [SerializeField] private float wheelMass = 30f;   // колесо со ступицей и долей полуоси (инерция вращения)
    [SerializeField] private float forceAppPointDistance = 0.25f;   // выше — меньше крен
    [SerializeField] private float antiRollFront = 7000f;     // Н на полный ход разницы
    [SerializeField] private float antiRollRear = 5000f;
    [SerializeField] private float antiRollTravel = 0.15f;    // «полный ход» для стабилизаторов, м (прежний ход — сила та же)

    [Header("Низкие препятствия")]
    [SerializeField] private CollisionDetectionMode drivingCollisionMode = CollisionDetectionMode.ContinuousDynamic;
    [SerializeField] private float lowObstacleHeight = 0.5f;  // касание кузова ниже этой высоты (от пятна колёс) — препятствие, м
    [SerializeField] private float bumpCompression = 0.07f;   // колесо выше покоя больше чем на столько — наезд, м
    [SerializeField] private float obstacleHold = 0.4f;       // сколько держится смягчение после касания, с
    [SerializeField] private float antiRollOnObstacle = 0.35f; // доля стабилизаторов при наезде
    [SerializeField] private float downforceOnObstacle = 0f;  // доля прижима при наезде

    [Header("Тормоза")]
    [SerializeField] private float frontBrakeTorque = 1600f;  // Н·м на колесо при полной педали
    [SerializeField] private float rearBrakeTorque = 1000f;
    [SerializeField] private float handbrakeTorque = 4000f;   // ручник блокирует задние
    [SerializeField] private float holdTorque = 250f;         // стоянка без газа
    [SerializeField] private float holdSpeed = 0.4f;          // ниже этой скорости, м/с

    [Header("Шины (кривые трения)")]
    [SerializeField] private float forwardExtremumSlip = 0.35f;
    [SerializeField] private float forwardExtremumValue = 1.05f;
    [SerializeField] private float forwardAsymptoteSlip = 0.9f;
    [SerializeField] private float forwardAsymptoteValue = 0.85f;
    [SerializeField] private float sideExtremumSlip = 0.22f;
    [SerializeField] private float sideExtremumValue = 1f;
    [SerializeField] private float sideAsymptoteSlip = 0.6f;
    [SerializeField] private float sideAsymptoteValue = 0.85f;
    [SerializeField] private float frontSideStiffness = 1.0f;
    [SerializeField] private float rearSideStiffness = 1.05f;  // задняя ось держит чуть хуже — срывается первой
    [SerializeField] private float handbrakeSideFactor = 0.7f; // боковое сцепление задних на ручнике
    [SerializeField] private float combinedSlipLoss = 0.35f;   // «круг трения»: буксующее/юзящее колесо теряет до этой доли бокового сцепления

    [Header("Поверхности")]
    [SerializeField] private float roadGrip = 1f;             // дорога, тротуар, плиты, стенд
    [SerializeField] private float terrainGrip = 0.65f;       // Terrain площадки (рыхлый грунт)
    [SerializeField] private float looseSoilLoss = 0.3f;      // на грунте при полном проскальзывании — ещё ×(1 − loss)
    [SerializeField] private float gripResponse = 8f;         // как быстро меняется сцепление при смене поверхности, 1/с

    [Header("Помощник заноса")]
    [Range(0f, 1f)] [SerializeField] private float driftAssist = 0.3f;
    [SerializeField] private float assistFullAngle = 35f;     // угол скольжения кузова, при котором контрруль полный, °
    [SerializeField] private float assistStartAngle = 6f;     // ниже — помощник молчит
    [SerializeField] private float yawDamping = 2.5f;         // гашение рыскания при скольжении, 1/с (× driftAssist)

    [Header("Возврат на колёса")]
    [SerializeField] private float resetHeight = 1f;

    private Rigidbody body;
    private bool active;
    private float[] grip = new float[4];
    private readonly WheelHit[] hits = new WheelHit[4];
    private float obstacleTimer;   // > 0 — машина наезжает на низкое препятствие

    public bool Active { get { return active; } }
    public float Speed { get; private set; }          // вдоль машины, м/с
    public float YawRate { get; private set; }        // °/с, против часовой сверху — «+»
    public bool[] Grounded { get; private set; }
    public float[] ForwardSlip { get; private set; }
    public float[] SidewaysSlip { get; private set; }
    public bool[] OnTerrain { get; private set; }
    public Vector3[] ContactPoint { get; private set; }
    public float SlipAngle { get; private set; }      // угол скольжения кузова, ° (между курсом и скоростью)
    public float FrontSlide { get { return Avg(SidewaysSlip, 0); } }
    public float RearSlide { get { return Avg(SidewaysSlip, 2); } }
    public WheelCollider[] Wheels { get { return wheels; } }

    private static float Avg(float[] values, int first)
    {
        return values == null ? 0f : 0.5f * (Mathf.Abs(values[first]) + Mathf.Abs(values[first + 1]));
    }

    public void Configure(MechanismModel m, WheelCollider[] set, Vector3[] centers)
    {
        model = m;
        wheels = set;
        wheelCenters = centers;
    }

    // Пружина и демпфер под массу: k = m·(2πf)², c = 2ζ√(k·m).
    public float Spring { get { float w = 2f * Mathf.PI * frequency; return sprungMass * w * w; } }
    public float Damper { get { return 2f * dampingRatio * Mathf.Sqrt(Spring * sprungMass); } }
    // На сколько поднять WheelCollider над центром колеса, чтобы под весом колесо встало в wheelCenters:
    // сжатие в покое = targetPosition·ход + m·g/k, колесо ниже крепления на (ход − сжатие).
    public float MountOffset { get { return Mathf.Max(0f, suspensionDistance * (1f - targetPosition) - sprungMass * 9.81f / Spring); } }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        Grounded = new bool[4];
        ForwardSlip = new float[4];
        SidewaysSlip = new float[4];
        OnTerrain = new bool[4];
        ContactPoint = new Vector3[4];
        for (int i = 0; i < 4; i++) grip[i] = roadGrip;
        SetupWheels();
    }

    private void Start()
    {
        // Больше подшагов шины на малой скорости — нет дрожания на месте; fixedDeltaTime не трогаем.
        if (wheels.Length > 0 && wheels[0] != null) wheels[0].ConfigureVehicleSubsteps(5f, 12, 15);
    }

    private void SetupWheels()
    {
        JointSpring spring = new JointSpring { spring = Spring, damper = Damper, targetPosition = targetPosition };
        float radius = model != null ? model.WheelRadius : 0.32f;
        for (int i = 0; i < wheels.Length; i++)
        {
            WheelCollider w = wheels[i];
            if (w == null) continue;
            if (i < wheelCenters.Length) w.transform.localPosition = wheelCenters[i] + Vector3.up * MountOffset;
            w.radius = radius;
            w.mass = wheelMass;
            w.suspensionDistance = suspensionDistance;
            w.suspensionSpring = spring;
            w.forceAppPointDistance = forceAppPointDistance;
            w.wheelDampingRate = 0.25f;
            w.enabled = active;
        }
    }

    // Включить физику (машина на колёсах) или выключить (стенд, кинематический режим).
    public void SetActive(bool on)
    {
        active = on;
        if (body == null) body = GetComponent<Rigidbody>();
        if (on)
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.mass = mass;
            body.centerOfMass = centerOfMass;
            body.maxAngularVelocity = maxAngularVelocity;
            body.collisionDetectionMode = drivingCollisionMode;
        }
        else
        {
            if (!body.isKinematic)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            body.useGravity = false;
        }
        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null) continue;
            wheels[i].enabled = on;
            wheels[i].motorTorque = 0f;
            wheels[i].brakeTorque = 0f;
        }
        if (model != null)
        {
            model.physicsDriven = on;
            model.steerAssist = 0f;
            if (!on && model.suspensionTravel != null) System.Array.Clear(model.suspensionTravel, 0, model.suspensionTravel.Length);
        }
        Speed = 0f;
        YawRate = 0f;
    }

    // Backspace: поставить на колёса — на resetHeight над землёй, вертикально, курс сохраняется, скорость 0.
    public void ResetUpright()
    {
        if (!active || body == null) return;
        Vector3 p = body.position;
        float ground = p.y;
        RaycastHit[] found = Physics.RaycastAll(p + Vector3.up * 5f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < found.Length; i++)
        {
            Collider c = found[i].collider;
            if (c == null || c.attachedRigidbody == body || c.transform.IsChildOf(transform)) continue;
            if (found[i].distance < best) { best = found[i].distance; ground = found[i].point.y; }
        }
        Quaternion upright = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
        Vector3 position = new Vector3(p.x, ground + resetHeight, p.z);
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = position;
        body.rotation = upright;
        transform.SetPositionAndRotation(position, upright);
        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] != null) { wheels[i].motorTorque = 0f; wheels[i].brakeTorque = 0f; }
        }
    }

    private void FixedUpdate()
    {
        if (!active || model == null || wheels.Length < 4) return;
        float dt = Time.fixedDeltaTime;

        Vector3 local = transform.InverseTransformDirection(body.velocity);
        Speed = local.z;
        YawRate = -body.angularVelocity.y * Mathf.Rad2Deg;
        float speedAbs = body.velocity.magnitude;
        SlipAngle = speedAbs > 2f && local.z > 0.5f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : 0f;   // только вперёд

        ReadContacts(dt);

        // Обратная связь: обороты колёс → модель (ω в рад/с), модель → момент на задние колёса.
        const float rpmToOmega = 2f * Mathf.PI / 60f;
        float front = 0.5f * (wheels[0].rpm + wheels[1].rpm) * rpmToOmega;
        model.StepPhysics(dt, wheels[2].rpm * rpmToOmega, wheels[3].rpm * rpmToOmega, front);

        wheels[0].steerAngle = model.steerAngleLeft;
        wheels[1].steerAngle = model.steerAngleRight;
        wheels[0].motorTorque = 0f;
        wheels[1].motorTorque = 0f;
        wheels[2].motorTorque = model.wheelTorqueLeft;
        wheels[3].motorTorque = model.wheelTorqueRight;

        // Тормоза: педаль — на все, ручник — блокирует задние; на стоянке без газа — лёгкое удержание.
        float hold = Mathf.Abs(Speed) < holdSpeed && model.throttle < 0.05f && Mathf.Abs(model.axleTorque) < 50f ? holdTorque : 0f;
        float frontBrake = Mathf.Max(model.frontBrake * frontBrakeTorque, hold);
        float rearBrake = Mathf.Max(Mathf.Max(model.brakePedal * rearBrakeTorque, model.handbrakeLever * handbrakeTorque), hold);
        wheels[0].brakeTorque = frontBrake;
        wheels[1].brakeTorque = frontBrake;
        wheels[2].brakeTorque = rearBrake;
        wheels[3].brakeTorque = rearBrake;

        ApplyFriction(dt);
        for (int i = 0; i < 4; i++)
        {
            if (Grounded[i] && RawDeflection(i) < -bumpCompression)
            {
                obstacleTimer = obstacleHold;   // колесо въехало на бордюр
            }
        }
        float soften = obstacleTimer > 0f ? 1f : 0f;
        obstacleTimer = Mathf.Max(0f, obstacleTimer - dt);
        AntiRoll(0, 1, antiRollFront * Mathf.Lerp(1f, antiRollOnObstacle, soften));
        AntiRoll(2, 3, antiRollRear * Mathf.Lerp(1f, antiRollOnObstacle, soften));
        body.AddForce(-transform.up * downforce * Mathf.Lerp(1f, downforceOnObstacle, soften) * speedAbs * speedAbs);
        if (speedAbs > 0.5f)   // воздух ∝ v² и качение (только на ходу — стоящую машину не толкает)
        {
            body.AddForce(-body.velocity * (airDrag * speedAbs + rollingResistance * mass * 9.81f / speedAbs));
        }
        DriftAssist(speedAbs);
    }

    // Пятна контакта, поверхность и проскальзывание каждого колеса.
    private void ReadContacts(float dt)
    {
        for (int i = 0; i < 4; i++)
        {
            WheelHit hit = new WheelHit();
            bool grounded = wheels[i] != null && wheels[i].GetGroundHit(out hit);
            hits[i] = hit;
            Grounded[i] = grounded;
            ForwardSlip[i] = grounded ? hit.forwardSlip : 0f;
            SidewaysSlip[i] = grounded ? hit.sidewaysSlip : 0f;
            OnTerrain[i] = grounded && hit.collider is TerrainCollider;
            ContactPoint[i] = grounded ? hit.point : Vector3.zero;
            // Ход подвески для показа пружин и амортизаторов (MechanismChassisVisuals): + — колесо выше покоя.
            if (model.suspensionTravel != null && i < model.suspensionTravel.Length && i < wheelCenters.Length)
            {
                float centerY = grounded ? transform.InverseTransformPoint(hit.point).y + wheels[i].radius
                                         : wheelCenters[i].y + MountOffset - suspensionDistance;
                model.suspensionTravel[i] = Mathf.Clamp(centerY - wheelCenters[i].y, -0.08f, 0.08f);
            }

            float target = roadGrip;
            if (OnTerrain[i])
            {
                float slip = Mathf.Max(Mathf.Abs(hit.forwardSlip), Mathf.Abs(hit.sidewaysSlip));
                target = terrainGrip * (1f - looseSoilLoss * Mathf.Clamp01((slip - 0.2f) / 0.8f));
            }
            if (grounded) grip[i] = Mathf.Lerp(grip[i], target, 1f - Mathf.Exp(-gripResponse * dt));
        }
    }

    private void ApplyFriction(float dt)
    {
        for (int i = 0; i < 4; i++)
        {
            bool rear = i >= 2;
            float side = rear ? rearSideStiffness * Mathf.Lerp(1f, handbrakeSideFactor, model.handbrakeLever) : frontSideStiffness;
            // Продольное проскальзывание «съедает» боковое сцепление: газ в повороте срывает заднюю ось.
            side *= 1f - combinedSlipLoss * Mathf.Clamp01(Mathf.Abs(ForwardSlip[i]) / Mathf.Max(0.05f, forwardAsymptoteSlip));
            wheels[i].forwardFriction = Curve(forwardExtremumSlip, forwardExtremumValue, forwardAsymptoteSlip, forwardAsymptoteValue, grip[i]);
            wheels[i].sidewaysFriction = Curve(sideExtremumSlip, sideExtremumValue, sideAsymptoteSlip, sideAsymptoteValue, grip[i] * side);
        }
    }

    private static WheelFrictionCurve Curve(float extremumSlip, float extremumValue, float asymptoteSlip, float asymptoteValue, float stiffness)
    {
        return new WheelFrictionCurve
        {
            extremumSlip = extremumSlip,
            extremumValue = extremumValue,
            asymptoteSlip = asymptoteSlip,
            asymptoteValue = asymptoteValue,
            stiffness = stiffness,
        };
    }

    // Стабилизатор: сила (ходЛ − ходП) · k прижимает сжатое колесо и поднимает разгруженное.
    private void AntiRoll(int left, int right, float stiffness)
    {
        WheelCollider l = wheels[left], r = wheels[right];
        float travelL = Deflection(left), travelR = Deflection(right);
        float force = (travelL - travelR) / Mathf.Max(0.01f, antiRollTravel) * stiffness;
        if (Grounded[left]) body.AddForceAtPosition(l.transform.up * -force, l.transform.position);
        if (Grounded[right]) body.AddForceAtPosition(r.transform.up * force, r.transform.position);
    }

    // Отклонение колеса от покоя, м: «+» — колесо ниже (разгружено), «−» — выше (сжато). Пределы — как у прежнего
    // хода antiRollTravel: от «сжато до упора» до «висит», поэтому сила стабилизатора не больше прежней.
    private float Deflection(int i)
    {
        float restOld = Mathf.Max(0f, antiRollTravel * (1f - targetPosition) - sprungMass * 9.81f / Spring);
        float droop = antiRollTravel - restOld;
        if (!Grounded[i]) return droop;
        return Mathf.Clamp(RawDeflection(i), -restOld, droop);
    }

    // То же без пределов (только для колеса на земле): насколько колесо выше или ниже покоя, м.
    private float RawDeflection(int i)
    {
        float extension = -wheels[i].transform.InverseTransformPoint(hits[i].point).y - wheels[i].radius;
        return extension - MountOffset;
    }

    // Кузов касается чего-то низко (бордюр, камень, ступенька) — смягчить стабилизаторы и снять прижим.
    private void OnCollisionStay(Collision collision)
    {
        if (!active) return;
        for (int i = 0; i < collision.contactCount; i++)
        {
            if (transform.InverseTransformPoint(collision.GetContact(i).point).y < lowObstacleHeight)
            {
                obstacleTimer = obstacleHold;
                return;
            }
        }
    }

    // Помощник заноса: при скольжении кузова — контрруль в сторону скорости и гашение рыскания;
    // при обычном повороте (малый угол скольжения) не вмешивается.
    private void DriftAssist(float speedAbs)
    {
        float angle = Mathf.Abs(SlipAngle);
        float slide = speedAbs > 3f ? Mathf.Clamp01((angle - assistStartAngle) / Mathf.Max(1f, assistFullAngle - assistStartAngle)) : 0f;
        model.steerAssist = driftAssist * slide * Mathf.Sign(SlipAngle);
        if (slide > 0f)
        {
            Vector3 yaw = Vector3.Project(body.angularVelocity, transform.up);
            body.AddTorque(-yaw * yawDamping * driftAssist * slide, ForceMode.Acceleration);
        }
    }
}
