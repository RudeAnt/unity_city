using System;
using UnityEngine;

// ПЗ 13–16: собирает телеметрию техники (позиция, курс, скорость, рабочий орган, груз)
// в один пакет TelemetryPacket. Скорость считается по изменению позиции между замерами.
// Площадка стоит внутри города (02_City), поэтому координаты отправляются относительно siteOrigin —
// центра площадки: дашборд рисует план площадки ±50 м.
public class TelemetryCollector : MonoBehaviour
{
    public string siteId = "construction-site-1";
    public MachineBase[] machines;
    public GranuleSpawner[] granuleSpawners;
    public Transform siteOrigin;          // центр площадки; если не задан — мировые координаты
    public float sampleInterval = 0.25f;

    private Vector3[] lastPositions;
    private float[] speeds;
    private float sampleTimer;
    private int sequence;

    private void Start()
    {
        int n = machines == null ? 0 : machines.Length;
        lastPositions = new Vector3[n];
        speeds = new float[n];
        for (int i = 0; i < n; i++)
        {
            if (machines[i] != null) lastPositions[i] = machines[i].transform.position;
        }
    }

    private void Update()
    {
        if (machines == null || lastPositions == null) return;
        sampleTimer += Time.deltaTime;
        if (sampleTimer < sampleInterval) return;

        for (int i = 0; i < machines.Length; i++)
        {
            if (machines[i] == null) continue;
            Vector3 position = machines[i].transform.position;
            float instant = (position - lastPositions[i]).magnitude / sampleTimer;
            speeds[i] = Mathf.Lerp(speeds[i], instant, 0.5f);   // сглаживаем шум
            lastPositions[i] = position;
        }
        sampleTimer = 0f;
    }

    // Собирает текущий снимок состояния площадки.
    public TelemetryPacket BuildPacket()
    {
        int n = machines == null ? 0 : machines.Length;
        TelemetryPacket packet = new TelemetryPacket();
        packet.siteId = siteId;
        packet.sequence = ++sequence;
        packet.timestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        packet.uptime = Time.timeSinceLevelLoad;
        packet.machines = new MachineTelemetry[n];

        int loose = 0;
        if (granuleSpawners != null)
        {
            for (int i = 0; i < granuleSpawners.Length; i++)
            {
                if (granuleSpawners[i] != null) loose += granuleSpawners[i].SpawnedCount;
            }
        }
        packet.looseTotal = loose;

        for (int i = 0; i < n; i++)
        {
            MachineTelemetry data = new MachineTelemetry();
            MachineBase machine = machines[i];
            if (machine != null)
            {
                Transform t = machine.transform;
                Vector3 local = siteOrigin != null ? t.position - siteOrigin.position : t.position;
                data.id = machine.machineId;
                data.type = machine.MachineType;
                data.name = machine.displayName;
                data.x = Round(local.x);
                data.y = Round(local.y);
                data.z = Round(local.z);
                data.heading = Round(t.eulerAngles.y);
                data.speed = speeds != null && i < speeds.Length ? Round(speeds[i]) : 0f;
                data.tool = Round(machine.ToolValue);
                data.toolLabel = machine.ToolLabel;
                data.load = machine.LoadCount;
                data.active = machine.isControlled;
            }
            packet.machines[i] = data;
        }
        return packet;
    }

    private static float Round(float value)
    {
        return Mathf.Round(value * 100f) / 100f;
    }
}
