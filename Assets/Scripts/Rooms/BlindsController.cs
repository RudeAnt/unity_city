using UnityEngine;

// ПЗ 10–11, задание 2: механизм жалюзи. Набор реек (ламелей):
// клавиша B поворачивает рейки (открыть/закрыть), клавиша N поднимает и опускает их.
// От степени открытия зависит яркость «солнечного» света из окна.
public class BlindsController : MonoBehaviour
{
    public Transform[] slats;                 // рейки сверху вниз, вытянуты вдоль своей оси X
    public float slatSpacing = 0.115f;        // шаг между рейками в опущенном состоянии
    public float raisedSpacing = 0.012f;      // шаг в поднятом (собранном) состоянии
    public float closedTilt = 78f;            // угол поворота рейки, когда жалюзи закрыты
    public float smoothTime = 0.4f;

    [Header("Управление")]
    public KeyCode tiltKey = KeyCode.B;
    public KeyCode raiseKey = KeyCode.N;
    public bool slatsOpen = false;
    public bool raised = false;

    [Header("Свет из окна")]
    public Light sunLight;
    public float sunMaxIntensity = 1.8f;
    public float sunMinIntensity = 0.05f;

    private float tilt;
    private float tiltVelocity;
    private float raise01;
    private float raiseVelocity;

    // 0 — свет не проходит, 1 — окно полностью открыто.
    public float Openness
    {
        get
        {
            float byTilt = closedTilt > 0.01f ? 1f - tilt / closedTilt : 1f;
            return Mathf.Clamp01(Mathf.Max(raise01, byTilt));
        }
    }

    private void Start()
    {
        tilt = slatsOpen ? 0f : closedTilt;
        raise01 = raised ? 1f : 0f;
        ApplyPose();
    }

    private void Update()
    {
        if (Input.GetKeyDown(tiltKey)) slatsOpen = !slatsOpen;
        if (Input.GetKeyDown(raiseKey)) raised = !raised;

        tilt = Mathf.SmoothDamp(tilt, slatsOpen ? 0f : closedTilt, ref tiltVelocity, smoothTime);
        raise01 = Mathf.SmoothDamp(raise01, raised ? 1f : 0f, ref raiseVelocity, smoothTime * 1.5f);
        ApplyPose();
    }

    private void ApplyPose()
    {
        if (slats != null)
        {
            float spacing = Mathf.Lerp(slatSpacing, raisedSpacing, raise01);
            // В собранном состоянии рейки лежат плашмя друг на друге.
            Quaternion rotation = Quaternion.Euler(tilt * (1f - raise01), 0f, 0f);
            for (int i = 0; i < slats.Length; i++)
            {
                if (slats[i] == null) continue;
                slats[i].localPosition = new Vector3(0f, -spacing * i, 0f);
                slats[i].localRotation = rotation;
            }
        }
        if (sunLight != null)
        {
            sunLight.intensity = Mathf.Lerp(sunMinIntensity, sunMaxIntensity, Openness);
        }
    }
}
