using UnityEditor;
using UnityEngine;
using static BuildKit;

// Editor-инструмент, ПЗ 4–5: префабы повторяющихся элементов улицы — фонарь, урна, дорожные указатели
// (вокзал, аэропорт, парковка). Каждый префаб — один меш с подмешами (один рендерер на объект),
// меш хранится ассетом в Assets/Prefabs/Meshes. В городе экземпляры лежат под City_Static и помечены
// Static — Unity собирает их в статические батчи.
public static class StreetPrefabs
{
    public const string MeshFolder = PrefabsFolder + "/Meshes";

    public static GameObject Lamp, Bin, SignStationAhead, SignStationRight, SignAirportAhead, SignAirportRight, SignParking;

    private static Material metal, glow, binPaint, signBlue, signWhite;

    public static void BuildAll()
    {
        if (!AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.CreateFolder(PrefabsFolder, "Meshes");
        metal = Mat("Metal", C(90, 95, 100));
        glow = Glow("StreetLampGlow", C(255, 240, 200), new Color(1f, 0.9f, 0.6f));
        binPaint = Mat("BinPaint", C(45, 85, 60));
        signBlue = Mat("SignBlue", C(30, 80, 170));
        signWhite = Mat("SignWhite", C(240, 240, 240));

        Lamp = BuildLamp();
        Bin = BuildBin();
        SignStationAhead = BuildSign("Sign_StationAhead", 0, 1);
        SignStationRight = BuildSign("Sign_StationRight", 0, 2);
        SignAirportAhead = BuildSign("Sign_AirportAhead", 1, 1);
        SignAirportRight = BuildSign("Sign_AirportRight", 1, 2);
        SignParking = BuildSign("Sign_Parking", 2, 0);
    }

    // Фонарь 6 м: основание, столб, кронштейн вдоль +Z (к дороге), плафон снизу светится.
    private static GameObject BuildLamp()
    {
        MeshBatch batch = new MeshBatch(2);
        Matrix4x4 m = Matrix4x4.identity;
        batch.Prism(0, m, Vector3.zero, 0.16f, 0.4f, 10);
        batch.Prism(0, m, new Vector3(0f, 0.4f, 0f), 0.075f, 5.6f, 10);
        batch.Box(0, m, new Vector3(0f, 5.92f, 0.55f), new Vector3(0.08f, 0.08f, 1.2f));
        batch.Box(0, m, new Vector3(0f, 5.86f, 1.2f), new Vector3(0.34f, 0.12f, 0.62f));
        batch.Box(1, m, new Vector3(0f, 5.79f, 1.2f), new Vector3(0.26f, 0.03f, 0.5f));

        GameObject go = MeshObject("Lamp", batch, new[] { metal, glow });
        CapsuleCollider col = go.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 3f, 0f);
        col.radius = 0.16f;
        col.height = 6f;
        AddCullLod(go, 0.012f);
        return SavePrefab(go, "StreetLamp");
    }

    // Урна: зелёный корпус-призма и металлический обод.
    private static GameObject BuildBin()
    {
        MeshBatch batch = new MeshBatch(2);
        Matrix4x4 m = Matrix4x4.identity;
        batch.Prism(0, m, Vector3.zero, 0.2f, 0.74f, 10);
        batch.Prism(1, m, new Vector3(0f, 0.74f, 0f), 0.23f, 0.06f, 10);
        GameObject go = MeshObject("Bin", batch, new[] { binPaint, metal });
        BoxCollider col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.4f, 0f);
        col.size = new Vector3(0.46f, 0.8f, 0.46f);
        AddCullLod(go, 0.01f);
        return SavePrefab(go, "StreetBin");
    }

    // Указатель: столб и синяя табличка лицом к +Z. kind: 0 — поезд, 1 — самолёт, 2 — «P»; arrow: 0 — нет, 1 — прямо, 2 — направо.
    private static GameObject BuildSign(string name, int kind, int arrow)
    {
        MeshBatch batch = new MeshBatch(3);
        Matrix4x4 m = Matrix4x4.identity;
        const float plateY = 2.55f, face = 0.03f;
        batch.Prism(0, m, Vector3.zero, 0.04f, plateY, 8);
        batch.Box(1, m, new Vector3(0f, plateY, 0f), new Vector3(0.7f, 0.9f, 0.04f));
        float iconY = arrow == 0 ? plateY : plateY + 0.15f;
        if (kind == 0)
        {
            Glyph(batch, m, 0f, iconY + 0.02f, 0.34f, 0.26f, face);           // кузов локомотива
            Glyph(batch, m, 0f, iconY + 0.17f, 0.26f, 0.04f, face);           // крыша
            Glyph(batch, m, -0.1f, iconY - 0.14f, 0.07f, 0.05f, face);        // колёса
            Glyph(batch, m, 0.1f, iconY - 0.14f, 0.07f, 0.05f, face);
            batch.Box(1, m, new Vector3(0f, iconY + 0.06f, face + 0.012f), new Vector3(0.24f, 0.09f, 0.01f));  // окно
        }
        else if (kind == 1)
        {
            Glyph(batch, m, 0f, iconY, 0.07f, 0.42f, face);                   // фюзеляж
            Glyph(batch, m, 0f, iconY + 0.03f, 0.44f, 0.07f, face);           // крылья
            Glyph(batch, m, 0f, iconY - 0.17f, 0.18f, 0.05f, face);           // хвост
        }
        else
        {
            // Буква «P». Табличку видят со стороны +Z, поэтому «право» для зрителя — это −X.
            Glyph(batch, m, 0.1f, plateY, 0.08f, 0.5f, face);
            Glyph(batch, m, 0f, plateY + 0.21f, 0.22f, 0.08f, face);
            Glyph(batch, m, 0f, plateY + 0.01f, 0.22f, 0.08f, face);
            Glyph(batch, m, -0.11f, plateY + 0.11f, 0.08f, 0.28f, face);
        }
        if (arrow != 0)
        {
            Vector3 pivot = new Vector3(0f, plateY - 0.25f, 0f);
            Matrix4x4 a = Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, arrow == 2 ? 90f : 0f), Vector3.one);
            Glyph(batch, a, 0f, -0.03f, 0.06f, 0.2f, face);
            Matrix4x4 left = a * Matrix4x4.TRS(new Vector3(-0.045f, 0.05f, 0f), Quaternion.Euler(0f, 0f, -45f), Vector3.one);
            Matrix4x4 right = a * Matrix4x4.TRS(new Vector3(0.045f, 0.05f, 0f), Quaternion.Euler(0f, 0f, 45f), Vector3.one);
            Glyph(batch, left, 0f, 0f, 0.06f, 0.15f, face);
            Glyph(batch, right, 0f, 0f, 0.06f, 0.15f, face);
        }
        GameObject go = MeshObject(name, batch, new[] { metal, signBlue, signWhite });
        CapsuleCollider col = go.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 1.5f, 0f);
        col.radius = 0.08f;
        col.height = 3f;
        AddCullLod(go, 0.008f);
        return SavePrefab(go, name);
    }

    // Белый элемент пиктограммы на лицевой стороне таблички.
    private static void Glyph(MeshBatch batch, Matrix4x4 m, float x, float y, float w, float h, float face)
    {
        batch.Box(2, m, new Vector3(x, y, face), new Vector3(w, h, 0.01f));
    }

    // Объект с мешем-ассетом (префаб не может ссылаться на меш из сцены).
    private static GameObject MeshObject(string name, MeshBatch batch, Material[] materials)
    {
        Material[] used;
        Mesh mesh = batch.ToMesh(name, materials, out used);
        string path = MeshFolder + "/" + name + ".asset";
        Mesh asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (asset == null) AssetDatabase.CreateAsset(mesh, path);
        else
        {
            EditorUtility.CopySerialized(mesh, asset);
            Object.DestroyImmediate(mesh);
            mesh = asset;
        }
        GameObject go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = used;
        return go;
    }
}
