using UnityEngine;

// ПЗ 6–7, задание 2: данные одного человека в зоне вокзала (без MonoBehaviour — хранятся в StationPassengers).
public class StationPerson
{
    public PedestrianAI ai;
    public StationPersonState state;
    public StationGroup group;
    public PlatformPoint point;     // точка интереса или очередь, к которой он относится
    public Transform slot;          // занятый слот
    public Transform spot;          // место в вагоне (маркер вагона или свой якорь после посадки)
    public Transform car;           // вагон, в котором он едет
    public int door = -1;           // номер двери (TrainDoors.Doorways)
    public float startTime;         // когда начать движение (задержка выхода, разнос в группе)
    public bool started;            // путь уже назначен пешеходу
    public float sillDistance;      // расстояние по пути до порога (у входящего — до прыжка: прыгнул — значит, успел)
    public float landDistance = -1f;   // у выходящего — точка приземления на платформе по пути (-1 — не проходит дверь)
    public StationPerson leader;    // кому уступаем проход в двери (идёт перед нами)
    public WaypointPath path;       // собственный путь (переиспользуется)
    public Transform anchor;        // собственный якорь для поездки после посадки
}
