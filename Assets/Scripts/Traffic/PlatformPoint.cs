using UnityEngine;

// ПЗ 6–7, задание 2: маркер точки интереса на платформе (киоск, табло, скамья, очередь у двери).
// Слоты — места, где встают люди: позиция и направление взгляда (forward). Кто где стоит, решает StationPassengers.
public class PlatformPoint : MonoBehaviour
{
    [SerializeField] private PlatformPointType type;
    [SerializeField] private Transform[] slots;

    public PlatformPointType Type { get { return type; } }
    public Transform[] Slots { get { return slots; } }

    // Вызывается сборщиками сцены (RailwayBuilder, TrainBuilder).
    public void Configure(PlatformPointType newType, Transform[] newSlots)
    {
        type = newType;
        slots = newSlots;
    }
}
