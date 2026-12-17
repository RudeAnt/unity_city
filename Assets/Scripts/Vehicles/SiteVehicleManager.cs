using UnityEngine;

// Диспетчер площадки: посадка игрока в технику (E) и выход (E), переключение камеры
// и экранная панель с подсказками по клавишам. H — скрыть/показать памятку.
public class SiteVehicleManager : MonoBehaviour
{
    public ConstructionVehicle[] vehicles;
    public OrbitVehicleCamera orbitCamera;

    private ConstructionVehicle current;
    private GameObject player;
    private int enteredFrame = -1;
    private bool showHints = true;
    private GUIStyle titleStyle, bodyStyle;
    private Texture2D panel;

    public bool IsSeated { get { return current != null; } }
    public ConstructionVehicle Current { get { return current; } }

    private void Awake()
    {
        SitePhysicsLayers.ApplyCollisionRules();
        foreach (ConstructionVehicle v in vehicles) if (v != null) v.isDriverInside = false;
        if (orbitCamera != null) orbitCamera.gameObject.SetActive(false);
    }

    public bool EnterVehicle(ConstructionVehicle vehicle, GameObject playerObject)
    {
        if (vehicle == null || current != null) return false;
        current = vehicle;
        player = playerObject;
        enteredFrame = Time.frameCount;
        vehicle.isDriverInside = true;
        if (player != null) player.SetActive(false);
        if (orbitCamera != null)
        {
            orbitCamera.gameObject.SetActive(true);
            orbitCamera.Follow(vehicle.cameraFocus != null ? vehicle.cameraFocus : vehicle.transform, vehicle.transform.eulerAngles.y);
        }
        return true;
    }

    public void ExitVehicle()
    {
        if (current == null) return;
        ConstructionVehicle vehicle = current;
        vehicle.isDriverInside = false;
        current = null;
        ConstructionVehicle.ClearSimulatedKeys();
        if (orbitCamera != null) orbitCamera.gameObject.SetActive(false);
        if (player != null)
        {
            Vector3 spot = FindExitSpot(vehicle);
            Vector3 look = vehicle.transform.position - spot;
            look.y = 0f;
            Quaternion rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
            player.SetActive(true);
            PlayerMovement movement = player.GetComponent<PlayerMovement>();
            if (movement != null) movement.Relocate(spot, rot);
            else player.transform.SetPositionAndRotation(spot, rot);
        }
        PlayerMovement.SetCursorLocked(true);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.H)) showHints = !showHints;
        if (current == null) return;
        if (Time.frameCount != enteredFrame && Input.GetKeyDown(KeyCode.E)) { ExitVehicle(); return; }
        if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) PlayerMovement.SetCursorLocked(true);
    }

    // Свободная точка рядом с машиной: сначала у exitMarker, затем по кругу.
    private Vector3 FindExitSpot(ConstructionVehicle vehicle)
    {
        Vector3 center = vehicle.transform.position;
        Vector3 preferred = vehicle.exitMarker != null ? vehicle.exitMarker.position : center - vehicle.transform.right * 4f;
        Vector3 offset = preferred - center;
        offset.y = 0f;
        float radius = Mathf.Max(3f, offset.magnitude);
        float baseAngle = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
        for (int step = 0; step < 24; step++)
        {
            float delta = ((step + 1) / 2) * 30f * (step % 2 == 0 ? 1f : -1f);
            float extra = (step / 12) * 2f;
            float a = (baseAngle + delta) * Mathf.Deg2Rad;
            Vector3 c = center + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (radius + extra);
            c.y = GroundHeight(c) + 0.05f;
            if (!Physics.CheckCapsule(c + Vector3.up * 0.4f, c + Vector3.up * 1.6f, 0.35f, ~0, QueryTriggerInteraction.Ignore)) return c;
        }
        preferred.y = GroundHeight(preferred) + 0.05f;
        return preferred;
    }

    private static float GroundHeight(Vector3 p)
    {
        RaycastHit hit;
        return Physics.Raycast(p + Vector3.up * 6f, Vector3.down, out hit, 20f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : p.y;
    }

    private void OnGUI()
    {
        if (panel == null)
        {
            panel = new Texture2D(1, 1);
            panel.SetPixel(0, 0, new Color(0.05f, 0.07f, 0.1f, 0.72f));
            panel.Apply();
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            titleStyle.normal.textColor = new Color(1f, 0.8f, 0.2f);
            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            bodyStyle.normal.textColor = Color.white;
        }

        if (!showHints)
        {
            GUI.Label(new Rect(Screen.width - 230f, 8f, 222f, 22f), "H — показать памятку", bodyStyle);
            return;
        }

        if (current == null)
        {
            string text = "WASD — ходьба, Shift — бег, Space — прыжок\nE (на машину) — сесть, E в машине — выйти\nEsc — курсор, H — скрыть памятку";
            DrawPanel(new Rect(Screen.width - 380f, 8f, 372f, 76f), "Стройплощадка", text);
            return;
        }

        string body = current.ControlsSummary + "\nE — выйти из машины, мышь — камера, колесо — зум, H — скрыть";
        string status = current.StatusLine;
        if (!string.IsNullOrEmpty(status)) body += "\n\n" + status;
        float height = bodyStyle.CalcHeight(new GUIContent(body), 380f) + 40f;
        DrawPanel(new Rect(10f, Screen.height - height - 10f, 400f, height), current.vehicleTitle, body);
    }

    private void DrawPanel(Rect rect, string title, string body)
    {
        GUI.DrawTexture(rect, panel);
        GUI.Label(new Rect(rect.x + 10f, rect.y + 4f, rect.width - 20f, 24f), title, titleStyle);
        GUI.Label(new Rect(rect.x + 10f, rect.y + 30f, rect.width - 20f, rect.height - 34f), body, bodyStyle);
    }
}
