using UnityEngine;

// ПЗ 12–16, доп. задание «рельеф»: следы техники на Terrain стройплощадки (колея).
// Один компонент на машину. Пятна контакта — локальные точки на уровне земли (у гусеничных — концы гусениц
// по бортам, у колёсных — колёса), для самосвала вместо них берётся точка касания WheelCollider.
// Пока пятно касается рельефа и машина едет, через каждые stepDistance пройденного пути в DeformableTerrain
// уходит отрезок колеи (AddRut) — с отставанием на один шаг, то есть позади колеса: колесо не стоит на
// только что опущенном участке, а стоящая техника новых следов не оставляет. Рельеф, ковш и объём грунта
// колея не меняет (отдельный слой глубины в DeformableTerrain), выгрузка — общая с копанием.
// ПЗ 13–16 (стенд-машина на физике): SetIntensity(i, k) — при проскальзывании колеса след шире и глубже
// (а значит темнее; глубина всё равно не больше DeformableTerrain.maxRutDepth). Если заданы и колёса, и точки,
// при выключенном WheelCollider (кинематический режим) берётся точка contacts[i]. По умолчанию k = 0 —
// у остальной техники след прежний.
public class TrackMarker : MonoBehaviour
{
    [Header("Пятна контакта")]
    [SerializeField] private Vector3[] contacts = new Vector3[0];         // локальные точки на земле
    [SerializeField] private WheelCollider[] wheels = new WheelCollider[0]; // если заданы — точка касания колеса

    [Header("Колея")]
    [SerializeField] private float width = 0.5f;            // ширина колеса / гусеницы, м
    [SerializeField] private float depth = 0.03f;           // глубина (2–4 см; предел — DeformableTerrain.maxRutDepth)
    [SerializeField] private float softEdge = 0.12f;        // ширина мягкого края, м
    [SerializeField] private float stepDistance = 0.35f;    // шаг по пройденному пути, м
    [SerializeField] private float contactTolerance = 0.15f; // насколько пятно может быть над рельефом и ещё «касаться», м
    [SerializeField] private float slipWiden = 1f;          // при полном проскальзывании ширина × (1 + slipWiden)
    [SerializeField] private float slipDeepen = 2.3f;       // и глубина × (1 + slipDeepen)

    private Vector3[] anchor;     // где поставлена последняя отметка
    private Vector3[] previous;   // предыдущая отметка (отрезок previous → anchor уходит в колею)
    private bool[] hasAnchor;
    private bool[] hasPrevious;
    private float[] intensity;    // 0..1 — проскальзывание колеса (SetIntensity)

    public void Configure(Vector3[] contactPoints, WheelCollider[] wheelColliders, float trackWidth)
    {
        contacts = contactPoints ?? new Vector3[0];
        wheels = wheelColliders ?? new WheelCollider[0];
        width = trackWidth;
    }

    private int Count { get { return wheels != null && wheels.Length > 0 ? wheels.Length : (contacts != null ? contacts.Length : 0); } }

    private void Awake()
    {
        int n = Count;
        anchor = new Vector3[n];
        previous = new Vector3[n];
        hasAnchor = new bool[n];
        hasPrevious = new bool[n];
        intensity = new float[n];
    }

    // Насколько буксует / скользит i-е колесо (0 — обычный след, 1 — широкий тёмный).
    public void SetIntensity(int index, float k)
    {
        if (intensity != null && index >= 0 && index < intensity.Length) intensity[index] = Mathf.Clamp01(k);
    }

    private void FixedUpdate()
    {
        DeformableTerrain terrain = DeformableTerrain.Instance;
        if (terrain == null || anchor == null) return;
        float halfWidth = width * 0.5f;
        for (int i = 0; i < anchor.Length; i++)
        {
            Vector3 point;
            if (!Contact(terrain, i, out point))
            {
                hasAnchor[i] = false;   // оторвались от земли или выехали с Terrain — след прерывается
                hasPrevious[i] = false;
                continue;
            }
            if (!hasAnchor[i])
            {
                anchor[i] = point;
                hasAnchor[i] = true;
                continue;
            }
            Vector3 moved = point - anchor[i];
            moved.y = 0f;
            if (moved.sqrMagnitude < stepDistance * stepDistance) continue;   // стоим или проехали мало

            float k = intensity[i];
            if (hasPrevious[i]) terrain.AddRut(previous[i], anchor[i], halfWidth * (1f + slipWiden * k), depth * (1f + slipDeepen * k), softEdge);
            previous[i] = anchor[i];
            hasPrevious[i] = true;
            anchor[i] = point;
        }
    }

    // Точка касания i-го пятна с рельефом площадки (false — нет касания).
    private bool Contact(DeformableTerrain terrain, int i, out Vector3 point)
    {
        point = Vector3.zero;
        bool useContact = contacts != null && i < contacts.Length && (wheels == null || i >= wheels.Length || wheels[i] == null || !wheels[i].enabled);
        if (wheels != null && wheels.Length > 0 && !useContact)
        {
            WheelCollider wheel = wheels[i];
            WheelHit hit;
            if (wheel == null || !wheel.GetGroundHit(out hit) || !(hit.collider is TerrainCollider)) return false;
            point = hit.point;
        }
        else
        {
            point = transform.TransformPoint(contacts[i]);
            if (!terrain.Contains(point, 0f)) return false;
            if (point.y - terrain.GetHeight(point) > contactTolerance) return false;
        }
        return terrain.IsEditable(point);
    }
}
