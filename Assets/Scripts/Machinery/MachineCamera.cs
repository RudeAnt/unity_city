using UnityEngine;

// ПЗ 12–16: камера техники. Плавно следует за машиной, в которой сидит игрок.
// Мышь вращает камеру вокруг машины (если курсор захвачен; если свободен — с зажатой ПКМ),
// колесо мыши — приближение.
// У крана два вида (Shift): из кабины и с крюка. У каждого вида свои дистанция, наклон и курс;
// при переключении они меняются местами, точка взгляда плавно перетекает (followSmoothing).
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

    private CraneController crane;          // не null, пока камера на кране
    private bool cameraHookView;
    private float otherDistance, otherPitch, otherYaw;   // сохранённый второй вид крана
    private float savedDistance, savedPitch;             // вид до посадки в кран — вернуть для другой техники

    // Мгновенно перевести камеру на новую цель (при посадке в машину) — смотреть из-за спины.
    public void SnapTo(Transform newTarget, float heading)
    {
        CraneController newCrane = newTarget != null ? newTarget.GetComponentInParent<CraneController>() : null;
        if (crane != null && newCrane == null)
        {
            distance = savedDistance;
            pitch = savedPitch;
        }
        else if (crane == null && newCrane != null)
        {
            savedDistance = distance;
            savedPitch = pitch;
        }
        crane = newCrane;
        if (crane != null)
        {
            distance = crane.cabinViewDistance;
            pitch = crane.cabinViewPitch;
            otherDistance = crane.hookViewDistance;
            otherPitch = crane.hookViewPitch;
            otherYaw = heading;
            cameraHookView = false;
        }

        target = newTarget;
        yaw = heading;
        focusInitialized = false;
    }

    // Кран переключил вид — меняем местами текущие и сохранённые настройки.
    private void SyncCraneView()
    {
        if (crane == null || crane.HookView == cameraHookView) return;
        cameraHookView = crane.HookView;
        float d = distance, p = pitch, y = yaw;
        distance = Mathf.Clamp(otherDistance, minDistance, maxDistance);
        pitch = Mathf.Clamp(otherPitch, minPitch, maxPitch);
        yaw = otherYaw;
        otherDistance = d; otherPitch = p; otherYaw = y;
    }

    private void LateUpdate()
    {
        if (target == null) return;
        SyncCraneView();

        if (Cursor.lockState == CursorLockMode.Locked || Input.GetMouseButton(1))
        {
            yaw += Input.GetAxis("Mouse X") * orbitSensitivity;
            pitch -= Input.GetAxis("Mouse Y") * orbitSensitivity;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
        distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * zoomSpeed, minDistance, maxDistance);

        Vector3 goal = crane != null && cameraHookView ? crane.HookFocus : target.position;
        if (!focusInitialized)
        {
            focus = goal;
            focusInitialized = true;
        }
        focus = Vector3.Lerp(focus, goal, Mathf.Clamp01(followSmoothing * Time.deltaTime));

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.position = focus - rotation * Vector3.forward * distance;
        transform.rotation = rotation;
    }
}
