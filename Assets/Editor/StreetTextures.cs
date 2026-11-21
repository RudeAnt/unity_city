using System.IO;
using UnityEditor;
using UnityEngine;
using static BuildKit;

// Editor-инструмент, ПЗ 4–5: процедурные текстуры улиц (без внешних ассетов) и материалы с ними.
// Тротуарная плитка 0.5 × 0.5 м со швами, брусчатка площади «вразбежку», бордюрный камень (гранит, стык
// через 1 м), тактильная плитка пандусов (жёлтая, с рифами). Пиксели считаются в коде с фиксированным
// зерном и пишутся в PNG в Assets/Materials/Textures — повторная сборка даёт те же файлы.
public static class StreetTextures
{
    public const string Folder = MaterialsFolder + "/Textures";
    public const float TileRepeat = 1f;     // м на один повтор текстуры плитки (2 × 2 плитки)
    public const float PaverRepeat = 1f;    // брусчатка площади
    public const float CurbRepeat = 1f;     // бордюрный камень: один камень на метр
    public const float TactileRepeat = 0.5f;

    public static Material Sidewalk()
    {
        return Textured("SidewalkTiles", Texture("SidewalkTiles", 256, 256, SidewalkPixel), new Color(1f, 1f, 1f));
    }

    public static Material Plaza()
    {
        return Textured("PlazaPavers", Texture("PlazaPavers", 256, 256, PaverPixel), new Color(1f, 1f, 1f));
    }

    public static Material Curb()
    {
        return Textured("CurbStone", Texture("CurbStone", 256, 64, CurbPixel), new Color(1f, 1f, 1f));
    }

    public static Material Tactile()
    {
        return Textured("TactileTiles", Texture("TactileTiles", 128, 128, TactilePixel), new Color(1f, 1f, 1f));
    }

    private static Material Textured(string name, Texture2D texture, Color tint)
    {
        Material material = Mat(name, tint);
        material.mainTexture = texture;
        material.mainTextureScale = Vector2.one;
        EditorUtility.SetDirty(material);
        return material;
    }

    private delegate Color32 Pixel(int x, int y, int w, int h);

    // PNG пишется, только если пиксели поменялись; импорт — с повтором (Repeat) и mip-уровнями.
    private static Texture2D Texture(string name, int w, int h, Pixel pixel)
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(MaterialsFolder, "Textures");
        string path = Folder + "/" + name + ".png";
        Color32[] data = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) data[y * w + x] = pixel(x, y, w, h);
        Texture2D tmp = new Texture2D(w, h, TextureFormat.RGB24, false);
        tmp.SetPixels32(data);
        tmp.Apply();
        byte[] png = tmp.EncodeToPNG();
        Object.DestroyImmediate(tmp);
        if (!File.Exists(path) || !Same(File.ReadAllBytes(path), png))
        {
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer != null && (importer.wrapMode != TextureWrapMode.Repeat || !importer.mipmapEnabled || importer.anisoLevel != 4))
        {
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // Детерминированный шум 0…1 по целым координатам.
    private static float Noise(int x, int y, int seed)
    {
        uint n = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
        n = (n ^ (n >> 13)) * 1274126177u;
        n ^= n >> 16;
        return (n & 0xFFFF) / 65535f;
    }

    private static Color32 Shade(Color baseColor, float k)
    {
        Color c = baseColor * k;
        c.a = 1f;
        return c;
    }

    // Плитка 0.5 м: 128 пикселей на плитку, шов 3 пикселя, у каждой плитки свой оттенок.
    private static Color32 SidewalkPixel(int x, int y, int w, int h)
    {
        const int tile = 128, seam = 3;
        int tx = x / tile, ty = y / tile, lx = x % tile, ly = y % tile;
        Color stone = new Color(0.70f, 0.69f, 0.66f);
        if (lx < seam || ly < seam) return Shade(stone, 0.55f + 0.05f * Noise(x, y, 1));
        float tileTone = 0.93f + 0.12f * Noise(tx, ty, 2);
        float grain = 0.95f + 0.07f * Noise(x, y, 3);
        float bevel = (lx < seam + 2 || ly < seam + 2 || lx > tile - 3 || ly > tile - 3) ? 0.9f : 1f;
        return Shade(stone, tileTone * grain * bevel);
    }

    // Брусчатка 0.5 × 0.25 м вразбежку: ряды по 64 пикселя, каждый второй сдвинут на полкамня.
    private static Color32 PaverPixel(int x, int y, int w, int h)
    {
        const int rowH = 64, brickW = 128, seam = 3;
        int row = y / rowH;
        int sx = x + (row % 2 == 1 ? brickW / 2 : 0);
        int col = (sx / brickW) % (w / brickW);
        int lx = sx % brickW, ly = y % rowH;
        Color stone = new Color(0.78f, 0.70f, 0.58f);
        if (lx < seam || ly < seam) return Shade(stone, 0.5f + 0.05f * Noise(x, y, 4));
        float tone = 0.86f + 0.2f * Noise(col, row, 5);
        return Shade(stone, tone * (0.95f + 0.07f * Noise(x, y, 6)));
    }

    // Гранитный бордюр: серый с крапом, тёмный стык на краю текстуры (стык через каждый метр).
    private static Color32 CurbPixel(int x, int y, int w, int h)
    {
        Color granite = new Color(0.47f, 0.48f, 0.50f);
        if (x < 3) return Shade(granite, 0.45f);
        float speck = Noise(x, y, 7);
        float k = speck > 0.93f ? 1.35f : speck < 0.06f ? 0.65f : 0.92f + 0.12f * Noise(x / 3, y / 3, 8);
        if (y > h - 4) k *= 1.12f;   // светлая фаска верхнего ребра
        return Shade(granite, k);
    }

    // Тактильная плитка: жёлтая, 4 × 4 рифа на повтор (0.5 м), шов по краю.
    private static Color32 TactilePixel(int x, int y, int w, int h)
    {
        Color yellow = new Color(0.86f, 0.72f, 0.22f);
        if (x < 2 || y < 2) return Shade(yellow, 0.6f);
        float cx = (x % 32) - 16f, cy = (y % 32) - 16f;
        float r = Mathf.Sqrt(cx * cx + cy * cy);
        float k = r < 9f ? 1.12f - r * 0.01f : r < 11f ? 0.78f : 0.95f;
        return Shade(yellow, k * (0.96f + 0.06f * Noise(x, y, 9)));
    }
}
