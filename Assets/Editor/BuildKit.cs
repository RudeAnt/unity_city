using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Editor-инструмент (все ПЗ): набор коротких функций, из которых сборщики сцен
// складывают объекты — примитивы, материалы, свет, префабы, сохранение сцен.
public static class BuildKit
{
    public const string ScenesFolder = "Assets/Scenes";
    public const string MaterialsFolder = "Assets/Materials";
    public const string PrefabsFolder = "Assets/Prefabs";

    // Режимы коллайдера для цилиндра.
    public const int ColNone = 0;
    public const int ColCapsule = 1;
    public const int ColBox = 2;
    public const int ColConvex = 3;

    private static readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();

    // ---------- Папки и сцены ----------

    public static void EnsureFolders()
    {
        EnsureFolder(ScenesFolder);
        EnsureFolder(MaterialsFolder);
        EnsureFolder(PrefabsFolder);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        Directory.CreateDirectory(path);
        AssetDatabase.Refresh();
    }

    public static string ScenePath(string sceneName)
    {
        return ScenesFolder + "/" + sceneName + ".unity";
    }

    public static Scene NewScene()
    {
        return EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    public static void SaveScene(Scene scene, string sceneName)
    {
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene, ScenePath(sceneName));
        if (!saved) Debug.LogError("SceneBuilder: не удалось сохранить сцену " + sceneName);
    }

    // ---------- Материалы ----------

    public static Color C(int r, int g, int b)
    {
        return new Color(r / 255f, g / 255f, b / 255f, 1f);
    }

    // Обычный матовый материал на шейдере Standard. Сохраняется как ассет в Assets/Materials.
    public static Material Mat(string name, Color color)
    {
        Material material = GetOrCreateMaterial(name);
        if (material == null) return null;
        material.color = color;
        material.SetFloat("_Glossiness", 0.15f);
        material.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Светящийся материал (лампы, сигналы светофора, портал).
    public static Material Glow(string name, Color color, Color emission)
    {
        Material material = Mat(name, color);
        if (material == null) return null;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emission);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(material);
        return material;
    }

    // Полупрозрачный материал (стекло, поверхность портала).
    public static Material Glass(string name, Color color)
    {
        Material material = Mat(name, color);
        if (material == null) return null;
        material.SetFloat("_Mode", 3f);
        material.SetInt("_SrcBlend", (int)BlendMode.One);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHABLEND_ON");
        material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        material.renderQueue = 3000;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material GetOrCreateMaterial(string name)
    {
        Material cached;
        if (materialCache.TryGetValue(name, out cached) && cached != null) return cached;

        string path = MaterialsFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogError("SceneBuilder: шейдер Standard не найден. Проект должен использовать Built-in Render Pipeline.");
                return null;
            }
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        materialCache[name] = material;
        return material;
    }

    public static PhysicMaterial PhysMat(string name, float friction, float bounciness)
    {
        string path = MaterialsFolder + "/" + name + ".physicMaterial";
        PhysicMaterial material = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(path);
        if (material == null)
        {
            material = new PhysicMaterial(name);
            AssetDatabase.CreateAsset(material, path);
        }
        material.dynamicFriction = friction;
        material.staticFriction = friction;
        material.bounciness = bounciness;
        material.frictionCombine = PhysicMaterialCombine.Average;
        material.bounceCombine = PhysicMaterialCombine.Minimum;
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- Объекты ----------

    public static GameObject Empty(string name, Transform parent, Vector3 localPosition)
    {
        GameObject go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        return go;
    }

    private static GameObject Primitive(PrimitiveType type, string name, Transform parent,
        Vector3 localPosition, Vector3 scale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localScale = scale;
        if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    // Куб заданного размера. collider = false убирает BoxCollider (для декора).
    public static GameObject Box(string name, Transform parent, Vector3 localPosition, Vector3 size,
        Material material, bool collider = true)
    {
        GameObject go = Primitive(PrimitiveType.Cube, name, parent, localPosition, size, material);
        if (!collider) NoCollider(go);
        return go;
    }

    public static GameObject Sph(string name, Transform parent, Vector3 localPosition, float diameter,
        Material material, bool collider = true)
    {
        GameObject go = Primitive(PrimitiveType.Sphere, name, parent, localPosition,
            new Vector3(diameter, diameter, diameter), material);
        if (!collider) NoCollider(go);
        return go;
    }

    // Цилиндр с осью Y. Стандартный цилиндр Unity имеет высоту 2, поэтому масштаб по Y = height / 2.
    public static GameObject Cyl(string name, Transform parent, Vector3 localPosition, float diameter,
        float height, Material material, int colliderMode)
    {
        GameObject go = Primitive(PrimitiveType.Cylinder, name, parent, localPosition,
            new Vector3(diameter, height * 0.5f, diameter), material);
        if (colliderMode != ColCapsule) NoCollider(go);
        if (colliderMode == ColBox)
        {
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(1f, 2f, 1f);
        }
        else if (colliderMode == ColConvex)
        {
            // MeshCollider у динамического тела обязан быть выпуклым (convex).
            MeshCollider mesh = go.AddComponent<MeshCollider>();
            mesh.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            mesh.convex = true;
        }
        return go;
    }

    public static GameObject Cap(string name, Transform parent, Vector3 localPosition, float diameter,
        float height, Material material, bool collider = true)
    {
        GameObject go = Primitive(PrimitiveType.Capsule, name, parent, localPosition,
            new Vector3(diameter, height * 0.5f, diameter), material);
        if (!collider) NoCollider(go);
        return go;
    }

    public static void NoCollider(GameObject go)
    {
        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
    }

    public static void NoShadows(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        for (int i = 0; i < renderers.Length; i++) renderers[i].shadowCastingMode = ShadowCastingMode.Off;
    }

    public static Rigidbody Body(GameObject go, float mass, float drag, float angularDrag)
    {
        Rigidbody body = go.GetComponent<Rigidbody>();
        if (body == null) body = go.AddComponent<Rigidbody>();
        body.mass = mass;
        body.drag = drag;
        body.angularDrag = angularDrag;
        return body;
    }

    public static Rigidbody KinematicBody(GameObject go)
    {
        Rigidbody body = Body(go, 1f, 0f, 0.05f);
        body.isKinematic = true;
        body.useGravity = false;
        return body;
    }

    // Назначает слой объекту и всем потомкам. Если слоя нет — остаётся Default.
    public static void SetLayer(GameObject root, string layerName)
    {
        int layer = PhysicsLayers.Get(layerName);
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = layer;
    }

    // Помечает неподвижную геометрию как Static (статический батчинг — меньше вызовов отрисовки).
    public static void MakeStatic(GameObject root)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            GameObjectUtility.SetStaticEditorFlags(all[i].gameObject, StaticEditorFlags.BatchingStatic);
        }
    }

    // LODGroup с одним уровнем: объект перестаёт рисоваться, когда занимает на экране меньше cullHeight.
    public static void AddCullLod(GameObject root, float cullHeight)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        LODGroup group = root.AddComponent<LODGroup>();
        group.SetLODs(new LOD[] { new LOD(cullHeight, renderers) });
        group.RecalculateBounds();
    }

    // ---------- Свет и камера ----------

    public static Light Sun(Vector3 euler, float intensity, Color color)
    {
        GameObject go = new GameObject("Directional Light");
        go.transform.rotation = Quaternion.Euler(euler);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = intensity;
        light.color = color;
        light.shadows = LightShadows.Soft;
        RenderSettings.sun = light;
        return light;
    }

    public static Light PointLight(string name, Transform parent, Vector3 localPosition, Color color,
        float intensity, float range)
    {
        GameObject go = Empty(name, parent, localPosition);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel; // всегда попиксельный, даже если источников много
        return light;
    }

    public static Light SpotLight(string name, Transform parent, Vector3 localPosition, Vector3 euler,
        Color color, float intensity, float range, float angle)
    {
        GameObject go = Empty(name, parent, localPosition);
        go.transform.localRotation = Quaternion.Euler(euler);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.spotAngle = angle;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel;
        return light;
    }

    public static Camera MakeCamera(string name, Vector3 position, Vector3 euler, bool main)
    {
        GameObject go = new GameObject(name);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(euler);
        Camera camera = go.AddComponent<Camera>();
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 600f;
        if (main)
        {
            go.tag = "MainCamera";
            go.AddComponent<AudioListener>();
        }
        return camera;
    }

    // Освещение улицы: трёхцветный ambient (не требует запекания) и лёгкий туман.
    public static void OutdoorLighting()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
        RenderSettings.ambientEquatorColor = new Color(0.42f, 0.44f, 0.46f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.21f, 0.2f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.72f, 0.8f, 0.88f);
        RenderSettings.fogStartDistance = 180f;
        RenderSettings.fogEndDistance = 580f;
    }

    // Освещение помещения: ровный ambient, которым управляет выключатель.
    public static void IndoorLighting(Color ambient)
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = ambient;
        RenderSettings.fog = false;
    }

    // ---------- Префабы и подсказки ----------

    public static GameObject SavePrefab(GameObject instance, string prefabName)
    {
        string path = PrefabsFolder + "/" + prefabName + ".prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
        Object.DestroyImmediate(instance);
        if (prefab == null) Debug.LogError("SceneBuilder: не удалось сохранить префаб " + prefabName);
        return prefab;
    }

    public static GameObject Spawn(GameObject prefab, Vector3 position, float rotationY)
    {
        if (prefab == null) return null;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
        return go;
    }

    public static ControlsHint Hint(string title, string text)
    {
        GameObject go = new GameObject("ControlsHint");
        ControlsHint hint = go.AddComponent<ControlsHint>();
        hint.title = title;
        hint.text = text;
        return hint;
    }

    public static PlayerSpawnPoint SpawnPoint(string id, Vector3 position, float rotationY)
    {
        GameObject go = new GameObject("Spawn_" + id);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
        PlayerSpawnPoint point = go.AddComponent<PlayerSpawnPoint>();
        point.spawnId = id;
        return point;
    }

    // Портал: арка, светящаяся поверхность, вращающееся кольцо и триггер перехода.
    public static GameObject Portal(string name, Vector3 position, float rotationY, string targetScene,
        string targetSpawnId, Color color)
    {
        Material stone = Mat("PortalStone", C(70, 70, 85));
        Material glow = Glow("PortalGlow_" + name, color, color * 1.6f);
        Color surfaceColor = new Color(color.r, color.g, color.b, 0.45f);
        Material surfaceMaterial = Glass("PortalSurface_" + name, surfaceColor);
        surfaceMaterial.EnableKeyword("_EMISSION");
        surfaceMaterial.SetColor("_EmissionColor", color * 0.8f);

        GameObject root = new GameObject(name);
        root.transform.position = position;
        root.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
        Transform t = root.transform;

        Box("PillarLeft", t, new Vector3(-1.3f, 1.6f, 0f), new Vector3(0.4f, 3.2f, 0.4f), stone);
        Box("PillarRight", t, new Vector3(1.3f, 1.6f, 0f), new Vector3(0.4f, 3.2f, 0.4f), stone);
        Box("Beam", t, new Vector3(0f, 3.4f, 0f), new Vector3(3.0f, 0.4f, 0.4f), stone);

        GameObject surface = Box("Surface", t, new Vector3(0f, 1.6f, 0f), new Vector3(2.2f, 3.2f, 0.06f),
            surfaceMaterial, false);
        NoShadows(surface);

        GameObject ring = Empty("Ring", t, new Vector3(0f, 1.7f, 0f));
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI * 2f / 8f;
            Vector3 p = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.95f;
            GameObject bit = Box("RingBit" + i, ring.transform, p, new Vector3(0.14f, 0.14f, 0.14f), glow, false);
            NoShadows(bit);
        }

        Light light = PointLight("Glow", t, new Vector3(0f, 1.7f, 0.7f), color, 2f, 7f);

        PortalEffect effect = root.AddComponent<PortalEffect>();
        effect.ring = ring.transform;
        effect.glowLight = light;
        effect.surface = surface.transform;

        GameObject trigger = Empty("Trigger", t, new Vector3(0f, 1.5f, 0f));
        BoxCollider box = trigger.AddComponent<BoxCollider>();
        box.size = new Vector3(2.0f, 3.0f, 0.8f);
        box.isTrigger = true;
        KinematicBody(trigger);
        PortalTrigger portal = trigger.AddComponent<PortalTrigger>();
        portal.targetScene = targetScene;
        portal.targetSpawnId = targetSpawnId;

        return root;
    }

    // Модели Kenney (бесплатные ассеты ПЗ 4–5): экземпляр FBX, отмасштабированный и поставленный основанием на y=0.
    // Возвращает null, если файла нет (тогда вызывающий код строит примитивы). Колайдеры модели убираются.
    public const string KenneyRoot = "Assets/ThirdParty/Kenney/";

    public static GameObject Model(string relPath, string name, Transform parent, Vector3 localPosition,
        float scale, out Bounds bounds)
    {
        bounds = new Bounds();
        GameObject asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(KenneyRoot + relPath);
        if (asset == null) { Debug.LogWarning("Kenney: нет модели " + relPath); return null; }
        GameObject root = Empty(name, parent, localPosition);
        GameObject inst = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(asset, root.transform);
        foreach (Collider c in inst.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        Renderer[] rs = inst.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Object.DestroyImmediate(root); return null; }
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        // Центр по XZ — в начало координат, низ — на y=0, затем равномерный масштаб.
        // bounds — в мировых координатах, а корень уже стоит на своём месте: переводим в локальные.
        Vector3 rootPos = root.transform.position;
        inst.transform.localPosition = new Vector3(-(b.center.x - rootPos.x), -(b.min.y - rootPos.y), -(b.center.z - rootPos.z)) * scale;
        Debug.Log("KenneyModel " + name + " size=" + b.size + " scale=" + scale + " renderers=" + rs.Length
            + " enabled=" + rs[0].enabled + " mat=" + (rs[0].sharedMaterial != null ? rs[0].sharedMaterial.name : "NONE"));
        inst.transform.localScale = Vector3.one * scale;
        bounds = new Bounds(new Vector3(0f, b.size.y * scale * 0.5f, 0f), b.size * scale);
        return root;
    }

    // Размер модели без масштаба (для подбора масштаба под участок).
    public static Vector3 ModelSize(string relPath)
    {
        GameObject asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(KenneyRoot + relPath);
        if (asset == null) return Vector3.zero;
        GameObject tmp = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(asset);
        Renderer[] rs = tmp.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds();
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        Object.DestroyImmediate(tmp);
        return b.size;
    }
}
