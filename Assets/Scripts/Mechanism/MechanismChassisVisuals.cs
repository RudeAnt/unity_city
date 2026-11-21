using UnityEngine;

// ПЗ 13–16 (цифровой двойник): показ рулевого управления, педалей, рычагов, тормозов и подвески по
// MechanismModel (своего Update нет, Apply вызывает модель). Руль, колонка и вал-шестерня вращаются на угол
// руля, рейка сдвигается на x = r·θ, поперечные тяги ставятся от шарнира рейки к рычагу кулака, кулаки — на
// углы, найденные моделью из трапеции; педали и рычаги — по положениям из модели; суппорты сжимают колодки
// и диск подсвечивается при торможении; пружины и амортизаторы следуют ходу колеса (пока 0).
public class MechanismChassisVisuals : MonoBehaviour
{
    [SerializeField] private MechanismModel model;

    [Header("Рулевое управление (оси вращения — локальная Z)")]
    [SerializeField] private Transform steeringWheel;
    [SerializeField] private Transform[] columnShafts = new Transform[0];   // верхний вал, промежуточный, вал-шестерня
    [SerializeField] private Transform rack;                 // сдвиг вдоль локальной X
    [SerializeField] private Transform[] rackJoints = new Transform[2];    // шарниры тяг на концах рейки (Л, П)
    [SerializeField] private Transform[] armEnds = new Transform[2];       // концы рычагов кулаков
    [SerializeField] private Transform[] tieRods = new Transform[2];       // ось тяги — локальная Z, длина по масштабу Z
    [SerializeField] private float tieRodLength = 0.23f;     // длина тяги в меше, м
    [SerializeField] private Transform frontLeftSteer;
    [SerializeField] private Transform frontRightSteer;
    [SerializeField] private Transform frontLeftSpin;
    [SerializeField] private Transform frontRightSpin;

    [Header("Педали (сцепление, тормоз, газ) и рычаги")]
    [SerializeField] private Transform[] pedals = new Transform[3];
    [SerializeField] private float pedalAngle = 22f;         // полный ход педали, °
    [SerializeField] private Transform gearLever;
    [SerializeField] private float leverSideAngle = 9f;      // наклон рычага КПП влево-вправо на столбец, °
    [SerializeField] private float leverAlongAngle = 13f;    // вперёд-назад до включения, °
    [SerializeField] private Transform handbrakeLever;
    [SerializeField] private float handbrakeAngle = 30f;

    [Header("Тормоза (ПЛ, ПП, ЗЛ, ЗП)")]
    [SerializeField] private Renderer[] discs = new Renderer[4];
    [SerializeField] private Transform[] padsInner = new Transform[4];
    [SerializeField] private Transform[] padsOuter = new Transform[4];
    [SerializeField] private float padGap = 0.008f;          // зазор колодки до диска в отпущенном положении, м
    [SerializeField] private Material discMaterial;
    [SerializeField] private Material discHotMaterial;

    [Header("Подвеска (ПЛ, ПП, ЗЛ, ЗП)")]
    [SerializeField] private Transform[] springs = new Transform[4];     // pivot — верхняя опора, пружина вниз по −Y
    [SerializeField] private Transform[] shockRods = new Transform[4];   // нижняя часть амортизатора, идёт с колесом
    [SerializeField] private float springLength = 0.3f;

    private Quaternion[] pedalBase;
    private Quaternion leverBase, handbrakeBase;
    private Vector3 rackBase;
    private Vector3[] innerBase, outerBase, shockBase;
    private bool[] discHot = new bool[4];

    private void Awake()
    {
        pedalBase = new Quaternion[pedals.Length];
        for (int i = 0; i < pedals.Length; i++) pedalBase[i] = pedals[i] != null ? pedals[i].localRotation : Quaternion.identity;
        if (gearLever != null) leverBase = gearLever.localRotation;
        if (handbrakeLever != null) handbrakeBase = handbrakeLever.localRotation;
        if (rack != null) rackBase = rack.localPosition;
        innerBase = Positions(padsInner);
        outerBase = Positions(padsOuter);
        shockBase = Positions(shockRods);
    }

    private static Vector3[] Positions(Transform[] set)
    {
        Vector3[] result = new Vector3[set != null ? set.Length : 0];
        for (int i = 0; i < result.Length; i++) result[i] = set[i] != null ? set[i].localPosition : Vector3.zero;
        return result;
    }

    public void Apply()
    {
        if (model == null) return;
        UpdateSteering();
        UpdateControls();
        UpdateBrakes();
        UpdateSuspension();
    }

    private void UpdateSteering()
    {
        // Руль вправо — по часовой для водителя (ось колонки смотрит от водителя вперёд).
        Quaternion turn = Quaternion.Euler(0f, 0f, -model.steeringWheelAngle);
        if (steeringWheel != null) steeringWheel.localRotation = turn;
        for (int i = 0; i < columnShafts.Length; i++)
        {
            if (columnShafts[i] != null) columnShafts[i].localRotation = turn;
        }
        if (rack != null) rack.localPosition = rackBase + Vector3.right * model.rackPosition;
        if (frontLeftSteer != null) frontLeftSteer.localRotation = Quaternion.Euler(0f, model.steerAngleLeft, 0f);
        if (frontRightSteer != null) frontRightSteer.localRotation = Quaternion.Euler(0f, model.steerAngleRight, 0f);
        Quaternion spin = Quaternion.Euler(model.frontWheelAngle, 0f, 0f);
        if (frontLeftSpin != null) frontLeftSpin.localRotation = spin;
        if (frontRightSpin != null) frontRightSpin.localRotation = spin;

        // Тяги: от шарнира рейки к концу рычага (кулаки уже повёрнуты), длина — по расстоянию.
        for (int i = 0; i < tieRods.Length; i++)
        {
            if (tieRods[i] == null || rackJoints[i] == null || armEnds[i] == null) continue;
            Vector3 from = rackJoints[i].position, to = armEnds[i].position;
            Vector3 dir = to - from;
            if (dir.sqrMagnitude < 1e-8f) continue;
            tieRods[i].SetPositionAndRotation(from, Quaternion.LookRotation(dir, transform.up));
            tieRods[i].localScale = new Vector3(1f, 1f, dir.magnitude / Mathf.Max(0.01f, tieRodLength));
        }
    }

    private void UpdateControls()
    {
        for (int i = 0; i < pedals.Length && i < 3; i++)
        {
            // Pivot педали — на оси вверху, площадка ниже: поворот вокруг X на −угол уводит её вперёд.
            float press = i == 0 ? model.clutchPedal : (i == 1 ? model.brakePedal : model.throttle);
            if (pedals[i] != null) pedals[i].localRotation = pedalBase[i] * Quaternion.Euler(-press * pedalAngle, 0f, 0f);
        }
        if (gearLever != null)
        {
            // Ручка вперёд — поворот вокруг X на +угол, вправо — вокруг Z на −угол.
            gearLever.localRotation = leverBase * Quaternion.Euler(model.leverY * leverAlongAngle, 0f, -model.leverX * leverSideAngle);
        }
        if (handbrakeLever != null) handbrakeLever.localRotation = handbrakeBase * Quaternion.Euler(-model.handbrakeLever * handbrakeAngle, 0f, 0f);
    }

    // Колодки сдвигаются к диску вдоль локальной X суппорта на зазор · силу торможения.
    private void UpdateBrakes()
    {
        for (int i = 0; i < 4; i++)
        {
            float b = i < 2 ? model.frontBrake : model.rearBrake;
            if (i < padsInner.Length && padsInner[i] != null) padsInner[i].localPosition = innerBase[i] - Vector3.right * Mathf.Sign(innerBase[i].x) * padGap * b;
            if (i < padsOuter.Length && padsOuter[i] != null) padsOuter[i].localPosition = outerBase[i] - Vector3.right * Mathf.Sign(outerBase[i].x) * padGap * b;
            bool hot = b > 0.05f;
            if (i < discs.Length && discs[i] != null && hot != discHot[i])
            {
                discHot[i] = hot;
                Material m = hot ? discHotMaterial : discMaterial;
                if (m != null) discs[i].sharedMaterial = m;
            }
        }
    }

    // Колесо вверх на ход s: пружина короче (масштаб по Y = (L − s) / L), шток амортизатора уходит в корпус.
    private void UpdateSuspension()
    {
        for (int i = 0; i < 4 && i < model.suspensionTravel.Length; i++)
        {
            float s = model.suspensionTravel[i];
            if (i < springs.Length && springs[i] != null)
            {
                springs[i].localScale = new Vector3(1f, Mathf.Max(0.2f, (springLength - s) / springLength), 1f);
            }
            if (i < shockRods.Length && shockRods[i] != null) shockRods[i].localPosition = shockBase[i] + Vector3.up * s;
        }
    }
}
