using UnityEngine;
using static BuildKit;

// Editor-инструмент: собирает из примитивов и сохраняет префабы, общие для нескольких сцен, —
// игрок, машины, пешеходы, гранула песка (PrefabUtility.SaveAsPrefabAsset).
public static class PrefabFactory
{
    public static GameObject Player;
    public static GameObject[] Cars;
    public static GameObject[] Pedestrians;
    public static GameObject Granule;

    public static void BuildAll()
    {
        NewScene(); // временная пустая сцена, чтобы заготовки не попали в открытую сцену пользователя
        Player = BuildPlayer();
        Cars = new GameObject[]
        {
            BuildCar("Car_Red", C(200, 50, 45), "sedan"),
            BuildCar("Car_Blue", C(45, 95, 190), "suv"),
            BuildCar("Car_White", C(225, 225, 220), "hatchback-sports"),
            BuildCar("Car_Yellow", C(235, 190, 40), "taxi")
        };
        Pedestrians = new GameObject[]
        {
            BuildPedestrian("Pedestrian_A", C(60, 110, 170), C(235, 200, 170)),
            BuildPedestrian("Pedestrian_B", C(170, 70, 80), C(200, 160, 130))
        };
        Granule = BuildGranule();
    }

    // Игрок: CharacterController + камера + системы взаимодействия и переноса предметов.
    private static GameObject BuildPlayer()
    {
        GameObject root = new GameObject("Player");
        CharacterController controller = root.AddComponent<CharacterController>();
        controller.height = 1.8f;
        controller.radius = 0.35f;
        controller.center = new Vector3(0f, 0.9f, 0f);
        controller.stepOffset = 0.35f;
        controller.slopeLimit = 45f;

        GameObject pivot = Empty("CameraPivot", root.transform, new Vector3(0f, 1.62f, 0f));
        pivot.tag = "MainCamera";
        Camera camera = pivot.AddComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 600f;
        camera.fieldOfView = 70f;
        pivot.AddComponent<AudioListener>();

        GameObject hold = Empty("HoldPoint", pivot.transform, new Vector3(0f, -0.15f, 1.3f));

        FirstPersonController player = root.AddComponent<FirstPersonController>();
        player.cameraPivot = pivot.transform;

        PickUpCarry carry = root.AddComponent<PickUpCarry>();
        carry.holdPoint = hold.transform;
        carry.playerController = controller;

        PlayerInteractor interactor = root.AddComponent<PlayerInteractor>();
        interactor.playerCamera = camera;
        interactor.carry = carry;

        root.AddComponent<TrafficObstacle>(); // машины тормозят перед игроком

        return SavePrefab(root, "Player");
    }

    // Машина: кузов, кабина, колёса, фары. Один BoxCollider на корне + кинематический Rigidbody.
    private static GameObject BuildCar(string name, Color bodyColor, string modelName)
    {
        Material paint = Mat(name + "_Paint", bodyColor);
        Material glass = Mat("CarGlass", C(40, 50, 60));
        Material tire = Mat("Tire", C(25, 25, 25));
        Material headlight = Glow("Headlight", C(255, 250, 220), new Color(1f, 0.95f, 0.8f));
        Material taillight = Glow("Taillight", C(200, 20, 20), new Color(0.8f, 0.05f, 0.05f));

        GameObject root = new GameObject(name);
        Transform t = root.transform;

        string path = "kenney_car-kit/Models/FBX format/" + modelName + ".fbx";
        Vector3 size = ModelSize(path);
        GameObject model = null;
        if (size.z > 0.01f)
        {
            Bounds mb;
            model = Model(path, "Model", t, Vector3.zero, 4.2f / Mathf.Max(size.z, size.x), out mb); // длина ≈ 4.2 м
        }
        if (model == null)
        {
            Box("Body", t, new Vector3(0f, 0.6f, 0f), new Vector3(1.8f, 0.6f, 4.2f), paint, false);
            Box("Cabin", t, new Vector3(0f, 1.15f, -0.2f), new Vector3(1.6f, 0.55f, 2.2f), glass, false);
            Box("HeadlightL", t, new Vector3(-0.6f, 0.65f, 2.11f), new Vector3(0.35f, 0.18f, 0.05f), headlight, false);
            Box("HeadlightR", t, new Vector3(0.6f, 0.65f, 2.11f), new Vector3(0.35f, 0.18f, 0.05f), headlight, false);
            Box("TaillightL", t, new Vector3(-0.6f, 0.65f, -2.11f), new Vector3(0.35f, 0.15f, 0.05f), taillight, false);
            Box("TaillightR", t, new Vector3(0.6f, 0.65f, -2.11f), new Vector3(0.35f, 0.15f, 0.05f), taillight, false);

            float[] wheelX = { -0.9f, 0.9f };
            float[] wheelZ = { 1.35f, -1.35f };
            for (int ix = 0; ix < 2; ix++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    GameObject wheel = Cyl("Wheel", t, new Vector3(wheelX[ix], 0.35f, wheelZ[iz]), 0.7f, 0.22f, tire, ColNone);
                    wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }

        }

        BoxCollider collider = root.AddComponent<BoxCollider>();
        collider.center = new Vector3(0f, 0.8f, 0f);
        collider.size = new Vector3(1.8f, 1.3f, 4.2f);
        KinematicBody(root);

        root.AddComponent<CarAI>();
        root.AddComponent<TrafficObstacle>();
        return SavePrefab(root, name);
    }

    // Пешеход: капсула-тело и голова; покачивается дочерний объект Body.
    private static GameObject BuildPedestrian(string name, Color clothes, Color skin)
    {
        Material clothesMaterial = Mat(name + "_Clothes", clothes);
        Material skinMaterial = Mat(name + "_Skin", skin);

        GameObject root = new GameObject(name);
        GameObject body = Empty("Body", root.transform, Vector3.zero);
        Cap("Torso", body.transform, new Vector3(0f, 0.8f, 0f), 0.5f, 1.6f, clothesMaterial, false);
        Sph("Head", body.transform, new Vector3(0f, 1.72f, 0f), 0.3f, skinMaterial, false);

        CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0f, 0.9f, 0f);
        collider.height = 1.8f;
        collider.radius = 0.3f;
        KinematicBody(root);

        PedestrianAI walker = root.AddComponent<PedestrianAI>();
        walker.body = body.transform;
        root.AddComponent<TrafficObstacle>();
        return SavePrefab(root, name);
    }

    // Гранула песка: маленькая сфера с дешёвыми настройками физики.
    private static GameObject BuildGranule()
    {
        Material sand = Mat("Sand", C(214, 184, 120));
        PhysicMaterial sandPhysics = PhysMat("SandPhysics", 0.85f, 0f);

        GameObject go = Sph("Granule", null, Vector3.zero, 0.28f, sand);
        go.GetComponent<SphereCollider>().sharedMaterial = sandPhysics;
        NoShadows(go);

        Rigidbody body = Body(go, 0.5f, 0.2f, 3f);
        body.sleepThreshold = 0.03f;                               // быстрее «засыпает»
        body.solverIterations = 4;                                 // меньше итераций решателя
        body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        body.interpolation = RigidbodyInterpolation.None;

        go.AddComponent<LooseMaterial>().materialName = "песок";
        SetLayer(go, PhysicsLayers.Granule);
        return SavePrefab(go, "Granule");
    }
}
