using UnityEngine;
using UnityEngine.Rendering;

// ПЗ 13–16 (цифровой двойник): полупрозрачный кузов стенда. Материалы кузова (Standard) переключаются
// в коде между режимами Opaque и прозрачным (Standard «Fade»: _Mode = 2, SrcAlpha / OneMinusSrcAlpha,
// ZWrite выкл., очередь 3000, ключевое слово _ALPHABLEND_ON) — так видно двигатель, коробку и дифференциал.
// Клавишу T обрабатывает MechanismController, здесь — только Toggle / SetTransparent.
public class BodyTransparency : MonoBehaviour
{
    [SerializeField] private Renderer[] bodyRenderers;
    [SerializeField] private float alpha = 0.25f;
    [SerializeField] private bool transparent = true;

    private Material[] materials;

    public bool IsTransparent { get { return transparent; } }

    public void SetRenderers(Renderer[] renderers)
    {
        bodyRenderers = renderers;
    }

    private void Awake()
    {
        if (bodyRenderers == null) bodyRenderers = new Renderer[0];
        materials = new Material[bodyRenderers.Length];
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            if (bodyRenderers[i] != null) materials[i] = bodyRenderers[i].material;   // свой экземпляр, ассет не трогаем
        }
        Apply();
    }

    public void Toggle()
    {
        SetTransparent(!transparent);
    }

    public void SetTransparent(bool on)
    {
        transparent = on;
        Apply();
    }

    private void Apply()
    {
        if (materials == null) return;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] != null) ApplyMode(materials[i], transparent, alpha);
        }
    }

    public static void ApplyMode(Material m, bool on, float alpha)
    {
        Color c = m.color;
        if (on)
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
        if (materials == null) return;
        for (int i = 0; i < materials.Length; i++)
        {
            if (materials[i] != null) Destroy(materials[i]);
        }
    }
}
