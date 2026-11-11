using UnityEngine;

// ПЗ 12–16: «место водителя» у машины на стройплощадке города. Игрок наводит прицел на технику,
// видит подсказку «E — сесть» (через PlayerInteractor) и по E садится: управление передаётся
// ConstructionManager, который выключает игрока и включает камеру техники.
public class MachineSeat : Interactable
{
    public MachineBase machine;
    public ConstructionManager manager;

    private void Reset()
    {
        machine = GetComponent<MachineBase>();
    }

    public override string GetPrompt(PlayerInteractor who)
    {
        string name = machine != null ? machine.displayName : "технику";
        return "E — сесть: " + name;
    }

    public override bool CanInteract(PlayerInteractor who)
    {
        return machine != null && manager != null && !manager.IsSeated;
    }

    public override void Interact(PlayerInteractor who)
    {
        if (!CanInteract(who)) return;
        manager.Enter(machine, who != null ? who.gameObject : null);
    }
}
