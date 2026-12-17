using UnityEngine;

// Метка сыпучего груза: песчинка, камень или кирпич. Ковш и кузов захватывают только такие тела.
[RequireComponent(typeof(Rigidbody))]
public class LooseCargoItem : MonoBehaviour
{
    public string itemLabel = "груз";
}
