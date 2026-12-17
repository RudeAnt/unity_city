using UnityEngine;

// Башенный кран (SM_Bld_Crane_01). A/D — поворот стрелы, W/S — тележка по стреле, R/F — крюк вверх/вниз,
// Space — зацепить/отпустить груз (LiftableCargo под крюком), Shift — вид из кабины / с крюка.
// Трос — цилиндр, который каждый шаг растягивается от тележки до крюка.
public class TowerCraneVehicle : ConstructionVehicle
{
    [Header("Части крана")]
    public Transform jib;          // поворотная часть (SM_Bld_Crane_Top_01)
    public Transform trolley;      // тележка (SM_Bld_Crane_Slide_01), едет по локальной оси Z
    public Transform hook;         // крюк (SM_Bld_Crane_Hook_01), висит под тележкой
    public Transform cable;        // цилиндр-трос, дочерний к тележке

    [Header("Скорости")]
    public float rotateSpeed = 9f;         // °/с
    public float rotateAcceleration = 18f;
    public float trolleySpeed = 4f;        // м/с
    public float hookSpeed = 5f;           // м/с

    [Header("Пределы")]
    public float trolleyMin = 6f;
    public float trolleyMax = 28f;
    public float cableMin = 1.8f;
    public float cableMax = 36f;
    public float groundY = 0f;
    public float hookClearance = 1.0f;

    [Header("Захват")]
    public float hookBottomOffset = 0.84f;   // от центра крюка до его нижней точки
    public float grabRadius = 2.8f;
    public float grabMaxGap = 0.75f;
    public float grabMaxHorizontal = 1.35f;
    public float cableThickness = 0.08f;

    [Header("Камера (Shift)")]
    public float cabinViewDistance = 38f;
    public float cabinViewPitch = 30f;
    public float hookViewDistance = 14f;
    public float hookViewPitch = 60f;
    public float hookViewDrop = 2f;

    public float jibAngle;
    public float trolleyPosition = 18f;
    public float cableLength = 14f;

    private readonly Collider[] buffer = new Collider[64];
    private Vector3 trolleyBase, hookBase;
    private float rotateVelocity;
    private bool hookView;
    private LiftableCargo carried;
    private float carriedBottomOffset;
    private Vector3 lastHook, hookVelocity;

    public bool HookView { get { return hookView; } }
    public Vector3 HookFocus { get { return hook != null ? hook.position + Vector3.down * hookViewDrop : transform.position; } }
    public bool IsCarrying { get { return carried != null; } }
    public override string ControlsSummary
    {
        get { return "A/D — поворот стрелы, W/S — тележка\nR/F — крюк вверх/вниз\nSpace — зацепить/отпустить груз\nShift — вид из кабины / с крюка"; }
    }
    public override string StatusLine
    {
        get { return "вылет: " + trolleyPosition.ToString("0.0") + " м, трос: " + cableLength.ToString("0.0") + " м\n" + (carried != null ? "на крюке: " + carried.cargoName : "крюк свободен"); }
    }

    private void Awake()
    {
        trolleyBase = trolley.localPosition;
        hookBase = hook.localPosition;
        ApplyPose();
        lastHook = hook.position;
    }

    private void Update()
    {
        if (!isDriverInside) { hookView = false; return; }
        if (Input.GetKeyDown(KeyCode.Space)) ToggleGrab();
        if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) hookView = !hookView;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        rotateVelocity = Mathf.MoveTowards(rotateVelocity, ReadAxis(KeyCode.D, KeyCode.A) * rotateSpeed, rotateAcceleration * dt);
        jibAngle += rotateVelocity * dt;
        trolleyPosition = Mathf.Clamp(trolleyPosition + ReadAxis(KeyCode.W, KeyCode.S) * trolleySpeed * dt, trolleyMin, trolleyMax);

        float lowestHookY = groundY + hookClearance;
        if (carried != null) lowestHookY = groundY + carriedBottomOffset + 0.02f;
        SiteTerrainSurface terrain = SiteTerrainSurface.Instance;
        if (terrain != null && terrain.Contains(hook.position, 0f)) lowestHookY = Mathf.Max(lowestHookY, terrain.GetHeight(hook.position) + (carried != null ? carriedBottomOffset + 0.02f : hookClearance));
        float maxByGround = trolley.position.y - lowestHookY;
        cableLength += ReadAxis(KeyCode.F, KeyCode.R) * hookSpeed * dt;
        cableLength = Mathf.Clamp(cableLength, cableMin, Mathf.Max(cableMin, Mathf.Min(cableMax, maxByGround)));
        ApplyPose();

        hookVelocity = (hook.position - lastHook) / dt;
        lastHook = hook.position;
    }

    private void ApplyPose()
    {
        jib.localRotation = Quaternion.Euler(0f, jibAngle, 0f);
        trolley.localPosition = new Vector3(trolleyBase.x, trolleyBase.y, trolleyPosition);
        hook.localPosition = new Vector3(hookBase.x, -cableLength, hookBase.z);
        if (cable != null)
        {
            cable.localPosition = new Vector3(hookBase.x, -cableLength * 0.5f, hookBase.z);
            cable.localScale = new Vector3(cableThickness, cableLength * 0.5f, cableThickness);   // высота цилиндра Unity — 2
        }
    }

    public void ToggleGrab()
    {
        if (carried != null)
        {
            carried.ReleaseFromHook(hookVelocity);
            carried = null;
            return;
        }
        Vector3 bottom = hook.position + Vector3.down * hookBottomOffset;
        int n = Physics.OverlapSphereNonAlloc(bottom, grabRadius, buffer, ~0, QueryTriggerInteraction.Ignore);
        LiftableCargo best = null;
        float bestGap = float.MaxValue;
        Vector3 snap = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            LiftableCargo c = buffer[i].GetComponentInParent<LiftableCargo>();
            if (c == null || c.IsHooked) continue;
            Bounds b = c.WorldBounds;
            float gap = bottom.y - b.max.y;
            Vector2 off = new Vector2(bottom.x - b.center.x, bottom.z - b.center.z);
            if (Mathf.Abs(gap) > grabMaxGap || off.magnitude > grabMaxHorizontal) continue;
            if (Mathf.Abs(gap) < bestGap) { bestGap = Mathf.Abs(gap); best = c; snap = new Vector3(off.x, Mathf.Max(gap, 0f), off.y); }
        }
        if (best == null) return;
        best.AttachToHook(hook, snap);
        carriedBottomOffset = hook.position.y - best.BottomY;
        carried = best;
    }
}
