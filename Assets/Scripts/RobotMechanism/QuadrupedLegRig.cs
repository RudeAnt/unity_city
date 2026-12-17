using System.Collections.Generic;
using UnityEngine;

// Узел одной биомеханической лапы робота (передней/задней, левой/правой).
// Содержит:
// - привод отведения бедра на телескопическом гидроцилиндре;
// - привод сгибания бедра (шестерня-шестерня Z12 -> Z28 + пара мышц Маккиббена);
// - открытую ферму бедра с внутренним зубчатым ремнём к колену;
// - замкнутый 4-звенный механизм колена (FourBarKneeSolver) + силовой гидроцилиндр + икроножную мышцу;
// - телескопический амортизатор стопы с 3D винтовой пружиной и двупалой опорой.
public class QuadrupedLegRig : MonoBehaviour
{
    public Transform hipCradle;          // вращение вокруг Z (отведение)
    public Transform hipPitchPivot;      // вращение вокруг X (шаг бедра)
    public Transform kneePivot;          // вращение вокруг X (сгиб колена)
    public Transform footPivot;          // вращение вокруг X (выравнивание стопы)
    public Transform ankleSlidingStrut;  // телескопический шток голеностопа
    public Transform ankleSpringVisual;  // сжимающаяся винтовая пружина
    public Transform achillesLink;       // параллельная тяга выравнивания стопы

    public Transform hipPinionGear;      // ведущая шестерня на раме
    public Transform hipBullGear;        // ведомое зубчатое колесо на бедре
    public ToothedBeltVisual kneeBelt;

    // 4-звенный механизм колена (в локальной системе бедра)
    public Transform fourBarCrank;
    public Transform fourBarCoupler;
    public Transform fourBarPinB;
    public Vector2 fourBarPivotA = new Vector2(-0.12f, -0.045f);
    public float fourBarCrankLen = 0.16f;
    public float fourBarCouplerLen = 0.35f;
    public Vector2 tibiaHornLocal = new Vector2(0.04f, -0.09f);

    public TelescopicActuatorVisual hipAbductionCylinder;
    public TelescopicActuatorVisual kneeCylinder;
    public BiomechanicalMuscleVisual anteriorMuscle;
    public BiomechanicalMuscleVisual posteriorMuscle;
    public BiomechanicalMuscleVisual calfMuscle;

    private float ankleRestOffset = -0.50f;
    private float springRestLen = 0.18f;
    private float femurLen = 0.58f;
    private float tibiaLen = 0.56f;
    private readonly List<Mesh> ownedMeshes = new List<Mesh>();

    public float AverageMuscleContraction
    {
        get
        {
            float sum = 0f;
            int n = 0;
            if (anteriorMuscle != null) { sum += anteriorMuscle.ContractionRatio; n++; }
            if (posteriorMuscle != null) { sum += posteriorMuscle.ContractionRatio; n++; }
            if (calfMuscle != null) { sum += calfMuscle.ContractionRatio; n++; }
            return n > 0 ? sum / n : 0f;
        }
    }

    public float CurrentSpringCompression { get; private set; }

    private void OnDestroy()
    {
        for (int i = 0; i < ownedMeshes.Count; i++)
        {
            if (ownedMeshes[i] != null) Destroy(ownedMeshes[i]);
        }
    }

    public static QuadrupedLegRig BuildLeg(Transform torsoRoot, int legIndex, Vector3 hipLocalPos, float femurLength, float tibiaLength,
        Material frameMat, Material darkSteelMat, Material chromeMat, Material brassMat, Material cylinderMat, Material beltMat, Material muscleMat, Material rubberMat)
    {
        bool isRight = (legIndex == 1 || legIndex == 3);
        float sideSign = isRight ? 1f : -1f;
        string tag = (legIndex < 2 ? "Front" : "Rear") + (isRight ? "R" : "L");

        GameObject holder = new GameObject("Leg_" + tag);
        holder.transform.SetParent(torsoRoot, false);
        holder.transform.localPosition = hipLocalPos;

        QuadrupedLegRig rig = holder.AddComponent<QuadrupedLegRig>();
        rig.femurLen = femurLength;
        rig.tibiaLen = tibiaLength;
        rig.ankleRestOffset = -tibiaLength + 0.06f;

        // Люлька отведения (ось Z)
        Transform cradle = Empty("HipCradle", holder.transform, Vector3.zero);
        rig.hipCradle = cradle;
        Box("CradleBlock", cradle, new Vector3(sideSign * 0.055f, 0f, 0f), new Vector3(0.09f, 0.14f, 0.18f), darkSteelMat);

        // Ведущая шестерня на раме + гидроцилиндр отведения сверху
        Transform pinion = Empty("HipPinion", cradle, new Vector3(sideSign * 0.02f, 0.095f, 0f));
        AddGear(pinion, 12, 0.042f, 0.028f, 0.011f, brassMat, rig.ownedMeshes);
        rig.hipPinionGear = pinion;

        Transform cylA = Empty("AbdAnchorTorso", torsoRoot, hipLocalPos + new Vector3(-sideSign * 0.06f, 0.20f, 0f));
        Transform cylB = Empty("AbdAnchorCradle", cradle, new Vector3(sideSign * 0.09f, 0.06f, 0f));
        rig.hipAbductionCylinder = CreateCylinder(holder.transform, "HipAbdCylinder", cylA, cylB, 0.026f, 0.16f, 0.15f, cylinderMat, chromeMat, 0.18f, 0.34f);

        // Шарнир сгибания бедра (ось X)
        Transform hipPitch = Empty("HipPitchPivot", cradle, new Vector3(sideSign * 0.11f, 0f, 0f));
        rig.hipPitchPivot = hipPitch;

        Transform bullGear = Empty("HipBullGear", hipPitch, new Vector3(-sideSign * 0.015f, 0f, 0f));
        AddGear(bullGear, 24, 0.088f, 0.026f, 0.012f, brassMat, rig.ownedMeshes);
        rig.hipBullGear = bullGear;

        // Открытая двухбалочная ферма бедра — сквозь просвет между балками виден зубчатый ремень
        Box("FemurPlateL", hipPitch, new Vector3(-0.042f, -femurLength * 0.5f, 0f), new Vector3(0.014f, femurLength + 0.04f, 0.11f), frameMat);
        Box("FemurPlateR", hipPitch, new Vector3(0.042f, -femurLength * 0.5f, 0f), new Vector3(0.014f, femurLength + 0.04f, 0.11f), frameMat);
        Box("FemurBridgeTop", hipPitch, new Vector3(0f, -0.10f, 0.045f), new Vector3(0.09f, 0.03f, 0.03f), darkSteelMat);
        Box("FemurBridgeMid", hipPitch, new Vector3(0f, -femurLength * 0.5f, -0.045f), new Vector3(0.09f, 0.03f, 0.03f), darkSteelMat);

        // Внутренний зубчатый ремень бедра (вдоль -Y от 0 до -femurLength)
        GameObject beltGo = new GameObject("KneeTimingBelt");
        beltGo.transform.SetParent(hipPitch, false);
        beltGo.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        beltGo.AddComponent<MeshRenderer>().sharedMaterial = beltMat;
        ToothedBeltVisual belt = beltGo.AddComponent<ToothedBeltVisual>();
        belt.Configure(Vector2.zero, 0.056f, new Vector2(0f, -femurLength), 0.046f, 28, 0.034f, 0.015f);
        rig.kneeBelt = belt;

        // Шкивы и зубчатый венец на колене
        Transform knee = Empty("KneePivot", hipPitch, new Vector3(0f, -femurLength, 0f));
        rig.kneePivot = knee;
        AddGear(knee, 18, 0.054f, 0.038f, 0.010f, brassMat, rig.ownedMeshes);

        // 4-звенный механизм колена (снаружи бедра)
        float extX = sideSign * 0.068f;
        Transform crank = Empty("FourBarCrank", hipPitch, new Vector3(extX, rig.fourBarPivotA.x, rig.fourBarPivotA.y));
        Box("CrankArm", crank, new Vector3(0f, rig.fourBarCrankLen * 0.5f, 0f), new Vector3(0.016f, rig.fourBarCrankLen + 0.02f, 0.026f), chromeMat);
        Cyl("PinA", hipPitch, new Vector3(extX, rig.fourBarPivotA.x, rig.fourBarPivotA.y), 0.018f, 0.04f, brassMat, true);
        rig.fourBarCrank = crank;

        Transform pinB = Empty("PinB", hipPitch, new Vector3(extX, -0.22f, -0.14f));
        Cyl("PinBCap", pinB, Vector3.zero, 0.018f, 0.04f, brassMat, true);
        rig.fourBarPinB = pinB;

        Transform coupler = Empty("FourBarCoupler", hipPitch, new Vector3(extX, -0.22f, -0.14f));
        Box("CouplerBar", coupler, new Vector3(0f, rig.fourBarCouplerLen * 0.5f, 0f), new Vector3(0.014f, rig.fourBarCouplerLen, 0.022f), frameMat);
        rig.fourBarCoupler = coupler;

        // Рог голени (точка крепления шатуна)
        Cyl("PinD", knee, new Vector3(extX, rig.tibiaHornLocal.x, rig.tibiaHornLocal.y), 0.018f, 0.04f, brassMat, true);
        Box("TibiaHorn", knee, new Vector3(extX * 0.6f, rig.tibiaHornLocal.x * 0.5f, rig.tibiaHornLocal.y * 0.5f),
            new Vector3(0.04f, 0.04f, 0.11f), darkSteelMat);

        // Передняя и задняя биомеханические мышцы бедра
        Transform antOrigin = Empty("AntMuscleOrigin", cradle, new Vector3(sideSign * 0.08f, 0.14f, 0.13f));
        Transform antInsert = Empty("AntMuscleInsert", hipPitch, new Vector3(0f, -0.27f, 0.075f));
        rig.anteriorMuscle = CreateMuscle(holder.transform, "AnteriorHipMuscle", antOrigin, antInsert, 0.41f, 0.036f, muscleMat, chromeMat, rig.ownedMeshes);

        Transform postOrigin = Empty("PostMuscleOrigin", cradle, new Vector3(sideSign * 0.08f, 0.14f, -0.13f));
        Transform postInsert = Empty("PostMuscleInsert", hipPitch, new Vector3(0f, -0.27f, -0.075f));
        rig.posteriorMuscle = CreateMuscle(holder.transform, "PosteriorHipMuscle", postOrigin, postInsert, 0.41f, 0.036f, muscleMat, chromeMat, rig.ownedMeshes);

        // Диагональный гидроцилиндр колена и задняя икроножная мышца
        Transform kCylA = Empty("KneeCylA", hipPitch, new Vector3(0f, -0.30f, 0.065f));
        Transform kCylB = Empty("KneeCylB", knee, new Vector3(0f, -0.20f, 0.055f));
        rig.kneeCylinder = CreateCylinder(hipPitch, "KneeHydraulic", kCylA, kCylB, 0.024f, 0.26f, 0.26f, cylinderMat, chromeMat, 0.26f, 0.50f);

        Transform calfA = Empty("CalfOrigin", hipPitch, new Vector3(0f, -0.26f, -0.085f));
        Transform calfB = Empty("CalfInsert", knee, new Vector3(0f, -0.22f, -0.065f));
        rig.calfMuscle = CreateMuscle(hipPitch, "CalfMuscle", calfA, calfB, 0.52f, 0.032f, muscleMat, chromeMat, rig.ownedMeshes);

        // Голень и телескопический пружинный амортизатор стопы
        Box("TibiaUpperSleeve", knee, new Vector3(0f, -tibiaLength * 0.34f, 0f), new Vector3(0.065f, tibiaLength * 0.62f, 0.065f), darkSteelMat);
        Box("TibiaCollar", knee, new Vector3(0f, -tibiaLength * 0.56f, 0f), new Vector3(0.09f, 0.03f, 0.09f), frameMat);

        Transform strut = Empty("AnkleSlidingStrut", knee, new Vector3(0f, rig.ankleRestOffset, 0f));
        rig.ankleSlidingStrut = strut;
        Cyl("StrutRod", strut, new Vector3(0f, 0.14f, 0f), 0.036f, 0.28f, chromeMat, false);

        // 3D винтовая пружина амортизатора (сжимается при сжатии стойки)
        GameObject springGo = new GameObject("AnkleCoilSpring");
        springGo.transform.SetParent(knee, false);
        springGo.transform.localPosition = new Vector3(0f, -tibiaLength * 0.57f, 0f);
        Mesh springMesh = RobotMeshGenerator.CreateHelixSpringMesh(0.048f, 0.010f, rig.springRestLen, 6.5f, 12, 5);
        rig.ownedMeshes.Add(springMesh);
        springGo.AddComponent<MeshFilter>().sharedMesh = springMesh;
        springGo.AddComponent<MeshRenderer>().sharedMaterial = brassMat;
        rig.ankleSpringVisual = springGo.transform;

        // Параллельная тяга Ахилла (выравнивает стопу параллельно земле)
        Transform achilles = Empty("AchillesLink", knee, new Vector3(-sideSign * 0.045f, -tibiaLength * 0.45f, -0.055f));
        Box("AchillesBar", achilles, new Vector3(0f, -0.14f, 0f), new Vector3(0.014f, 0.28f, 0.014f), chromeMat);
        rig.achillesLink = achilles;

        // Двупалая биомеханическая стопа с резиновыми подушками
        Transform foot = Empty("FootPivot", strut, new Vector3(0f, -0.05f, 0f));
        rig.footPivot = foot;
        Box("AnkleHub", foot, new Vector3(0f, 0.02f, 0f), new Vector3(0.09f, 0.045f, 0.09f), darkSteelMat);
        Box("ToeLeft", foot, new Vector3(-0.038f, -0.01f, 0.04f), new Vector3(0.04f, 0.03f, 0.16f), rubberMat);
        Box("ToeRight", foot, new Vector3(0.038f, -0.01f, 0.04f), new Vector3(0.04f, 0.03f, 0.16f), rubberMat);
        Box("HeelPad", foot, new Vector3(0f, -0.01f, -0.05f), new Vector3(0.10f, 0.03f, 0.07f), rubberMat);

        return rig;
    }

    public void ApplyPose(QuadrupedKinematicsModel.LegPose pose, float motorDeg)
    {
        if (hipCradle != null) hipCradle.localRotation = Quaternion.Euler(0f, 0f, pose.hipAbductionDeg);
        if (hipPitchPivot != null) hipPitchPivot.localRotation = Quaternion.Euler(pose.hipPitchDeg, 0f, 0f);
        if (kneePivot != null) kneePivot.localRotation = Quaternion.Euler(pose.kneeFlexDeg, 0f, 0f);
        if (footPivot != null) footPivot.localRotation = Quaternion.Euler(pose.ankleLevelDeg, 0f, 0f);
        if (achillesLink != null) achillesLink.localRotation = Quaternion.Euler(pose.ankleLevelDeg * 0.25f, 0f, 0f);

        // Шестерни бедра и ремень колена крутятся согласованно с приводом и углом сгиба
        if (hipBullGear != null) hipBullGear.localRotation = Quaternion.identity;
        if (hipPinionGear != null) hipPinionGear.localRotation = Quaternion.Euler(-pose.hipPitchDeg * 2f + motorDeg * 0.15f, 0f, 0f);
        if (kneeBelt != null) kneeBelt.SetBeltTravel(pose.kneeFlexDeg * Mathf.Deg2Rad * 0.054f + motorDeg * 0.0004f);

        // Аналитический 4-звенник колена
        if (fourBarCrank != null && fourBarCoupler != null)
        {
            float kr = pose.kneeFlexDeg * Mathf.Deg2Rad;
            float dy = tibiaHornLocal.x * Mathf.Cos(kr) - tibiaHornLocal.y * Mathf.Sin(kr);
            float dz = tibiaHornLocal.x * Mathf.Sin(kr) + tibiaHornLocal.y * Mathf.Cos(kr);
            Vector2 hornInFemur = new Vector2(-femurLen + dy, dz);
            FourBarKneeSolver.Result res = FourBarKneeSolver.Solve(fourBarPivotA, fourBarCrankLen, fourBarCouplerLen, hornInFemur);
            fourBarCrank.localRotation = Quaternion.Euler(res.crankPitchDeg, 0f, 0f);
            if (fourBarPinB != null) fourBarPinB.localPosition = new Vector3(fourBarPinB.localPosition.x, res.pinB.x, res.pinB.y);
            fourBarCoupler.localPosition = new Vector3(fourBarCoupler.localPosition.x, res.pinB.x, res.pinB.y);
            fourBarCoupler.localRotation = Quaternion.Euler(res.couplerPitchDeg, 0f, 0f);
        }

        // Телескопический ход голеностопа и сжатие 3D-пружины
        CurrentSpringCompression = pose.springCompression;
        if (ankleSlidingStrut != null)
            ankleSlidingStrut.localPosition = new Vector3(0f, ankleRestOffset + pose.springCompression, 0f);
        if (ankleSpringVisual != null)
        {
            float scaleY = Mathf.Clamp((springRestLen - pose.springCompression) / springRestLen, 0.42f, 1.05f);
            ankleSpringVisual.localScale = new Vector3(1f, scaleY, 1f);
        }

        // Гидроцилиндры и сокращающиеся мышцы (обновляются уже после поворота всех звеньев)
        if (hipAbductionCylinder != null) hipAbductionCylinder.UpdateActuator();
        if (kneeCylinder != null) kneeCylinder.UpdateActuator();
        if (anteriorMuscle != null) anteriorMuscle.UpdateMuscle(pose.muscleEffort);
        if (posteriorMuscle != null) posteriorMuscle.UpdateMuscle(pose.muscleEffort);
        if (calfMuscle != null) calfMuscle.UpdateMuscle(pose.muscleEffort);
    }

    // ---------- Вспомогательные строители деталей ----------

    private static Transform Empty(string name, Transform parent, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    private static void Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void Cyl(string name, Transform parent, Vector3 pos, float diam, float len, Material mat, bool axisX)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = new Vector3(diam, len * 0.5f, diam);
        if (axisX) go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static void AddGear(Transform parent, int teeth, float radius, float width, float depth, Material mat, List<Mesh> owned)
    {
        GameObject g = new GameObject("Gear");
        g.transform.SetParent(parent, false);
        g.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        Mesh m = RobotMeshGenerator.CreateGearMesh(teeth, radius, width, depth);
        owned.Add(m);
        g.AddComponent<MeshFilter>().sharedMesh = m;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    private static TelescopicActuatorVisual CreateCylinder(Transform parent, string name, Transform a, Transform b,
        float diam, float barrelLen, float rodLen, Material cylMat, Material chromeMat, float minL, float maxL)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        TelescopicActuatorVisual act = root.AddComponent<TelescopicActuatorVisual>();
        act.anchorA = a;
        act.anchorB = b;
        act.minLength = minL;
        act.maxLength = maxL;

        Transform barrel = Empty("Barrel", root.transform, Vector3.zero);
        Cyl("Sleeve", barrel, new Vector3(0f, barrelLen * 0.5f, 0f), diam, barrelLen, cylMat, false);
        Cyl("Port", barrel, new Vector3(0f, barrelLen * 0.25f, diam * 0.55f), diam * 0.45f, 0.025f, chromeMat, false);
        act.barrelTransform = barrel;

        Transform rod = Empty("Rod", root.transform, Vector3.zero);
        Cyl("ChromePiston", rod, new Vector3(0f, rodLen * 0.5f, 0f), diam * 0.56f, rodLen, chromeMat, false);
        act.rodTransform = rod;
        return act;
    }

    private static BiomechanicalMuscleVisual CreateMuscle(Transform parent, string name, Transform origin, Transform insert,
        float restLen, float baseRad, Material muscleMat, Material chromeMat, List<Mesh> owned)
    {
        GameObject root = new GameObject(name);
        root.transform.SetParent(parent, false);
        BiomechanicalMuscleVisual m = root.AddComponent<BiomechanicalMuscleVisual>();
        m.originAnchor = origin;
        m.insertionAnchor = insert;
        m.restLength = restLen;
        m.baseRadius = baseRad;
        m.tendonLength = 0.055f;

        Transform tStart = Empty("TendonStart", root.transform, Vector3.zero);
        Cyl("RodA", tStart, new Vector3(0f, 0.03f, 0f), 0.015f, 0.06f, chromeMat, false);
        m.tendonStart = tStart;

        Transform tEnd = Empty("TendonEnd", root.transform, Vector3.zero);
        Cyl("RodB", tEnd, new Vector3(0f, 0.03f, 0f), 0.015f, 0.06f, chromeMat, false);
        m.tendonEnd = tEnd;

        GameObject belly = new GameObject("MuscleBelly");
        belly.transform.SetParent(root.transform, false);
        Mesh bellyMesh = RobotMeshGenerator.CreateMuscleBellyMesh(14, 12);
        owned.Add(bellyMesh);
        m.AssignGeneratedMesh(bellyMesh);
        belly.AddComponent<MeshFilter>().sharedMesh = bellyMesh;
        MeshRenderer mr = belly.AddComponent<MeshRenderer>();
        mr.sharedMaterial = muscleMat;
        m.bellyTransform = belly.transform;
        m.bellyRenderer = mr;
        return m;
    }
}
