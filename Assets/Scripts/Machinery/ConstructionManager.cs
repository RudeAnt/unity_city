using UnityEngine;

// ПЗ 12–16: диспетчер стройплощадки. Клавиши 1–4 переключают управляемую машину,
// камера переводится на неё, на экране (OnGUI) показываются подсказки по её клавишам.
// При старте включает матрицу коллизий слоёв (PhysicsLayers).
public class ConstructionManager : MonoBehaviour
{
    public MachineBase[] machines;
    public MachineCamera machineCamera;
    public int startIndex = 0;

    private int currentIndex = -1;
    private GUIStyle helpStyle;

    public MachineBase Current
    {
        get
        {
            if (machines == null || currentIndex < 0 || currentIndex >= machines.Length) return null;
            return machines[currentIndex];
        }
    }

    private void Awake()
    {
        PhysicsLayers.ApplyCollisionMatrix();
    }

    private void Start()
    {
        Select(startIndex);
    }

    private void Update()
    {
        if (machines == null) return;
        for (int i = 0; i < machines.Length && i < 9; i++)
        {
            KeyCode key = (KeyCode)((int)KeyCode.Alpha1 + i);
            if (Input.GetKeyDown(key)) Select(i);
        }
    }

    public void Select(int index)
    {
        if (machines == null || index < 0 || index >= machines.Length || machines[index] == null) return;
        currentIndex = index;
        for (int i = 0; i < machines.Length; i++)
        {
            if (machines[i] != null) machines[i].isControlled = (i == index);
        }
        if (machineCamera != null)
        {
            MachineBase machine = machines[index];
            machineCamera.target = machine.cameraTarget != null ? machine.cameraTarget : machine.transform;
        }
    }

    private void OnGUI()
    {
        if (machines == null) return;
        if (helpStyle == null)
        {
            helpStyle = new GUIStyle(GUI.skin.label);
            helpStyle.fontSize = 13;
            helpStyle.wordWrap = true;
        }

        string list = "";
        for (int i = 0; i < machines.Length; i++)
        {
            if (machines[i] == null) continue;
            string marker = i == currentIndex ? "> " : "   ";
            list += marker + (i + 1) + " — " + machines[i].displayName + "\n";
        }

        MachineBase current = Current;
        string help = current != null ? current.ControlsHelp : "";
        string status = "";
        if (current != null)
        {
            if (!string.IsNullOrEmpty(current.ToolLabel))
            {
                status += current.ToolLabel + ": " + current.ToolValue.ToString("0.0") + "\n";
            }
            status += "груз: " + current.LoadCount;
        }

        string text = list + "\n" + help + "\n\n" + status;
        GUIContent content = new GUIContent(text);
        float width = 300f;
        float height = helpStyle.CalcHeight(content, width - 16f) + 34f;
        GUI.Box(new Rect(8f, 8f, width, height), "Техника (клавиши 1–" + machines.Length + ")");
        GUI.Label(new Rect(16f, 32f, width - 16f, height - 28f), content, helpStyle);
    }
}
