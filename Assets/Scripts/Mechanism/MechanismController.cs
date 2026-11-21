using UnityEngine;

// ПЗ 13–16 (цифровой двойник): управление «полупрозрачной машиной» в 02_City (стенд и поездка).
// Игрок садится по E (MachineSeat → ConstructionManager, как в технику), камера — MachineCamera сзади-сверху.
// Клавиши читаются только пока игрок в машине (KeyHeld/KeyAxis из MachineBase и проверка isControlled),
// поэтому не мешают другой технике: W — педаль газа, S — тормоза, Left Ctrl — педаль сцепления, Space — ручник
// (вкл/выкл), A/D — руль, PageUp/R и PageDown/F — рычаг КПП на передачу вверх/вниз, N — нейтраль, X — задний ход,
// B — заехать на стенд, T — прозрачность, M — замедленный показ, L — блокировка дифференциала, K — физика ↔
// кинематика (запасной режим), Backspace — поставить машину на колёса. E (выход), F1–F3, Tab, C, Esc не заняты.
// Руль на скорости ограничивается: к 100 км/ч — до steerAt100 от полного угла (≈9° на колёсах).
// Контроллер только выставляет входы модели (педали, руль, рычаг): шаг модели и показ — в MechanismModel.Update,
// поэтому у контроллера более ранний порядок выполнения. Включённая передача снимает машину с домкратов
// (MechanismStandMount), дальше она едет по ωЛ/ωП модели (MechanismDrive). Не управляют — нейтраль и ручник.
// Машина не входит в ConstructionManager.machines, поэтому телеметрия в облако пока не уходит (отдельный заход).
[DefaultExecutionOrder(-50)]
public class MechanismController : MachineBase
{
    [SerializeField] private MechanismModel model;
    [SerializeField] private BodyTransparency body;
    [SerializeField] private MechanismDrive drive;
    [SerializeField] private MechanismStandMount mount;
    [SerializeField] private float highSpeedSteer = 0.35f;   // доля руля на максимальной скорости (чтобы не крутиться волчком)
    [SerializeField] private float reverseMaxSpeed = 0.5f;   // задний ход включается только почти на месте, м/с
    [SerializeField] private float cameraDistance = 7f;      // третье лицо сзади-сверху: виден механизм под кузовом
    [SerializeField] private float cameraPitch = 24f;
    [SerializeField] private float messageTime = 2.5f;       // сколько секунд держится подсказка «нельзя»
    [SerializeField] private KeyCode reverseKey = KeyCode.X;
    [SerializeField] private KeyCode standKey = KeyCode.B;
    [SerializeField] private KeyCode clutchKey = KeyCode.LeftControl;
    [SerializeField] private KeyCode handbrakeKey = KeyCode.Space;
    [SerializeField] private KeyCode diffLockKey = KeyCode.L;
    [SerializeField] private KeyCode fallbackKey = KeyCode.K;
    [SerializeField] private KeyCode resetKey = KeyCode.Backspace;
    [SerializeField] private float steerAt100 = 0.3f;        // физика: доля руля на 100 км/ч (≈9° на колёсах)

    private bool wasControlled;
    private float savedDistance;
    private float savedPitch;
    private MachineCamera machineCamera;
    private GUIStyle bigStyle;
    private GUIStyle smallStyle;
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
            return "W — газ (заслонка), S — тормоз (суппорты на всех колёсах)\n" +
                   clutchKey + " — сцепление (держать), " + handbrakeKey + " — ручник вкл/выкл\n" +
                   "A/D — руль ±" + (model != null ? model.MaxWheelTurn : 450f).ToString("0") + "° (рейка, трапеция, дифференциал)\n" +
                   "PageUp / R — передача вверх, PageDown / F — вниз, N — нейтраль\n" +
                   "без сцепления при разнице оборотов — «хруст» синхронизатора\n" +
                   reverseKey + " — задний ход вкл/выкл (почти на месте)\n" +
                   "передача на стенде — съезд с домкратов\n" +
                   standKey + " — заехать на стенд (рядом с постаментом)\n" +
                   diffLockKey + " — блокировка дифференциала, " + fallbackKey + " — физика / кинематика\n" +
                   resetKey + " — поставить на колёса (1 м над землёй, курс тот же)\n" +
                   "T — прозрачность кузова вкл/выкл\n" +
                   "M — замедленный показ вкл/выкл";
        }
    }

    public override string StatusText
    {
        get
        {
            if (model == null) return "";
            return "передача: " + GearName + "   i = " + (model.gear != 0 ? model.CurrentRatio.ToString("0.00") : "—") +
                   ", iГП = " + model.FinalDrive.ToString("0.0") + "   рычаг: " + LeverText + (model.grinding ? "   ХРУСТ" : "") + "\n" +
                   "сцепление c = " + model.clutchEngagement.ToString("0.00") + ", M = " + model.clutchTorque.ToString("0") +
                   " Н·м, пробуксовка " + model.clutchSlipRpm.ToString("0") + " об/мин   ручник: " + (model.handbrake ? "вкл" : "выкл") + "\n" +
                   "руль " + model.steeringWheelAngle.ToString("+0;-0;0") + "°, рейка " + (model.rackPosition * 1000f).ToString("+0;-0;0") +
                   " мм, колёса Л " + model.steerAngleLeft.ToString("0.0") + "° / П " + model.steerAngleRight.ToString("0.0") + "°\n" +
                   "момент на колёсах: Л " + model.wheelTorqueLeft.ToString("0") + ", П " + model.wheelTorqueRight.ToString("0") + " Н·м\n" +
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
        get { return model == null ? "N" : Name(model.gear); }
    }

    private static string Name(int g)
    {
        return g == 0 ? "N" : (g < 0 ? "R" : g.ToString());
    }

    // Рычаг: куда переключаем и включилась ли передача (рычаг дошёл до конца хода).
    private string LeverText
    {
        get
        {
            if (model == null) return "";
            if (model.selectedGear == model.gear) return Name(model.gear);
            return Name(model.gear) + " → " + Name(model.selectedGear) + " (ход рычага)";
        }
    }

    // Строки о поездке: скорость, vЛ/vП (с масштабом оборотов k) и рыскание, режим стенда.
    private string DriveText
    {
        get
        {
            if (drive == null) return "";
            string mode = mount == null ? "" : ModeName(mount.Current);
            string text = "режим: " + ModeText + "   дифференциал: " + (model.diffLocked ? "заблокирован" : "открытый") + "\n" +
                          SlipText +
                          "v = " + (drive.Speed * 3.6f).ToString("0") + " км/ч   vЛ = " + drive.LeftSpeed.ToString("0.0") +
                          ", vП = " + drive.RightSpeed.ToString("0.0") + " м/с (k = " + drive.SpeedScale.ToString("0.00") + ")\n" +
                          "ψ' = (vП − vЛ) / B = " + drive.YawRate.ToString("0.0") + " °/с   " + mode +
                          (drive.Blocked ? "   ПРЕПЯТСТВИЕ" : "") + "\n";
            if (Time.time < messageUntil) text += message + "\n";
            return text;
        }
    }

    private string ModeText
    {
        get { return drive == null || drive.KinematicFallback ? "кинематика (" + fallbackKey + ")" : "физика (" + fallbackKey + ")"; }
    }

    // Боковое (и продольное) проскальзывание шин спереди и сзади — из WheelHit (только в физике).
    private string SlipText
    {
        get
        {
            MechanismVehiclePhysics p = drive != null ? drive.VehiclePhysics : null;
            if (p == null || !p.Active) return "";
            return "скольжение шин: перед " + p.FrontSlide.ToString("0.00") + ", зад " + p.RearSlide.ToString("0.00") +
                   "   угол скольжения кузова " + p.SlipAngle.ToString("0") + "°\n";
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
            if (Input.GetKeyDown(handbrakeKey)) model.handbrake = !model.handbrake;
            if (Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.R)) model.ShiftUp();
            if (Input.GetKeyDown(KeyCode.PageDown) || Input.GetKeyDown(KeyCode.F)) model.ShiftDown();
            if (Input.GetKeyDown(KeyCode.N)) model.SetNeutral();
            if (Input.GetKeyDown(KeyCode.T) && body != null) body.Toggle();
            if (Input.GetKeyDown(KeyCode.M)) model.useSlowMotion = !model.useSlowMotion;
            if (Input.GetKeyDown(reverseKey)) ToggleReverse();
            if (Input.GetKeyDown(diffLockKey)) model.diffLocked = !model.diffLocked;
            if (Input.GetKeyDown(fallbackKey) && drive != null)
            {
                drive.SetKinematicFallback(!drive.KinematicFallback);
                Say("вождение: " + ModeText);
            }
            if (Input.GetKeyDown(resetKey) && drive != null && drive.VehiclePhysics != null && drive.VehiclePhysics.Active)
            {
                drive.VehiclePhysics.ResetUpright();
            }
            if (Input.GetKeyDown(standKey) && mount != null)
            {
                string reason;
                if (mount.ReturnToStand(out reason)) model.SetNeutral();
                else Say(reason);
            }
            // Включили передачу на стенде — домкраты убираются, машина встаёт на колёса.
            if (model.gear != 0 && mount != null && mount.OnStand) mount.Lower();
        }

        // Только входы: педали, руль и ручник двигает сама модель (MechanismModel.Update, после этого Update).
        model.throttleInput = KeyHeld(KeyCode.W) ? 1f : 0f;
        model.brakeInput = KeyHeld(KeyCode.S) ? 1f : 0f;
        model.clutchInput = KeyHeld(clutchKey) ? 1f : 0f;
        if (!isControlled) model.handbrake = true;
        float steerLimit;
        if (drive != null && !drive.KinematicFallback)
        {
            steerLimit = Mathf.Lerp(1f, steerAt100, Mathf.Clamp01(Mathf.Abs(drive.Speed) * 3.6f / 100f));
        }
        else
        {
            float speedShare = drive != null ? Mathf.Clamp01(Mathf.Abs(drive.Speed) / drive.MaxSpeed) : 0f;
            steerLimit = Mathf.Lerp(1f, highSpeedSteer, speedShare);
        }
        model.steerInput = KeyAxis(KeyCode.D, KeyCode.A) * steerLimit;
    }

    private void ToggleReverse()
    {
        if (model.selectedGear < 0)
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
        if (model != null)
        {
            // Вышли — нейтраль и ручник; сели — ручник отпущен (машина стоит на стенде).
            if (!controlled) model.SetNeutral();
            model.handbrake = !controlled;
        }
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
        if (smallStyle == null)
        {
            smallStyle = new GUIStyle(GUI.skin.label);
            smallStyle.fontSize = 13;
        }
        Rect box = new Rect(Screen.width - 338f, Screen.height - 302f, 330f, 294f);
        GUI.Box(box, "Машина: двигатель и трансмиссия");
        GUI.Label(new Rect(box.x, box.y + 22f, box.width, 30f), "Передача  " + GearName + (model.grinding ? "  ХРУСТ" : ""), bigStyle);
        GUI.Label(new Rect(box.x, box.y + 50f, box.width, 30f), model.rpm.ToString("0") + " об/мин", bigStyle);
        float kmh = drive != null ? Mathf.Abs(drive.Speed) * 3.6f : 0f;
        GUI.Label(new Rect(box.x, box.y + 78f, box.width, 30f), kmh.ToString("0") + " км/ч", bigStyle);
        float x = box.x + 10f, w = box.width - 16f, y = box.y + 110f;
        GUI.Label(new Rect(x, y, w, 20f), "Сцепление (" + clutchKey + "): c = " + (model.clutchEngagement * 100f).ToString("0") +
            "%, пробуксовка " + model.clutchSlipRpm.ToString("0") + " об/мин", smallStyle);
        GUI.Label(new Rect(x, y + 20f, w, 20f), "Ручник (" + handbrakeKey + "): " + (model.handbrake ? "ВКЛ" : "выкл") +
            "   тормоз " + (model.brakePedal * 100f).ToString("0") + "%", smallStyle);
        GUI.Label(new Rect(x, y + 40f, w, 20f), "Рычаг КПП (1 3 5 / 2 4 R): " + LeverText, smallStyle);
        GUI.Label(new Rect(x, y + 60f, w, 20f), "Руль " + model.steeringWheelAngle.ToString("+0;-0;0") + "°   колёса Л " +
            model.steerAngleLeft.ToString("0.0") + "° / П " + model.steerAngleRight.ToString("0.0") + "°", smallStyle);
        GUI.Label(new Rect(x, y + 80f, w, 20f), "Момент на колёсах: Л " + model.wheelTorqueLeft.ToString("0") + " / П " +
            model.wheelTorqueRight.ToString("0") + " Н·м", smallStyle);
        MechanismVehiclePhysics p = drive != null ? drive.VehiclePhysics : null;
        bool physical = p != null && p.Active;
        GUI.Label(new Rect(x, y + 100f, w, 20f), "Режим: " + ModeText + "   дифф. (" + diffLockKey + "): " +
            (model.diffLocked ? "БЛОК" : "открыт"), smallStyle);
        GUI.Label(new Rect(x, y + 120f, w, 20f), physical
            ? "Боковое скольжение: перед " + p.FrontSlide.ToString("0.00") + ", зад " + p.RearSlide.ToString("0.00") +
              "  (β " + p.SlipAngle.ToString("0") + "°)"
            : "Скольжение шин — только в физике", smallStyle);
        GUI.Label(new Rect(x, y + 140f, w, 20f), physical
            ? "Буксование зад: Л " + p.ForwardSlip[2].ToString("0.00") + " / П " + p.ForwardSlip[3].ToString("0.00") +
              (p.OnTerrain[2] || p.OnTerrain[3] ? "   грунт" : "   дорога")
            : "", smallStyle);
        GUI.Label(new Rect(x, y + 160f, w, 20f), handbrakeKey + " ручник, " + diffLockKey + " блок, " + fallbackKey +
            " физика/кинем., " + resetKey + " на колёса", smallStyle);
    }
}
