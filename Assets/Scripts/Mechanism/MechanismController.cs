using UnityEngine;

// ПЗ 13–16 (цифровой двойник): управление «полупрозрачной машиной» в 02_City (стенд и поездка).
// Игрок садится по E (MachineSeat → ConstructionManager, как в технику), камера — MachineCamera сзади-сверху.
// Клавиши читаются только пока игрок в машине (KeyHeld/KeyAxis из MachineBase и проверка isControlled),
// поэтому не мешают другой технике: W — газ, S — тормоз, A/D — руль, PageUp/R и PageDown/F — передача
// вверх/вниз, N — нейтраль, X — задний ход, B — заехать на стенд, T — прозрачность, M — замедленный показ.
// E (выход), F1–F3, Tab, C, Esc не заняты. Включённая передача снимает машину с домкратов (MechanismStandMount),
// дальше она едет по ωЛ/ωП модели (MechanismDrive). Не управляют — нейтраль и тормоз: машина стоит.
// Машина не входит в ConstructionManager.machines, поэтому телеметрия в облако пока не уходит (отдельный заход).
public class MechanismController : MachineBase
{
    [SerializeField] private MechanismModel model;
    [SerializeField] private BodyTransparency body;
    [SerializeField] private MechanismDrive drive;
    [SerializeField] private MechanismStandMount mount;
    [SerializeField] private float steerSpeed = 2f;          // как быстро руль доходит до упора, 1/с
    [SerializeField] private float highSpeedSteer = 0.35f;   // доля руля на максимальной скорости (чтобы не крутиться волчком)
    [SerializeField] private float reverseMaxSpeed = 0.5f;   // задний ход включается только почти на месте, м/с
    [SerializeField] private float cameraDistance = 7f;      // третье лицо сзади-сверху: виден механизм под кузовом
    [SerializeField] private float cameraPitch = 24f;
    [SerializeField] private float messageTime = 2.5f;       // сколько секунд держится подсказка «нельзя»
    [SerializeField] private KeyCode reverseKey = KeyCode.X;
    [SerializeField] private KeyCode standKey = KeyCode.B;

    private bool wasControlled;
    private float savedDistance;
    private float savedPitch;
    private MachineCamera machineCamera;
    private GUIStyle bigStyle;
    private string message = "";
    private float messageUntil;

    public MechanismModel Model { get { return model; } }

    public override string MachineType { get { return "mechanism"; } }
    public override float ToolValue { get { return model != null ? model.rpm : 0f; } }
    public override string ToolLabel { get { return "обороты, об/мин"; } }

    public override string ControlsHelp
    {
        get
        {
            return "W — газ, S — тормоз (плавно до остановки)\n" +
                   "A/D — руль (разные скорости колёс в дифференциале)\n" +
                   "PageUp / R — передача вверх, PageDown / F — вниз, N — нейтраль\n" +
                   reverseKey + " — задний ход вкл/выкл (почти на месте)\n" +
                   "передача на стенде — съезд с домкратов\n" +
                   standKey + " — заехать на стенд (рядом с постаментом)\n" +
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
                   DriveText +
                   "кузов: " + (body != null && body.IsTransparent ? "прозрачный" : "непрозрачный") +
                   (model.useSlowMotion ? "   показ замедлен" : "");
        }
    }

    private string GearName
    {
        get { return model == null || model.gear == 0 ? "N" : (model.gear < 0 ? "R" : model.gear.ToString()); }
    }

    // Строки о поездке: скорость, vЛ/vП (с масштабом оборотов k) и рыскание, режим стенда.
    private string DriveText
    {
        get
        {
            if (drive == null) return "";
            string mode = mount == null ? "" : ModeName(mount.Current);
            string text = "v = " + (drive.Speed * 3.6f).ToString("0") + " км/ч   vЛ = " + drive.LeftSpeed.ToString("0.0") +
                          ", vП = " + drive.RightSpeed.ToString("0.0") + " м/с (k = " + drive.SpeedScale.ToString("0.00") + ")\n" +
                          "ψ' = (vП − vЛ) / B = " + drive.YawRate.ToString("0.0") + " °/с   " + mode +
                          (drive.Blocked ? "   ПРЕПЯТСТВИЕ" : "") + "\n";
            if (Time.time < messageUntil) text += message + "\n";
            return text;
        }
    }

    private static string ModeName(MechanismStandMount.State state)
    {
        switch (state)
        {
            case MechanismStandMount.State.OnStand: return "на стенде";
            case MechanismStandMount.State.Lowering: return "съезд с домкратов";
            case MechanismStandMount.State.Raising: return "заезд на стенд";
            default: return "в пути";
        }
    }

    public void Configure(MechanismModel m, BodyTransparency b, MechanismDrive d, MechanismStandMount s)
    {
        model = m;
        body = b;
        drive = d;
        mount = s;
    }

    private void Say(string text)
    {
        message = text;
        messageUntil = Time.time + messageTime;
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
            if (Input.GetKeyDown(reverseKey)) ToggleReverse();
            if (Input.GetKeyDown(standKey) && mount != null)
            {
                string reason;
                if (mount.ReturnToStand(out reason)) model.SetNeutral();
                else Say(reason);
            }
            // Включили передачу на стенде — домкраты убираются, машина встаёт на колёса.
            if (model.gear != 0 && mount != null && mount.OnStand) mount.Lower();
        }

        model.throttle = KeyHeld(KeyCode.W) ? 1f : 0f;
        model.brake = !isControlled || KeyHeld(KeyCode.S);
        float speedShare = drive != null ? Mathf.Clamp01(Mathf.Abs(drive.Speed) / drive.MaxSpeed) : 0f;
        float steerLimit = Mathf.Lerp(1f, highSpeedSteer, speedShare);
        model.steer = Mathf.MoveTowards(model.steer, KeyAxis(KeyCode.D, KeyCode.A) * steerLimit, steerSpeed * Time.deltaTime);
        model.Step(Time.deltaTime);
    }

    private void ToggleReverse()
    {
        if (model.gear < 0)
        {
            model.SetNeutral();
            return;
        }
        if (drive != null && Mathf.Abs(drive.Speed) > reverseMaxSpeed)
        {
            Say("задний ход — только после остановки (S)");
            return;
        }
        model.SetReverse();
    }

    // Камера техники по умолчанию далеко — пока игрок у стенда, придвигаем её, при выходе возвращаем.
    private void OnControlChanged(bool controlled)
    {
        wasControlled = controlled;
        if (!controlled && model != null) model.SetNeutral();   // вышли — машина на нейтрали и на тормозе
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
        Rect box = new Rect(Screen.width - 230f, Screen.height - 120f, 222f, 112f);
        GUI.Box(box, "Машина: двигатель и трансмиссия");
        GUI.Label(new Rect(box.x, box.y + 22f, box.width, 30f), "Передача  " + GearName, bigStyle);
        GUI.Label(new Rect(box.x, box.y + 50f, box.width, 30f), model.rpm.ToString("0") + " об/мин", bigStyle);
        float kmh = drive != null ? Mathf.Abs(drive.Speed) * 3.6f : 0f;
        GUI.Label(new Rect(box.x, box.y + 78f, box.width, 30f), kmh.ToString("0") + " км/ч", bigStyle);
    }
}
