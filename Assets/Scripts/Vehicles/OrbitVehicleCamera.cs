using UnityEngine;

// Камера от третьего лица вокруг машины: мышь вращает, колесо приближает.
// Если курсор свободен — вращение с зажатой ПКМ. У башенного крана два вида (Shift): с кабины и с крюка.
public class OrbitVehicleCamera : MonoBehaviour
{
    public Transform target;
    public float distance = 16f;
    public float minDistance = 4f;
    public float maxDistance = 60f;
    public float yaw = 35f;
    public float pitch = 28f;
    public float sensitivity = 3f;
    public float zoomStep = 2f;
    public float smoothing = 6f;

    private Vector3 focus;
    private bool focusReady;
    private TowerCraneVehicle crane;
    private bool hookViewActive;
    private float otherDistance, otherPitch, otherYaw, savedDistance, savedPitch;

    public void Follow(Transform newTarget, float heading)
    {
        TowerCraneVehicle newCrane = newTarget != null ? newTarget.GetComponentInParent<TowerCraneVehicle>() : null;
        if (crane != null && newCrane == null) { distance = savedDistance; pitch = savedPitch; }
        else if (crane == null && newCrane != null) { savedDistance = distance; savedPitch = pitch; }
        crane = newCrane;
        if (crane != null)
        {
            distance = crane.cabinViewDistance; pitch = crane.cabinViewPitch;
            otherDistance = crane.hookViewDistance; otherPitch = crane.hookViewPitch; otherYaw = heading;
            hookViewActive = false;
        }
        target = newTarget;
        yaw = heading;
        focusReady = false;
    }

    private void LateUpdate()
    {
        if (target == null) return;
        if (crane != null && crane.HookView != hookViewActive)
        {
            hookViewActive = crane.HookView;
            float d = distance, p = pitch, y = yaw;
            distance = otherDistance; pitch = otherPitch; yaw = otherYaw;
            otherDistance = d; otherPitch = p; otherYaw = y;
        }
        if (Cursor.lockState == CursorLockMode.Locked || Input.GetMouseButton(1))
        {
            yaw += Input.GetAxis("Mouse X") * sensitivity;
            pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * sensitivity, 5f, 85f);
        }
        distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * zoomStep, minDistance, maxDistance);

        Vector3 goal = crane != null && hookViewActive ? crane.HookFocus : target.position;
        if (!focusReady) { focus = goal; focusReady = true; }
        focus = Vector3.Lerp(focus, goal, Mathf.Clamp01(smoothing * Time.deltaTime));
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
        transform.position = focus - rot * Vector3.forward * distance;
        transform.rotation = rot;
    }
}
