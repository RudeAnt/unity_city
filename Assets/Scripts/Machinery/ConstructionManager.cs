using UnityEngine;

// ПЗ 12–16: диспетчер стройплощадки в городе (сцена 02_City).
// Игрок подходит к машине и садится в неё клавишей E (MachineSeat вызывает Enter), повторное E — выйти.
// Пока игрок в машине, его объект выключен, а работает камера техники (MachineCamera);
// на экране (OnGUI) — подсказки по клавишам машины и её состояние.
// При старте включает матрицу коллизий слоёв (PhysicsLayers).
public class ConstructionManager : MonoBehaviour
{
    public MachineBase[] machines;
    public MachineCamera machineCamera;
    public KeyCode exitKey = KeyCode.E;
    public float exitCheckRadius = 0.35f;

    private MachineBase current;
    private GameObject player;
    private int enteredFrame = -1;
    private GUIStyle helpStyle;

    public MachineBase Current { get { return current; } }
    public bool IsSeated { get { return current != null; } }

    private void Awake()
    {
        PhysicsLayers.ApplyCollisionMatrix();
        if (machines != null)
        {
            for (int i = 0; i < machines.Length; i++)
            {
                if (machines[i] != null) machines[i].isControlled = false;
            }
        }
        if (machineCamera != null) machineCamera.gameObject.SetActive(false);
    }

    // Игрок садится в машину. playerObject — корень игрока (на время езды выключается).
    public bool Enter(MachineBase machine, GameObject playerObject)
    {
        if (machine == null || current != null) return false;

        current = machine;
        player = playerObject;
        enteredFrame = Time.frameCount;   // то же нажатие E не должно сразу высадить игрока
        machine.isControlled = true;

        if (player != null) player.SetActive(false);
        if (machineCamera != null)
        {
            machineCamera.gameObject.SetActive(true);
            Transform target = machine.cameraTarget != null ? machine.cameraTarget : machine.transform;
            machineCamera.SnapTo(target, machine.transform.eulerAngles.y);
        }
        return true;
    }

    public void Exit()
    {
        if (current == null) return;
        MachineBase machine = current;
        machine.isControlled = false;
        current = null;
        MachineBase.ClearSimulatedKeys();

        if (machineCamera != null) machineCamera.gameObject.SetActive(false);
        if (player != null)
        {
            Vector3 position = FindExitPosition(machine);
            Vector3 look = machine.transform.position - position;
            look.y = 0f;
            Quaternion rotation = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;

            player.SetActive(true);
            FirstPersonController fps = player.GetComponent<FirstPersonController>();
            if (fps != null) fps.Teleport(position, rotation);
            else player.transform.SetPositionAndRotation(position, rotation);
        }
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        if (current == null) return;

        if (Time.frameCount != enteredFrame && Input.GetKeyDown(exitKey))
        {
            Exit();
            return;
        }

        // Игрок выключен, поэтому курсором управляем здесь (как в FirstPersonController).
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // Точка выхода: exitPoint машины, если там свободно, иначе — по кругу вокруг машины.
    private Vector3 FindExitPosition(MachineBase machine)
    {
        Vector3 center = machine.transform.position;
        Vector3 preferred = machine.exitPoint != null ? machine.exitPoint.position : center + machine.transform.right * -3f;
        Vector3 offset = preferred - center;
        offset.y = 0f;
        float radius = Mathf.Max(2f, offset.magnitude);
        float baseAngle = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;

        for (int step = 0; step < 16; step++)
        {
            // 0, +45, −45, +90, … — сначала ближайшие к предпочтительной стороне.
            float delta = ((step + 1) / 2) * 45f * (step % 2 == 0 ? 1f : -1f);
            float extra = step >= 8 ? 1.5f : 0f;
            float angle = (baseAngle + delta) * Mathf.Deg2Rad;
            Vector3 candidate = center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (radius + extra);
            candidate.y = GroundY(candidate) + 0.05f;
            Vector3 bottom = candidate + Vector3.up * (exitCheckRadius + 0.05f);
            Vector3 top = candidate + Vector3.up * 1.6f;
            if (!Physics.CheckCapsule(bottom, top, exitCheckRadius, ~0, QueryTriggerInteraction.Ignore)) return candidate;
        }
        preferred.y = GroundY(preferred) + 0.05f;
        return preferred;
    }

    private static float GroundY(Vector3 point)
    {
        RaycastHit hit;
        if (Physics.Raycast(point + Vector3.up * 4f, Vector3.down, out hit, 12f, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point.y;
        }
        return point.y;
    }

    private void OnGUI()
    {
        if (current == null) return;
        if (helpStyle == null)
        {
            helpStyle = new GUIStyle(GUI.skin.label);
            helpStyle.fontSize = 13;
            helpStyle.wordWrap = true;
        }

        string status = "";
        if (!string.IsNullOrEmpty(current.ToolLabel))
        {
            status += current.ToolLabel + ": " + current.ToolValue.ToString("0.0") + "\n";
        }
        status += "груз: " + current.LoadCount;
        string extra = current.StatusText;
        if (!string.IsNullOrEmpty(extra)) status += "\n" + extra;

        string text = current.ControlsHelp + "\n" +
                      "Мышь — обзор (ПКМ, если курсор свободен), колесо — приблизить\n" +
                      exitKey + " — выйти из машины\n\n" + status;
        GUIContent content = new GUIContent(text);
        float width = 320f;
        float height = helpStyle.CalcHeight(content, width - 16f) + 34f;
        GUI.Box(new Rect(8f, 8f, width, height), current.displayName);
        GUI.Label(new Rect(16f, 32f, width - 16f, height - 28f), content, helpStyle);
    }
}
