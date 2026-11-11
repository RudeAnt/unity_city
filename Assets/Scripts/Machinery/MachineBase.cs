using UnityEngine;

// ПЗ 12–16: общий предок всей строительной техники.
// Знает, управляет ли ею сейчас игрок (isControlled), и отдаёт данные для подсказок и телеметрии.
public abstract class MachineBase : MonoBehaviour
{
    [Header("Общее")]
    public string machineId = "machine";
    public string displayName = "Машина";
    public Transform cameraTarget;
    public bool isControlled = false;

    // Тип техники для телеметрии: bulldozer / excavator / crane / truck.
    public abstract string MachineType { get; }

    // Текст подсказки по клавишам этой машины.
    public abstract string ControlsHelp { get; }

    // Главный параметр рабочего органа (угол стрелы, высота отвала и т. п.) и его подпись.
    public virtual float ToolValue { get { return 0f; } }
    public virtual string ToolLabel { get { return ""; } }

    // Сколько единиц груза сейчас несёт машина.
    public virtual int LoadCount { get { return 0; } }

    // Ось из двух клавиш: +1, -1 или 0. Если машиной не управляют — всегда 0.
    protected float KeyAxis(KeyCode positive, KeyCode negative)
    {
        if (!isControlled) return 0f;
        float value = 0f;
        if (Input.GetKey(positive)) value += 1f;
        if (Input.GetKey(negative)) value -= 1f;
        return value;
    }
}
