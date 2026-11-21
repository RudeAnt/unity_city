using UnityEngine;

// ПЗ 6–7: пешеход. Идёт по тротуару вдоль WaypointPath, перед переходом ждёт, пока «его» сигнал не станет
// зелёным. Модель — анимированный персонаж Kenney: Animator с состояниями Idle/Walk (параметр Speed),
// скорость проигрывания шага подгоняется под реальную скорость, чтобы ноги не скользили. Скин и рост (±8 %)
// выбираются детерминированно по номеру спавна.
public class PedestrianAI : MonoBehaviour
{
    public float walkSpeed = 1.4f;
    public float speedVariation = 0.3f;
    public float acceleration = 3f;
    public float turnSmoothing = 6f;

    [Header("Модель и анимация")]
    [SerializeField] private Animator animator;
    [SerializeField] private Renderer skinRenderer;
    [SerializeField] private Material[] skins;
    [SerializeField] private float heightVariation = 0.08f;   // разброс роста, доля
    [SerializeField] private float strideSpeed = 1.75f;       // скорость, м/с, при которой клип шага идёт без скольжения (рост 1.0)
    [SerializeField] private float minWalkRate = 0.35f;       // пределы скорости проигрывания шага
    [SerializeField] private float maxWalkRate = 1.4f;

    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int WalkRateId = Animator.StringToHash("WalkRate");
    private static int spawnCounter;

    private WaypointPath path;
    private float distance;
    private float speed;
    private float personalSpeed;
    private float heightScale = 1f;

    public WaypointPath CurrentPath { get { return path; } }
    public float Distance { get { return distance; } }
    public bool AtPathEnd { get { return path != null && !path.loop && distance >= path.Length - 0.05f; } }

    // Перевод на другой путь без смены скина, роста и скорости (посадка и высадка на вокзале, StationPassengers).
    public void Redirect(WaypointPath newPath, float startDistance)
    {
        path = newPath;
        distance = startDistance;
    }

    // Вызывается сборщиком префаба (PrefabFactory): ссылки на аниматор, рендерер, скины и измеренную скорость шага.
    public void Configure(Animator newAnimator, Renderer newRenderer, Material[] newSkins, float newStrideSpeed)
    {
        animator = newAnimator;
        skinRenderer = newRenderer;
        skins = newSkins;
        strideSpeed = newStrideSpeed;
    }

    // Счётчик спавнов сбрасывается при запуске, чтобы раскладка скинов и роста была одинаковой от запуска к запуску.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSpawnCounter()
    {
        spawnCounter = 0;
    }

    public void Begin(WaypointPath newPath, float startDistance)
    {
        path = newPath;
        distance = startDistance;
        speed = 0f;
        personalSpeed = walkSpeed + Random.Range(-speedVariation, speedVariation);
        ApplyLook(spawnCounter++);
        if (path != null)
        {
            transform.SetPositionAndRotation(path.GetPoint(distance),
                Quaternion.LookRotation(path.GetDirection(distance), Vector3.up));
        }
    }

    // Скин — по кругу, рост — по золотому сечению от номера спавна (равномерно в пределах ±heightVariation).
    private void ApplyLook(int number)
    {
        if (skinRenderer != null && skins != null && skins.Length > 0)
        {
            skinRenderer.sharedMaterial = skins[number % skins.Length];
        }
        float t = Mathf.Repeat(number * 0.618034f + 0.5f, 1f) * 2f - 1f;
        heightScale = 1f + heightVariation * t;
        transform.localScale = Vector3.one * heightScale;
        if (animator != null)
        {
            animator.SetFloat(SpeedId, 0f);
            animator.Play(0, 0, Mathf.Repeat(number * 0.37f, 1f));   // разная фаза Idle у соседей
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

        if (animator != null)
        {
            // Шаг длиннее у высокого человека: скорость клипа делим на рост.
            float rate = speed / Mathf.Max(0.01f, strideSpeed * heightScale);
            animator.SetFloat(SpeedId, speed);
            animator.SetFloat(WalkRateId, Mathf.Clamp(rate, minWalkRate, maxWalkRate));
        }
    }
}
