using UnityEngine;

// Editor-инструмент, ПЗ 4–7: дорожная разметка города в один меш (MeshBatch) — осевая (прерывистая, у перекрёстка
// сплошная), кромки проезжей части, стоп-линии на подходах к перекрёсткам, «зебры», разметка парковки.
// Раньше каждый штрих был отдельным кубом (≈160 рендереров), теперь вся разметка участка — один рендерер.
public static class RoadMarkings
{
    public const float Y = 0.036f;              // чуть выше асфальта (0.03)
    public const float LineWidth = 0.15f;
    public const float EdgeOffset = 5.6f;       // кромка: в 0.4 м от бордюра при полуширине дороги 6 м
    public const float StopLineOffset = 12.4f;  // середина стоп-линии от центра перекрёстка
    public const float StopLineWidth = 0.4f;
    public const float ZebraOffset = 9.5f;      // середина «зебры» от центра перекрёстка (зебра 8…11 м)
    public const float ZebraLength = 3f;
    public const float EdgeGap = 11.5f;         // кромки прерываются на перекрёстке и «зебре»
    public const float SolidApproach = 10f;     // сплошная осевая перед стоп-линией, м

    // Линия вдоль X (z — середина) и вдоль Z (x — середина).
    public static void LineX(MeshBatch b, float x0, float x1, float z, float width)
    {
        b.TopRect(0, Mathf.Min(x0, x1), Mathf.Max(x0, x1), z - width * 0.5f, z + width * 0.5f, Y, 1f);
    }

    public static void LineZ(MeshBatch b, float z0, float z1, float x, float width)
    {
        b.TopRect(0, x - width * 0.5f, x + width * 0.5f, Mathf.Min(z0, z1), Mathf.Max(z0, z1), Y, 1f);
    }

    // Прерывистая линия: штрих dash, промежуток gap, штрихи равномерно распределены по отрезку.
    public static void Dashed(MeshBatch b, bool alongZ, float from, float to, float c, float width, float dash, float gap)
    {
        float length = to - from;
        if (length < dash) return;
        int count = Mathf.Max(1, Mathf.FloorToInt((length + gap) / (dash + gap)));
        float start = from + (length - (count * dash + (count - 1) * gap)) * 0.5f;
        for (int i = 0; i < count; i++)
        {
            float a = start + i * (dash + gap);
            if (alongZ) LineZ(b, a, a + dash, c, width); else LineX(b, a, a + dash, c, width);
        }
    }

    // Участок двухполосной дороги шириной 12 м между from и to (вдоль Z при alongZ, иначе вдоль X), c — ось.
    // fromCross/toCross — на конце перекрёсток: стоп-линия, сплошная осевая перед ней, разрыв кромок.
    public static void Segment(MeshBatch b, bool alongZ, float c, float from, float to, bool fromCross, bool toCross)
    {
        float a = from + (fromCross ? StopLineOffset + StopLineWidth * 0.5f : 0f);
        float e = to - (toCross ? StopLineOffset + StopLineWidth * 0.5f : 0f);
        float dashFrom = a + (fromCross ? SolidApproach : 0f), dashTo = e - (toCross ? SolidApproach : 0f);
        if (fromCross) Line(b, alongZ, a, dashFrom, c);
        if (toCross) Line(b, alongZ, dashTo, e, c);
        Dashed(b, alongZ, dashFrom, dashTo, c, LineWidth, 3f, 5f);

        float edgeFrom = from + (fromCross ? EdgeGap : 0f), edgeTo = to - (toCross ? EdgeGap : 0f);
        Line(b, alongZ, edgeFrom, edgeTo, c - EdgeOffset);
        Line(b, alongZ, edgeFrom, edgeTo, c + EdgeOffset);

        // Стоп-линии: движение в +направлении идёт по правой половине (c + …) для дорог вдоль Z,
        // и по половине c − … для дорог вдоль X (восток — южная полоса).
        if (toCross) StopLine(b, alongZ, to - StopLineOffset, alongZ ? c : c - 6f, alongZ ? c + 6f : c);
        if (fromCross) StopLine(b, alongZ, from + StopLineOffset, alongZ ? c - 6f : c, alongZ ? c : c + 6f);
    }

    private static void Line(MeshBatch b, bool alongZ, float from, float to, float c)
    {
        if (to - from < 0.05f) return;
        if (alongZ) LineZ(b, from, to, c, LineWidth); else LineX(b, from, to, c, LineWidth);
    }

    // Стоп-линия поперёк дороги на координате at, от across0 до across1 (с отступом 0.1 м от оси и кромки).
    private static void StopLine(MeshBatch b, bool alongZ, float at, float across0, float across1)
    {
        float lo = Mathf.Min(across0, across1) + 0.1f, hi = Mathf.Max(across0, across1) - 0.1f;
        if (alongZ) LineX(b, lo, hi, at, StopLineWidth); else LineZ(b, lo, hi, at, StopLineWidth);
    }

    // Четыре «зебры» перекрёстка с центром (cx, cz): полосы 0.7 м через 2.4 м поперёк дороги шириной 12 м.
    public static void Zebras(MeshBatch b, float cx, float cz)
    {
        for (int k = 0; k < 5; k++)
        {
            float o = -4.8f + k * 2.4f;
            foreach (float sgn in new[] { -1f, 1f })
            {
                float z = cz + sgn * ZebraOffset, x = cx + sgn * ZebraOffset;
                b.TopRect(0, cx + o - 0.35f, cx + o + 0.35f, z - ZebraLength * 0.5f, z + ZebraLength * 0.5f, Y, 1f);
                b.TopRect(0, x - ZebraLength * 0.5f, x + ZebraLength * 0.5f, cz + o - 0.35f, cz + o + 0.35f, Y, 1f);
            }
        }
    }
}
