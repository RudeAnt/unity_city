using UnityEngine;

// ПЗ 12–16: бульдозер. W/S — вперёд/назад, A/D — поворот, R/F — поднять/опустить отвал.
// Опущенный отвал (набор Box-коллайдеров) сгребает перед собой песок, камни и кирпичи.
public class BulldozerController : TrackedMachine
{
    [Header("Отвал")]
    public Transform bladePivot;
    public float bladeMaxHeight = 1.1f;
    public float bladeSpeed = 0.8f;       // м/с

    private Vector3 bladeBasePosition;
    private float bladeHeight;

    public override string MachineType { get { return "bulldozer"; } }
    public override float ToolValue { get { return bladeHeight; } }
    public override string ToolLabel { get { return "отвал, м"; } }

    public override string ControlsHelp
    {
        get { return "W/S — вперёд/назад\nA/D — поворот\nR/F — отвал вверх/вниз"; }
    }

    protected override void Awake()
    {
        base.Awake();
        if (bladePivot != null) bladeBasePosition = bladePivot.localPosition;
    }

    private void FixedUpdate()
    {
        DriveTracks(KeyAxis(KeyCode.W, KeyCode.S), KeyAxis(KeyCode.D, KeyCode.A));

        if (bladePivot != null)
        {
            float lift = KeyAxis(KeyCode.R, KeyCode.F);
            if (lift != 0f)
            {
                bladeHeight = Mathf.Clamp(bladeHeight + lift * bladeSpeed * Time.fixedDeltaTime, 0f, bladeMaxHeight);
                bladePivot.localPosition = bladeBasePosition + Vector3.up * bladeHeight;
            }
        }
    }
}
