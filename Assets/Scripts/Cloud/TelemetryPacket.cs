using System;

// ПЗ 13–16: один пакет телеметрии всей площадки, который уходит в облако.
[Serializable]
public class TelemetryPacket
{
    public string siteId;
    public int sequence;          // порядковый номер пакета
    public long timestampMs;      // время отправки, миллисекунды Unix
    public float uptime;          // секунды с запуска сцены
    public int looseTotal;        // сколько всего гранул на площадке
    public MachineTelemetry[] machines;
}
