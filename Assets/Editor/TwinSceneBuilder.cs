using UnityEngine;
using UnityEngine.SceneManagement;
using static BuildKit;

// Editor-инструмент, ПЗ 13–16: собирает сцену 05_DigitalTwin — упрощённую копию стройплощадки.
// Машин в сцене нет: их создаёт TwinReceiver по данным, полученным из облака.
public static class TwinSceneBuilder
{
    public const string SceneName = "05_DigitalTwin";

    public static void Build()
    {
        Scene scene = NewScene();
        OutdoorLighting();
        RenderSettings.fog = false;
        Sun(new Vector3(55f, 30f, 0f), 1f, Color.white);

        GameObject site = new GameObject("TwinSite");
        Transform t = site.transform;
        Material ground = Mat("TwinGround", C(40, 55, 75));
        Material grid = Glow("TwinGrid", C(70, 130, 190), new Color(0.15f, 0.4f, 0.7f));
        Material border = Glow("TwinBorder", C(240, 190, 60), new Color(0.8f, 0.6f, 0.1f));

        Box("Ground", t, new Vector3(0f, -0.5f, 0f), new Vector3(120f, 1f, 120f), ground);

        // Координатная сетка с шагом 10 м и контур площадки (как забор в 04_Construction).
        for (int i = -5; i <= 5; i++)
        {
            Box("GridX", t, new Vector3(i * 10f, 0.01f, 0f), new Vector3(0.08f, 0.02f, 100f), grid, false);
            Box("GridZ", t, new Vector3(0f, 0.01f, i * 10f), new Vector3(100f, 0.02f, 0.08f), grid, false);
        }
        Box("Border_N", t, new Vector3(0f, 0.1f, 48f), new Vector3(96f, 0.2f, 0.3f), border, false);
        Box("Border_S", t, new Vector3(0f, 0.1f, -48f), new Vector3(96f, 0.2f, 0.3f), border, false);
        Box("Border_E", t, new Vector3(48f, 0.1f, 0f), new Vector3(0.3f, 0.2f, 96f), border, false);
        Box("Border_W", t, new Vector3(-48f, 0.1f, 0f), new Vector3(0.3f, 0.2f, 96f), border, false);
        MakeStatic(site);

        Camera camera = MakeCamera("Main Camera", new Vector3(0f, 55f, -48f), new Vector3(52f, 0f, 0f), true);

        GameObject receiverObject = new GameObject("TwinReceiver");
        TwinReceiver receiver = receiverObject.AddComponent<TwinReceiver>();
        receiver.labelCamera = camera;

        Hint("ПЗ 13–16: цифровой двойник",
            "Сцена получает состояние техники из облака и повторяет его.\n" +
            "1. Запустите сервер: папка cloud → node server.js\n" +
            "2. В одном экземпляре Unity играйте в 04_Construction (F4)\n" +
            "3. Двойник смотрите здесь (F5) или в браузере: http://localhost:3000\n" +
            "Адрес сервера — поле Server Url у объектов Cloud и TwinReceiver");

        SaveScene(scene, SceneName);
    }
}
