using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// EditMode-тесты структуры проекта (ПЗ 12–16, перенос стройплощадки в город):
// в Build Settings три сцены, сцен 04/05 больше нет, в 02_City есть площадка с техникой и телеметрией.
public class ProjectStructureTests
{
    private const string CityScene = "Assets/Scenes/02_City.unity";

    [Test]
    public void BuildSettingsContainOnlyThreeScenes()
    {
        string[] expected =
        {
            "Assets/Scenes/01_Basics.unity",
            "Assets/Scenes/02_City.unity",
            "Assets/Scenes/03_Room.unity"
        };
        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
        Assert.AreEqual(expected.Length, scenes.Length, "Число сцен в Build Settings");
        for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], scenes[i].path);
        CollectionAssert.AreEqual(new[] { "01_Basics", "02_City", "03_Room" }, GameManager.SceneNames);
    }

    [Test]
    public void OldConstructionAndTwinScenesRemoved()
    {
        Assert.IsFalse(File.Exists("Assets/Scenes/04_Construction.unity"));
        Assert.IsFalse(File.Exists("Assets/Scenes/05_DigitalTwin.unity"));
    }

    [Test]
    public void CitySceneContainsConstructionSite()
    {
        EditorSceneManager.OpenScene(CityScene, OpenSceneMode.Single);

        ConstructionManager manager = Object.FindObjectOfType<ConstructionManager>(true);
        Assert.IsNotNull(manager, "В 02_City нет ConstructionManager");
        Assert.AreEqual(4, manager.machines.Length);
        foreach (MachineBase machine in manager.machines)
        {
            Assert.IsNotNull(machine);
            MachineSeat seat = machine.GetComponent<MachineSeat>();
            Assert.IsNotNull(seat, machine.name + " без MachineSeat");
            Assert.AreSame(manager, seat.manager);
            Assert.IsNotNull(machine.exitPoint, machine.name + " без точки выхода");
            Assert.IsFalse(machine.isControlled);
        }
        Assert.IsNotNull(manager.machineCamera);
        Assert.IsFalse(manager.machineCamera.gameObject.activeSelf, "Камера техники должна быть выключена до посадки");

        CloudClient client = Object.FindObjectOfType<CloudClient>(true);
        Assert.IsNotNull(client, "Телеметрия должна отправляться из 02_City");
        Assert.IsNotNull(client.collector);
        Assert.IsNotNull(client.collector.siteOrigin);

        Assert.IsNotNull(Object.FindObjectOfType<FirstPersonController>(true), "В городе должен быть игрок");
    }
}
