using UnityEngine;

// ПЗ 12–16: камера техники. Плавно следует за машиной, в которой сидит игрок.
// Мышь вращает камеру вокруг машины (если курсор захвачен; если свободен — с зажатой ПКМ),
// колесо мыши — приближение.
public class MachineCamera : MonoBehaviour
{
    public Transform target;
    public float distance = 16f;
    public float minDistance = 5f;
    public float maxDistance = 45f;
    public float yaw = 35f;
    public float pitch = 28f;
    public float minPitch = 5f;
    public float maxPitch = 85f;
    public float orbitSensitivity = 3f;
    public float zoomSpeed = 2f;
    public float followSmoothing = 6f;

    private Vector3 focus;
    private bool focusInitialized;

    // Мгновенно перевести камеру на новую цель (при посадке в машину) — смотреть из-за спины.
    public void SnapTo(Transform newTarget, float heading)
    {
        target = newTarget;
        yaw = heading;
        focusInitialized = false;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        if (Cursor.lockState == CursorLockMode.Locked || Input.GetMouseButton(1))
        {
            yaw += Input.GetAxis("Mouse X") * orbitSensitivity;
            pitch -= Input.GetAxis("Mouse Y") * orbitSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
        distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * zoomSpeed, minDistance, maxDistance);

        if (!focusInitialized)
        {
            focus = target.position;
            focusInitialized = true;
        }
        focus = Vector3.Lerp(focus, target.position, Mathf.Clamp01(followSmoothing * Time.deltaTime));

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.position = focus - rotation * Vector3.forward * distance;
        transform.rotation = rotation;
    }
}
