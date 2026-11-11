using UnityEngine;

// ПЗ 6–7: пешеход. Идёт по тротуару вдоль WaypointPath, перед переходом ждёт,
// пока «его» сигнал не станет зелёным, при ходьбе слегка покачивается.
public class PedestrianAI : MonoBehaviour
{
    public float walkSpeed = 1.4f;
    public float speedVariation = 0.3f;
    public float acceleration = 3f;
    public float turnSmoothing = 6f;

    [Header("Покачивание при ходьбе")]
    public Transform body;
    public float bobHeight = 0.05f;
    public float bobFrequency = 9f;

    private WaypointPath path;
    private float distance;
    private float speed;
    private float personalSpeed;
    private float bobPhase;
    private Vector3 bodyBasePosition;
    private bool bodyBaseSaved;

    public void Begin(WaypointPath newPath, float startDistance)
    {
        path = newPath;
        distance = startDistance;
        speed = 0f;
        personalSpeed = walkSpeed + Random.Range(-speedVariation, speedVariation);
        bobPhase = Random.Range(0f, 6.28f);
        if (body != null && !bodyBaseSaved)
        {
            bodyBasePosition = body.localPosition;
            bodyBaseSaved = true;
        }
        if (path != null)
        {
            transform.SetPositionAndRotation(path.GetPoint(distance),
                Quaternion.LookRotation(path.GetDirection(distance), Vector3.up));
        }
    }

    private void Update()
    {
        if (path == null || path.Length <= 0f) return;
        float dt = Time.deltaTime;

        float desired = personalSpeed;

        // Ждём у перехода, пока сигнал не зелёный.
        float stopDistance;
        TrafficLight signal;
        if (path.TryGetNextStop(distance, 3f, out stopDistance, out signal) &&
            signal.State != TrafficLightState.Green)
        {
            desired = stopDistance <= 0.25f ? 0f : Mathf.Min(desired, stopDistance * 2f);
        }

        speed = Mathf.MoveTowards(speed, desired, acceleration * dt);
        distance += speed * dt;
        if (path.loop) distance = Mathf.Repeat(distance, path.Length);
        else distance = Mathf.Min(distance, path.Length);

        transform.position = path.GetPoint(distance);
        Quaternion targetRotation = Quaternion.LookRotation(path.GetDirection(distance), Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, turnSmoothing * dt);

        if (body != null && bodyBaseSaved)
        {
            bobPhase += bobFrequency * dt * (speed / Mathf.Max(0.1f, personalSpeed));
            float lift = Mathf.Abs(Mathf.Sin(bobPhase)) * bobHeight;
            body.localPosition = bodyBasePosition + Vector3.up * lift;
        }
    }
}
