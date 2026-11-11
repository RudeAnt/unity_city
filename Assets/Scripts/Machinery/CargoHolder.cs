using System.Collections.Generic;
using UnityEngine;

// ПЗ 12–16: «ёмкость» для сыпучего груза (ковш экскаватора, кузов самосвала).
// Зона задаётся коробкой в локальных координатах. CaptureInside() находит в ней тела с меткой
// LooseMaterial (Physics.OverlapBox) и прикрепляет их к ёмкости: тело становится кинематическим
// и дочерним. ReleaseAll() возвращает им обычную физику.
public class CargoHolder : MonoBehaviour
{
    public Vector3 zoneCenter = Vector3.zero;
    public Vector3 zoneSize = Vector3.one;
    public int capacity = 60;

    private static readonly Collider[] overlapBuffer = new Collider[512];

    private readonly List<Rigidbody> heldBodies = new List<Rigidbody>();

    public int HeldCount { get { return heldBodies.Count; } }

    // Сколько свободных (не зафиксированных) тел груза лежит в зоне.
    public int CountInside()
    {
        int found = Overlap();
        int count = 0;
        for (int i = 0; i < found; i++)
        {
            if (FindLoose(overlapBuffer[i]) != null) count++;
        }
        return count;
    }

    // Фиксирует в ёмкости всё, что сейчас лежит в зоне. Возвращает общее число удерживаемых тел.
    public int CaptureInside()
    {
        int found = Overlap();
        for (int i = 0; i < found && heldBodies.Count < capacity; i++)
        {
            Rigidbody body = FindLoose(overlapBuffer[i]);
            if (body == null || body.isKinematic) continue;

            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            overlapBuffer[i].enabled = false;          // зафиксированное тело не участвует в столкновениях
            body.transform.SetParent(transform, true);
            heldBodies.Add(body);
        }
        return heldBodies.Count;
    }

    // Освобождает груз; velocity — скорость, которую он наследует (например, скорость кузова).
    public void ReleaseAll(Vector3 velocity)
    {
        for (int i = 0; i < heldBodies.Count; i++)
        {
            Rigidbody body = heldBodies[i];
            if (body == null) continue;
            body.transform.SetParent(null, true);
            Collider col = body.GetComponent<Collider>();
            if (col != null) col.enabled = true;
            body.isKinematic = false;
            body.velocity = velocity;
            body.WakeUp();
        }
        heldBodies.Clear();
    }

    private int Overlap()
    {
        Vector3 center = transform.TransformPoint(zoneCenter);
        return Physics.OverlapBoxNonAlloc(center, zoneSize * 0.5f, overlapBuffer, transform.rotation,
            PhysicsLayers.LooseMask, QueryTriggerInteraction.Ignore);
    }

    private static Rigidbody FindLoose(Collider col)
    {
        if (col == null) return null;
        Rigidbody body = col.attachedRigidbody;
        if (body == null) return null;
        if (body.GetComponent<LooseMaterial>() == null) return null;
        return body;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(zoneCenter, zoneSize);
    }
}
