using System;

// ПЗ 13–16: телеметрия одной машины — то, что цифровой двойник знает о ней.
// Поля public и класс [Serializable], чтобы JsonUtility превратил объект в JSON.
[Serializable]
public class MachineTelemetry
{
    public string id;
    public string type;        // bulldozer / excavator / crane / truck
    public string name;
    public float x;
    public float y;
    public float z;
    public float heading;      // курс, градусы (0 — вдоль оси Z)
    public float speed;        // м/с
    public float tool;         // угол стрелы, высота отвала и т. п.
    public string toolLabel;
    public int load;           // количество груза
    public bool active;        // управляет ли машиной оператор
}
