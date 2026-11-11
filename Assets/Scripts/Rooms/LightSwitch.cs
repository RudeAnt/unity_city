using UnityEngine;

// ПЗ 8–9, задание 2: выключатель на стене. Подсвечивается при наведении, по E переключает
// освещение комнаты: источники Light, свечение (emission) плафонов и фоновый свет (ambient).
public class LightSwitch : Interactable
{
    [Header("Что переключаем")]
    public Light[] lights;
    public Renderer[] lampRenderers;
    public Color lampEmissionOn = new Color(1f, 0.95f, 0.8f);
    public Color ambientOn = new Color(0.42f, 0.42f, 0.45f);
    public Color ambientOff = new Color(0.05f, 0.05f, 0.07f);
    public bool isOn = true;
    public bool rememberBetweenScenes = true;

    [Header("Клавиша выключателя (визуально)")]
    public Transform rocker;
    public float rockerAngle = 12f;

    private Material[] lampMaterials;

    private void Start()
    {
        if (rememberBetweenScenes && GameManager.Instance != null) isOn = GameManager.Instance.roomLightOn;

        lampMaterials = new Material[lampRenderers == null ? 0 : lampRenderers.Length];
        for (int i = 0; i < lampMaterials.Length; i++)
        {
            if (lampRenderers[i] == null) continue;
            lampMaterials[i] = lampRenderers[i].material;
            lampMaterials[i].EnableKeyword("_EMISSION");
        }
        Apply();
    }

    public override string GetPrompt(PlayerInteractor who)
    {
        return isOn ? "E — выключить свет" : "E — включить свет";
    }

    public override void Interact(PlayerInteractor who)
    {
        isOn = !isOn;
        if (rememberBetweenScenes && GameManager.Instance != null) GameManager.Instance.roomLightOn = isOn;
        Apply();
    }

    private void Apply()
    {
        if (lights != null)
        {
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null) lights[i].enabled = isOn;
            }
        }
        if (lampMaterials != null)
        {
            for (int i = 0; i < lampMaterials.Length; i++)
            {
                if (lampMaterials[i] != null)
                {
                    lampMaterials[i].SetColor("_EmissionColor", isOn ? lampEmissionOn : Color.black);
                }
            }
        }
        RenderSettings.ambientLight = isOn ? ambientOn : ambientOff;
        if (rocker != null)
        {
            rocker.localRotation = Quaternion.Euler(isOn ? -rockerAngle : rockerAngle, 0f, 0f);
        }
    }
}
