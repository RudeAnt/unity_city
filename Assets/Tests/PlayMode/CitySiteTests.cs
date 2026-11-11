using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// PlayMode-тесты стройплощадки в городе (ПЗ 12–16): игрок садится в технику по E (MachineSeat),
// управляет ею (клавиши имитируются через MachineBase.SimulateKey) и выходит обратно.
public class CitySiteTests
{
    [UnitySetUp]
    public IEnumerator LoadCity()
    {
        MachineBase.ClearSimulatedKeys();
        SceneManager.LoadScene("02_City");
        yield return null;
        yield return null;
    }

    [TearDown]
    public void ClearKeys()
    {
        MachineBase.ClearSimulatedKeys();
    }

    [UnityTest]
    public IEnumerator PlayerEntersDrivesAndExitsExcavator()
    {
        ConstructionManager manager = Object.FindObjectOfType<ConstructionManager>();
        FirstPersonController player = Object.FindObjectOfType<FirstPersonController>();
        ExcavatorController excavator = Object.FindObjectOfType<ExcavatorController>();
        Assert.IsNotNull(manager);
        Assert.IsNotNull(player);
        Assert.IsNotNull(excavator);

        MachineSeat seat = excavator.GetComponent<MachineSeat>();
        PlayerInteractor interactor = player.GetComponent<PlayerInteractor>();
        Assert.IsTrue(seat.CanInteract(interactor));
        StringAssert.Contains("E", seat.GetPrompt(interactor));

        seat.Interact(interactor);
        yield return null;

        Assert.IsTrue(manager.IsSeated);
        Assert.AreSame(excavator, manager.Current);
        Assert.IsTrue(excavator.isControlled);
        Assert.IsFalse(player.gameObject.activeSelf, "Игрок должен выключаться, пока сидит в машине");
        Assert.IsTrue(manager.machineCamera.gameObject.activeSelf, "Должна включиться камера техники");
        Assert.IsFalse(seat.CanInteract(interactor), "Во вторую машину сесть нельзя, пока сидим в первой");

        Vector3 start = excavator.transform.position;
        MachineBase.SimulateKey(KeyCode.W, true);
        yield return new WaitForSeconds(1.5f);
        MachineBase.SimulateKey(KeyCode.W, false);
        float moved = Vector3.Distance(start, excavator.transform.position);
        Assert.Greater(moved, 0.5f, "Экскаватор не поехал по W");

        manager.Exit();
        yield return null;

        Assert.IsFalse(manager.IsSeated);
        Assert.IsFalse(excavator.isControlled);
        Assert.IsTrue(player.gameObject.activeSelf);
        Assert.IsFalse(manager.machineCamera.gameObject.activeSelf);
        float distance = Vector3.Distance(player.transform.position, excavator.transform.position);
        Assert.Less(distance, 8f, "Игрок должен выйти рядом с машиной");
    }

    [UnityTest]
    public IEnumerator SiteMachinesStayInsideFence()
    {
        ConstructionManager manager = Object.FindObjectOfType<ConstructionManager>();
        BulldozerController bulldozer = Object.FindObjectOfType<BulldozerController>();
        FirstPersonController player = Object.FindObjectOfType<FirstPersonController>();
        manager.Enter(bulldozer, player.gameObject);

        // Едем назад (на юг) дольше, чем нужно, чтобы доехать до забора.
        MachineBase.SimulateKey(KeyCode.S, true);
        yield return new WaitForSeconds(10f);
        MachineBase.SimulateKey(KeyCode.S, false);

        Vector3 p = bulldozer.transform.position;
        Assert.LessOrEqual(Mathf.Abs(p.x - bulldozer.areaCenter.x), bulldozer.areaHalfSize.x + 0.01f);
        Assert.LessOrEqual(Mathf.Abs(p.z - bulldozer.areaCenter.y), bulldozer.areaHalfSize.y + 0.01f);
        manager.Exit();
    }
}
