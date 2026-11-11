using UnityEngine;

// ПЗ 10–11: дверь (входная или дверца шкафа). Висит на пустом объекте-петле и поворачивается
// вокруг его оси через Mathf.SmoothDampAngle — плавно, с разгоном и торможением.
// Открывается клавишей E при наведении или горячей клавишей hotkey.
public class DoorController : Interactable
{
    [Header("Дверь")]
    public float openAngle = 95f;                 // знак задаёт сторону открывания
    public Vector3 hingeAxis = new Vector3(0f, 1f, 0f);
    public float smoothTime = 0.35f;
    public KeyCode hotkey = KeyCode.None;
    public bool startsOpen = false;
    public string doorName = "дверь";

    private Quaternion closedRotation;
    private float currentAngle;
    private float angularVelocity;
    private bool targetOpen;

    // Считаем дверь открытой, когда она прошла больше половины хода.
    public bool IsOpen
    {
        get { return Mathf.Abs(currentAngle) > Mathf.Abs(openAngle) * 0.5f; }
    }

    private void Awake()
    {
        closedRotation = transform.localRotation;
        targetOpen = startsOpen;
        currentAngle = startsOpen ? openAngle : 0f;
        ApplyRotation();
    }

    private void Update()
    {
        if (hotkey != KeyCode.None && Input.GetKeyDown(hotkey)) Toggle();

        float target = targetOpen ? openAngle : 0f;
        if (Mathf.Abs(currentAngle - target) > 0.01f || Mathf.Abs(angularVelocity) > 0.01f)
        {
            currentAngle = Mathf.SmoothDampAngle(currentAngle, target, ref angularVelocity, smoothTime);
            ApplyRotation();
        }
    }

    public void Toggle()
    {
        targetOpen = !targetOpen;
    }

    public override string GetPrompt(PlayerInteractor who)
    {
        return (targetOpen ? "E — закрыть: " : "E — открыть: ") + doorName;
    }

    public override void Interact(PlayerInteractor who)
    {
        Toggle();
    }

    private void ApplyRotation()
    {
        transform.localRotation = closedRotation * Quaternion.AngleAxis(currentAngle, hingeAxis);
    }
}
