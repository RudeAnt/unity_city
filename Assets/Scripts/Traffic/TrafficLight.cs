using UnityEngine;

// ПЗ 6–7: один светофорный столб. Хранит текущий сигнал и зажигает нужную лампу
// (подмена материала лампы на светящийся). Сигнал ему задаёт TrafficLightController.
public class TrafficLight : MonoBehaviour
{
    public Renderer redLamp;
    public Renderer yellowLamp;
    public Renderer greenLamp;

    public Material redOn;
    public Material yellowOn;
    public Material greenOn;
    public Material lampOff;

    // На жёлтый машина проезжает, если до стоп-линии осталось меньше этого расстояния.
    public float yellowCommitDistance = 6f;

    private TrafficLightState state = TrafficLightState.Red;

    public TrafficLightState State { get { return state; } }

    private void Awake()
    {
        ApplyLamps();
    }

    public void SetState(TrafficLightState newState)
    {
        state = newState;
        ApplyLamps();
    }

    // Должна ли машина остановиться, если до стоп-линии distance метров.
    public bool MustStop(float distance)
    {
        if (state == TrafficLightState.Green) return false;
        if (state == TrafficLightState.Yellow) return distance > yellowCommitDistance;
        return true;
    }

    private void ApplyLamps()
    {
        SetLamp(redLamp, state == TrafficLightState.Red ? redOn : lampOff);
        SetLamp(yellowLamp, state == TrafficLightState.Yellow ? yellowOn : lampOff);
        SetLamp(greenLamp, state == TrafficLightState.Green ? greenOn : lampOff);
    }

    private static void SetLamp(Renderer lamp, Material material)
    {
        if (lamp != null && material != null) lamp.sharedMaterial = material;
    }
}
