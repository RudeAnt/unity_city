using UnityEngine;
using UnityEngine.Rendering;

// Управление защитным кожухом робота (клавиша T):
// 0 = полупрозрачный кожух (видно все шестерни, ремни и мышцы), 1 = кожух скрыт, 2 = сплошная броня.
public class ShellOpacityController : MonoBehaviour
{
    public enum Mode { Transparent = 0, Hidden = 1, Opaque = 2 }

    [SerializeField] private Renderer[] shellRenderers;
    [SerializeField] private float transparentAlpha = 0.24f;
    [SerializeField] private Mode currentMode = Mode.Transparent;

    private Material[] instances;

    public Mode CurrentMode { get { return currentMode; } }
    public string ModeLabel
    {
        get
        {
            if (currentMode == Mode.Transparent) return "полупрозрачный";
            if (currentMode == Mode.Hidden) return "скрыт (открыт механизм)";
            return "сплошной";
        }
    }

    public void SetRenderers(Renderer[] renderers)
    {
        shellRenderers = renderers;
    }

    private void Awake()
    {
        if (shellRenderers == null) shellRenderers = new Renderer[0];
        instances = new Material[shellRenderers.Length];
        for (int i = 0; i < shellRenderers.Length; i++)
        {
            if (shellRenderers[i] != null) instances[i] = shellRenderers[i].material;
        }
        Apply();
    }

    public void CycleMode()
    {
        currentMode = (Mode)(((int)currentMode + 1) % 3);
        Apply();
    }

    private void Apply()
    {
        if (shellRenderers == null || instances == null) return;
        bool visible = currentMode != Mode.Hidden;
        bool alphaOn = currentMode == Mode.Transparent;
        for (int i = 0; i < shellRenderers.Length; i++)
        {
            if (shellRenderers[i] != null) shellRenderers[i].enabled = visible;
            if (instances[i] != null) ConfigureMaterial(instances[i], alphaOn, transparentAlpha);
        }
    }

    public static void ConfigureMaterial(Material m, bool transparent, float alpha)
    {
        Color c = m.color;
        if (transparent)
        {
            m.SetFloat("_Mode", 2f);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            c.a = alpha;
        }
        else
        {
            m.SetFloat("_Mode", 0f);
            m.SetInt("_SrcBlend", (int)BlendMode.One);
            m.SetInt("_DstBlend", (int)BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = -1;
            c.a = 1f;
        }
        m.color = c;
    }

    private void OnDestroy()
    {
        if (instances == null) return;
        for (int i = 0; i < instances.Length; i++)
        {
            if (instances[i] != null) Destroy(instances[i]);
        }
    }
}
