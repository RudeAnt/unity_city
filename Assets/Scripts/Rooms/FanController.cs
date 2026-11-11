using UnityEngine;

// ПЗ 10–11, задание 2: вентилятор. Лопасти плавно раскручиваются и останавливаются.
// Пока он работает, на лёгкие тела в конусе перед ним действует сила AddForce —
// мелкие предметы сдувает со стола, тяжёлые остаются на месте.
public class FanController : Interactable
{
    [Header("Лопасти")]
    public Transform blades;
    public Vector3 spinAxis = new Vector3(0f, 0f, 1f);
    public float maxSpinSpeed = 900f;     // градусов в секунду
    public float spinAcceleration = 500f;

    [Header("Поток воздуха")]
    public Transform airOrigin;           // forward этой точки — направление потока
    public float range = 5f;
    public float coneAngle = 28f;
    public float force = 1.5f;            // ньютоны у самого вентилятора
    public float maxAffectedMass = 1.5f;

    [Header("Управление")]
    public KeyCode hotkey = KeyCode.F;
    public bool isOn = false;

    private readonly Collider[] overlapBuffer = new Collider[64];
    private float currentSpin;

    private void Update()
    {
        if (hotkey != KeyCode.None && Input.GetKeyDown(hotkey)) isOn = !isOn;

        float targetSpin = isOn ? maxSpinSpeed : 0f;
        currentSpin = Mathf.MoveTowards(currentSpin, targetSpin, spinAcceleration * Time.deltaTime);
        if (blades != null && currentSpin > 0.01f)
        {
            blades.Rotate(spinAxis, currentSpin * Time.deltaTime, Space.Self);
        }
    }

    private void FixedUpdate()
    {
        if (airOrigin == null || maxSpinSpeed <= 0f) return;
        float power = currentSpin / maxSpinSpeed;
        if (power < 0.05f) return;

        Vector3 origin = airOrigin.position;
        Vector3 blowDirection = airOrigin.forward;
        int count = Physics.OverlapSphereNonAlloc(origin, range, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Rigidbody body = overlapBuffer[i].attachedRigidbody;
            if (body == null || body.isKinematic || body.mass > maxAffectedMass) continue;

            Vector3 toBody = body.worldCenterOfMass - origin;
            float distance = toBody.magnitude;
            if (distance < 0.05f || distance > range) continue;
            if (Vector3.Angle(blowDirection, toBody) > coneAngle) continue;

            float falloff = 1f - distance / range;   // чем дальше, тем слабее
            body.AddForce(blowDirection * force * power * falloff, ForceMode.Force);
        }
    }

    public override string GetPrompt(PlayerInteractor who)
    {
        return isOn ? "E — выключить вентилятор" : "E — включить вентилятор";
    }

    public override void Interact(PlayerInteractor who)
    {
        isOn = !isOn;
    }
}
