using UnityEngine;

// ПЗ 12–16: бульдозер. W/S — вперёд/назад, A/D — поворот, R/F — поднять/опустить отвал.
// Опущенный отвал (набор Box-коллайдеров) сгребает перед собой песок, камни и кирпичи.
// Рельеф (доп. задание): на ходу вперёд отвал срезает всё, что выше его кромки (CutAbove в трёх пятнах
// по ширине отвала), и тот же объём сразу насыпает чуть впереди (Deposit) — перед отвалом растёт валик,
// который при движении снова срезается и переносится дальше. Объём грунта сохраняется.
public class BulldozerController : TrackedMachine
{
    [Header("Отвал")]
    public Transform bladePivot;
    public float bladeMaxHeight = 1.1f;
    public float bladeSpeed = 0.8f;       // м/с

    [Header("Срезка рельефа (доп. задание, Terrain)")]
    [SerializeField] private float bladeMinHeight = -0.2f;     // отвал можно опустить ниже гусениц — врезаться в грунт, м
    [SerializeField] private Vector3 bladeEdgeLocal = new Vector3(0f, -0.6f, 0.44f); // нижняя кромка отвала в координатах BladePivot
    [SerializeField] private float bladeHalfWidth = 1.2f;      // крайние пятна срезки: ±по ширине отвала, м
    [SerializeField] private float cutRadius = 0.9f;           // радиус одного пятна срезки, м
    [SerializeField] private float cutAhead = 0.3f;            // центр пятен срезки впереди кромки, м
    [SerializeField] private float ridgeAhead = 1.4f;          // центр валика впереди кромки, м
    [SerializeField] private float ridgeRadius = 1.0f;         // радиус пятна валика, м
    [SerializeField] private float minCutSpeed = 0.05f;        // медленнее — не режем (стоим или едем назад)

    private Vector3 bladeBasePosition;
    private float bladeHeight;
    private float cutVolume;   // срезано за последний шаг, м³ (для подсказки)
    private readonly float[] removed = new float[3];   // срезано в каждом пятне за шаг (без аллокаций в FixedUpdate)

    public override string StatusText
    {
        get { return cutVolume > 0.0005f ? "отвал срезает грунт" : ""; }
    }

    public override string MachineType { get { return "bulldozer"; } }
    public override float ToolValue { get { return bladeHeight; } }
    public override string ToolLabel { get { return "отвал, м"; } }

    public override string ControlsHelp
    {
        get { return "W/S — вперёд/назад\nA/D — поворот\nR/F — отвал вверх/вниз (опущенный режет грунт на ходу)"; }
    }

    protected override void Awake()
    {
        base.Awake();
        if (bladePivot != null) bladeBasePosition = bladePivot.localPosition;
    }

    private void FixedUpdate()
    {
        DriveTracks(KeyAxis(KeyCode.W, KeyCode.S), KeyAxis(KeyCode.D, KeyCode.A));

        if (bladePivot != null)
        {
            float lift = KeyAxis(KeyCode.R, KeyCode.F);
            if (lift != 0f)
            {
                bladeHeight = Mathf.Clamp(bladeHeight + lift * bladeSpeed * Time.fixedDeltaTime, bladeMinHeight, bladeMaxHeight);
                bladePivot.localPosition = bladeBasePosition + Vector3.up * bladeHeight;
            }
            CutTerrain();
        }
    }

    // Срезка и валик: три пятна по ширине отвала, срезанное сразу насыпается впереди теми же тремя пятнами.
    private void CutTerrain()
    {
        cutVolume = 0f;
        DeformableTerrain terrain = DeformableTerrain.Instance;
        if (terrain == null || currentSpeed < minCutSpeed) return;

        Vector3 edge = bladePivot.TransformPoint(bladeEdgeLocal);
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
        if (!terrain.IsEditable(edge)) return;

        for (int i = 0; i < 3; i++)
        {
            Vector3 spot = edge + right * ((i - 1) * bladeHalfWidth) + forward * cutAhead;
            removed[i] = terrain.CutAbove(spot, cutRadius, edge.y);
            cutVolume += removed[i];
        }
        for (int i = 0; i < 3; i++)
        {
            if (removed[i] <= 0f) continue;
            Vector3 spot = edge + right * ((i - 1) * bladeHalfWidth) + forward * ridgeAhead;
            terrain.Deposit(spot, ridgeRadius, removed[i]);   // вне Terrain грунт просто пропадает — допустимо
        }
    }
}
