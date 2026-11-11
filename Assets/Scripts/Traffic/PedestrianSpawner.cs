using UnityEngine;

// ПЗ 6–7: расставляет пешеходов равномерно вдоль пути (через пул объектов).
public class PedestrianSpawner : MonoBehaviour
{
    public WaypointPath path;
    public ObjectPool pool;
    public int count = 4;

    private void Start()
    {
        if (path == null || pool == null || count <= 0) return;
        float length = path.Length;
        for (int i = 0; i < count; i++)
        {
            float distance = length * i / count + Random.Range(0f, 2f);
            GameObject go = pool.Get(path.GetPoint(distance), Quaternion.LookRotation(path.GetDirection(distance)));
            if (go == null) continue;
            PedestrianAI walker = go.GetComponent<PedestrianAI>();
            if (walker != null) walker.Begin(path, distance);
        }
    }
}
