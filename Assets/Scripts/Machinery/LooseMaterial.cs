using UnityEngine;

// ПЗ 12–16: компонент-метка сыпучего груза (гранула песка, камень, кирпич).
// По ней ковш и кузов отличают груз от всего остального — без тегов.
[RequireComponent(typeof(Rigidbody))]
public class LooseMaterial : MonoBehaviour
{
    public string materialName = "песок";
}
