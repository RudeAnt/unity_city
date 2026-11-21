using UnityEngine;

// ПЗ 13–16 (цифровой двойник): показ трансмиссии по MechanismModel (своего Update нет, Apply вызывает модель).
// КПП: входной вал (с ведомым диском сцепления), промежуточный вал, свободные шестерни вторичного вала,
// паразитная шестерня и шестерня задней передачи крутятся каждая со своей ω; муфты синхронизаторов и штоки
// вилок сдвигаются на ход, посчитанный моделью по положению рычага. Включённая цепочка шестерён подсвечена,
// при «хрусте» муфта светится красным. Дальше — вторичный вал с вилкой кардана, труба кардана (угол после
// шарнира с изломом), хвостовик с ведущей конической шестернёй, корпус дифференциала с коронной шестернёй,
// сателлиты, полуоси с задними колёсами.
public class MechanismDrivelineVisuals : MonoBehaviour
{
    [SerializeField] private MechanismModel model;

    [Header("Валы КПП (ось вращения — локальная Z)")]
    [SerializeField] private Transform inputShaft;
    [SerializeField] private Transform countershaft;
    [SerializeField] private Transform outputShaft;
    [SerializeField] private Transform[] freeGears = new Transform[5];   // шестерни 1..5 на вторичном валу (у прямой — нет)
    [SerializeField] private Transform idler;
    [SerializeField] private Transform reverseGear;

    [Header("Синхронизаторы и вилки (1–2, 3–4, 5–R)")]
    [SerializeField] private Transform[] sleeves = new Transform[3];
    [SerializeField] private Transform[] forkRails = new Transform[3];
    [SerializeField] private Renderer[] sleeveRenderers = new Renderer[3];
    [SerializeField] private float sleeveStroke = 0.018f;   // ход муфты до венца шестерни, м (рычаг вперёд — муфта назад)

    [Header("Подсветка включённой цепочки")]
    [SerializeField] private Renderer inputGearRenderer;      // постоянная пара: на входном валу
    [SerializeField] private Renderer countershaftDriveRenderer;   // и на промежуточном
    [SerializeField] private Renderer[] countershaftGearRenderers = new Renderer[5];
    [SerializeField] private Renderer[] freeGearRenderers = new Renderer[5];
    [SerializeField] private Renderer countershaftReverseRenderer;
    [SerializeField] private Renderer idlerRenderer;
    [SerializeField] private Renderer reverseGearRenderer;
    [SerializeField] private Material activeGearMaterial;
    [SerializeField] private Material idleGearMaterial;
    [SerializeField] private Material grindMaterial;

    [Header("Кардан и задний мост")]
    [SerializeField] private Transform cardanTube;     // ось трубы — локальная Z (базовый поворот задан сборщиком)
    [SerializeField] private Transform pinionShaft;    // хвостовик главной пары, ось — Z
    [SerializeField] private Transform carrier;        // корпус дифференциала, ось — X
    [SerializeField] private Transform[] spiders = new Transform[2];   // ось каждого — его локальная Y
    [SerializeField] private Transform halfShaftLeft;
    [SerializeField] private Transform halfShaftRight;

    private Quaternion cardanBase;
    private Quaternion[] spiderBase;
    private Vector3[] sleeveBase;
    private Vector3[] railBase;
    private int shownGear = int.MinValue;
    private bool shownGrind;

    private void Awake()
    {
        if (cardanTube != null) cardanBase = cardanTube.localRotation;
        spiderBase = new Quaternion[spiders != null ? spiders.Length : 0];
        for (int i = 0; i < spiderBase.Length; i++) spiderBase[i] = spiders[i] != null ? spiders[i].localRotation : Quaternion.identity;
        sleeveBase = Positions(sleeves);
        railBase = Positions(forkRails);
    }

    private static Vector3[] Positions(Transform[] set)
    {
        Vector3[] result = new Vector3[set != null ? set.Length : 0];
        for (int i = 0; i < result.Length; i++) result[i] = set[i] != null ? set[i].localPosition : Vector3.zero;
        return result;
    }

    private static void Spin(Transform t, float angle)
    {
        if (t != null) t.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    public void Apply()
    {
        if (model == null) return;

        // Все валы КПП — вокруг Z; знак угла уже учитывает направление (промвал — в обратную сторону).
        Spin(inputShaft, model.inputShaftAngle);
        Spin(countershaft, model.countershaftAngle);
        Spin(outputShaft, model.outputShaftAngle);
        for (int i = 0; i < freeGears.Length && i < model.gearOutputAngle.Length; i++) Spin(freeGears[i], model.gearOutputAngle[i]);
        Spin(idler, model.idlerAngle);
        Spin(reverseGear, model.reverseGearAngle);

        // Шток вилки и муфта: рычаг вперёд (+1) — назад по машине (к шестерням 1, 3, 5), назад — вперёд.
        for (int f = 0; f < MechanismModel.ForkCount; f++)
        {
            Vector3 shift = Vector3.back * model.forkPosition[f] * sleeveStroke;
            if (f < sleeves.Length && sleeves[f] != null) sleeves[f].localPosition = sleeveBase[f] + shift;
            if (f < forkRails.Length && forkRails[f] != null) forkRails[f].localPosition = railBase[f] + shift;
        }
        UpdateHighlight();

        if (cardanTube != null) cardanTube.localRotation = cardanBase * Quaternion.Euler(0f, 0f, -model.cardanTubeAngle);
        Spin(pinionShaft, model.outputShaftAngle);
        if (carrier != null) carrier.localRotation = Quaternion.Euler(model.carrierAngle, 0f, 0f);
        for (int i = 0; i < spiderBase.Length; i++)
        {
            if (spiders[i] != null) spiders[i].localRotation = spiderBase[i] * Quaternion.Euler(0f, model.spiderAngle, 0f);
        }
        if (halfShaftLeft != null) halfShaftLeft.localRotation = Quaternion.Euler(model.wheelAngleLeft, 0f, 0f);
        if (halfShaftRight != null) halfShaftRight.localRotation = Quaternion.Euler(model.wheelAngleRight, 0f, 0f);
    }

    // Подсветка: постоянная пара, пара включённой передачи (у задней — с паразитной) и муфта; у прямой —
    // только входная шестерня и муфта 3–4. Материалы меняются, только когда сменилась передача или «хруст».
    private void UpdateHighlight()
    {
        if (shownGear == model.gear && shownGrind == model.grinding) return;
        shownGear = model.gear;
        shownGrind = model.grinding;

        Set(inputGearRenderer, false);
        Set(countershaftDriveRenderer, false);
        for (int i = 0; i < countershaftGearRenderers.Length; i++) Set(countershaftGearRenderers[i], false);
        for (int i = 0; i < freeGearRenderers.Length; i++) Set(freeGearRenderers[i], false);
        Set(countershaftReverseRenderer, false);
        Set(idlerRenderer, false);
        Set(reverseGearRenderer, false);
        int fork = MechanismModel.ForkOf(model.gear);
        for (int f = 0; f < sleeveRenderers.Length; f++)
        {
            Material m = f == fork ? (model.grinding ? grindMaterial : activeGearMaterial) : idleGearMaterial;
            if (sleeveRenderers[f] != null && m != null) sleeveRenderers[f].sharedMaterial = m;
        }
        if (model.gear == 0) return;

        Set(inputGearRenderer, true);
        if (model.gear == model.DirectGear) return;
        Set(countershaftDriveRenderer, true);
        if (model.gear > 0)
        {
            int i = model.gear - 1;
            if (i < countershaftGearRenderers.Length) Set(countershaftGearRenderers[i], true);
            if (i < freeGearRenderers.Length) Set(freeGearRenderers[i], true);
        }
        else
        {
            Set(countershaftReverseRenderer, true);
            Set(idlerRenderer, true);
            Set(reverseGearRenderer, true);
        }
    }

    private void Set(Renderer r, bool active)
    {
        Material m = active ? activeGearMaterial : idleGearMaterial;
        if (r != null && m != null) r.sharedMaterial = m;
    }
}
