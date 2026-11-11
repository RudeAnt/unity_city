using UnityEngine;

// ПЗ 4–5, 8–9: игрок от первого лица на CharacterController.
// Мышь — обзор, WASD — ходьба, Shift — бег, Space — прыжок.
// CharacterController не проходит сквозь коллайдеры (стены, здания) и толкает мебель с Rigidbody.
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("Ссылки")]
    public Transform cameraPivot;

    [Header("Движение")]
    public float walkSpeed = 5f;
    public float runSpeed = 9f;
    public float jumpHeight = 1.2f;
    public float gravity = -20f;

    [Header("Обзор")]
    public float mouseSensitivity = 2f;
    public float minPitch = -80f;
    public float maxPitch = 80f;

    [Header("Толкание мебели")]
    public float pushSpeed = 2.5f;          // до какой скорости разгоняем предмет
    public float pushAcceleration = 20f;    // м/с², насколько резко
    public float referenceMass = 20f;       // предметы тяжелее разгоняются медленнее
    public float maxPushMass = 120f;

    private CharacterController controller;
    private float yaw;
    private float pitch;
    private float verticalVelocity;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        yaw = transform.eulerAngles.y;
    }

    private void Start()
    {
        LockCursor(true);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) LockCursor(false);
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);

        Look();
        Walk();
    }

    private void Look()
    {
        if (Cursor.lockState != CursorLockMode.Locked) return;
        yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
        pitch -= Input.GetAxis("Mouse Y") * mouseSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private void Walk()
    {
        if (!controller.enabled) return;

        float forward = 0f;
        float right = 0f;
        if (Input.GetKey(KeyCode.W)) forward += 1f;
        if (Input.GetKey(KeyCode.S)) forward -= 1f;
        if (Input.GetKey(KeyCode.D)) right += 1f;
        if (Input.GetKey(KeyCode.A)) right -= 1f;

        Vector3 direction = transform.forward * forward + transform.right * right;
        if (direction.sqrMagnitude > 1f) direction.Normalize();

        float speed = Input.GetKey(KeyCode.LeftShift) ? runSpeed : walkSpeed;

        if (controller.isGrounded)
        {
            if (verticalVelocity < 0f) verticalVelocity = -2f; // прижимаем к земле
            if (Input.GetKeyDown(KeyCode.Space))
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
        }
        verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = direction * speed + Vector3.up * verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    // Толкаем столы и стулья: CharacterController сам не передаёт импульс телам.
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Rigidbody body = hit.collider.attachedRigidbody;
        if (body == null || body.isKinematic) return;
        if (hit.moveDirection.y < -0.3f) return; // не давим на то, на чём стоим

        if (body.mass > maxPushMass) return;

        Vector3 pushDirection = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
        if (pushDirection.sqrMagnitude < 0.0001f) return;
        pushDirection.Normalize();

        // Доводим горизонтальную скорость предмета до pushSpeed. Изменение скорости за кадр ограничено
        // (ускорение * время кадра), поэтому результат не зависит от частоты кадров и массы лёгких тел.
        Vector3 horizontalVelocity = new Vector3(body.velocity.x, 0f, body.velocity.z);
        Vector3 delta = pushDirection * pushSpeed - horizontalVelocity;
        float massFactor = Mathf.Min(1f, referenceMass / Mathf.Max(0.01f, body.mass));
        float maxDelta = pushAcceleration * massFactor * Time.deltaTime;
        body.AddForce(Vector3.ClampMagnitude(delta, maxDelta), ForceMode.VelocityChange);
    }

    // Мгновенный перенос игрока (после портала). Контроллер на время выключается,
    // иначе он вернёт игрока на старое место.
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        bool wasEnabled = controller.enabled;
        controller.enabled = false;
        transform.position = position;
        yaw = rotation.eulerAngles.y;
        pitch = 0f;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
        verticalVelocity = 0f;
        controller.enabled = wasEnabled;
    }

    private static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
