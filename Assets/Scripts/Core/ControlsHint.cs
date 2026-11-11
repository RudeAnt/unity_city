using UnityEngine;

// Общая система: окно с подсказками управления (OnGUI). Клавиша Tab скрывает/показывает.
public class ControlsHint : MonoBehaviour
{
    public string title = "Управление";
    [TextArea(4, 20)]
    public string text = "";
    public KeyCode toggleKey = KeyCode.Tab;
    public bool visible = true;
    public float width = 360f;

    private GUIStyle textStyle;

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey)) visible = !visible;
    }

    private void OnGUI()
    {
        if (!visible)
        {
            GUI.Box(new Rect(8f, Screen.height - 32f, 150f, 24f), "Tab — подсказки");
            return;
        }
        if (textStyle == null)
        {
            textStyle = new GUIStyle(GUI.skin.label);
            textStyle.wordWrap = true;
            textStyle.fontSize = 13;
        }
        GUIContent content = new GUIContent(text);
        float height = textStyle.CalcHeight(content, width - 16f) + 34f;
        Rect area = new Rect(8f, Screen.height - height - 8f, width, height);
        GUI.Box(area, title + "  (Tab — скрыть)");
        GUI.Label(new Rect(area.x + 8f, area.y + 24f, width - 16f, height - 28f), content, textStyle);
    }
}
