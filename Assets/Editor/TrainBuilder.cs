using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BuildKit;

// Editor-инструмент, ПЗ 6–7 (задание 2): пассажирский состав — локомотив и три вагона из примитивов с деталями
// (модели Kenney train-kit игрушечных пропорций и без салона, поэтому не подошли). У вагона: кузов с оконными
// проёмами и простенками, полупрозрачные стёкла (Standard, режим Fade), сиденья в салоне, крыша, гармошки
// переходов, две тележки с рамами и колёсными парами (колёса со спицей-меткой, чтобы было видно вращение).
// У каждого вагона две раздвижные двери со стороны платформы (левый борт по ходу, −X): проёмы в боковине,
// створки (низ — окраска кузова, верх — стекло) и зоны проверки проёма для TrainDoors.
// В вагоне — маркеры мест пассажиров (PassengerSpot: у дверей и в проходе), на платформе напротив каждой
// будущей двери — линия ожидания (PlatformPoint типа DoorQueue), посчитанная по положению вагонов на остановке.
// У локомотива — кабина с наклонным лобовым стеклом, пультом и креслами, фары, решётки, оборудование на крыше.
// Начало координат вагона — середина на уровне головки рельса, +Z — вперёд. Движение — TrainController.
public static class TrainBuilder
{
    public const float CarLength = 13f;
    public const float CarSpacing = 14f;       // от середины до середины соседних вагонов, м
    public const float BogieHalfBase = 4.2f;   // от середины вагона до шкворня тележки, м
    public const float WheelRadius = 0.46f;
    public const int Wagons = 3;

    private const float Half = 1.45f;           // половина ширины кузова
    private const float WallX = 1.41f, WallT = 0.08f;
    private const float FloorY = 1.15f, WindowY0 = 1.95f, WindowY1 = 2.85f, RoofY = 3.55f;
    private const float AxleHalfBase = 1.1f;    // от шкворня тележки до оси колёсной пары
    private const float DoorCenter = 5.8f, DoorHalf = 0.55f;   // двери у концов вагона: середина ±5.8 м, проём 1.1 м
    private const float LeafLength = 1.2f, LeafSlide = 1.2f;   // створка шире проёма, отъезжает к середине вагона

    private static Material body, roof, dark, stripe, glass, seat, seatFrame, wheel, wheelMark, headlight, taillight;
    private static readonly List<Transform> wheelsets = new List<Transform>();
    private static readonly List<Transform> leaves = new List<Transform>();
    private static readonly List<Vector3> leafOffsets = new List<Vector3>();
    private static readonly List<Transform> doorways = new List<Transform>();
    private static readonly List<Transform> spots = new List<Transform>();

    public static Transform[] PassengerSpots { get { return spots.ToArray(); } }
    public static float FloorHeight { get { return FloorY; } }   // пол вагона над головкой рельса, м (прыжок через порог)
    public static float HeadAhead { get { return Wagons * 0.5f * CarSpacing + CarLength * 0.5f; } }   // голова состава от его центра, м

    public static TrainController Build(Transform parent, WaypointPath track, Vector3 stopPosition)
    {
        Materials();
        wheelsets.Clear();
        leaves.Clear();
        leafOffsets.Clear();
        doorways.Clear();
        spots.Clear();

        GameObject stop = Empty("TrainStop", parent, stopPosition);
        GameObject train = Empty("Train", parent, stopPosition);
        train.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // едет вдоль оси X, на восток

        GameObject visuals = Empty("Visuals", train.transform, Vector3.zero);
        int units = Wagons + 1;
        Transform[] cars = new Transform[units];
        float[] lags = new float[units];
        for (int i = 0; i < units; i++)
        {
            lags[i] = (i - (units - 1) * 0.5f) * CarSpacing;   // локомотив впереди: −21, −7, 7, 21
            cars[i] = i == 0 ? Locomotive(visuals.transform) : Wagon(visuals.transform, i);
            cars[i].localPosition = new Vector3(0f, 0f, -lags[i]);
            Debug.Log("поезд — " + cars[i].name + ": рендереров " + cars[i].GetComponentsInChildren<Renderer>().Length);
        }

        BuildQueues(parent);

        TrainController controller = train.AddComponent<TrainController>();
        controller.stationStop = stop.transform;
        controller.visualsRoot = visuals;
        controller.approachDistance = 300f;
        controller.departDistance = 300f;
        controller.awayTime = 50f;   // между поездами на платформе успевают погулять и выстроиться в очереди
        TrainDoors doors = train.AddComponent<TrainDoors>();
        doors.Configure(leaves.ToArray(), leafOffsets.ToArray(), doorways.ToArray());
        controller.Configure(track, cars, lags, BogieHalfBase, wheelsets.ToArray(), WheelRadius, doors);
        return controller;
    }

    private static void Materials()
    {
        roof = Mat("TrainRoof", C(150, 150, 155));
        dark = Mat("TrainDark", C(40, 40, 45));
        stripe = Mat("TrainStripe", C(235, 235, 228));
        seat = Mat("TrainSeat", C(150, 45, 55));
        seatFrame = Mat("TrainSeatFrame", C(75, 75, 80));
        wheel = Mat("TrainWheel", C(70, 68, 66));
        wheelMark = Mat("TrainWheelMark", C(185, 185, 178));
        headlight = Glow("TrainHeadlight", C(255, 250, 225), new Color(1f, 0.95f, 0.8f));
        taillight = Glow("TrainTaillight", C(200, 30, 30), new Color(0.9f, 0.1f, 0.1f));
        glass = Fade("TrainGlass", new Color(0.55f, 0.72f, 0.82f, 0.35f));
    }

    // Полупрозрачный материал Standard в режиме Fade (альфа-смешивание, бликов на прозрачных местах нет).
    private static Material Fade(string name, Color color)
    {
        Material material = Mat(name, color);
        material.SetFloat("_Mode", 2f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.SetFloat("_Glossiness", 0.8f);
        material.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(material);
        return material;
    }

    // Корень вагона: кинематическое тело и один коллайдер по габариту кузова (детали — без коллайдеров).
    private static Transform Car(Transform parent, string name)
    {
        GameObject car = Empty(name, parent, Vector3.zero);
        KinematicBody(car);
        BoxCollider collider = car.AddComponent<BoxCollider>();
        collider.center = new Vector3(0f, 2.3f, 0f);
        collider.size = new Vector3(Half * 2f, 2.6f, CarLength);
        return car.transform;
    }

    private static GameObject Part(string name, Transform parent, Vector3 position, Vector3 size, Material material)
    {
        return Box(name, parent, position, size, material, false);
    }

    // Общее для вагона и локомотива: пол, оборудование под полом, низ и верх боковин, полоса, крыша, тележки.
    // doors — на левом борту вырезаются дверные проёмы (низ боковины и полоса идут кусками).
    private static void Shell(Transform car, float wallFront, bool doors)
    {
        float wallLength = wallFront + CarLength * 0.5f;
        float wallCenter = (wallFront - CarLength * 0.5f) * 0.5f;
        Part("Floor", car, new Vector3(0f, FloorY - 0.1f, 0f), new Vector3(Half * 2f, 0.2f, CarLength), dark);
        Part("Underframe", car, new Vector3(0f, 0.72f, 0f), new Vector3(2f, 0.45f, 4.6f), dark);
        for (int side = -1; side <= 1; side += 2)
        {
            string s = side < 0 ? "L" : "R";
            float[] runs = doors && side < 0
                ? new[] { -CarLength * 0.5f, -DoorCenter - DoorHalf, -DoorCenter + DoorHalf, DoorCenter - DoorHalf, DoorCenter + DoorHalf, CarLength * 0.5f }
                : new[] { -CarLength * 0.5f, wallFront };
            for (int i = 0; i < runs.Length; i += 2)
            {
                float c = (runs[i] + runs[i + 1]) * 0.5f, l = runs[i + 1] - runs[i];
                Part("WallLower" + s, car, new Vector3(side * WallX, (FloorY + WindowY0) * 0.5f, c), new Vector3(WallT, WindowY0 - FloorY, l), body);
                Part("Stripe" + s, car, new Vector3(side * (Half + 0.005f), 1.78f, doors ? c : 0f), new Vector3(0.02f, 0.14f, doors ? l : CarLength), stripe);
            }
            Part("WallUpper" + s, car, new Vector3(side * WallX, (WindowY1 + RoofY) * 0.5f, wallCenter),
                new Vector3(WallT, RoofY - WindowY1, wallLength), body);
        }
        Part("Roof", car, new Vector3(0f, RoofY + 0.07f, 0f), new Vector3(Half * 2f + 0.1f, 0.14f, CarLength + 0.1f), roof);
        Bogie(car, BogieHalfBase);
        Bogie(car, -BogieHalfBase);
    }

    // Тележка: две боковые рамы и две колёсные пары.
    private static void Bogie(Transform car, float z)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            Part("BogieFrame", car, new Vector3(side * 0.98f, 0.5f, z), new Vector3(0.14f, 0.3f, 2.9f), dark);
        }
        Wheelset(car, z + AxleHalfBase);
        Wheelset(car, z - AxleHalfBase);
    }

    // Колёсная пара: два колеса (цилиндры с осью X) и сквозная светлая «спица» — по ней видно вращение.
    private static void Wheelset(Transform car, float z)
    {
        Transform axle = Empty("Wheelset", car, new Vector3(0f, WheelRadius, z)).transform;
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject w = Cyl("Wheel", axle, new Vector3(side * RailwayBuilder.Gauge * 0.5f, 0f, 0f), WheelRadius * 2f, 0.12f, wheel, ColNone);
            w.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
        Part("Spoke", axle, Vector3.zero, new Vector3(RailwayBuilder.Gauge + 0.18f, 0.09f, WheelRadius * 1.3f), wheelMark);
        wheelsets.Add(axle);
    }

    // Торец с гармошкой перехода.
    private static void End(Transform car, float sign, bool bellows)
    {
        float z = sign * (CarLength * 0.5f - WallT * 0.5f);
        Part("EndWall", car, new Vector3(0f, (FloorY + RoofY) * 0.5f, z), new Vector3(Half * 2f, RoofY - FloorY, WallT), body);
        if (bellows) Part("Bellows", car, new Vector3(0f, 2.3f, sign * (CarLength * 0.5f + 0.25f)), new Vector3(1.5f, 2.3f, 0.5f), dark);
    }

    // Пассажирский вагон: 4 окна на сторону, сиденья у каждого окна по обе стороны прохода.
    private static Transform Wagon(Transform parent, int number)
    {
        body = Mat("TrainWagon", C(60, 110, 160));
        Transform car = Car(parent, "Wagon" + number);
        Shell(car, CarLength * 0.5f, true);
        End(car, 1f, true);
        End(car, -1f, true);

        float windowY = (WindowY0 + WindowY1) * 0.5f, windowH = WindowY1 - WindowY0;
        float[] piers = { -6.5f, -5.2f, -3.2f, -2.4f, -0.4f, 0.4f, 2.4f, 3.2f, 5.2f, 6.5f };   // пары [начало, конец]
        float[] doorPiers = { -6.5f, -DoorCenter - DoorHalf, -3.2f, -2.4f, -0.4f, 0.4f, 2.4f, 3.2f, DoorCenter + DoorHalf, 6.5f };
        float[] bays = { -4.2f, -1.4f, 1.4f, 4.2f };
        for (int side = -1; side <= 1; side += 2)
        {
            string s = side < 0 ? "L" : "R";
            if (side < 0) piers = doorPiers;   // со стороны платформы крайние простенки заняты дверями
            else piers = new[] { -6.5f, -5.2f, -3.2f, -2.4f, -0.4f, 0.4f, 2.4f, 3.2f, 5.2f, 6.5f };
            for (int i = 0; i < piers.Length; i += 2)
            {
                Part("Pier" + s, car, new Vector3(side * WallX, windowY, (piers[i] + piers[i + 1]) * 0.5f),
                    new Vector3(WallT, windowH, piers[i + 1] - piers[i]), body);
            }
            Part("Glass" + s, car, new Vector3(side * (WallX - 0.01f), windowY, 0f), new Vector3(0.02f, windowH, 10.4f), glass);
            foreach (float z in bays)
            {
                float x = side * 0.9f;
                Part("SeatCushion", car, new Vector3(x, FloorY + 0.45f, z - 0.1f), new Vector3(0.95f, 0.12f, 0.5f), seat);
                Part("SeatBack", car, new Vector3(x, FloorY + 0.8f, z - 0.4f), new Vector3(0.95f, 0.65f, 0.1f), seatFrame);
            }
        }
        Door(car, -DoorCenter);
        Door(car, DoorCenter);

        // Места пассажиров: по три в тамбуре у каждой двери (лицом к двери) и два в проходе.
        foreach (float sign in new[] { -1f, 1f })
        {
            float z = sign * DoorCenter;
            Spot(car, new Vector3(-0.7f, FloorY, z - sign * 0.3f), -90f);
            Spot(car, new Vector3(0.1f, FloorY, z + sign * 0.15f), -110f);
            Spot(car, new Vector3(0.75f, FloorY, z - sign * 0.45f), -100f);
            Spot(car, new Vector3(0f, FloorY, sign * 2.2f), sign > 0 ? 0f : 180f);
        }
        return car;
    }

    private static void Spot(Transform car, Vector3 position, float rotationY)
    {
        Transform spot = Empty("PassengerSpot", car, position).transform;
        spot.localRotation = Quaternion.Euler(0f, rotationY, 0f);
        spots.Add(spot);
    }

    // Линии ожидания: по четыре места по обе стороны от каждой двери, за жёлтой линией, лицом к пути.
    private static void BuildQueues(Transform parent)
    {
        Transform root = Empty("PlatformQueues", parent, Vector3.zero).transform;
        float z = RailwayBuilder.PlatformEdgeZ + 1.05f;
        for (int i = 0; i < doorways.Count; i++)
        {
            Vector3 d = doorways[i].position;
            GameObject queue = Empty("DoorQueue_" + i, root, new Vector3(d.x, RailwayBuilder.PlatformTop, z));
            Transform[] slots = new Transform[4];
            float[] dx = { -0.9f, 0.9f, -1.6f, 1.6f };
            for (int k = 0; k < 4; k++)
            {
                slots[k] = Empty("Slot", queue.transform, new Vector3(dx[k], 0f, k < 2 ? 0f : 0.15f)).transform;
                slots[k].localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            queue.AddComponent<PlatformPoint>().Configure(PlatformPointType.DoorQueue, slots);
        }
    }

    // Раздвижная дверь на левом борту: створка снаружи кузова (низ — окраска, верх — стекло) и зона проверки проёма.
    private static void Door(Transform car, float z)
    {
        Transform leaf = Empty("DoorLeaf", car, new Vector3(-(Half + 0.03f), 0f, z)).transform;
        Part("Panel", leaf, new Vector3(0f, (FloorY + WindowY0) * 0.5f, 0f), new Vector3(0.05f, WindowY0 - FloorY, LeafLength), body);
        Part("Glass", leaf, new Vector3(0f, (WindowY0 + WindowY1) * 0.5f, 0f), new Vector3(0.03f, WindowY1 - WindowY0, LeafLength), glass);
        leaves.Add(leaf);
        leafOffsets.Add(new Vector3(0f, 0f, -Mathf.Sign(z) * LeafSlide));
        doorways.Add(Empty("Doorway", car, new Vector3(-(Half + 0.45f), FloorY + 0.95f, z)).transform);
    }

    // Локомотив: машинное отделение с решётками, кабина спереди (z > 3.8) с окнами, пультом и двумя креслами.
    private static Transform Locomotive(Transform parent)
    {
        body = Mat("TrainLoco", C(190, 45, 40));
        Transform car = Car(parent, "Locomotive");
        const float front = 5.9f, cab = 3.8f, pillar = 5.3f;
        Shell(car, front, false);
        End(car, -1f, true);

        float windowY = (WindowY0 + WindowY1) * 0.5f, windowH = WindowY1 - WindowY0;
        for (int side = -1; side <= 1; side += 2)
        {
            string s = side < 0 ? "L" : "R";
            float x = side * WallX;
            Part("Band" + s, car, new Vector3(x, windowY, (cab - CarLength * 0.5f) * 0.5f), new Vector3(WallT, windowH, cab + CarLength * 0.5f), body);
            Part("CabGlass" + s, car, new Vector3(x, windowY, (cab + pillar) * 0.5f), new Vector3(0.02f, windowH, pillar - cab), glass);
            Part("CabPillar" + s, car, new Vector3(x, windowY, 5.8f), new Vector3(WallT, windowH, 1f), body);
            for (int i = 0; i < 4; i++)
            {
                Part("Grille" + s, car, new Vector3(side * (Half + 0.01f), windowY, -5f + i * 2f), new Vector3(0.03f, 0.6f, 1.4f), dark);
            }
        }

        // Лоб: нижняя часть, наклонное стекло (низ у z 6.5, верх у z 6.1), козырёк над стеклом.
        Part("Nose", car, new Vector3(0f, (FloorY + WindowY0) * 0.5f + 0.05f, 6.2f), new Vector3(Half * 2f, 0.9f, 0.6f), body);
        GameObject windscreen = Part("Windscreen", car, new Vector3(0f, 2.575f, 6.3f), new Vector3(2.8f, 1.12f, 0.05f), glass);
        windscreen.transform.localRotation = Quaternion.Euler(-20.9f, 0f, 0f);
        Part("CabCap", car, new Vector3(0f, 3.33f, 6.15f), new Vector3(Half * 2f, 0.45f, 0.5f), body);
        Part("BufferBeam", car, new Vector3(0f, 0.95f, 6.45f), new Vector3(Half * 2f, 0.35f, 0.3f), dark);
        Part("Coupler", car, new Vector3(0f, 0.95f, 6.75f), new Vector3(0.3f, 0.25f, 0.4f), dark);
        for (int side = -1; side <= 1; side += 2)
        {
            Part("Headlight", car, new Vector3(side * 0.9f, 1.75f, 6.51f), new Vector3(0.32f, 0.18f, 0.04f), headlight);
            Part("Taillight", car, new Vector3(side * 0.9f, 1.75f, -6.51f), new Vector3(0.22f, 0.16f, 0.04f), taillight);
        }

        // Кабина изнутри: перегородка, пульт, кресла машиниста и помощника.
        Part("CabPartition", car, new Vector3(0f, (FloorY + RoofY) * 0.5f, cab - 0.05f), new Vector3(Half * 2f - 0.2f, RoofY - FloorY, 0.06f), seatFrame);
        Part("Console", car, new Vector3(0f, FloorY + 0.45f, 5.65f), new Vector3(2.4f, 0.9f, 0.45f), dark);
        for (int side = -1; side <= 1; side += 2)
        {
            Part("CabSeat", car, new Vector3(side * 0.6f, FloorY + 0.45f, 4.7f), new Vector3(0.5f, 0.1f, 0.5f), seat);
            Part("CabSeatBack", car, new Vector3(side * 0.6f, FloorY + 0.8f, 4.42f), new Vector3(0.5f, 0.6f, 0.08f), seatFrame);
        }

        // Крыша: блок оборудования, два вентилятора, тифон.
        Part("RoofUnit", car, new Vector3(0f, RoofY + 0.34f, -3f), new Vector3(1.8f, 0.4f, 3f), roof);
        for (int i = 0; i < 2; i++)
        {
            Cyl("RoofFan", car, new Vector3(0f, RoofY + 0.21f, 0.2f + i * 1.2f), 1f, 0.15f, dark, ColNone);
        }
        Part("Horn", car, new Vector3(0.5f, RoofY + 0.22f, 5f), new Vector3(0.12f, 0.12f, 0.35f), stripe);
        return car;
    }
}
