using UnityEngine;

// ПЗ 8–11 (InteractionSystem): пускает луч из центра камеры, находит Interactable,
// подсвечивает его, показывает подсказку и по клавише E вызывает Interact().
// Клавишу E читает только этот класс, чтобы «взять» и «положить» не срабатывали в одном кадре.
public class PlayerInteractor : MonoBehaviour
{
    public Camera playerCamera;
    public PickUpCarry carry;
    public float reach = 3f;
    public KeyCode interactKey = KeyCode.E;
    public bool showCrosshair = true;

    private Interactable current;
    private string currentPrompt = "";
    private GUIStyle promptStyle;

    private void Update()
    {
        if (playerCamera == null) return;

        // Пока держим предмет — E кладёт его, другие объекты не выбираются.
        if (carry != null && carry.IsHolding)
        {
            SetCurrent(null);
            currentPrompt = "E — положить,  ЛКМ — бросить";
            if (Input.GetKeyDown(interactKey)) carry.Drop();
            return;
        }

        Interactable found = null;
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, reach, ~0, QueryTriggerInteraction.Ignore))
        {
            found = hit.collider.GetComponentInParent<Interactable>();
        }

        SetCurrent(found);
        currentPrompt = found != null ? found.GetPrompt(this) : "";

        if (found != null && Input.GetKeyDown(interactKey) && found.CanInteract(this))
        {
            found.Interact(this);
        }
    }

    private void SetCurrent(Interactable next)
    {
        if (current == next) return;
        if (current != null) current.SetHighlighted(false);
        current = next;
        if (current != null) current.SetHighlighted(true);
    }

    private void OnDisable()
    {
        SetCurrent(null);
    }

    private void OnGUI()
    {
        float cx = Screen.width * 0.5f;
        float cy = Screen.height * 0.5f;
        if (showCrosshair)
        {
            GUI.Label(new Rect(cx - 5f, cy - 11f, 20f, 22f), "+");
        }
        if (!string.IsNullOrEmpty(currentPrompt))
        {
            if (promptStyle == null)
            {
                promptStyle = new GUIStyle(GUI.skin.box);
                promptStyle.alignment = TextAnchor.MiddleCenter;
                promptStyle.fontSize = 15;
            }
            GUI.Box(new Rect(cx - 190f, cy + 40f, 380f, 28f), currentPrompt, promptStyle);
        }
    }
}
