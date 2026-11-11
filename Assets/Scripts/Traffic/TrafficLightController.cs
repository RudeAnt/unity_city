using System.Collections;
using UnityEngine;

// ПЗ 6–7: управляет светофорами одного перекрёстка. Две группы (А — север/юг, Б — запад/восток)
// по очереди получают зелёный; между ними жёлтый и короткая фаза «всем красный».
public class TrafficLightController : MonoBehaviour
{
    public TrafficLight[] groupA;
    public TrafficLight[] groupB;

    public float greenTime = 9f;
    public float yellowTime = 2.5f;
    public float allRedTime = 1.5f;
    public float startDelay = 0f;
    public bool startWithGroupA = true;

    private IEnumerator Start()
    {
        SetGroup(groupA, TrafficLightState.Red);
        SetGroup(groupB, TrafficLightState.Red);
        if (startDelay > 0f) yield return new WaitForSeconds(startDelay);

        bool groupATurn = startWithGroupA;
        while (true)
        {
            TrafficLight[] active = groupATurn ? groupA : groupB;

            SetGroup(active, TrafficLightState.Green);
            yield return new WaitForSeconds(greenTime);

            SetGroup(active, TrafficLightState.Yellow);
            yield return new WaitForSeconds(yellowTime);

            SetGroup(active, TrafficLightState.Red);
            yield return new WaitForSeconds(allRedTime);

            groupATurn = !groupATurn;
        }
    }

    private static void SetGroup(TrafficLight[] group, TrafficLightState state)
    {
        if (group == null) return;
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] != null) group[i].SetState(state);
        }
    }
}
