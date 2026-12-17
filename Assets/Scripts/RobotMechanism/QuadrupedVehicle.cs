using UnityEngine;

// Управляемый четвероногий робот-шагоход БМШ-4 (садится игрок по E через VehicleEntryTrigger / SiteVehicleManager).
// Объединяет кинематическую модель (QuadrupedKinematicsModel), 4 многозвенные лапы (QuadrupedLegRig),
// внутреннюю силовую установку (мотор, редуктор, гидронасос с поршнями и клапанами, зубчатые ремни, гироскоп),
// поясничный шарнир с боковыми мышцами, шею-голову с LiDAR и прозрачный/скрытый кожух (T).
// На стенде стоит на центральном домкрате и показывает демо-анимации даже без водителя;
// при движении W/S в режимах 1 или 2 автоматически спускается со стенда и идёт по дороге и рельефу стройплощадки.
[RequireComponent(typeof(Rigidbody))]
public class QuadrupedVehicle : ConstructionVehicle
{
    [Header("Модель и кожух")]
    public QuadrupedKinematicsModel model;
    public ShellOpacityController shell;
    public QuadrupedLegRig[] legs;           // FL, FR, RL, RR

    [Header("Узлы корпуса и силовой установки")]
    public Transform bodyPivot;              // наклон/присед всего корпуса
    public Transform rearSpinePivot;         // поворотный поясничный шарнир (задняя секция)
    public Transform headYawPivot;
    public Transform headPitchPivot;
    public Transform lidarRotor;

    public Transform motorRotor;
    public Transform coolingTurbine;
    public Transform stage1Gear;
    public Transform spineShaft;
    public Transform[] differentialGears;
    public ToothedBeltVisual frontBelt;
    public ToothedBeltVisual rearBelt;

    public Transform pumpCrank;
    public Transform pistonLeft;
    public Transform pistonRight;
    public Transform conRodLeft;
    public Transform conRodRight;
    public Transform valveLeft;
    public Transform valveRight;
    public Transform valveSpringLeft;
    public Transform valveSpringRight;
    public Transform gyroOuterGimbal;
    public Transform gyroInnerGimbal;
    public Transform gyroFlywheel;

    public BiomechanicalMuscleVisual spineMuscleLeft;
    public BiomechanicalMuscleVisual spineMuscleRight;
    public TelescopicActuatorVisual neckActuator;

    [Header("Стенд")]
    public Transform standJackPost;
    public Vector3 standAnchorPos;
    public float standAnchorYaw;
    public float standDeckY = 0.14f;

    private Rigidbody body;
    private float yaw;
    private Vector3 groundUp = Vector3.up;
    private float jackRatio = 1f;            // 1 = на домкрате, 0 = опущен на ноги
    private bool wasDriverInside;
    private float pistonLeftBaseY, pistonRightBaseY, valveLeftBaseY, valveRightBaseY;
    private bool baseCaptured;
    private GUIStyle panelTitle, panelText;
    private Texture2D panelBg, barFill, barTrack;

    public override string ControlsSummary
    {
        get
        {
            return "W/S — шаг вперёд/назад (Shift — быстрее),  A/D — поворот\n" +
                   "R/F — выше / присесть\n" +
                   "1 / 2 / 3 — Рысь / Шаг / Демо на стенде\n" +
                   "T — прозрачность кожуха,  M — замедление ×0.25,  B — на стенд";
        }
    }

    public override string StatusLine
    {
        get
        {
            if (model == null) return "";
            return "режим: " + model.ModeName +
                   "\nмотор: " + model.motorRPM.ToString("0") + " об/мин, клиренс: " + (model.currentHeight * 100f).ToString("0") + " см" +
                   "\nкожух (T): " + (shell != null ? shell.ModeLabel : "—") + (model.slowMotion ? "  [SLOW-MO]" : "");
        }
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        yaw = transform.eulerAngles.y;
        CaptureBases();
    }

    private void CaptureBases()
    {
        if (baseCaptured) return;
        baseCaptured = true;
        if (pistonLeft != null) pistonLeftBaseY = pistonLeft.localPosition.y;
        if (pistonRight != null) pistonRightBaseY = pistonRight.localPosition.y;
        if (valveLeft != null) valveLeftBaseY = valveLeft.localPosition.y;
        if (valveRight != null) valveRightBaseY = valveRight.localPosition.y;
    }

    private void OnDestroy()
    {
        if (panelBg != null) Destroy(panelBg);
        if (barFill != null) Destroy(barFill);
        if (barTrack != null) Destroy(barTrack);
    }

    private void Update()
    {
        if (isDriverInside != wasDriverInside)
        {
            wasDriverInside = isDriverInside;
            SiteVehicleManager mgr = FindObjectOfType<SiteVehicleManager>();
            if (mgr != null && mgr.orbitCamera != null)
            {
                if (isDriverInside)
                {
                    mgr.orbitCamera.minDistance = 1.4f;
                    mgr.orbitCamera.distance = 4.2f;
                    mgr.orbitCamera.pitch = 20f;
                }
                else
                {
                    mgr.orbitCamera.minDistance = 4f;
                    mgr.orbitCamera.distance = 16f;
                    mgr.orbitCamera.pitch = 28f;
                }
            }
        }
        if (!isDriverInside) return;

        if (Input.GetKeyDown(KeyCode.Alpha1)) SwitchMode(QuadrupedKinematicsModel.GaitMode.Trot);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SwitchMode(QuadrupedKinematicsModel.GaitMode.Walk);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SwitchMode(QuadrupedKinematicsModel.GaitMode.StandDemo);
        if (Input.GetKeyDown(KeyCode.T) && shell != null) shell.CycleMode();
        if (Input.GetKeyDown(KeyCode.M) && model != null) model.slowMotion = !model.slowMotion;
        if (Input.GetKeyDown(KeyCode.B)) ReturnToStand();
    }

    private void SwitchMode(QuadrupedKinematicsModel.GaitMode next)
    {
        if (model == null) return;
        model.mode = next;
        if (next == QuadrupedKinematicsModel.GaitMode.StandDemo && model.mountedOnStand) jackRatio = 1f;
    }

    private void ReturnToStand()
    {
        if (model == null) return;
        model.mountedOnStand = true;
        model.mode = QuadrupedKinematicsModel.GaitMode.StandDemo;
        model.forwardSpeed = 0f;
        model.turnRateDeg = 0f;
        yaw = standAnchorYaw;
        groundUp = Vector3.up;
        body.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        body.MovePosition(standAnchorPos);
    }

    private void FixedUpdate()
    {
        if (model == null) return;
        CaptureBases();

        float dt = Time.fixedDeltaTime;
        float drive = ReadAxis(KeyCode.W, KeyCode.S);
        float turn = ReadAxis(KeyCode.D, KeyCode.A);
        float crouch = ReadAxis(KeyCode.R, KeyCode.F);
        bool sprint = IsKeyHeld(KeyCode.LeftShift) || IsKeyHeld(KeyCode.RightShift);

        // Если водитель нажал движение в демо-режиме — автоматически переключаемся на Рысь и сходим со стенда
        if (isDriverInside && (Mathf.Abs(drive) > 0.05f || Mathf.Abs(turn) > 0.05f))
        {
            if (model.mode == QuadrupedKinematicsModel.GaitMode.StandDemo) model.mode = QuadrupedKinematicsModel.GaitMode.Trot;
            model.mountedOnStand = false;
        }

        model.StepSimulation(dt, drive, turn, crouch, sprint);

        // Плавная анимация домкрата стенда
        float targetJack = (model.mountedOnStand && model.mode == QuadrupedKinematicsModel.GaitMode.StandDemo) ? 1f : 0f;
        jackRatio = Mathf.MoveTowards(jackRatio, targetJack, 2.5f * dt);
        if (standJackPost != null) standJackPost.localScale = new Vector3(1f, Mathf.Lerp(0.18f, 1f, jackRatio), 1f);

        // Перемещение робота по земле (когда сошёл со стенда)
        float scaledDt = dt * (model.slowMotion ? 0.25f : 1f);
        if (!model.mountedOnStand)
        {
            yaw += model.turnRateDeg * scaledDt;
            Vector3 pos = body.position;
            Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            pos += heading * (model.forwardSpeed * scaledDt);
            pos.x = Mathf.Clamp(pos.x, -42f, 42f);
            pos.z = Mathf.Clamp(pos.z, -63f, 35f);

            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            SampleGroundPose(ref pos, yawRot, dt);
            body.MoveRotation(Quaternion.FromToRotation(Vector3.up, groundUp) * yawRot);
            body.MovePosition(pos);
        }
        else
        {
            body.MoveRotation(Quaternion.Euler(0f, standAnchorYaw, 0f));
            body.MovePosition(standAnchorPos + Vector3.up * (jackRatio * 0.14f));
        }

        ApplyMechanismVisuals();
    }

    private void SampleGroundPose(ref Vector3 pos, Quaternion yawRot, float dt)
    {
        Vector3 fwd = yawRot * Vector3.forward;
        Vector3 right = yawRot * Vector3.right;
        float hF = RaycastGround(pos + fwd * 0.7f, pos.y);
        float hB = RaycastGround(pos - fwd * 0.7f, pos.y);
        float hL = RaycastGround(pos - right * 0.35f, pos.y);
        float hR = RaycastGround(pos + right * 0.35f, pos.y);

        Vector3 along = fwd * 1.4f + Vector3.up * (hF - hB);
        Vector3 across = right * 0.7f + Vector3.up * (hR - hL);
        Vector3 targetUp = Vector3.Cross(along, across).normalized;
        if (targetUp.y < 0f) targetUp = -targetUp;
        float tilt = Vector3.Angle(Vector3.up, targetUp);
        if (tilt > 24f) targetUp = Vector3.Slerp(Vector3.up, targetUp, 24f / tilt);

        float targetY = (hF + hB + hL + hR) * 0.25f;
        float k = 1f - Mathf.Exp(-9f * dt);
        pos.y = Mathf.Lerp(pos.y, targetY, k);
        groundUp = Vector3.Slerp(groundUp, targetUp, k).normalized;
    }

    private float RaycastGround(Vector3 xz, float fallback)
    {
        float terrainH = SiteTerrainSurface.SampleGround(xz, float.NaN);
        if (!float.IsNaN(terrainH)) return terrainH;
        int mask = ~(1 << SitePhysicsLayers.Get(SitePhysicsLayers.Machine));
        RaycastHit hit;
        if (Physics.Raycast(new Vector3(xz.x, fallback + 2.5f, xz.z), Vector3.down, out hit, 6f, mask, QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return 0f;
    }

    private void ApplyMechanismVisuals()
    {
        if (bodyPivot != null)
        {
            bodyPivot.localPosition = new Vector3(0f, model.currentHeight, 0f);
            bodyPivot.localRotation = Quaternion.Euler(model.torsoPitchDeg, 0f, model.torsoRollDeg);
        }
        if (rearSpinePivot != null) rearSpinePivot.localRotation = Quaternion.Euler(0f, model.spineYawDeg, 0f);
        if (headYawPivot != null) headYawPivot.localRotation = Quaternion.Euler(0f, model.headYawDeg, 0f);
        if (headPitchPivot != null) headPitchPivot.localRotation = Quaternion.Euler(model.headPitchDeg, 0f, 0f);
        if (lidarRotor != null) lidarRotor.localRotation = Quaternion.Euler(0f, model.lidarDeg, 0f);

        // Мотор, редуктор, валы и ремни
        if (motorRotor != null) motorRotor.localRotation = Quaternion.Euler(0f, 0f, model.motorDeg);
        if (coolingTurbine != null) coolingTurbine.localRotation = Quaternion.Euler(0f, 0f, -model.motorDeg * 1.2f);
        if (stage1Gear != null) stage1Gear.localRotation = Quaternion.Euler(0f, 0f, model.stage1Deg);
        if (spineShaft != null) spineShaft.localRotation = Quaternion.Euler(0f, 0f, model.spineShaftDeg);
        if (frontBelt != null) frontBelt.SetBeltTravel(model.beltTravelMeters);
        if (rearBelt != null) rearBelt.SetBeltTravel(model.beltTravelMeters);
        if (differentialGears != null)
        {
            for (int i = 0; i < differentialGears.Length; i++)
                if (differentialGears[i] != null) differentialGears[i].localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * model.spineShaftDeg * 1.5f);
        }

        // Двухцилиндровый кривошипно-шатунный гидронасос и клапанный механизм
        if (pumpCrank != null) pumpCrank.localRotation = Quaternion.Euler(0f, 0f, model.pumpCrankDeg);
        if (pistonLeft != null) pistonLeft.localPosition = new Vector3(pistonLeft.localPosition.x, pistonLeftBaseY + model.pistonLeftOffset, pistonLeft.localPosition.z);
        if (pistonRight != null) pistonRight.localPosition = new Vector3(pistonRight.localPosition.x, pistonRightBaseY + model.pistonRightOffset, pistonRight.localPosition.z);

        float crankRad = model.pumpCrankDeg * Mathf.Deg2Rad;
        float rodTiltL = -Mathf.Asin(Mathf.Clamp((model.pumpEccentric * Mathf.Sin(crankRad)) / model.pumpConRod, -0.95f, 0.95f)) * Mathf.Rad2Deg;
        float rodTiltR = -Mathf.Asin(Mathf.Clamp((model.pumpEccentric * Mathf.Sin(crankRad + Mathf.PI)) / model.pumpConRod, -0.95f, 0.95f)) * Mathf.Rad2Deg;
        if (conRodLeft != null) conRodLeft.localRotation = Quaternion.Euler(0f, 0f, rodTiltL);
        if (conRodRight != null) conRodRight.localRotation = Quaternion.Euler(0f, 0f, rodTiltR);

        if (valveLeft != null) valveLeft.localPosition = new Vector3(valveLeft.localPosition.x, valveLeftBaseY - model.valveLeftLift, valveLeft.localPosition.z);
        if (valveRight != null) valveRight.localPosition = new Vector3(valveRight.localPosition.x, valveRightBaseY - model.valveRightLift, valveRight.localPosition.z);
        if (valveSpringLeft != null) valveSpringLeft.localScale = new Vector3(1f, 1f - model.valveLeftLift * 14f, 1f);
        if (valveSpringRight != null) valveSpringRight.localScale = new Vector3(1f, 1f - model.valveRightLift * 14f, 1f);

        // Двухосевой гироскопический стабилизатор
        if (gyroOuterGimbal != null) gyroOuterGimbal.localRotation = Quaternion.Euler(model.gyroGimbalPitchDeg, 0f, 0f);
        if (gyroInnerGimbal != null) gyroInnerGimbal.localRotation = Quaternion.Euler(0f, 0f, model.gyroGimbalRollDeg);
        if (gyroFlywheel != null) gyroFlywheel.localRotation = Quaternion.Euler(0f, model.gyroSpinDeg, 0f);

        // Четыре лапы
        if (legs != null)
        {
            for (int i = 0; i < legs.Length && i < 4; i++)
                if (legs[i] != null) legs[i].ApplyPose(model.GetLeg(i), model.motorDeg);
        }

        // Боковые мышцы поясницы и гидропривод шеи (после поворота позвоночника и головы)
        if (spineMuscleLeft != null) spineMuscleLeft.UpdateMuscle(Mathf.Clamp01(-model.spineYawDeg / 14f));
        if (spineMuscleRight != null) spineMuscleRight.UpdateMuscle(Mathf.Clamp01(model.spineYawDeg / 14f));
        if (neckActuator != null) neckActuator.UpdateActuator();
    }

    // Правая панель телеметрии в реальном времени: обороты, сокращение мышц, сжатие пружин каждой лапы
    private void OnGUI()
    {
        if (!isDriverInside || model == null) return;
        if (panelBg == null)
        {
            panelBg = Tex(new Color(0.05f, 0.07f, 0.11f, 0.76f));
            barTrack = Tex(new Color(0.18f, 0.22f, 0.28f, 0.9f));
            barFill = Tex(new Color(0.95f, 0.50f, 0.14f, 0.95f));
            panelTitle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            panelTitle.normal.textColor = new Color(0.45f, 0.85f, 1f);
            panelText = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            panelText.normal.textColor = Color.white;
        }

        float w = 276f, h = 232f;
        float x = Screen.width - w - 12f, y = 12f;
        GUI.DrawTexture(new Rect(x, y, w, h), panelBg);
        GUI.Label(new Rect(x + 12f, y + 8f, w - 24f, 22f), "Телеметрия узлов БМШ-4", panelTitle);

        float beltSpeed = (model.motorRPM / 60f) * Mathf.Abs(model.stage1Ratio * model.stage2Ratio) * 2f * Mathf.PI * 0.062f;
        string info = "Мотор: " + model.motorRPM.ToString("0") + " об/мин   Редуктор: 1:5.6" +
                      "\nРемень: " + beltSpeed.ToString("0.00") + " м/с   Насос: " + (model.pumpCrankDeg).ToString("0") + "°" +
                      "\nГироскоп: P " + model.gyroGimbalPitchDeg.ToString("+0.0;-0.0") + "° / R " + model.gyroGimbalRollDeg.ToString("+0.0;-0.0") + "°";
        GUI.Label(new Rect(x + 12f, y + 34f, w - 24f, 54f), info, panelText);

        string[] legNames = { "ПЛ", "ПП", "ЗЛ", "ЗП" };
        if (legs != null)
        {
            for (int i = 0; i < 4 && i < legs.Length; i++)
            {
                if (legs[i] == null) continue;
                float ry = y + 96f + i * 32f;
                float mus = legs[i].AverageMuscleContraction;
                float spr = Mathf.Clamp01(legs[i].CurrentSpringCompression / 0.075f);
                GUI.Label(new Rect(x + 12f, ry, 28f, 20f), legNames[i], panelText);

                GUI.Label(new Rect(x + 42f, ry - 2f, 95f, 16f), "мышцы " + (mus * 100f).ToString("0") + "%", panelText);
                GUI.DrawTexture(new Rect(x + 42f, ry + 15f, 100f, 6f), barTrack);
                GUI.DrawTexture(new Rect(x + 42f, ry + 15f, 100f * mus, 6f), barFill);

                GUI.Label(new Rect(x + 154f, ry - 2f, 110f, 16f), "аморт. " + (legs[i].CurrentSpringCompression * 1000f).ToString("0") + " мм", panelText);
                GUI.DrawTexture(new Rect(x + 154f, ry + 15f, 106f, 6f), barTrack);
                GUI.DrawTexture(new Rect(x + 154f, ry + 15f, 106f * spr, 6f), barFill);
            }
        }
    }

    private static Texture2D Tex(Color c)
    {
        Texture2D t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
