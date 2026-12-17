using UnityEngine;

// Аналитический решатель замкнутого четырёхзвенного шарнирного механизма колена (в плоскости YZ бедра).
// По известной точке опоры кривошипа A на бедре и рогу голени D находит точное положение шатунного пальца B
// так, чтобы длины кривошипа (rCrank) и шатуна (rCoupler) сохранялись без разрывов.
public static class FourBarKneeSolver
{
    public struct Result
    {
        public Vector2 pinB;           // (y, z) шарнир между кривошипом и шатуном
        public float crankPitchDeg;    // угол поворота вокруг локальной оси X
        public float couplerPitchDeg;
    }

    public static Result Solve(Vector2 pivotA, float rCrank, float rCoupler, Vector2 hornD)
    {
        Vector2 ad = hornD - pivotA;
        float dist = ad.magnitude;
        float minD = Mathf.Abs(rCrank - rCoupler) + 0.002f;
        float maxD = (rCrank + rCoupler) - 0.002f;
        float clamped = Mathf.Clamp(dist, minD, maxD);

        Vector2 dir = dist > 1e-5f ? ad / dist : Vector2.down;
        float x = (rCrank * rCrank - rCoupler * rCoupler + clamped * clamped) / (2f * clamped);
        float h = Mathf.Sqrt(Mathf.Max(0f, rCrank * rCrank - x * x));

        // Перпендикуляр в плоскости (y, z): (dir.y, -dir.x) -> задняя/тыльная ветвь (-z)
        Vector2 perp = new Vector2(dir.y, -dir.x);
        if (perp.y > 0f) perp = -perp;

        Vector2 b = pivotA + dir * x + perp * h;
        Vector2 ab = b - pivotA;
        Vector2 bd = hornD - b;

        // Для деталей, вытянутых вдоль локальной оси +Y: в Unity поворот around +X на theta переводят (0, 1, 0) в (0, cos(theta), sin(theta)) -> (y, z)
        return new Result
        {
            pinB = b,
            crankPitchDeg = Mathf.Atan2(ab.y, ab.x) * Mathf.Rad2Deg,
            couplerPitchDeg = Mathf.Atan2(bd.y, bd.x) * Mathf.Rad2Deg
        };
    }
}
