using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static BuildKit;

// Editor-инструмент: собирает и сохраняет префабы, общие для нескольких сцен (PrefabUtility.SaveAsPrefabAsset), —
// игрок, машины, пешеход (ПЗ 6–7: анимированная модель Kenney с AnimatorController Idle/Walk), гранула песка.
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
        Pedestrians = new GameObject[] { BuildPedestrian() };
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

    // ---------- Пешеход ----------

    private const string PedestrianPack = KenneyRoot + "animated-characters-3/";
    // Человеческие скины пака (cyborgFemaleA — полуробот, не берём).
    private static readonly string[] PedestrianSkins = { "criminalMaleA", "skaterFemaleA", "skaterMaleA" };
    private const float PedestrianHeight = 1.75f;       // рост без разброса, м
    private const float WalkThreshold = 0.1f;           // Speed выше — Walk, ниже — Idle, м/с

    // Пешеход: модель Kenney characterMedium (Generic-риг), Animator на её узле Root — клипы idle/run записаны
    // относительно этого узла. Масштаб — по высоте кости Head_end, ноги в позе Idle стоят на y = 0,
    // модель смотрит в +Z (вперёд по пути). Walk — клип run с замедленным проигрыванием (шага в паке нет).
    private static GameObject BuildPedestrian()
    {
        AnimationClip idle = LoopClip("Animations/idle.fbx", "Root|Idle");
        AnimationClip run = LoopClip("Animations/run.fbx", "Root|Run");
        AnimationClip jump = AssetDatabase.LoadAllAssetsAtPath(PedestrianPack + "Animations/jump.fbx")
            .OfType<AnimationClip>().FirstOrDefault(c => c.name == "Root|Jump");   // без зацикливания
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(PedestrianPack + "Model/characterMedium.fbx");
        if (asset == null || idle == null || run == null)
        {
            Debug.LogError("PrefabFactory: нет модели или клипов " + PedestrianPack);
            return null;
        }

        GameObject root = new GameObject("Pedestrian");
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "Model";
        Transform rig = model.transform.Find("Root");
        SkinnedMeshRenderer skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
        skin.transform.SetParent(rig, true);   // рендерер внутри Animator — отсечение анимации вне камеры

        // Замеры в единицах модели (масштаб 1): рост по Head_end в позе Idle, скорость шага клипа run.
        idle.SampleAnimation(rig.gameObject, 0f);
        float modelHeight = FindDeep(rig, "Head_end").position.y - model.transform.position.y;
        float scale = PedestrianHeight / modelHeight;
        float stride = StrideSpeed(run, rig) * scale;
        idle.SampleAnimation(rig.gameObject, 0f);
        model.transform.localScale = Vector3.one * scale;
        Debug.Log("PrefabFactory: пешеход — высота модели " + modelHeight.ToString("F2") + ", масштаб " + scale.ToString("F3")
            + ", скорость шага клипа run " + stride.ToString("F2") + " м/с");

        Material[] skins = new Material[PedestrianSkins.Length];
        for (int i = 0; i < skins.Length; i++)
        {
            skins[i] = Mat("Pedestrian_" + PedestrianSkins[i], Color.white);
            skins[i].mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(PedestrianPack + "Skins/" + PedestrianSkins[i] + ".png");
        }
        skin.sharedMaterial = skins[0];

        Animator animator = rig.gameObject.AddComponent<Animator>();
        animator.runtimeAnimatorController = PedestrianController(idle, run, jump);
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0f, PedestrianHeight * 0.5f, 0f);
        collider.height = PedestrianHeight;
        collider.radius = 0.25f;
        KinematicBody(root);

        PedestrianAI walker = root.AddComponent<PedestrianAI>();
        walker.Configure(animator, skin, skins, stride);
        walker.ConfigureJump(jump != null, jump != null ? jump.length : 1f);
        root.AddComponent<TrafficObstacle>();
        return SavePrefab(root, "Pedestrian");
    }

    // Клип из FBX пака с включённым зацикливанием (настройка импорта меняется один раз).
    private static AnimationClip LoopClip(string relPath, string clipName)
    {
        string path = PedestrianPack + relPath;
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return null;
        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        bool changed = false;
        if (clips.Length == 0) { clips = importer.defaultClipAnimations; changed = true; }
        foreach (ModelImporterClipAnimation clip in clips)
        {
            if (clip.name == clipName && !clip.loopTime) { clip.loopTime = true; changed = true; }
        }
        if (changed)
        {
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
    }

    // Скорость, с которой опорная стопа уходит назад в клипе бега (= скорость тела без скольжения), ед./с.
    private static float StrideSpeed(AnimationClip clip, Transform rig)
    {
        Transform foot = FindDeep(rig, "LeftFoot");
        const int samples = 64;
        float[] y = new float[samples + 1], z = new float[samples + 1];
        for (int i = 0; i <= samples; i++)
        {
            clip.SampleAnimation(rig.gameObject, clip.length * i / samples);
            y[i] = foot.position.y;
            z[i] = foot.position.z;
        }
        float ground = y.Min() + 0.08f, sum = 0f, dt = clip.length / samples;
        int count = 0;
        for (int i = 0; i < samples; i++)
        {
            if (y[i] > ground || y[i + 1] > ground) continue;
            sum += (z[i] - z[i + 1]) / dt;
            count++;
        }
        return count > 0 ? sum / count : 3.8f;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        return parent.GetComponentsInChildren<Transform>().First(t => t.name == name);
    }

    // AnimatorController: Idle ⇄ Walk по порогу Speed; скорость Walk — параметр WalkRate (задаёт PedestrianAI).
    // Jump (если клип есть) — из любого состояния по триггеру Jump, скорость — JumpRate, по окончании — Idle.
    // Ассет переиспользуется, чтобы GUID в префабе не менялся от сборки к сборке.
    private static AnimatorController PedestrianController(AnimationClip idle, AnimationClip walk, AnimationClip jump)
    {
        string path = PrefabsFolder + "/Pedestrian.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        foreach (AnimatorControllerParameter parameter in controller.parameters) controller.RemoveParameter(parameter);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states) machine.RemoveState(child.state);

        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("WalkRate", AnimatorControllerParameterType.Float);
        AnimatorState idleState = machine.AddState("Idle");
        idleState.motion = idle;
        AnimatorState walkState = machine.AddState("Walk");
        walkState.motion = walk;
        walkState.speedParameter = "WalkRate";
        walkState.speedParameterActive = true;
        machine.defaultState = idleState;

        AnimatorStateTransition toWalk = idleState.AddTransition(walkState);
        toWalk.hasExitTime = false;
        toWalk.duration = 0.15f;
        toWalk.AddCondition(AnimatorConditionMode.Greater, WalkThreshold, "Speed");
        AnimatorStateTransition toIdle = walkState.AddTransition(idleState);
        toIdle.hasExitTime = false;
        toIdle.duration = 0.2f;
        toIdle.AddCondition(AnimatorConditionMode.Less, WalkThreshold, "Speed");

        foreach (AnimatorStateTransition old in machine.anyStateTransitions) machine.RemoveAnyStateTransition(old);
        if (jump != null)
        {
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("JumpRate", AnimatorControllerParameterType.Float);
            AnimatorState jumpState = machine.AddState("Jump");
            jumpState.motion = jump;
            jumpState.speedParameter = "JumpRate";
            jumpState.speedParameterActive = true;
            AnimatorStateTransition toJump = machine.AddAnyStateTransition(jumpState);
            toJump.hasExitTime = false;
            toJump.duration = 0.05f;
            toJump.canTransitionToSelf = false;
            toJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            AnimatorStateTransition land = jumpState.AddTransition(idleState);
            land.hasExitTime = true;
            land.exitTime = 0.95f;
            land.duration = 0.1f;
        }
        EditorUtility.SetDirty(controller);
        return controller;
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
