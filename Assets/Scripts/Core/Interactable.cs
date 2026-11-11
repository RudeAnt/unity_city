using UnityEngine;

// ПЗ 8–11: базовый класс всего, с чем игрок взаимодействует клавишей E
// (предметы, двери, выключатель, вентилятор). Умеет подсвечиваться при наведении.
public abstract class Interactable : MonoBehaviour
{
    [Header("Взаимодействие")]
    public string prompt = "E — использовать";
    public Renderer[] highlightRenderers;
    public Color highlightColor = new Color(0.35f, 0.3f, 0.05f);

    private Material[] highlightMaterials;
    private Color[] baseEmission;
    private bool highlighted;

    public virtual string GetPrompt(PlayerInteractor who)
    {
        return prompt;
    }

    public virtual bool CanInteract(PlayerInteractor who)
    {
        return true;
    }

    public abstract void Interact(PlayerInteractor who);

    // Подсветка: добавляем к собственному свечению материала цвет highlightColor.
    public virtual void SetHighlighted(bool on)
    {
        if (highlighted == on) return;
        highlighted = on;
        PrepareHighlight();
        for (int i = 0; i < highlightMaterials.Length; i++)
        {
            Material mat = highlightMaterials[i];
            if (mat == null) continue;
            if (on)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", baseEmission[i] + highlightColor);
            }
            else
            {
                mat.SetColor("_EmissionColor", baseEmission[i]);
            }
        }
    }

    private void PrepareHighlight()
    {
        if (highlightMaterials != null) return;
        if (highlightRenderers == null || highlightRenderers.Length == 0)
        {
            highlightRenderers = GetComponentsInChildren<Renderer>();
        }
        highlightMaterials = new Material[highlightRenderers.Length];
        baseEmission = new Color[highlightRenderers.Length];
        for (int i = 0; i < highlightRenderers.Length; i++)
        {
            if (highlightRenderers[i] == null) continue;
            Material mat = highlightRenderers[i].material; // отдельная копия материала для этого объекта
            highlightMaterials[i] = mat;
            bool hasEmission = mat.HasProperty("_EmissionColor") && mat.IsKeywordEnabled("_EMISSION");
            baseEmission[i] = hasEmission ? mat.GetColor("_EmissionColor") : Color.black;
        }
    }
}
