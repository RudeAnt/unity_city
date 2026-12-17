using UnityEngine;

// Луч из центра камеры игрока ищет машину (VehicleEntryTrigger) и показывает подсказку; E — сесть.
public class VehicleInteraction : MonoBehaviour
{
    public Camera playerCamera;
    public float reach = 4.5f;

    private VehicleEntryTrigger target;
    private Texture2D dim;
    private GUIStyle style;

    private void Update()
    {
        target = null;
        if (playerCamera == null) return;
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, reach, ~0, QueryTriggerInteraction.Ignore))
        {
            VehicleEntryTrigger found = hit.collider.GetComponentInParent<VehicleEntryTrigger>();
            if (found != null && found.CanEnter) target = found;
        }
        if (target != null && Input.GetKeyDown(KeyCode.E)) target.manager.EnterVehicle(target.vehicle, gameObject);
    }

    private void OnGUI()
    {
        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
        if (dim == null)
        {
            dim = new Texture2D(1, 1);
            dim.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
            dim.Apply();
        }
        GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), Texture2D.whiteTexture);
        if (target == null) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold };
            style.normal.textColor = Color.white;
        }
        Rect box = new Rect(cx - 160f, Screen.height - 120f, 320f, 34f);
        GUI.DrawTexture(box, dim);
        GUI.Label(box, target.Prompt, style);
    }
}
