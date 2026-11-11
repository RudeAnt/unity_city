using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ПЗ 12–16, задание 2: насыпает кучу гранул песка. Гранулы создаются при старте сцены
// плотной решёткой над землёй и осыпаются в кучу. Количество ограничено полем count.
// Раз в несколько секунд гранулы, провалившиеся под землю, возвращаются наверх.
public class GranuleSpawner : MonoBehaviour
{
    public GameObject granulePrefab;
    public int count = 200;
    public Vector3 areaSize = new Vector3(3.2f, 3f, 3.2f);
    public float spacing = 0.31f;
    public float jitter = 0.03f;
    public float rescueBelowY = -2f;
    public float rescueInterval = 3f;

    private readonly List<Rigidbody> granules = new List<Rigidbody>();

    public int SpawnedCount { get { return granules.Count; } }

    private void Start()
    {
        if (granulePrefab == null)
        {
            Debug.LogWarning("GranuleSpawner: не назначен префаб гранулы.");
            return;
        }

        int perX = Mathf.Max(1, Mathf.FloorToInt(areaSize.x / spacing));
        int perZ = Mathf.Max(1, Mathf.FloorToInt(areaSize.z / spacing));
        int created = 0;
        int layer = 0;

        while (created < count)
        {
            for (int ix = 0; ix < perX && created < count; ix++)
            {
                for (int iz = 0; iz < perZ && created < count; iz++)
                {
                    Vector3 local = new Vector3(
                        (ix - (perX - 1) * 0.5f) * spacing,
                        0.3f + layer * spacing,
                        (iz - (perZ - 1) * 0.5f) * spacing);
                    local += Random.insideUnitSphere * jitter;

                    GameObject go = Instantiate(granulePrefab, transform.position + local, Random.rotation, transform);
                    Rigidbody body = go.GetComponent<Rigidbody>();
                    if (body != null) granules.Add(body);
                    created++;
                }
            }
            layer++;
        }

        StartCoroutine(RescueLoop());
    }

    private IEnumerator RescueLoop()
    {
        WaitForSeconds wait = new WaitForSeconds(rescueInterval);
        while (true)
        {
            yield return wait;
            for (int i = 0; i < granules.Count; i++)
            {
                Rigidbody body = granules[i];
                if (body == null || body.isKinematic) continue;
                if (body.position.y < rescueBelowY)
                {
                    body.velocity = Vector3.zero;
                    body.position = transform.position + new Vector3(
                        Random.Range(-0.5f, 0.5f), 1.5f, Random.Range(-0.5f, 0.5f));
                }
            }
        }
    }
}
