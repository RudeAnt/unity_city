using UnityEngine;

// ПЗ 6–7, задание 2: раздвижные двери вагонов со стороны платформы. Створка плавно (за openTime) отъезжает
// вдоль кузова на свой сдвиг и возвращается обратно. Над каждой дверью — сигнальный огонёк (создаётся в коде
// при старте: маленькая светящаяся сфера и точечный свет), он мигает, пока двери готовятся закрыться и
// закрываются. Проём проверяется Physics.CheckBox: пока в нём кто-то стоит, поезд не отправляется.
// Фазами управляет TrainController.
public class TrainDoors : MonoBehaviour
{
    [SerializeField] private Transform[] leaves;            // створки
    [SerializeField] private Vector3[] openOffsets;         // сдвиг каждой створки в открытом положении (локально к вагону), м
    [SerializeField] private Transform[] doorways;          // центры зон проверки перед проёмами (оси — как у вагона)
    [SerializeField] private Vector3 doorwayHalfExtents = new Vector3(0.42f, 0.9f, 0.55f);
    [SerializeField] private Vector3 lampOffset = new Vector3(0.42f, 0.95f, 0f);   // огонёк от центра зоны — на стенке над дверью
    [SerializeField] private float openTime = 1.2f;         // время открытия и закрытия, с
    [SerializeField] private float blinkRate = 2.5f;        // миганий в секунду
    [SerializeField] private Color lampColor = new Color(1f, 0.6f, 0.1f);

    private Vector3[] closedPositions;
    private GameObject[] lamps;
    private float openness;    // 0 — закрыты, 1 — открыты
    private float blinkClock;

    public bool IsClosed { get { return openness <= 0f; } }
    public bool IsOpen { get { return openness >= 1f; } }
    public Transform[] Doorways { get { return doorways; } }

    // Вызывается сборщиком сцены (TrainBuilder).
    public void Configure(Transform[] newLeaves, Vector3[] newOpenOffsets, Transform[] newDoorways)
    {
        leaves = newLeaves;
        openOffsets = newOpenOffsets;
        doorways = newDoorways;
    }

    private void Awake()
    {
        closedPositions = new Vector3[leaves != null ? leaves.Length : 0];
        for (int i = 0; i < closedPositions.Length; i++)
        {
            if (leaves[i] != null) closedPositions[i] = leaves[i].localPosition;
        }
        CreateLamps();
        SetLamps(false);
    }

    // Огоньки: сфера с самосветящимся материалом и маленький точечный свет над каждой дверью.
    private void CreateLamps()
    {
        int n = doorways != null ? doorways.Length : 0;
        lamps = new GameObject[n];
        Material material = new Material(Shader.Find("Standard")) { name = "DoorLamp" };
        material.color = lampColor;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", lampColor * 2f);
        for (int i = 0; i < n; i++)
        {
            if (doorways[i] == null) continue;
            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "DoorLamp";
            Destroy(lamp.GetComponent<Collider>());
            lamp.GetComponent<Renderer>().sharedMaterial = material;
            lamp.transform.SetParent(doorways[i], false);
            lamp.transform.localPosition = lampOffset;
            lamp.transform.localScale = Vector3.one * 0.14f;
            Light light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lampColor;
            light.range = 2.5f;
            light.intensity = 1.5f;
            light.shadows = LightShadows.None;
            lamps[i] = lamp;
        }
    }

    // Один шаг к открытому (open = true) или закрытому положению; blink — мигать огоньками.
    public void Step(bool open, bool blink, float dt)
    {
        openness = Mathf.MoveTowards(openness, open ? 1f : 0f, dt / Mathf.Max(0.05f, openTime));
        float k = Mathf.SmoothStep(0f, 1f, openness);
        for (int i = 0; i < closedPositions.Length; i++)
        {
            if (leaves[i] == null) continue;
            Vector3 shift = openOffsets != null && i < openOffsets.Length ? openOffsets[i] : Vector3.zero;
            leaves[i].localPosition = closedPositions[i] + shift * k;
        }

        if (blink)
        {
            blinkClock += dt;
            SetLamps(Mathf.Repeat(blinkClock * blinkRate, 1f) < 0.5f);
        }
        else
        {
            blinkClock = 0f;
            SetLamps(false);
        }
    }

    // Стоит ли кто-нибудь перед проёмом (триггеры не считаются).
    public bool DoorwayBlocked()
    {
        if (doorways == null) return false;
        for (int i = 0; i < doorways.Length; i++)
        {
            Transform d = doorways[i];
            if (d == null) continue;
            if (Physics.CheckBox(d.position, doorwayHalfExtents, d.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return true;
            }
        }
        return false;
    }

    private void SetLamps(bool on)
    {
        if (lamps == null) return;
        for (int i = 0; i < lamps.Length; i++)
        {
            if (lamps[i] != null && lamps[i].activeSelf != on) lamps[i].SetActive(on);
        }
    }
}
