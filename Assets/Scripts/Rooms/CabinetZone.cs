using System.Collections.Generic;
using UnityEngine;

// ПЗ 10–11: внутренний объём шкафа. Пока все дверцы закрыты, предметы внутри зоны взять нельзя.
// Проверка идёт по положению предмета, поэтому вынутый из шкафа предмет снова свободен.
public class CabinetZone : MonoBehaviour
{
    public DoorController[] doors;
    public Vector3 size = new Vector3(1.1f, 1.9f, 0.45f);

    private static readonly List<CabinetZone> zones = new List<CabinetZone>();

    private void OnEnable()
    {
        zones.Add(this);
    }

    private void OnDisable()
    {
        zones.Remove(this);
    }

    public bool IsAccessible
    {
        get
        {
            if (doors == null || doors.Length == 0) return true;
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null && doors[i].IsOpen) return true;
            }
            return false;
        }
    }

    public bool Contains(Vector3 worldPosition)
    {
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        return Mathf.Abs(local.x) <= size.x * 0.5f
            && Mathf.Abs(local.y) <= size.y * 0.5f
            && Mathf.Abs(local.z) <= size.z * 0.5f;
    }

    // true, если точка находится внутри какого-либо шкафа с закрытыми дверцами.
    public static bool IsLocked(Vector3 worldPosition)
    {
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] != null && zones[i].Contains(worldPosition) && !zones[i].IsAccessible) return true;
        }
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0f, 1f, 0.5f, 0.6f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, size);
    }
}
