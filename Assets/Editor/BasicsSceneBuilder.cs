using UnityEngine;
using UnityEngine.SceneManagement;
using static BuildKit;

// Editor-инструмент, ПЗ 1–3: собирает сцену 01_Basics — площадка, куб, шар, цилиндр, капсула,
// три источника света (Directional, Point, Spot), три камеры на разных дисплеях,
// скрипты Move / Scale / Rotate (все три — на шаре).
public static class BasicsSceneBuilder
{
    public const string SceneName = "01_Basics";

    public static void Build()
    {
        Scene scene = NewScene();
        OutdoorLighting();
        RenderSettings.fog = false;

        // --- Объекты (ПЗ 2) ---
        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = "Plane";
        plane.transform.localScale = new Vector3(3f, 1f, 3f);
        plane.GetComponent<Renderer>().sharedMaterial = Mat("BasicsFloor", C(150, 155, 160));

        GameObject cube = Box("Cube", null, new Vector3(-4.5f, 0.5f, 0f), Vector3.one, Mat("BasicsCube", C(210, 80, 70)));
        GameObject sphere = Sph("Sphere", null, new Vector3(-1.5f, 0.5f, 0f), 1f, Mat("BasicsSphere", C(70, 140, 210)));
        GameObject cylinder = Cyl("Cylinder", null, new Vector3(1.5f, 1f, 0f), 1f, 2f, Mat("BasicsCylinder", C(90, 180, 100)), ColCapsule);
        GameObject capsule = Cap("Capsule", null, new Vector3(4.5f, 1f, 0f), 1f, 2f, Mat("BasicsCapsule", C(230, 190, 60)));

        // --- Скрипты (ПЗ 3) ---
        cube.AddComponent<Move>();
        cylinder.AddComponent<Scale>();
        capsule.AddComponent<Rotate>();
        // Задание 3: все три скрипта на шаре.
        sphere.AddComponent<Move>();
        sphere.AddComponent<Scale>();
        sphere.AddComponent<Rotate>();

        // --- Три типа света (ПЗ 2) ---
        Sun(new Vector3(50f, -30f, 0f), 0.9f, Color.white);
        PointLight("Point Light", null, new Vector3(-4.5f, 2.2f, -1.6f), new Color(1f, 0.45f, 0.3f), 3.5f, 8f);
        SpotLight("Spot Light", null, new Vector3(4.5f, 5f, -2.5f), new Vector3(62f, 0f, 0f),
            new Color(0.4f, 0.6f, 1f), 5f, 12f, 45f);

        // --- Три камеры на трёх дисплеях (ПЗ 2) ---
        Camera overview = MakeCamera("Camera 1 (Display 1)", new Vector3(0f, 6f, -12f), new Vector3(24f, 0f, 0f), true);
        overview.targetDisplay = 0;
        overview.gameObject.AddComponent<MultiDisplaySetup>();

        Camera pointView = MakeCamera("Camera 2 (Display 2)", new Vector3(-8f, 3f, -5f), Vector3.zero, false);
        pointView.transform.LookAt(new Vector3(-4.5f, 0.5f, 0f));
        pointView.targetDisplay = 1;

        Camera spotView = MakeCamera("Camera 3 (Display 3)", new Vector3(8.5f, 3.5f, -5f), Vector3.zero, false);
        spotView.transform.LookAt(new Vector3(4.5f, 1f, 0f));
        spotView.targetDisplay = 2;

        Hint("ПЗ 1–3: основы",
            "Стрелки / WASD — двигать куб и шар\n" +
            "Q / E — вниз / вверх\n" +
            "U/J, I/K, O/L — масштаб по осям X, Y, Z (цилиндр и шар)\n" +
            "X, Y, Z — вращение вокруг осей (капсула и шар), с Shift — обратно\n" +
            "Камеры: окно Game → список Display 1 / 2 / 3");

        SaveScene(scene, SceneName);
    }
}
