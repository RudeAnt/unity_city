using System.Collections.Generic;
using UnityEngine;

// ПЗ 6–7 (оптимизация): пул объектов. Вместо Destroy объект выключается и кладётся в стек,
// вместо нового Instantiate — достаётся из стека. Instantiate вызывается, только когда стек пуст.
public class ObjectPool : MonoBehaviour
{
    public GameObject prefab;
    public int prewarmCount = 0;

    private readonly Stack<GameObject> freeObjects = new Stack<GameObject>();
    private int createdCount;

    public int CreatedCount { get { return createdCount; } }
    public int FreeCount { get { return freeObjects.Count; } }

    private void Awake()
    {
        for (int i = 0; i < prewarmCount; i++)
        {
            GameObject go = CreateNew(transform.position, Quaternion.identity);
            if (go == null) break;
            go.SetActive(false);
            freeObjects.Push(go);
        }
    }

    public GameObject Get(Vector3 position, Quaternion rotation)
    {
        GameObject go = null;
        while (freeObjects.Count > 0 && go == null)
        {
            go = freeObjects.Pop();
        }
        if (go == null)
        {
            go = CreateNew(position, rotation);
            if (go == null) return null;
        }
        else
        {
            go.transform.SetPositionAndRotation(position, rotation);
        }
        go.SetActive(true);
        return go;
    }

    public void Release(GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        freeObjects.Push(go);
    }

    // Возвращает объект в тот пул, из которого он был взят.
    public static void ReleaseObject(GameObject go)
    {
        if (go == null) return;
        PooledObject pooled = go.GetComponent<PooledObject>();
        if (pooled != null && pooled.owner != null)
        {
            pooled.owner.Release(go);
        }
        else
        {
            Destroy(go);
        }
    }

    private GameObject CreateNew(Vector3 position, Quaternion rotation)
    {
        if (prefab == null)
        {
            Debug.LogError("ObjectPool '" + name + "': не назначен prefab.");
            return null;
        }
        GameObject go = Instantiate(prefab, position, rotation, transform);
        PooledObject pooled = go.GetComponent<PooledObject>();
        if (pooled == null) pooled = go.AddComponent<PooledObject>();
        pooled.owner = this;
        createdCount++;
        return go;
    }
}
