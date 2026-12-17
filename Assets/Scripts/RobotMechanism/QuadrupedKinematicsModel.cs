using UnityEngine;

// Кинематическая и силовая модель четвероногого биомеханического робота-шагохода БМШ-4.
// Считает:
// - 3 режима работы (Рысь / Шаг / Демо на стенде) и плавные переходы;
// - 2-звенную аналитическую обратную кинематику (IK) для всех 4 лап с учётом поворота, высоты приседа и наклона корпуса;
// - сжатие пружинных амортизаторов стоп под опорой и приседом;
// - связанную силовую установку: ротор мотора -> 2-ступенчатый зубчатый редуктор -> продольный вал ->
//   2-цилиндровый кривошипно-шатунный гидронасос (поршни и клапаны) -> зубчатые ремни -> конические дифференциалы -> гироскоп.
public class QuadrupedKinematicsModel : MonoBehaviour
{
    public enum GaitMode { Trot = 0, Walk = 1, StandDemo = 2 }

    public struct LegPose
    {
        public float hipAbductionDeg;
        public float hipPitchDeg;
        public float kneeFlexDeg;
        public float ankleLevelDeg;
        public float springCompression;   // 0..0.075 м
        public float footLift;            // высота подъёма стопы над опорной плоскостью
        public bool isStance;
        public float muscleEffort;        // 0..1 нагрузка на мышцы лапы
    }

    [Header("Геометрия шасси, м")]
    public float halfLength = 0.78f;
    public float halfWidth = 0.32f;
    public float femurLength = 0.58f;
    public float tibiaLength = 0.56f;
    public float nominalHeight = 0.92f;
    public float minHeight = 0.60f;
    public float maxHeight = 1.06f;

    [Header("Силовая установка")]
    public float motorRPM = 480f;
    public float stage1Ratio = -10f / 24f;
    public float stage2Ratio = 12f / 28f;
    public float pumpEccentric = 0.038f;
    public float pumpConRod = 0.115f;

    // Текущее состояние (читается узлами визуализации и телеметрией)
    public GaitMode mode = GaitMode.StandDemo;
    public bool slowMotion;
    public bool mountedOnStand = true;

    public float targetHeight = 0.92f;
    public float currentHeight = 0.92f;
    public float forwardSpeed;
    public float turnRateDeg;
    public float gaitPhase;

    public float spineYawDeg;
    public float torsoPitchDeg;
    public float torsoRollDeg;
    public float headYawDeg;
    public float headPitchDeg;
    public float lidarDeg;

    public float motorDeg;
    public float stage1Deg;
    public float spineShaftDeg;
    public float beltTravelMeters;
    public float pumpCrankDeg;
    public float pistonLeftOffset;
    public float pistonRightOffset;
    public float valveLeftLift;
    public float valveRightLift;
    public float gyroSpinDeg;
    public float gyroGimbalPitchDeg;
    public float gyroGimbalRollDeg;

    private float demoClock;
    private readonly LegPose[] legs = new LegPose[4]; // 0=FL, 1=FR, 2=RL, 3=RR

    public LegPose GetLeg(int index) { return legs[index]; }

    public string ModeName
    {
        get
        {
            if (mode == GaitMode.Trot) return "Рысь (Trot)";
            if (mode == GaitMode.Walk) return "Шаг (Walk)";
            return "Демо-режим на стенде";
        }
    }

    public void StepSimulation(float rawDt, float driveInput, float turnInput, float crouchInput, bool sprinting)
    {
        float dt = rawDt * (slowMotion ? 0.25f : 1f);
        demoClock += dt;

        // В демо-режиме робот циклично показывает походку, глубокий присед и стабилизацию гироскопа
        float demoStride = 0f;
        float demoCycle = Mathf.Repeat(demoClock, 12f);
        float demoHeight = nominalHeight;
        float demoPitch = 0f;
        float demoRoll = 0f;
        float demoYaw = 0f;

        if (mode == GaitMode.StandDemo)
        {
            if (demoCycle < 4.5f)
            {
                // Фаза 1: активная рысь на месте
                demoStride = 0.65f;
                demoPitch = Mathf.Sin(demoClock * 5f) * 2.5f;
            }
            else if (demoCycle < 8.5f)
            {
                // Фаза 2: глубокие приседания и прокачка гидроцилиндров и пружин
                float t = (demoCycle - 4.5f) / 4.0f;
                demoHeight = nominalHeight - 0.26f * (0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 4f));
                demoPitch = Mathf.Sin(t * Mathf.PI * 2f) * 6f;
            }
            else
            {
                // Фаза 3: работа поясничного шарнира, боковых мышц и гироскопа
                float t = (demoCycle - 8.5f) / 3.5f;
                demoRoll = Mathf.Sin(t * Mathf.PI * 2f) * 9f;
                demoPitch = Mathf.Cos(t * Mathf.PI * 2f) * 7f;
                demoYaw = Mathf.Sin(t * Mathf.PI * 2f) * 14f;
            }
            targetHeight = demoHeight;
        }
        else
        {
            targetHeight = Mathf.Clamp(targetHeight + crouchInput * 0.45f * dt, minHeight, maxHeight);
        }

        currentHeight = Mathf.MoveTowards(currentHeight, targetHeight, 0.85f * dt);

        float maxSpd = sprinting ? 5.6f : 3.4f;
        float targetSpd = mode == GaitMode.StandDemo ? 0f : driveInput * maxSpd;
        float targetTurn = mode == GaitMode.StandDemo ? 0f : turnInput * 62f;
        forwardSpeed = Mathf.MoveTowards(forwardSpeed, targetSpd, 10f * dt);
        turnRateDeg = Mathf.MoveTowards(turnRateDeg, targetTurn, 180f * dt);

        // Поясница и голова слегка поворачиваются в сторону манёвра — видны сокращения мышц спины и шеи
        float targetSpineYaw = mode == GaitMode.StandDemo ? demoYaw : turnInput * 13f;
        spineYawDeg = Mathf.MoveTowards(spineYawDeg, targetSpineYaw, 65f * dt);
        torsoPitchDeg = Mathf.Lerp(torsoPitchDeg, mode == GaitMode.StandDemo ? demoPitch : -driveInput * 4.5f, 1f - Mathf.Exp(-7f * dt));
        torsoRollDeg = Mathf.Lerp(torsoRollDeg, mode == GaitMode.StandDemo ? demoRoll : -turnInput * 5.5f, 1f - Mathf.Exp(-7f * dt));
        headYawDeg = Mathf.Lerp(headYawDeg, mode == GaitMode.StandDemo ? Mathf.Sin(demoClock * 1.4f) * 26f : turnInput * 22f, 1f - Mathf.Exp(-6f * dt));
        headPitchDeg = Mathf.Lerp(headPitchDeg, mode == GaitMode.StandDemo ? Mathf.Sin(demoClock * 2.1f) * 12f : -crouchInput * 10f, 1f - Mathf.Exp(-6f * dt));
        lidarDeg = Mathf.Repeat(lidarDeg + 360f * dt, 360f);

        // Частота шага и фаза походки
        float motionMag = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / 3.2f + Mathf.Abs(turnRateDeg) / 55f + demoStride);
        float cycleHz = mode == GaitMode.Walk ? Mathf.Lerp(0.75f, 1.35f, motionMag) : Mathf.Lerp(1.25f, 2.25f, motionMag);
        if (motionMag > 0.02f) gaitPhase = Mathf.Repeat(gaitPhase + cycleHz * dt, 1f);

        // Обороты приводного электромотора растут при нагрузке, ходьбе и приседании
        float crouchEffort = Mathf.Abs(crouchInput) + Mathf.InverseLerp(nominalHeight, minHeight, currentHeight) * 0.55f;
        float desiredRPM = 460f + motionMag * 1550f + crouchEffort * 650f;
        motorRPM = Mathf.MoveTowards(motorRPM, desiredRPM, 1600f * dt);

        // Углы всех валов, шестерён, ремней и кривошипа гидронасоса
        float dMotorDeg = motorRPM * 6f * dt; // 1 об/мин = 6 °/с
        motorDeg = Mathf.Repeat(motorDeg + dMotorDeg, 360f);
        stage1Deg = Mathf.Repeat(stage1Deg + dMotorDeg * stage1Ratio, 360f);
        float dSpineDeg = dMotorDeg * stage1Ratio * stage2Ratio;
        spineShaftDeg = Mathf.Repeat(spineShaftDeg + dSpineDeg, 360f);
        beltTravelMeters += (dSpineDeg * Mathf.Deg2Rad) * 0.062f;

        pumpCrankDeg = Mathf.Repeat(pumpCrankDeg + dSpineDeg * 1.4f, 360f);
        pistonLeftOffset = SliderCrank(pumpCrankDeg * Mathf.Deg2Rad, pumpEccentric, pumpConRod);
        pistonRightOffset = SliderCrank((pumpCrankDeg + 180f) * Mathf.Deg2Rad, pumpEccentric, pumpConRod);
        valveLeftLift = Mathf.Max(0f, Mathf.Sin(pumpCrankDeg * Mathf.Deg2Rad)) * 0.024f;
        valveRightLift = Mathf.Max(0f, Mathf.Sin((pumpCrankDeg + 180f) * Mathf.Deg2Rad)) * 0.024f;

        gyroSpinDeg = Mathf.Repeat(gyroSpinDeg + 2200f * dt, 360f);
        gyroGimbalPitchDeg = -torsoPitchDeg * 1.35f;
        gyroGimbalRollDeg = -torsoRollDeg * 1.35f;

        // Пошаговая кинематика 4 ног
        float[] phaseOffsets = mode == GaitMode.Walk
            ? new[] { 0.25f, 0.75f, 0.00f, 0.50f }   // RL -> FL -> RR -> FR
            : new[] { 0.00f, 0.50f, 0.50f, 0.00f };  // Trot: (FL, RR) и (FR, RL)
        float duty = mode == GaitMode.Walk ? 0.72f : 0.52f;

        for (int i = 0; i < 4; i++)
        {
            bool isFront = i < 2;
            bool isRight = (i == 1 || i == 3);
            float legPhase = Mathf.Repeat(gaitPhase + phaseOffsets[i], 1f);
            bool activeMove = motionMag > 0.03f;
            bool stance = !activeMove || legPhase < duty;

            float swingT = activeMove && !stance ? (legPhase - duty) / (1f - duty) : 0f;
            float stanceT = activeMove && stance ? legPhase / duty : 0.5f;

            float stride = activeMove ? (forwardSpeed / Mathf.Max(1.0f, cycleHz * 2.4f)) : 0f;
            float stepTurn = activeMove ? (turnRateDeg * Mathf.Deg2Rad) * 0.24f * (isRight ? -1f : 1f) : 0f;
            float footZ = stance ? Mathf.Lerp(stride, -stride, stanceT) : Mathf.Lerp(-stride, stride, swingT);
            footZ += (stance ? Mathf.Lerp(stepTurn, -stepTurn, stanceT) : Mathf.Lerp(-stepTurn, stepTurn, swingT));

            float lift = (!stance && activeMove) ? Mathf.Sin(swingT * Mathf.PI) * 0.16f : 0f;
            float sideSplay = (isRight ? 0.055f : -0.055f);
            float latSwing = (!stance && activeMove) ? Mathf.Sin(swingT * Mathf.PI) * (isRight ? 0.025f : -0.025f) : 0f;

            // Влияние наклона корпуса на высоту каждого угла
            float pitchLift = (isFront ? 1f : -1f) * Mathf.Sin(torsoPitchDeg * Mathf.Deg2Rad) * halfLength;
            float rollLift = (isRight ? -1f : 1f) * Mathf.Sin(torsoRollDeg * Mathf.Deg2Rad) * halfWidth;
            float footY = -(currentHeight + pitchLift + rollLift) + lift;

            // Сжатие пружины стопы: сильнее в опоре и в глубоком приседе
            float crouchLoad = Mathf.InverseLerp(nominalHeight, minHeight, currentHeight);
            float springComp = stance ? (0.024f + crouchLoad * 0.044f + (activeMove ? Mathf.Sin(stanceT * Mathf.PI) * 0.012f : 0f)) : 0.004f;
            springComp = Mathf.Clamp(springComp, 0f, 0.075f);

            float abdDeg, hipDeg, kneeDeg;
            SolveLegIK(new Vector3(sideSplay + latSwing, footY + springComp * 0.35f, footZ), out abdDeg, out hipDeg, out kneeDeg);

            legs[i] = new LegPose
            {
                hipAbductionDeg = abdDeg,
                hipPitchDeg = hipDeg,
                kneeFlexDeg = kneeDeg,
                ankleLevelDeg = -(hipDeg + kneeDeg),
                springCompression = springComp,
                footLift = lift,
                isStance = stance,
                muscleEffort = Mathf.Clamp01(crouchLoad * 0.65f + (stance ? 0.25f : 0.55f) * motionMag)
            };
        }
    }

    // Точная аналитическая 2-звенная обратная кинематика лапы.
    public void SolveLegIK(Vector3 target, out float abdDeg, out float hipPitchDeg, out float kneeFlexDeg)
    {
        float down = Mathf.Max(0.15f, -target.y);
        abdDeg = Mathf.Atan2(target.x, down) * Mathf.Rad2Deg;

        float planarDown = Mathf.Sqrt(target.x * target.x + down * down);
        float d = Mathf.Clamp(Mathf.Sqrt(planarDown * planarDown + target.z * target.z), 0.28f, femurLength + tibiaLength - 0.015f);

        float dirAngle = Mathf.Atan2(target.z, planarDown);
        float cosHip = Mathf.Clamp((femurLength * femurLength + d * d - tibiaLength * tibiaLength) / (2f * femurLength * d), -1f, 1f);
        float hipOff = Mathf.Acos(cosHip);

        float cosKnee = Mathf.Clamp((femurLength * femurLength + tibiaLength * tibiaLength - d * d) / (2f * femurLength * tibiaLength), -1f, 1f);
        float kneeRad = Mathf.PI - Mathf.Acos(cosKnee);

        // Колено сгибается назад (сустав уходит вперёд по +Z): бедро вперёд (-X), голень назад (+X)
        hipPitchDeg = -(dirAngle + hipOff) * Mathf.Rad2Deg;
        kneeFlexDeg = kneeRad * Mathf.Rad2Deg;
    }

    public static float SliderCrank(float thetaRad, float r, float l)
    {
        float s = r * Mathf.Sin(thetaRad);
        return r * Mathf.Cos(thetaRad) + Mathf.Sqrt(Mathf.Max(1e-5f, l * l - s * s)) - l;
    }
}
