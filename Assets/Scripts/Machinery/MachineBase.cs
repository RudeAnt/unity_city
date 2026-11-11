using System.Collections.Generic;
using UnityEngine;

// ПЗ 12–16: общий предок всей строительной техники.
// Знает, управляет ли ею сейчас игрок (isControlled), и отдаёт данные для подсказок и телеметрии.
// Клавиши читаются через KeyAxis/KeyHeld: кроме клавиатуры, учитываются «нажатия» из тестов (SimulateKey).
public abstract class MachineBase : MonoBehaviour
{
    [Header("Общее")]
    public string machineId = "machine";
    public string displayName = "Машина";
    public Transform cameraTarget;
    public Transform exitPoint;            // куда встаёт игрок, выйдя из машины
    public bool isControlled = false;

    // Клавиши, «зажатые» программно (PlayMode-тесты не могут нажимать настоящие клавиши).
    private static readonly HashSet<KeyCode> simulatedKeys = new HashSet<KeyCode>();

    public static void SimulateKey(KeyCode key, bool held)
    {
        if (held) simulatedKeys.Add(key);
        else simulatedKeys.Remove(key);
    }

    public static void ClearSimulatedKeys()
    {
        simulatedKeys.Clear();
    }

    // Тип техники для телеметрии: bulldozer / excavator / crane / truck.
    public abstract string MachineType { get; }

    // Текст подсказки по клавишам этой машины.
    public abstract string ControlsHelp { get; }

    // Главный параметр рабочего органа (угол стрелы, высота отвала и т. п.) и его подпись.
    public virtual float ToolValue { get { return 0f; } }
    public virtual string ToolLabel { get { return ""; } }

    // Сколько единиц груза сейчас несёт машина.
    public virtual int LoadCount { get { return 0; } }

    // Дополнительные строки состояния для экрана (грунт в ковше, режим копания…).
    public virtual string StatusText { get { return ""; } }

    // Зажата ли клавиша (только если машиной управляют).
    protected bool KeyHeld(KeyCode key)
    {
        if (!isControlled) return false;
        return Input.GetKey(key) || simulatedKeys.Contains(key);
    }

    // Ось из двух клавиш: +1, -1 или 0. Если машиной не управляют — всегда 0.
    protected float KeyAxis(KeyCode positive, KeyCode negative)
    {
        if (!isControlled) return 0f;
        float value = 0f;
        if (KeyHeld(positive)) value += 1f;
        if (KeyHeld(negative)) value -= 1f;
        return value;
    }
}
