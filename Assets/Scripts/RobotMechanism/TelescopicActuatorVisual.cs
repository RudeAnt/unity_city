using UnityEngine;

// Телескопический гидроцилиндр между двумя подвижными проушинами (anchorA и anchorB).
// Корпус цилиндра всегда ориентирован от A к B, а хромированный шток — от B к A и входит внутрь.
public class TelescopicActuatorVisual : MonoBehaviour
{
    public Transform anchorA;
    public Transform anchorB;
    public Transform barrelTransform;
    public Transform rodTransform;
    public float minLength = 0.25f;
    public float maxLength = 0.55f;

    public float CurrentLength { get; private set; }
    public float StrokeRatio { get; private set; }

    public void UpdateActuator()
    {
        if (anchorA == null || anchorB == null) return;
        Vector3 a = anchorA.position;
        Vector3 b = anchorB.position;
        Vector3 diff = b - a;
        float dist = diff.magnitude;
        if (dist < 1e-4f) return;

        Vector3 dir = diff / dist;
        if (barrelTransform != null)
        {
            barrelTransform.position = a;
            barrelTransform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
        }
        if (rodTransform != null)
        {
            rodTransform.position = b;
            rodTransform.rotation = Quaternion.FromToRotation(Vector3.up, -dir);
        }
        CurrentLength = dist;
        StrokeRatio = Mathf.InverseLerp(minLength, maxLength, dist);
    }
}
