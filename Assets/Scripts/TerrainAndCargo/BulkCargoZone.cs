using System.Collections.Generic;
using UnityEngine;

// Объём внутри ковша или кузова. Пока ёмкость наклонена «открытой стороной вверх», тела LooseCargoItem
// внутри зоны замораживаются (кинематика + дочерние объекты), при высыпании снова становятся физическими.
// Так груз не вываливается через стенки при движении, а честная физика включается при разгрузке.
public class BulkCargoZone : MonoBehaviour
{
    public Vector3 zoneCenter = Vector3.zero;
    public Vector3 zoneSize = Vector3.one;
    public int capacity = 60;

    private static readonly Collider[] hits = new Collider[512];
    private readonly List<Rigidbody> locked = new List<Rigidbody>();

    public int LockedCount { get { return locked.Count; } }

    // Сколько свободных тел лежит в зоне.
    public int CountLoose()
    {
        int n = Scan();
        int count = 0;
        for (int i = 0; i < n; i++) if (ItemBody(hits[i]) != null) count++;
        return count;
    }

    // Замораживает всё, что лежит в зоне.
    public void LockItemsInside()
    {
        int n = Scan();
        for (int i = 0; i < n && locked.Count < capacity; i++)
        {
            Rigidbody body = ItemBody(hits[i]);
            if (body == null || body.isKinematic) continue;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            hits[i].enabled = false;
            body.transform.SetParent(transform, true);
            locked.Add(body);
        }
    }

    // Отпускает замороженный груз; скорость наследуется от ёмкости.
    public void ReleaseItems(Vector3 inheritedVelocity)
    {
        for (int i = 0; i < locked.Count; i++)
        {
            Rigidbody body = locked[i];
            if (body == null) continue;
            body.transform.SetParent(null, true);
            Collider c = body.GetComponent<Collider>();
            if (c != null) c.enabled = true;
            body.isKinematic = false;
            body.velocity = inheritedVelocity + Random.insideUnitSphere * 0.2f;
            body.angularVelocity = Random.insideUnitSphere * 1.5f;
            body.WakeUp();
        }
        locked.Clear();
    }

    private int Scan()
    {
        Vector3 center = transform.TransformPoint(zoneCenter);
        return Physics.OverlapBoxNonAlloc(center, Vector3.Scale(zoneSize, transform.lossyScale) * 0.5f, hits,
            transform.rotation, SitePhysicsLayers.LooseMask, QueryTriggerInteraction.Ignore);
    }

    private static Rigidbody ItemBody(Collider c)
    {
        if (c == null) return null;
        Rigidbody body = c.attachedRigidbody;
        if (body == null || body.GetComponent<LooseCargoItem>() == null) return null;
        return body;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(zoneCenter, zoneSize);
    }
}
