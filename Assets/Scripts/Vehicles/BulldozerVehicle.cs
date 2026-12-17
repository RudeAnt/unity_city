using UnityEngine;

// Бульдозер (SM_Veh_Bulldozer_01). W/S — ход, A/D — поворот, R/F — отвал вверх/вниз.
// Отвал качается на раме вокруг оси X. На ходу вперёд с опущенным отвалом кромка срезает рельеф
// (ScrapeBlade в пяти пятнах по ширине отвала), а срезанный грунт сразу ложится валиком впереди (PourSoil):
// перед отвалом растёт вал, который при движении снова срезается и переносится дальше. Объём сохраняется.
// Песок, камни и кирпичи толкаются физическим коллайдером отвала.
public class BulldozerVehicle : TrackedChassis
{
    [Header("Отвал")]
    public Transform blade;
    public float raiseMin = -4f;          // °, ниже нуля — врезаемся в грунт
    public float raiseMax = 16f;          // °, максимальный подъём
    public float raiseSpeed = 14f;        // °/с
    public Vector3 edgeLocal = new Vector3(0f, -0.80f, 4.32f);   // нижняя кромка отвала в координатах Blade
    public float edgeHalfWidth = 1.95f;    // крайние пятна среза по ширине отвала, м

    [Header("Срезка рельефа")]
    [SerializeField] private float cutRadius = 0.9f;
    [SerializeField] private float cutAhead = 0.3f;
    [SerializeField] private float ridgeAhead = 1.5f;
    [SerializeField] private float ridgeRadius = 1.1f;
    [SerializeField] private float minCutSpeed = 0.05f;
    [SerializeField] private int spots = 5;

    private float raise;
    private float cutVolume;
    private float[] removed;
    private SoilParticleEmitter particles;

    public override string ControlsSummary
    {
        get { return "W/S — вперёд/назад, A/D — поворот\nR/F — отвал вверх/вниз\n(опущенный отвал срезает грунт и толкает груз)"; }
    }

    public override string StatusLine
    {
        get { return "отвал: " + raise.ToString("0") + "°" + (cutVolume > 0.0005f ? "\nсрезает грунт" : ""); }
    }

    protected override void Awake()
    {
        base.Awake();
        removed = new float[spots];
        particles = gameObject.AddComponent<SoilParticleEmitter>();
        ApplyBlade();
    }

    private void FixedUpdate()
    {
        DriveTracks(ReadAxis(KeyCode.W, KeyCode.S), ReadAxis(KeyCode.D, KeyCode.A));
        float lift = ReadAxis(KeyCode.R, KeyCode.F);
        if (lift != 0f)
        {
            raise = Mathf.Clamp(raise + lift * raiseSpeed * Time.fixedDeltaTime, raiseMin, raiseMax);
            ApplyBlade();
        }
        ScrapeTerrain();
    }

    private void ApplyBlade()
    {
        if (blade != null) blade.localRotation = Quaternion.Euler(-raise, 0f, 0f);
    }

    private void ScrapeTerrain()
    {
        cutVolume = 0f;
        SiteTerrainSurface terrain = SiteTerrainSurface.Instance;
        if (terrain == null || blade == null || currentSpeed < minCutSpeed) return;

        Vector3 edge = blade.TransformPoint(edgeLocal);
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
        if (!terrain.IsEditable(edge)) return;

        for (int i = 0; i < spots; i++)
        {
            float t = spots == 1 ? 0f : (i / (float)(spots - 1)) * 2f - 1f;
            Vector3 spot = edge + right * (t * edgeHalfWidth) + forward * cutAhead;
            removed[i] = terrain.ScrapeBlade(spot, cutRadius, edge.y);
            cutVolume += removed[i];
        }
        for (int i = 0; i < spots; i++)
        {
            if (removed[i] <= 0f) continue;
            float t = spots == 1 ? 0f : (i / (float)(spots - 1)) * 2f - 1f;
            Vector3 spot = edge + right * (t * edgeHalfWidth) + forward * ridgeAhead;
            terrain.PourSoil(spot, ridgeRadius, removed[i]);
        }
        if (cutVolume > 0.0005f && particles != null)
            particles.Burst(edge + forward * 0.4f + Vector3.up * 0.15f, Vector3.up * 1.2f + forward * 0.4f, cutVolume * 4f, 0.5f);
    }
}
