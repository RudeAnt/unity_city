using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Насыпает кучу песчинок-шаров при старте сцены: решётка слоями над землёй, дальше работает физика.
// Песчинки, провалившиеся ниже rescueBelowY, возвращаются наверх.
public class SandPileGenerator : MonoBehaviour
{
    public GameObject grainPrefab;
    public int count = 200;
    public Vector2 footprint = new Vector2(3.2f, 3.2f);
    public float spacing = 0.31f;
    public float rescueBelowY = -6f;

    private readonly List<Rigidbody> grains = new List<Rigidbody>();

    private IEnumerator Start()
    {
        if (grainPrefab == null) yield break;
        yield return null;   // даём Terrain создать рабочую копию рельефа

        int perX = Mathf.Max(1, Mathf.FloorToInt(footprint.x / spacing));
        int perZ = Mathf.Max(1, Mathf.FloorToInt(footprint.y / spacing));
        float ground = SiteTerrainSurface.SampleGround(transform.position, transform.position.y);
        int created = 0;
        for (int layer = 0; created < count; layer++)
        {
            for (int ix = 0; ix < perX && created < count; ix++)
            {
                for (int iz = 0; iz < perZ && created < count; iz++)
                {
                    Vector3 p = transform.position + new Vector3((ix - (perX - 1) * 0.5f) * spacing, 0f, (iz - (perZ - 1) * 0.5f) * spacing);
                    p.y = ground + 0.3f + layer * spacing;
                    p += Random.insideUnitSphere * 0.03f;
                    GameObject g = Instantiate(grainPrefab, p, Random.rotation, transform);
                    Rigidbody body = g.GetComponent<Rigidbody>();
                    if (body != null) grains.Add(body);
                    created++;
                }
            }
        }

        WaitForSeconds wait = new WaitForSeconds(3f);
        while (true)
        {
            yield return wait;
            for (int i = 0; i < grains.Count; i++)
            {
                Rigidbody b = grains[i];
                if (b == null || b.isKinematic || b.position.y > rescueBelowY) continue;
                b.velocity = Vector3.zero;
                b.position = transform.position + new Vector3(Random.Range(-0.5f, 0.5f), 2f, Random.Range(-0.5f, 0.5f));
            }
        }
    }
}
