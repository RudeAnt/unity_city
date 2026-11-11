using UnityEngine;

// ПЗ 12–16 (производительность физики): имена слоёв и матрица коллизий.
// Слои создаёт Editor-скрипт ProjectSetup; если слоя нет, код работает на слое Default.
public static class PhysicsLayers
{
    public const string Granule = "Granule";   // гранулы песка
    public const string Debris = "Debris";     // камни и кирпичи
    public const string Machine = "Machine";   // корпуса техники
    public const string Wheel = "Wheel";       // WheelCollider самосвала
    public const string Decor = "Decor";       // забор, конусы, каркас здания

    public static readonly string[] All = { Granule, Debris, Machine, Wheel, Decor };

    // Номер слоя по имени; 0 (Default), если слой не создан.
    public static int Get(string layerName)
    {
        int index = LayerMask.NameToLayer(layerName);
        return index < 0 ? 0 : index;
    }

    // Маска «сыпучие грузы». Если слои не созданы — проверяем все слои.
    public static int LooseMask
    {
        get
        {
            int granule = LayerMask.NameToLayer(Granule);
            int debris = LayerMask.NameToLayer(Debris);
            if (granule < 0 || debris < 0) return ~0;
            return (1 << granule) | (1 << debris);
        }
    }

    // Отключаем пары слоёв, которым незачем сталкиваться.
    public static void ApplyCollisionMatrix()
    {
        Ignore(Wheel, Granule);   // колёса не подпрыгивают на песчинках
        Ignore(Wheel, Debris);
        Ignore(Wheel, Machine);
        Ignore(Wheel, Wheel);
        Ignore(Decor, Granule);   // песок не считает столкновения с декором
        Ignore(Decor, Decor);
    }

    private static void Ignore(string a, string b)
    {
        int la = LayerMask.NameToLayer(a);
        int lb = LayerMask.NameToLayer(b);
        if (la < 0 || lb < 0) return;
        Physics.IgnoreLayerCollision(la, lb, true);
    }
}
