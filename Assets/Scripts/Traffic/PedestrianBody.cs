using UnityEngine;

// ПЗ 6–7: маркер тела пешехода. Отдельного слоя Pedestrian в проекте нет, поэтому капсула пешехода лежит
// на обычном слое, а при поиске соседей (Physics.OverlapSphereNonAlloc в PedestrianAI) «свои» узнаются
// по этому компоненту — он висит на том же объекте, что и коллайдер.
public class PedestrianBody : MonoBehaviour
{
    [SerializeField] private PedestrianAI owner;

    public PedestrianAI Owner { get { return owner; } }

    public void Bind(PedestrianAI ai)
    {
        owner = ai;
    }
}
