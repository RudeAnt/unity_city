using System.Collections.Generic;
using UnityEngine;

// Editor-инструмент, ПЗ 4–5: описание одной приподнятой плиты (квартал, площадь, полоса тротуара) для
// SidewalkBuilder. Прямоугольник [x0, x1] × [z0, z1] высотой Height; у каждой стороны свои участки:
// «дорога» — бордюрный камень и полоса плитки шириной Band (тротуар), «край» — только бордюрный камень
// (плита выходит на газон или пустую землю), без участка — сторона примыкает к соседней плите.
// Углы у перекрёстков скругляются радиусом CornerRadius, у переходов в бордюре делаются пандусы (Notch).
// Стороны: 0 — юг (z0), 1 — восток (x1), 2 — север (z1), 3 — запад (x0); вдоль юга/севера координата — x,
// вдоль востока/запада — z. Углы: 0 — ЮЗ, 1 — ЮВ, 2 — СВ, 3 — СЗ.
public class SidewalkSlab
{
    public const float Height = 0.15f;        // высота бордюра над землёй (= PadHeight города), м
    public const float CurbWidth = 0.3f;      // ширина бордюрного камня, м
    public const float CornerRadius = 2f;     // радиус скругления угла у перекрёстка, м
    public const float RampDepth = 2f;        // длина пандуса поперёк тротуара (уклон 0.15 / 2 ≈ 4°), м
    public const float RampWidth = 3f;        // ширина пандуса = ширина «зебры», м

    public const int Tiles = 0, Curb = 1, Lawn = 2, Plaza = 3, Ramp = 4, Asphalt = 5;   // подмеши визуального меша

    public string name;
    public float x0, x1, z0, z1;
    public float band = 3f;                    // ширина тротуара от края дороги (с бордюром), м
    public int interior = Lawn;                // покрытие внутри: газон, брусчатка площади или плитка
    public string padName;                     // имя внутренней плиты-коллайдера (Pad у кварталов)
    public readonly List<Vector2>[] road = NewLists();
    public readonly List<Vector2>[] edge = NewLists();
    public readonly List<Vector2>[] notches = NewLists();
    public readonly bool[] rounded = new bool[4];

    public SidewalkSlab(string name, float x0, float x1, float z0, float z1)
    {
        this.name = name;
        this.x0 = x0; this.x1 = x1; this.z0 = z0; this.z1 = z1;
        padName = "Sidewalk_" + name;
    }

    private static List<Vector2>[] NewLists()
    {
        List<Vector2>[] lists = new List<Vector2>[4];
        for (int i = 0; i < 4; i++) lists[i] = new List<Vector2>();
        return lists;
    }

    public float From(int side) { return side % 2 == 0 ? x0 : z0; }
    public float To(int side) { return side % 2 == 0 ? x1 : z1; }

    public SidewalkSlab Road(int side) { road[side].Add(new Vector2(From(side), To(side))); return this; }
    public SidewalkSlab Road(int side, float a, float b) { road[side].Add(new Vector2(a, b)); return this; }
    public SidewalkSlab Edge(int side) { edge[side].Add(new Vector2(From(side), To(side))); return this; }
    public SidewalkSlab Edge(int side, float a, float b) { edge[side].Add(new Vector2(a, b)); return this; }
    public SidewalkSlab Notch(int side, float center) { notches[side].Add(new Vector2(center - RampWidth * 0.5f, center + RampWidth * 0.5f)); return this; }
    public SidewalkSlab Round(int corner) { rounded[corner] = true; return this; }

    public bool HasRoad(int side) { return road[side].Count > 0; }

    // Точка по координате вдоль стороны и глубине от края внутрь плиты (y = 0).
    public Vector3 Point(int side, float along, float depth)
    {
        switch (side)
        {
            case 0: return new Vector3(along, 0f, z0 + depth);
            case 1: return new Vector3(x1 - depth, 0f, along);
            case 2: return new Vector3(along, 0f, z1 - depth);
            default: return new Vector3(x0 + depth, 0f, along);
        }
    }

    // Наружная нормаль стороны (от плиты к дороге).
    public static Vector3 Outward(int side)
    {
        switch (side)
        {
            case 0: return Vector3.back;
            case 1: return Vector3.right;
            case 2: return Vector3.forward;
            default: return Vector3.left;
        }
    }

    public float Along(int side, float x, float z) { return side % 2 == 0 ? x : z; }

    public float Depth(int side, float x, float z)
    {
        switch (side)
        {
            case 0: return z - z0;
            case 1: return x1 - x;
            case 2: return z1 - z;
            default: return x - x0;
        }
    }

    // Углы стороны: в начале (меньшая координата) и в конце.
    public static int StartCorner(int side) { return side == 0 ? 0 : side == 1 ? 1 : side == 2 ? 3 : 0; }
    public static int EndCorner(int side) { return side == 0 ? 1 : side == 1 ? 2 : side == 2 ? 2 : 3; }

    // Центр скругления угла (внутренняя точка на расстоянии CornerRadius от обеих сторон).
    public Vector3 CornerCenter(int corner)
    {
        float r = CornerRadius;
        switch (corner)
        {
            case 0: return new Vector3(x0 + r, 0f, z0 + r);
            case 1: return new Vector3(x1 - r, 0f, z0 + r);
            case 2: return new Vector3(x1 - r, 0f, z1 - r);
            default: return new Vector3(x0 + r, 0f, z1 - r);
        }
    }

    // Внешняя вершина угла плиты (за дугой скругления — асфальт перекрёстка).
    public Vector3 CornerPoint(int corner)
    {
        switch (corner)
        {
            case 0: return new Vector3(x0, 0f, z0);
            case 1: return new Vector3(x1, 0f, z0);
            case 2: return new Vector3(x1, 0f, z1);
            default: return new Vector3(x0, 0f, z1);
        }
    }

    // Начальный угол дуги скругления (градусы в плоскости XZ: 0 — +X, 90 — +Z); дуга идёт на 90° дальше.
    public static float CornerStartAngle(int corner)
    {
        return corner == 0 ? 180f : corner == 1 ? 270f : corner == 2 ? 0f : 90f;
    }
}
