using UnityEngine;

// ПЗ 13–16 (цифровой двойник): постамент «полупрозрачной машины». На стенде машина стоит на четырёх
// домкратах, колёса крутятся в воздухе. Как только включена передача (машина поехала бы), домкраты плавно
// опускаются к земле, машина встаёт колёсами на дорожки подъёмника — дальше её ведёт MechanismDrive.
// Заезд обратно — по команде ReturnToStand (клавиша B у MechanismController): рядом с постаментом машина
// встаёт на своё место, домкраты поднимают её. Машина и стенд — один объект сцены, стенд не двигается.
public class MechanismStandMount : MonoBehaviour
{
    public enum State { OnStand, Lowering, Driving, Raising }

    [SerializeField] private MechanismDrive drive;
    [SerializeField] private Transform standAnchor;      // поза машины на стенде (колёса в воздухе)
    [SerializeField] private Transform[] jacks;          // масштаб по Y = высота домкрата, м (pivot — на земле)
    [SerializeField] private float liftHeight = 0.15f;   // на сколько домкраты поднимают колёса над плитой, м
    [SerializeField] private float jackHeight = 0.43f;   // высота поднятого домкрата, м
    [SerializeField] private float jackRetracted = 0.02f;
    [SerializeField] private float moveTime = 0.8f;      // время спуска / подъёма, с
    [SerializeField] private float returnRadius = 5f;    // ближе этого к постаменту можно заехать обратно, м
    [SerializeField] private float returnMaxSpeed = 1.5f;   // и не быстрее, м/с

    private State state = State.OnStand;
    private float progress;   // 0 — на домкратах, 1 — на дорожках

    public State Current { get { return state; } }
    public bool OnStand { get { return state == State.OnStand; } }
    public float DistanceToStand
    {
        get
        {
            if (standAnchor == null) return 0f;
            Vector3 d = transform.position - standAnchor.position;
            d.y = 0f;
            return d.magnitude;
        }
    }

    public void Configure(MechanismDrive d, Transform anchor, Transform[] jackSet, float lift, float height)
    {
        drive = d;
        standAnchor = anchor;
        jacks = jackSet;
        liftHeight = lift;
        jackHeight = height;
    }

    // Съезд со стенда (вызывает контроллер при включённой передаче).
    public void Lower()
    {
        if (state == State.OnStand) state = State.Lowering;
    }

    // Заезд на стенд: возвращает false и причину, если нельзя.
    public bool ReturnToStand(out string reason)
    {
        reason = "";
        if (state != State.Driving)
        {
            reason = state == State.OnStand ? "машина уже на стенде" : "подождите, стенд занят";
            return false;
        }
        if (DistanceToStand > returnRadius)
        {
            reason = "до стенда " + DistanceToStand.ToString("0") + " м — подъедьте ближе " + returnRadius.ToString("0") + " м";
            return false;
        }
        if (drive != null && Mathf.Abs(drive.Speed) > returnMaxSpeed)
        {
            reason = "сначала остановитесь";
            return false;
        }

        // Ставим машину на дорожки в позу стенда и поднимаем.
        if (drive != null)
        {
            drive.SetDriving(false);
            drive.Teleport(LoweredPosition(), standAnchor.rotation);
        }
        state = State.Raising;
        return true;
    }

    private Vector3 LoweredPosition()
    {
        return standAnchor.position - standAnchor.up * liftHeight;
    }

    private void Start()
    {
        if (drive != null) drive.SetDriving(false);
        progress = 0f;
        ApplyJacks();
    }

    private void FixedUpdate()
    {
        if (state != State.Lowering && state != State.Raising) return;
        float step = Time.fixedDeltaTime / Mathf.Max(0.05f, moveTime);
        progress = Mathf.Clamp01(progress + (state == State.Lowering ? step : -step));
        ApplyJacks();

        // Машина лежит на домкратах — идёт вниз/вверх вместе с ними.
        Rigidbody body = drive != null ? drive.GetComponent<Rigidbody>() : null;
        if (body != null && standAnchor != null)
        {
            body.MovePosition(Vector3.Lerp(standAnchor.position, LoweredPosition(), progress));
            body.MoveRotation(standAnchor.rotation);
        }

        if (state == State.Lowering && progress >= 1f)
        {
            state = State.Driving;
            if (drive != null) drive.SetDriving(true);
        }
        else if (state == State.Raising && progress <= 0f)
        {
            state = State.OnStand;
        }
    }

    // Высота домкратов: верх касается балки моста, пока машина на них; потом — ниже, до плиты.
    private void ApplyJacks()
    {
        if (jacks == null) return;
        float h = Mathf.Lerp(jackHeight, jackRetracted, Mathf.SmoothStep(0f, 1f, progress));
        for (int i = 0; i < jacks.Length; i++)
        {
            if (jacks[i] == null) continue;
            Vector3 s = jacks[i].localScale;
            s.y = h;
            jacks[i].localScale = s;
        }
    }
}
