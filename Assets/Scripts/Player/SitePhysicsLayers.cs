using UnityEngine;

// Имена физических слоёв стройплощадки и матрица столкновений.
// Слои создаёт сцена; если слоя нет, код работает на слое Default.
public static class SitePhysicsLayers
{
    public const string Granule = "Granule";   // песчинки
    public const string Debris = "Debris";     // камни, кирпичи, грузы крана
    public const string Machine = "Machine";   // корпуса техники
    public const string Wheel = "Wheel";       // WheelCollider самосвала
    public const string Decor = "Decor";       // забор, каркас здания, вагончики

    public static readonly string[] All = { Granule, Debris, Machine, Wheel, Decor };

    public static int Get(string layerName)
    {
        int index = LayerMask.NameToLayer(layerName);
        return index < 0 ? 0 : index;
    }

    // Маска сыпучих грузов (песок, камни, кирпичи).
    public static int LooseMask
    {
        get
        {
            int g = LayerMask.NameToLayer(Granule), d = LayerMask.NameToLayer(Debris);
            if (g < 0 || d < 0) return ~0;
            return (1 << g) | (1 << d);
        }
    }

    // Отключаем пары слоёв, которым незачем сталкиваться: колёса с грузом и техникой, песок с декором.
    public static void ApplyCollisionRules()
    {
        Ignore(Wheel, Granule);
        Ignore(Wheel, Debris);
        Ignore(Wheel, Machine);
        Ignore(Wheel, Wheel);
        Ignore(Decor, Granule);
        Ignore(Decor, Decor);
    }

    private static void Ignore(string a, string b)
    {
        int la = LayerMask.NameToLayer(a), lb = LayerMask.NameToLayer(b);
        if (la >= 0 && lb >= 0) Physics.IgnoreLayerCollision(la, lb, true);
    }
}
