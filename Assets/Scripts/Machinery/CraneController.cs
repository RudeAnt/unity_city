using UnityEngine;

// ПЗ 12–16: башенный кран. A/D — поворот башни, W/S — тележка по стреле,
// R/F — крюк вверх/вниз, Space — зацепить или отпустить груз (CraneCargo) рядом с крюком.
// Трос — цилиндр, который каждый шаг растягивается от тележки до крюка.
// Shift — вид из кабины ↔ вид с крюка (камеру переключает MachineCamera по HookView).
// Shift не конфликтует с бегом: пока игрок в технике, его объект выключен; другие машины Shift не читают.
public class CraneController : MachineBase
{
    [Header("Части крана")]
    public Transform tower;      // поворотная часть (вращается вокруг Y)
    public Transform trolley;    // тележка, дочерняя к tower, ездит вдоль локальной оси Z
    public Transform hook;       // крюк, дочерний к trolley, опускается вдоль локальной оси Y
    public Transform cable;      // цилиндр-трос, дочерний к trolley

    [Header("Скорости")]
    public float rotateSpeed = 20f;        // °/с
    public float rotateAcceleration = 40f;
    public float trolleySpeed = 2.5f;      // м/с
    public float hookSpeed = 3f;           // м/с

    [Header("Пределы")]
    public float trolleyMin = 3f;
    public float trolleyMax = 15f;
    public float cableMin = 1f;
    public float cableMax = 30f;
    public float groundY = 0f;
    public float hookGroundClearance = 0.4f;

    [Header("Состояние")]
    public float towerAngle = 0f;
    public float trolleyPosition = 8f;
    public float cableLength = 6f;

    [Header("Захват")]
    public float grabRadius = 1.3f;   // грубый поиск кандидатов вокруг крюка
    [SerializeField] private float grabMaxHeight = 0.3f;      // низ крюка не дальше этого от верхней грани груза, м
    [SerializeField] private float grabMaxHorizontal = 0.5f;  // крюк не дальше этого от центра груза по горизонтали, м
    [SerializeField] private float hookHalfHeight = 0.14f;    // половина высоты HookBlock
    public float cableThickness = 0.07f;

    [Header("Камера (Shift — кабина / крюк)")]
    public float cabinViewDistance = 10f;   // от точки над кабиной
    public float cabinViewPitch = 35f;
    public float hookViewDistance = 7f;     // от точки под крюком
    public float hookViewPitch = 65f;       // смотрим сверху вниз на груз и землю
    public float hookViewDrop = 1f;         // точка взгляда ниже крюка — там висит груз

    private bool hookView;

    public bool HookView { get { return hookView; } }
    public Vector3 HookFocus { get { return hook != null ? hook.position + Vector3.down * hookViewDrop : transform.position; } }

    private readonly Collider[] overlapBuffer = new Collider[32];
    private Vector3 trolleyBasePosition;
    private float rotateVelocity;
    private float appliedTrolley;
    private float appliedCable;
    private CraneCargo carried;
    private float carriedBottomOffset;
    private Vector3 lastHookPosition;
    private Vector3 hookVelocity;

    public override string MachineType { get { return "crane"; } }
    public override float ToolValue { get { return Mathf.Repeat(towerAngle, 360f); } }
    public override string ToolLabel { get { return "башня, °"; } }
    public override int LoadCount { get { return carried != null ? 1 : 0; } }

    public override string ControlsHelp
    {
        get
        {
            return "A/D — поворот башни\n" +
                   "W/S — тележка от башни/к башне\n" +
                   "R/F — крюк вверх/вниз\n" +
                   "Space — зацепить/отпустить груз\n" +
                   "Shift — вид из кабины / с крюка";
        }
    }

    private void Awake()
    {
        if (trolley != null) trolleyBasePosition = trolley.localPosition;
        ApplyPose();
        if (hook != null) lastHookPosition = hook.position;
    }

    private void Update()
    {
        if (!isControlled)
        {
            hookView = false;   // следующая посадка — снова вид из кабины
            return;
        }
        if (Input.GetKeyDown(KeyCode.Space)) ToggleGrab();
        if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) hookView = !hookView;
    }

    private void FixedUpdate()
    {
        if (tower == null || trolley == null || hook == null) return;
        float dt = Time.fixedDeltaTime;

        rotateVelocity = Mathf.MoveTowards(rotateVelocity, KeyAxis(KeyCode.D, KeyCode.A) * rotateSpeed,
            rotateAcceleration * dt);
        towerAngle += rotateVelocity * dt;

        trolleyPosition = Mathf.Clamp(trolleyPosition + KeyAxis(KeyCode.W, KeyCode.S) * trolleySpeed * dt,
            trolleyMin, trolleyMax);

        // Крюк (или груз под ним) не должен уйти под землю.
        float lowestHookY = groundY + hookGroundClearance;
        if (carried != null) lowestHookY = groundY + carriedBottomOffset + 0.02f;
        float maxLengthByGround = trolley.position.y - lowestHookY;

        cableLength += KeyAxis(KeyCode.F, KeyCode.R) * hookSpeed * dt;
        cableLength = Mathf.Clamp(cableLength, cableMin, Mathf.Max(cableMin, Mathf.Min(cableMax, maxLengthByGround)));

        bool moving = Mathf.Abs(rotateVelocity) > 0.0001f
                   || Mathf.Abs(trolleyPosition - appliedTrolley) > 0.0001f
                   || Mathf.Abs(cableLength - appliedCable) > 0.0001f;
        if (moving) ApplyPose();

        hookVelocity = (hook.position - lastHookPosition) / dt;
        lastHookPosition = hook.position;
    }

    private void ApplyPose()
    {
        appliedTrolley = trolleyPosition;
        appliedCable = cableLength;
        if (tower != null) tower.localRotation = Quaternion.Euler(0f, towerAngle, 0f);
        if (trolley != null)
        {
            trolley.localPosition = new Vector3(trolleyBasePosition.x, trolleyBasePosition.y, trolleyPosition);
        }
        if (hook != null) hook.localPosition = new Vector3(0f, -cableLength, 0f);
        if (cable != null)
        {
            // Стандартный цилиндр Unity имеет высоту 2, поэтому масштаб по Y = половина длины.
            cable.localPosition = new Vector3(0f, -cableLength * 0.5f, 0f);
            cable.localScale = new Vector3(cableThickness, cableLength * 0.5f, cableThickness);
        }
    }

    private void ToggleGrab()
    {
        if (hook == null) return;

        if (carried != null)
        {
            carried.Detach(hookVelocity);
            carried = null;
            return;
        }

        // Цепляем, только если крюк почти лёг на верхнюю грань груза: по высоте ≤ grabMaxHeight,
        // по горизонтали от центра ≤ grabMaxHorizontal. Из подходящих — ближайший по высоте.
        Vector3 hookBottom = hook.position + Vector3.down * hookHalfHeight;
        int count = Physics.OverlapSphereNonAlloc(hook.position, grabRadius, overlapBuffer, ~0,
            QueryTriggerInteraction.Ignore);
        CraneCargo best = null;
        float bestGap = float.MaxValue;
        Vector3 bestSnap = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            CraneCargo cargo = overlapBuffer[i].GetComponentInParent<CraneCargo>();
            if (cargo == null || cargo.IsAttached) continue;
            Bounds b = cargo.WorldBounds;
            float gap = hookBottom.y - b.max.y;   // > 0 — крюк выше груза, < 0 — немного врезался
            Vector2 offset = new Vector2(hookBottom.x - b.center.x, hookBottom.z - b.center.z);
            if (gap > grabMaxHeight || gap < -grabMaxHeight || offset.magnitude > grabMaxHorizontal) continue;
            if (Mathf.Abs(gap) < bestGap)
            {
                bestGap = Mathf.Abs(gap);
                best = cargo;
                // Груз — точно под крюк, верхней гранью к крюку; вниз не двигаем (не вдавить в землю).
                bestSnap = new Vector3(offset.x, Mathf.Max(gap, 0f), offset.y);
            }
        }
        if (best == null) return;

        best.AttachTo(hook, bestSnap);
        carriedBottomOffset = hook.position.y - best.BottomY;
        carried = best;
    }
}
