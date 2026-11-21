using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ПЗ 13–16 (цифровой двойник), производительность стенда: группа мелких деталей, которые двигаются как одно
// целое (коленвал с противовесами, шатун с крышкой, блок с коллекторами, рама...). При старте все рендереры
// внутри группы объединяются в один меш на каждый материал, исходные рендереры убираются. Ставится только на
// «жёсткие» группы: внутри не должно быть деталей, которые двигаются сами или меняют материал.
// Сборщик стенда строит детали из примитивов, а в игре их становится в разы меньше (лимит ~600 рендереров).
public class MechanismMeshMerge : MonoBehaviour
{
    private readonly List<Mesh> merged = new List<Mesh>();

    private void Awake()
    {
        Merge();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < merged.Count; i++)
        {
            if (merged[i] != null) Destroy(merged[i]);
        }
    }

    // Сколько рендереров останется после объединения (для отчёта сборщика): по одному на материал.
    public static int MergedCount(Transform group)
    {
        HashSet<Material> materials = new HashSet<Material>();
        foreach (MeshRenderer r in group.GetComponentsInChildren<MeshRenderer>(true)) materials.Add(r.sharedMaterial);
        return materials.Count;
    }

    private void Merge()
    {
        Dictionary<Material, List<CombineInstance>> byMaterial = new Dictionary<Material, List<CombineInstance>>();
        Dictionary<Material, ShadowCastingMode> shadows = new Dictionary<Material, ShadowCastingMode>();
        List<MeshRenderer> sources = new List<MeshRenderer>();
        Matrix4x4 toLocal = transform.worldToLocalMatrix;
        foreach (MeshRenderer r in GetComponentsInChildren<MeshRenderer>(true))
        {
            Mesh mesh = SourceMesh(r);
            if (mesh == null || r.sharedMaterial == null) continue;
            List<CombineInstance> list;
            if (!byMaterial.TryGetValue(r.sharedMaterial, out list))
            {
                list = new List<CombineInstance>();
                byMaterial[r.sharedMaterial] = list;
                shadows[r.sharedMaterial] = r.shadowCastingMode;
            }
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = toLocal * r.transform.localToWorldMatrix });
            }
            sources.Add(r);
        }
        if (sources.Count < 2) return;

        foreach (KeyValuePair<Material, List<CombineInstance>> pair in byMaterial)
        {
            Mesh combined = new Mesh();
            combined.name = name + " merged (runtime)";
            combined.indexFormat = IndexFormat.UInt32;
            combined.CombineMeshes(pair.Value.ToArray(), true, true);
            merged.Add(combined);
            GameObject part = new GameObject("Merged_" + pair.Key.name);
            part.layer = gameObject.layer;
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = combined;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = pair.Key;
            renderer.shadowCastingMode = shadows[pair.Key];
        }
        // Исходные детали: убираем только рендерер (Transform и MeshFilter остаются — на них могут ссылаться,
        // а у сгенерированных деталей MeshFilter обязателен).
        foreach (MeshRenderer r in sources) Destroy(r);
    }

    // Меш детали: у сгенерированных (шестерня, тор, пружина) строим сейчас, не дожидаясь их Awake.
    private static Mesh SourceMesh(MeshRenderer r)
    {
        GearVisual gear = r.GetComponent<GearVisual>();
        if (gear != null) return gear.EnsureMesh();
        ProceduralPartMesh part = r.GetComponent<ProceduralPartMesh>();
        if (part != null) return part.EnsureMesh();
        if (r.GetComponent<LoopBeltVisual>() != null) return null;   // цепь двигается сама по себе
        MeshFilter filter = r.GetComponent<MeshFilter>();
        return filter != null ? filter.sharedMesh : null;
    }
}
