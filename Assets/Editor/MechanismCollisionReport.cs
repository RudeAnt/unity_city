using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// ПЗ 13–16 (физическое вождение стенда-машины): отчёт в лог о том, как машина встречает бордюры — высота
// бордюров города (плиты кварталов, площади и тротуаров, их коллайдеры и фаски), радиус колёс, ход подвески,
// клиренс кузовного коллайдера в покое и при полном сжатии, форма переднего и заднего края кузова, физический
// материал кузова и режим обнаружения столкновений. Только чтение сцены, ничего не меняет.
public static class MechanismCollisionReport
{
    [MenuItem("Tools/Report Mechanism Collisions (02_City)")]
    public static void RunInCity()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/" + CitySceneBuilder.SceneName + ".unity");
        Report();
    }

    public static void Report()
    {
        StringBuilder log = new StringBuilder("MechanismCollisionReport:\n");
        ReportCurbs(log);
        ReportCar(log);
        Debug.Log(log.ToString());
    }

    // Бордюры: края плит высотой 0.08–0.35 м, стоящих на земле (y = 0); дороги без коллайдера, т.е. колесо едет по земле.
    private static void ReportCurbs(StringBuilder log)
    {
        List<string> kinds = new List<string>();
        int count = 0, vertical = 0;
        float minH = float.MaxValue, maxH = 0f;
        foreach (BoxCollider box in Object.FindObjectsOfType<BoxCollider>())
        {
            if (!CurbChamferBuilder.IsCurbSlab(box)) continue;
            count++;
            Bounds b = box.bounds;
            minH = Mathf.Min(minH, b.max.y);
            maxH = Mathf.Max(maxH, b.max.y);
            if (Quaternion.Angle(box.transform.rotation, Quaternion.identity) < 0.5f) vertical++;
            string kind = box.name;
            if (!kinds.Contains(kind)) kinds.Add(kind);
        }
        GameObject chamfers = GameObject.Find(CurbChamferBuilder.RootName);
        int chamferCount = chamfers != null ? chamfers.GetComponentsInChildren<BoxCollider>().Length : 0;
        float chamferAngle = 0f;
        if (chamferCount > 0)
        {
            Transform first = chamfers.GetComponentsInChildren<BoxCollider>()[0].transform;
            chamferAngle = Vector3.Angle(Vector3.ProjectOnPlane(first.forward, Vector3.up), first.forward);
        }
        log.AppendLine("  бордюры: " + count + " плит (" + string.Join(", ", kinds.ToArray()) + "), верх " + minH.ToString("0.00") +
                       "–" + maxH.ToString("0.00") + " м над землёй (над видимым асфальтом y = 0.03 — на 0.03 меньше), BoxCollider, " +
                       "вертикальная стенка у " + vertical + " из " + count + "; фасок " + chamferCount +
                       (chamferCount > 0 ? " (уклон " + chamferAngle.ToString("0") + "°)" : ""));
    }

    private static void ReportCar(StringBuilder log)
    {
        MechanismVehiclePhysics physics = Object.FindObjectOfType<MechanismVehiclePhysics>();
        if (physics == null)
        {
            log.AppendLine("  машина: нет MechanismVehiclePhysics");
            return;
        }
        Transform car = physics.transform;
        SerializedObject so = new SerializedObject(physics);
        float distance = so.FindProperty("suspensionDistance").floatValue;
        float target = so.FindProperty("targetPosition").floatValue;
        float sprung = so.FindProperty("sprungMass").floatValue;
        float frequency = so.FindProperty("frequency").floatValue;
        float zeta = so.FindProperty("dampingRatio").floatValue;
        float w = 2f * Mathf.PI * frequency;
        float spring = sprung * w * w, damper = 2f * zeta * Mathf.Sqrt(spring * sprung);
        float sag = sprung * 9.81f / spring;
        float upTravel = physics.MountOffset;               // колесо ниже крепления в покое = запас хода вверх
        WheelCollider wheel = car.GetComponentInChildren<WheelCollider>(true);
        float radius = wheel != null ? wheel.radius : 0f;
        log.AppendLine("  колёса: радиус " + radius.ToString("0.00") + " м, suspensionDistance " + distance.ToString("0.00") +
                       " м, targetPosition " + target.ToString("0.00") + ", пружина " + spring.ToString("0") + " Н/м, демпфер " +
                       damper.ToString("0") + " Н·с/м, прогиб под весом " + sag.ToString("0.000") + " м, ход вверх из покоя " +
                       upTravel.ToString("0.000") + " м");

        // Кузовные коллайдеры (без WheelCollider): нижняя точка, передний и задний край в координатах машины
        // (начало машины — пятно контакта колёс в покое, т.е. уровень земли).
        float bottom = float.MaxValue, front = float.MinValue, rear = float.MaxValue;
        List<Collider> body = new List<Collider>();
        foreach (Collider c in car.GetComponentsInChildren<Collider>(true))
        {
            if (c is WheelCollider || c.isTrigger) continue;
            BoxCollider box = c as BoxCollider;
            if (box == null) continue;
            body.Add(c);
            foreach (Vector3 corner in Corners(box))
            {
                Vector3 p = car.InverseTransformPoint(corner);
                bottom = Mathf.Min(bottom, p.y);
                front = Mathf.Max(front, p.z);
                rear = Mathf.Min(rear, p.z);
            }
        }
        log.AppendLine("  кузов: коллайдеров " + body.Count + ", низ " + bottom.ToString("0.00") + " м над землёй в покое, при полном ходе вверх " +
                       (bottom - upTravel).ToString("0.00") + " м");
        log.AppendLine("  края кузова: перед z = " + front.ToString("0.00") + " (" + EdgeShape(body, car, front) + "), зад z = " +
                       rear.ToString("0.00") + " (" + EdgeShape(body, car, rear) + ")");

        PhysicMaterial material = body.Count > 0 ? body[0].sharedMaterial : null;
        log.AppendLine("  материал кузова: " + (material == null
            ? "нет (по умолчанию: bounciness 0, bounceCombine Average, friction 0.6/0.6 Average)"
            : material.name + ": bounciness " + material.bounciness + ", bounceCombine " + material.bounceCombine +
              ", friction " + material.dynamicFriction + "/" + material.staticFriction + " " + material.frictionCombine));

        Rigidbody rb = car.GetComponent<Rigidbody>();
        SerializedProperty mode = so.FindProperty("drivingCollisionMode");
        string driving = mode != null ? ((CollisionDetectionMode)mode.enumValueIndex).ToString() : "ContinuousSpeculative (задаётся в SetActive)";
        log.AppendLine("  Rigidbody: в сцене " + (rb != null ? rb.collisionDetectionMode + (rb.isKinematic ? ", кинематический (стенд)" : "") : "нет") +
                       ", в физической езде " + driving);
    }

    // Форма края у торца z = edge: с какой высоты начинается вертикальная стенка (Box без наклона) и есть ли под
    // ней скос (наклонный Box) — с углом к горизонтали.
    private static string EdgeShape(List<Collider> body, Transform car, float edge)
    {
        float wallBottom = float.MaxValue, lowest = float.MaxValue, slope = 0f;
        foreach (Collider c in body)
        {
            BoxCollider box = (BoxCollider)c;
            Quaternion local = Quaternion.Inverse(car.rotation) * c.transform.rotation;
            float pitch = Mathf.Abs(Mathf.DeltaAngle(0f, local.eulerAngles.x));
            foreach (Vector3 corner in Corners(box))
            {
                Vector3 p = car.InverseTransformPoint(corner);
                if (Mathf.Abs(p.z - edge) > 0.01f) continue;
                if (pitch < 0.5f) wallBottom = Mathf.Min(wallBottom, p.y);
                else { slope = pitch; lowest = Mathf.Min(lowest, p.y); }
            }
        }
        if (slope <= 0f) return "Box, вертикальная стенка до низа (от " + wallBottom.ToString("0.00") + " м)";
        return "вертикальная стенка от " + wallBottom.ToString("0.00") + " м, ниже — скос " + slope.ToString("0") + "° к горизонтали до низа кузова";
    }

    private static IEnumerable<Vector3> Corners(BoxCollider box)
    {
        Vector3 h = box.size * 0.5f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 local = box.center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            yield return box.transform.TransformPoint(local);
        }
    }
}
