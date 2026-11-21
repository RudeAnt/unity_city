using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// ПЗ 13–16 (физическое вождение стенда-машины), город 02_City: невидимые фаски у бордюров. Бордюр в городе — край
// плиты квартала, площади или тротуара (Box 0.15 м с вертикальной стенкой, стоит на земле y = 0, дороги без
// коллайдера). Вдоль каждого края, который выходит на землю (не на соседнюю плиту, не на Terrain стройплощадки
// и не на другие коллайдеры), ставится наклонный BoxCollider без рендерера: верхняя грань идёт от верхнего ребра
// бордюра вниз под углом angle до земли, остальное тело клина спрятано в плите и в земле. Колесо (луч
// WheelCollider) и скос кузова въезжают по нему, а не бьются о стенку. Внешний вид бордюров не меняется,
// у дороги клин начинается ровно на уровне земли — ступеньки нет. Слой Default: трафик и пешеходы едут по
// путям (CarAI реагирует только на TrafficObstacle), игрок просто поднимается по скату.
public static class CurbChamferBuilder
{
    public const string RootName = "CurbChamfers";
    private const float Angle = 40f;          // уклон фаски к горизонтали, °
    private const float Thickness = 0.12f;    // толщина клина (в плиту и в землю), м
    private const float Overshoot = 0.05f;    // клин уходит под землю на столько по скату, м
    private const float SampleStep = 0.5f;    // шаг проверки края, м
    private const float Probe = 0.45f;        // на сколько наружу от края смотреть землю, м
    private const float MinSlabHeight = 0.08f, MaxSlabHeight = 0.35f;

    [MenuItem("Tools/Rebuild Curb Chamfers (02_City)")]
    public static void RebuildInCity()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/" + CitySceneBuilder.SceneName + ".unity");
        Build();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("CurbChamferBuilder: фаски пересобраны в " + CitySceneBuilder.SceneName);
    }

    // Плита-бордюр: неповёрнутый Box без Rigidbody, низ на земле, высота 0.08–0.35 м, площадь больше 4 м².
    public static bool IsCurbSlab(BoxCollider box)
    {
        if (box == null || box.isTrigger || box.attachedRigidbody != null) return false;
        if (box.name != "Pad" && !box.name.StartsWith("Sidewalk_")) return false;
        if (Quaternion.Angle(box.transform.rotation, Quaternion.identity) > 0.5f) return false;
        Bounds b = box.bounds;
        return Mathf.Abs(b.min.y) < 0.02f && b.size.y >= MinSlabHeight && b.size.y <= MaxSlabHeight && b.size.x * b.size.z > 4f;
    }

    public static void Build()
    {
        GameObject old = GameObject.Find(RootName);
        if (old != null) Object.DestroyImmediate(old);
        Physics.SyncTransforms();

        List<BoxCollider> slabs = new List<BoxCollider>();
        foreach (BoxCollider box in Object.FindObjectsOfType<BoxCollider>())
        {
            if (IsCurbSlab(box)) slabs.Add(box);
        }
        Transform root = new GameObject(RootName).transform;
        int count = 0;
        foreach (BoxCollider slab in slabs)
        {
            Bounds b = slab.bounds;
            // Четыре края: начало, направление вдоль края, длина, наружная нормаль.
            count += Edge(root, slab, new Vector3(b.min.x, b.max.y, b.max.z), Vector3.right, b.size.x, Vector3.forward);
            count += Edge(root, slab, new Vector3(b.min.x, b.max.y, b.min.z), Vector3.right, b.size.x, Vector3.back);
            count += Edge(root, slab, new Vector3(b.max.x, b.max.y, b.min.z), Vector3.forward, b.size.z, Vector3.right);
            count += Edge(root, slab, new Vector3(b.min.x, b.max.y, b.min.z), Vector3.forward, b.size.z, Vector3.left);
        }
        GameObjectUtility.SetStaticEditorFlags(root.gameObject, StaticEditorFlags.BatchingStatic);
        Debug.Log("CurbChamferBuilder: плит " + slabs.Count + ", фасок " + count);
    }

    // Край делится на отрезки, где снаружи — открытая земля; на каждый отрезок — одна фаска.
    private static int Edge(Transform root, BoxCollider slab, Vector3 start, Vector3 along, float length, Vector3 outward)
    {
        int samples = Mathf.Max(1, Mathf.CeilToInt(length / SampleStep));
        float step = length / samples;
        int made = 0;
        float runStart = -1f, ground = 0f;
        for (int i = 0; i <= samples; i++)
        {
            bool open = false;
            float y = 0f;
            if (i < samples) open = OpenGround(start + along * ((i + 0.5f) * step) + outward * Probe, slab, out y);
            if (open)
            {
                if (runStart < 0f) { runStart = i * step; ground = y; }
                else ground = Mathf.Max(ground, y);
            }
            else if (runStart >= 0f)
            {
                made += Chamfer(root, start + along * runStart, along, i * step - runStart, outward, start.y, ground);
                runStart = -1f;
            }
        }
        return made;
    }

    // Снаружи края — земля (плита Ground на y ≈ 0), а не соседняя плита, Terrain, здание или пусто.
    private static bool OpenGround(Vector3 point, BoxCollider slab, out float y)
    {
        y = 0f;
        RaycastHit hit;
        if (!Physics.Raycast(new Vector3(point.x, 2f, point.z), Vector3.down, out hit, 3f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (hit.collider == slab || hit.collider is TerrainCollider) return false;
        if (!hit.collider.name.StartsWith("Ground")) return false;
        y = hit.point.y;
        return Mathf.Abs(y) < 0.03f;
    }

    private static int Chamfer(Transform root, Vector3 start, Vector3 along, float length, Vector3 outward, float top, float ground)
    {
        float h = top - ground;
        if (length < 0.2f || h < 0.02f) return 0;
        float rad = Angle * Mathf.Deg2Rad;
        Vector3 slope = (outward * Mathf.Cos(rad) - Vector3.up * Mathf.Sin(rad)).normalized;   // вниз по скату
        Vector3 normal = (outward * Mathf.Sin(rad) + Vector3.up * Mathf.Cos(rad)).normalized;  // от ската наружу-вверх
        float slopeLength = h / Mathf.Sin(rad) + Overshoot;
        Vector3 topEdge = start + along * (length * 0.5f);   // середина верхнего ребра бордюра
        Vector3 center = topEdge + slope * (slopeLength * 0.5f) - normal * (Thickness * 0.5f);

        GameObject go = new GameObject("CurbChamfer");
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(center, Quaternion.LookRotation(slope, normal));
        BoxCollider col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(length, Thickness, slopeLength);
        return 1;
    }
}
