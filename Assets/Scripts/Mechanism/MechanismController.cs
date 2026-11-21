using UnityEngine;

// ПЗ 13–16 (цифровой двойник): управление стендом «полупрозрачная машина» в 02_City.
// Игрок садится по E (MachineSeat → ConstructionManager, как в технику), камера — MachineCamera.
// Клавиши читаются только пока игрок за стендом (KeyHeld/KeyAxis из MachineBase), поэтому не мешают
// другой технике: W — газ, S — тормоз, A/D — руль, PageUp/R и PageDown/F — передача вверх/вниз, N — нейтраль,
// T — прозрачность кузова, M — замедленный показ. E (выход), F1–F3, Tab, C, Esc не заняты.
// Стенд не входит в ConstructionManager.machines, поэтому телеметрия в облако пока не уходит (отдельный заход).
public class MechanismController : MachineBase
{
    [SerializeField] private MechanismModel model;
    [SerializeField] private BodyTransparency body;
    [SerializeField] private float steerSpeed = 2f;          // как быстро руль доходит до упора, 1/с
    [SerializeField] private float cameraDistance = 6f;      // камера ближе, чем у техники: стенд маленький
    [SerializeField] private float cameraPitch = 24f;

    private bool wasControlled;
    private float savedDistance;
    private float savedPitch;
    private MachineCamera machineCamera;
    private GUIStyle bigStyle;

    public MechanismModel Model { get { return model; } }

    public override string MachineType { get { return "mechanism"; } }
    public override float ToolValue { get { return model != null ? model.rpm : 0f; } }
    public override string ToolLabel { get { return "обороты, об/мин"; } }

    public override string ControlsHelp
    {
        get
        {
            return "W — газ, S — тормоз\n" +
                   "A/D — руль (разные скорости колёс в дифференциале)\n" +
                   "PageUp / R — передача вверх, PageDown / F — вниз, N — нейтраль\n" +
                   "T — прозрачность кузова вкл/выкл\n" +
                   "M — замедленный показ вкл/выкл";
        }
    }

    public override string StatusText
    {
        get
        {
            if (model == null) return "";
            return "передача: " + GearName + "   i = " + (model.gear > 0 ? model.CurrentRatio.ToString("0.00") : "—") +
                   ", iГП = " + model.FinalDrive.ToString("0.0") + "\n" +
                   "φ коленвала: " + model.crankAngle.ToString("0") + "°   поршень 1: " + (model.pistonPosition[0] * 1000f).ToString("0") + " мм\n" +
                   "ω кардана: " + model.outputShaftOmega.ToString("0.0") + " рад/с\n" +
                   "колесо Л: " + model.wheelOmegaLeft.ToString("0.0") + "   П: " + model.wheelOmegaRight.ToString("0.0") + " рад/с\n" +
                   "кузов: " + (body != null && body.IsTransparent ? "прозрачный" : "непрозрачный") +
                   (model.useSlowMotion ? "   показ замедлен" : "");
        }
    }

    private string GearName { get { return model == null || model.gear == 0 ? "N" : model.gear.ToString(); } }

    public void Configure(MechanismModel m, BodyTransparency b)
    {
        model = m;
        body = b;
    }

    private void Update()
    {
        if (model == null) return;

        if (isControlled != wasControlled) OnControlChanged(isControlled);

        if (isControlled)
        {
            if (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.R)) model.ShiftUp();
            if (Input.GetKeyDown(KeyCode.PageDown) || Input.GetKeyDown(KeyCode.F)) model.ShiftDown();
            if (Input.GetKeyDown(KeyCode.N)) model.SetNeutral();
            if (Input.GetKeyDown(KeyCode.T) && body != null) body.Toggle();
            if (Input.GetKeyDown(KeyCode.M)) model.useSlowMotion = !model.useSlowMotion;
        }

        model.throttle = KeyHeld(KeyCode.W) ? 1f : 0f;
        model.brake = KeyHeld(KeyCode.S);
        model.steer = Mathf.MoveTowards(model.steer, KeyAxis(KeyCode.D, KeyCode.A), steerSpeed * Time.deltaTime);
        model.Step(Time.deltaTime);
    }

    // Камера техники по умолчанию далеко — пока игрок у стенда, придвигаем её, при выходе возвращаем.
    private void OnControlChanged(bool controlled)
    {
        wasControlled = controlled;
        if (machineCamera == null) machineCamera = FindObjectOfType<MachineCamera>(true);
        if (machineCamera == null) return;
        if (controlled)
        {
            savedDistance = machineCamera.distance;
            savedPitch = machineCamera.pitch;
            machineCamera.distance = cameraDistance;
            machineCamera.pitch = cameraPitch;
        }
        else
        {
            machineCamera.distance = savedDistance;
            machineCamera.pitch = savedPitch;
        }
    }

    // Крупно — передача и обороты (справа внизу: сверху справа пишет CloudClient), подробности — в панели ConstructionManager.
    private void OnGUI()
    {
        if (!isControlled || model == null) return;
        if (bigStyle == null)
        {
            bigStyle = new GUIStyle(GUI.skin.label);
            bigStyle.fontSize = 22;
            bigStyle.fontStyle = FontStyle.Bold;
            bigStyle.alignment = TextAnchor.MiddleCenter;
        }
        Rect box = new Rect(Screen.width - 230f, Screen.height - 92f, 222f, 84f);
        GUI.Box(box, "Стенд: двигатель и трансмиссия");
        GUI.Label(new Rect(box.x, box.y + 22f, box.width, 30f), "Передача  " + GearName, bigStyle);
        GUI.Label(new Rect(box.x, box.y + 50f, box.width, 30f), model.rpm.ToString("0") + " об/мин", bigStyle);
    }
}
