using UnityEngine;

// Игрок от первого лица: WASD — ходьба, Shift — бег, Space — прыжок, мышь — обзор,
// Esc — отпустить курсор, ЛКМ — захватить снова. Лёгкие предметы (кирпичи, камни) можно толкать.
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    public Transform cameraHolder;
    public float walkSpeed = 5f;
    public float sprintSpeed = 8.5f;
    public float jumpHeight = 1.1f;
    public float gravity = -20f;
    public float mouseSensitivity = 2f;
    public float pushSpeed = 2.5f;
    public float maxPushMass = 60f;

    private CharacterController controller;
    private float yaw, pitch, fallSpeed;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        yaw = transform.eulerAngles.y;
    }

    private void Start() { SetCursorLocked(true); }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) SetCursorLocked(false);
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) SetCursorLocked(true);

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
            pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -80f, 80f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (cameraHolder != null) cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        if (!controller.enabled) return;
        float forward = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
        float side = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
        Vector3 move = transform.forward * forward + transform.right * side;
        if (move.sqrMagnitude > 1f) move.Normalize();
        float speed = Input.GetKey(KeyCode.LeftShift) ? sprintSpeed : walkSpeed;

        if (controller.isGrounded)
        {
            if (fallSpeed < 0f) fallSpeed = -2f;
            if (Input.GetKeyDown(KeyCode.Space)) fallSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        fallSpeed += gravity * Time.deltaTime;
        controller.Move((move * speed + Vector3.up * fallSpeed) * Time.deltaTime);
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Rigidbody body = hit.collider.attachedRigidbody;
        if (body == null || body.isKinematic || body.mass > maxPushMass || hit.moveDirection.y < -0.3f) return;
        Vector3 dir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z).normalized;
        body.AddForce(dir * pushSpeed - new Vector3(body.velocity.x, 0f, body.velocity.z), ForceMode.VelocityChange);
    }

    // Мгновенный перенос (после выхода из машины): контроллер на время выключается.
    public void Relocate(Vector3 position, Quaternion rotation)
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        bool was = controller.enabled;
        controller.enabled = false;
        transform.position = position;
        yaw = rotation.eulerAngles.y;
        pitch = 0f;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraHolder != null) cameraHolder.localRotation = Quaternion.identity;
        fallSpeed = 0f;
        controller.enabled = was;
    }

    public static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
