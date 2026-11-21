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
    private GUIStyle gearStyle, speedStyle, smallStyle, chipStyle;
    private Texture2D pixel;   // 1×1 белая текстура для полосок и индикаторов панели
    private string message = "";
    private float messageUntil;

    public MechanismModel Model { get { return model; } }

    public override string MachineType { get { return "mechanism"; } }
    public override float ToolValue { get { return model != null ? model.rpm : 0f; } }
    public override string ToolLabel { get { return ""; } }   // обороты — в правой панели, в левой не дублируем

    // Левая панель (ConstructionManager): только клавиши, коротко.
    public override string ControlsHelp
    {
        get
        {
            return "W / S — газ / тормоз,   A / D — руль\n" +
                   KeyName(clutchKey) + " — сцепление,   " + KeyName(handbrakeKey) + " — ручник\n" +
                   "R / F — передача ↑ / ↓,   N — нейтраль,   " + reverseKey + " — задний\n" +
                   diffLockKey + " — блок. дифф.,   " + KeyName(resetKey) + " — на колёса\n" +
                   standKey + " — на стенд,   " + fallbackKey + " — физика / кинематика\n" +
                   "T — прозрачность,   M — замедленный показ";
        }
    }

    // Под клавишами — только состояние стенда и короткие сообщения («нельзя…»).
    public override string StatusText
    {
        get
        {
            if (model == null) return "";
            string text = mount != null && mount.Current != MechanismStandMount.State.Driving
                ? ModeName(mount.Current) + (mount.OnStand ? " — включите передачу, чтобы съехать" : "")
                : "";
            if (Time.time < messageUntil) text += (text.Length > 0 ? "\n" : "") + message;
            return text;
        }
    }

    private static string KeyName(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.LeftControl: return "Ctrl";
            case KeyCode.Space: return "Space";
            case KeyCode.Backspace: return "Backspace";
            default: return key.ToString();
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
            return Name(model.gear) + "→" + Name(model.selectedGear);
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
                Say("вождение: " + (drive.KinematicFallback ? "кинематика" : "физика"));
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

    // Правая нижняя панель: передача, скорость, обороты, педали и индикаторы (ручник, блокировка, режим).
    private void OnGUI()
    {
        if (!isControlled || model == null) return;
        if (gearStyle == null)
        {
            gearStyle = new GUIStyle(GUI.skin.label) { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            speedStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            chipStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            chipStyle.normal.textColor = Color.white;
        }
        if (pixel == null)
        {
            pixel = new Texture2D(1, 1);
            pixel.SetPixel(0, 0, Color.white);
            pixel.Apply();
        }

        const float W = 250f, H = 168f, pad = 10f;
        Rect box = new Rect(Screen.width - W - 8f, Screen.height - H - 8f, W, H);
        GUI.Box(box, GUIContent.none);
        float x = box.x + pad, y = box.y + pad, inner = W - 2f * pad;

        // Передача (с ходом рычага «3→4») и скорость с оборотами.
        GUI.color = model.grinding ? new Color(1f, 0.45f, 0.35f) : Color.white;
        GUI.Label(new Rect(x, y, 70f, 52f), LeverText, gearStyle);
        GUI.color = Color.white;
        float kmh = drive != null ? Mathf.Abs(drive.Speed) * 3.6f : 0f;
        GUI.Label(new Rect(x + 78f, y + 2f, inner - 78f, 28f), kmh.ToString("0") + " км/ч", speedStyle);
        GUI.Label(new Rect(x + 78f, y + 30f, inner - 78f, 18f), model.rpm.ToString("0") + " об/мин" + (model.grinding ? "   хруст!" : ""), smallStyle);
        y += 56f;
        float rpmShare = Mathf.Clamp01(model.rpm / Mathf.Max(1f, model.MaxRpm));
        Bar(new Rect(x, y, inner, 5f), rpmShare, rpmShare > 0.9f ? new Color(0.95f, 0.3f, 0.25f) : new Color(0.9f, 0.9f, 0.9f));
        y += 13f;

        // Педали.
        Pedal(x, ref y, inner, "Газ", model.throttle, new Color(0.35f, 0.85f, 0.4f));
        Pedal(x, ref y, inner, "Тормоз", model.brakePedal, new Color(0.95f, 0.35f, 0.3f));
        Pedal(x, ref y, inner, "Сцепл.", model.clutchPedal, new Color(0.4f, 0.65f, 1f));
        y += 4f;

        // Индикаторы.
        float cw = (inner - 8f) / 3f;
        Chip(new Rect(x, y, cw, 20f), "РУЧНИК", model.handbrake, new Color(0.85f, 0.2f, 0.2f));
        Chip(new Rect(x + cw + 4f, y, cw, 20f), "БЛОК ДИФФ", model.diffLocked, new Color(0.85f, 0.6f, 0.1f));
        bool kinematic = drive != null && drive.KinematicFallback;
        Chip(new Rect(x + 2f * (cw + 4f), y, cw, 20f), kinematic ? "КИНЕМАТИКА" : "ФИЗИКА", true,
             kinematic ? new Color(0.5f, 0.4f, 0.75f) : new Color(0.25f, 0.5f, 0.35f));
    }

    private void Pedal(float x, ref float y, float width, string label, float value, Color color)
    {
        GUI.Label(new Rect(x, y, 56f, 16f), label, smallStyle);
        Bar(new Rect(x + 58f, y + 4f, width - 58f, 8f), value, color);
        y += 18f;
    }

    private void Bar(Rect r, float value, Color color)
    {
        GUI.color = new Color(1f, 1f, 1f, 0.15f);
        GUI.DrawTexture(r, pixel);
        GUI.color = color;
        GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), pixel);
        GUI.color = Color.white;
    }

    private void Chip(Rect r, string text, bool on, Color color)
    {
        GUI.color = on ? color : new Color(1f, 1f, 1f, 0.12f);
        GUI.DrawTexture(r, pixel);
        GUI.color = on ? Color.white : new Color(1f, 1f, 1f, 0.45f);
        GUI.Label(r, text, chipStyle);
        GUI.color = Color.white;
    }

    private void OnDestroy()
    {
        if (pixel != null) Destroy(pixel);
    }
}
