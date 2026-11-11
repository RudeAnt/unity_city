using UnityEngine;

// ПЗ 8–9, 10–11: мелкий предмет, который можно взять (E), нести и бросить.
// Если предмет лежит в шкафу с закрытыми дверцами (зона CabinetZone) — взять его нельзя.
[RequireComponent(typeof(Rigidbody))]
public class Pickable : Interactable
{
    public string itemName = "предмет";

    private Rigidbody body;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    public override bool CanInteract(PlayerInteractor who)
    {
        if (who == null || who.carry == null) return false;
        if (CabinetZone.IsLocked(transform.position)) return false;
        return who.carry.CanCarry(body);
    }

    public override string GetPrompt(PlayerInteractor who)
    {
        if (CabinetZone.IsLocked(transform.position)) return "Сначала откройте дверцу шкафа";
        return "E — взять: " + itemName;
    }

    public override void Interact(PlayerInteractor who)
    {
        who.carry.PickUp(body);
    }
}
