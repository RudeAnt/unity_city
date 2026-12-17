using System.Collections.Generic;
using UnityEngine;

// Общий предок всей строительной техники. Хранит название, точку камеры, точку выхода игрока
// и читает клавиши (только пока в машине сидит игрок). SetSimulatedKey нужен автотестам.
public abstract class ConstructionVehicle : MonoBehaviour
{
    [Header("Общее")]
    public string vehicleTitle = "Машина";
    public Transform cameraFocus;      // точка, вокруг которой вращается камера
    public Transform exitMarker;       // куда встаёт игрок, выйдя из машины
    public bool isDriverInside;

    private static readonly HashSet<KeyCode> simulated = new HashSet<KeyCode>();

    public static void SetSimulatedKey(KeyCode key, bool held)
    {
        if (held) simulated.Add(key); else simulated.Remove(key);
    }

    public static void ClearSimulatedKeys() { simulated.Clear(); }

    public abstract string ControlsSummary { get; }
    public virtual string StatusLine { get { return ""; } }

    protected bool IsKeyHeld(KeyCode key)
    {
        return isDriverInside && (Input.GetKey(key) || simulated.Contains(key));
    }

    // Ось из двух клавиш: +1, −1 или 0.
    protected float ReadAxis(KeyCode positive, KeyCode negative)
    {
        float v = 0f;
        if (IsKeyHeld(positive)) v += 1f;
        if (IsKeyHeld(negative)) v -= 1f;
        return v;
    }
}
