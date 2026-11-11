using System.Collections.Generic;
using UnityEngine;

// ПЗ 6–7: создаёт машины на одном пути. На сквозной дороге — по таймеру в начале пути
// (машина доезжает до конца и возвращается в пул). На кольцевом пути — сразу initialCount машин.
// Объекты берутся из ObjectPool: Instantiate вызывается только когда свободных машин нет.
public class CarSpawner : MonoBehaviour
{
    public WaypointPath path;
    public ObjectPool[] pools;

    [Header("Сквозной путь")]
    public float spawnInterval = 5f;
    public float intervalRandom = 2f;
    public int maxActive = 4;
    public float minEntryGap = 10f;
    public float firstSpawnDelay = 0.5f;

    [Header("Кольцевой путь")]
    public int initialCount = 0;

    private readonly List<CarAI> activeCars = new List<CarAI>();
    private float timer;

    public int ActiveCount { get { return activeCars.Count; } }

    private void Start()
    {
        timer = firstSpawnDelay;
        if (path == null) return;
        for (int i = 0; i < initialCount; i++)
        {
            SpawnAt(path.Length * i / Mathf.Max(1, initialCount));
        }
    }

    private void Update()
    {
        if (path == null || path.loop) return;

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        if (activeCars.Count >= maxActive || !EntryIsFree())
        {
            timer = 0.5f; // въезд занят — проверим чуть позже
            return;
        }
        SpawnAt(0f);
        timer = spawnInterval + Random.Range(0f, intervalRandom);
    }

    private bool EntryIsFree()
    {
        for (int i = 0; i < activeCars.Count; i++)
        {
            if (activeCars[i] != null && activeCars[i].DistanceOnPath < minEntryGap) return false;
        }
        return true;
    }

    private void SpawnAt(float distance)
    {
        if (pools == null || pools.Length == 0) return;
        ObjectPool pool = pools[Random.Range(0, pools.Length)];
        if (pool == null) return;

        GameObject go = pool.Get(path.GetPoint(distance), Quaternion.LookRotation(path.GetDirection(distance)));
        if (go == null) return;
        CarAI car = go.GetComponent<CarAI>();
        if (car == null)
        {
            Debug.LogError("CarSpawner: в префабе машины нет компонента CarAI.");
            pool.Release(go);
            return;
        }
        car.Begin(path, distance, this);
        activeCars.Add(car);
    }

    // Машина доехала до конца пути — возвращаем её в пул.
    public void Despawn(CarAI car)
    {
        activeCars.Remove(car);
        ObjectPool.ReleaseObject(car.gameObject);
    }
}
