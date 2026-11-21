using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-инструмент, ПЗ 4–7 (и сверка ПЗ 12–16): отчёт о планировке 02_City в лог — дороги, тротуары и бордюры,
// вокзал и аэродром, пути WaypointPath (кто по ним ездит/ходит, какие светофоры), число рендереров города.
// Дополнительно считает «отпечаток» защищённых частей сцены (стройплощадка с техникой и краном, рельеф Terrain,
// колея, стенд механизма и фаски бордюров у стенда): если после пересборки города хеши совпали — эти части
// не изменились. Только чтение сцены. Полный текст отчёта и отпечатка пишется в Logs/CityLayoutReport.txt
// и Logs/CityFingerprint.txt. Batch: -executeMethod CityLayoutReport.RunInCity
public static class CityLayoutReport
{
    private static readonly string[] ProtectedRoots = { "ConstructionSite", "MechanismStand" };
    private const float StandCurbRadius = 12f;   // фаски бордюров в этом радиусе от стенда входят в отпечаток

    [MenuItem("Tools/Report City Layout (02_City)")]
    public static void RunInCity()
    {
        EditorSceneManager.OpenScene(BuildKit.ScenePath(CitySceneBuilder.SceneName), OpenSceneMode.Single);
        Report();
    }

    public static void Report()
    {
        StringBuilder log = new StringBuilder("CityLayoutReport (02_City):\n");
        ReportRoots(log);
        ReportRoads(log);
        ReportSidewalks(log);
        ReportStationAndAirport(log);
        ReportPaths(log);
        ReportRenderers(log);

        StringBuilder print = new StringBuilder();
        log.AppendLine("Отпечаток защищённых частей:");
        foreach (string rootName in ProtectedRoots)
        {
            GameObject root = GameObject.Find(rootName);
            string text = root != null ? Fingerprint(root.transform) : "нет объекта";
            print.AppendLine("### " + rootName).Append(text);
            log.AppendLine("  " + rootName + ": " + Hash(text) + " (" + Count(root) + " объектов)");
        }
        string terrain = TerrainFingerprint();
        print.AppendLine("### Terrain").Append(terrain);
        log.AppendLine("  Terrain (высоты, размер, позиция): " + Hash(terrain));
        string curbs = StandCurbFingerprint();
        print.AppendLine("### StandCurbs").Append(curbs);
        log.AppendLine("  бордюры и фаски у стенда (r = " + StandCurbRadius + " м): " + Hash(curbs));

        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/CityLayoutReport.txt", log.ToString());
        File.WriteAllText("Logs/CityFingerprint.txt", print.ToString());
        Debug.Log(log.ToString());
    }

    private static void ReportRoots(StringBuilder log)
    {
        List<string> names = new List<string>();
        foreach (GameObject go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            names.Add(go.name + "[" + Count(go) + "]");
        }
        log.AppendLine("Корни сцены: " + string.Join(", ", names.ToArray()));
    }

    // Дороги: асфальтовые полосы (Road_*, Forecourt_*), разметка, тоннели на краях.
    private static void ReportRoads(StringBuilder log)
    {
        log.AppendLine("Дороги (асфальт, x/z — границы):");
        int markings = 0, tunnels = 0;
        foreach (Renderer r in Object.FindObjectsOfType<Renderer>())
        {
            string n = r.gameObject.name;
            if (n.StartsWith("Road_") || n.StartsWith("Forecourt") || n == "Runway" || n == "Driveway")
            {
                log.AppendLine("  " + n + ": " + Rect(r.bounds) + (r.GetComponent<Collider>() != null ? ", коллайдер" : ", без коллайдера"));
            }
            else if (n == "Dash" || n == "Zebra" || n.StartsWith("RoadMarkings") || n.StartsWith("Markings")) markings++;
            else if (n == "Tunnel") { tunnels++; log.AppendLine("  тоннель: " + Rect(r.bounds)); }
        }
        log.AppendLine("  объектов разметки: " + markings + ", тоннелей: " + tunnels);
    }

    // Тротуары: плиты-бордюры (Pad, Sidewalk_*), пандусы, скругления, фаски, фонари и урны.
    private static void ReportSidewalks(StringBuilder log)
    {
        Dictionary<string, int> kinds = new Dictionary<string, int>();
        float minH = float.MaxValue, maxH = 0f;
        int slabs = 0;
        foreach (BoxCollider box in Object.FindObjectsOfType<BoxCollider>())
        {
            if (!CurbChamferBuilder.IsCurbSlab(box)) continue;
            slabs++;
            minH = Mathf.Min(minH, box.bounds.max.y);
            maxH = Mathf.Max(maxH, box.bounds.max.y);
            string kind = box.name.Split('_')[0];
            kinds[kind] = kinds.TryGetValue(kind, out int c) ? c + 1 : 1;
        }
        List<string> list = new List<string>();
        foreach (var pair in kinds) list.Add(pair.Key + " ×" + pair.Value);
        log.AppendLine("Тротуары: плит-бордюров " + slabs + " (" + string.Join(", ", list.ToArray()) + "), верх " +
                       minH.ToString("0.00") + "–" + maxH.ToString("0.00") + " м");
        log.AppendLine("  скруглений углов: " + CountNamed("CurbCorner") + ", пандусов: " + CountNamed("CurbRamp") +
                       ", фасок: " + CountChildren(CurbChamferBuilder.RootName) + ", фонарей: " + (CountNamed("Lamp") + CountNamed("StreetLamp")) +
                       ", урн: " + CountNamed("StreetBin") + ", знаков: " + CountPrefix("Sign_"));
        foreach (string n in new[] { "Block_1_0", "Block_2_1", "Plaza", "SiteSidewalks" })
        {
            GameObject go = GameObject.Find(n);
            if (go == null) continue;
            List<string> parts = new List<string>();
            foreach (Transform child in go.transform)
            {
                if (child.name == "Building" || child.name == "Tree" || child.name.Contains("Lamp") || child.name.Contains("Bin")) continue;
                Renderer r = child.GetComponent<Renderer>();
                Material m = r != null ? r.sharedMaterial : null;
                parts.Add(child.name + (m != null ? "(" + m.name + (m.mainTexture != null ? ", текстура" : "") + ")" : ""));
            }
            log.AppendLine("  " + n + ": " + string.Join(", ", parts.ToArray()));
        }
    }

    private static void ReportStationAndAirport(StringBuilder log)
    {
        foreach (string n in new[] { "Station", "Airport" })
        {
            GameObject go = GameObject.Find(n);
            if (go == null) { log.AppendLine(n + ": нет"); continue; }
            List<string> parts = new List<string>();
            foreach (Transform child in go.transform)
            {
                Renderer r = child.GetComponentInChildren<Renderer>();
                if (r == null) continue;
                parts.Add(child.name + " " + Rect(r.bounds));
            }
            log.AppendLine(n + ": " + string.Join("; ", parts.ToArray()));
        }
        GameObject stop = GameObject.Find("TrainStop");
        if (stop != null) log.AppendLine("  остановка поезда: " + V(stop.transform.position));
        GameObject touchdown = GameObject.Find("Touchdown");
        if (touchdown != null) log.AppendLine("  касание самолёта: " + V(touchdown.transform.position));
    }

    // Пути: кто использует (машины/пешеходы), кольцо или сквозной, точки (x; z), светофоры на точках.
    private static void ReportPaths(StringBuilder log)
    {
        log.AppendLine("Пути WaypointPath:");
        WaypointPath[] paths = Object.FindObjectsOfType<WaypointPath>();
        System.Array.Sort(paths, (a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (WaypointPath path in paths)
        {
            string user = path.GetComponent<CarSpawner>() != null ? "машины" :
                path.GetComponent<PedestrianSpawner>() != null ? "пешеходы" : "—";
            StringBuilder pts = new StringBuilder();
            int stops = 0;
            if (path.points != null)
            {
                foreach (Transform p in path.points)
                {
                    if (p == null) continue;
                    TrafficStop stop = p.GetComponent<TrafficStop>();
                    if (stop != null && stop.signal != null) stops++;
                    pts.Append("(" + p.position.x.ToString("0.#") + ";" + p.position.z.ToString("0.#") + (stop != null ? "*" : "") + ") ");
                }
            }
            log.AppendLine("  " + path.name + " [" + user + ", " + (path.loop ? "кольцо" : "сквозной") + ", R=" + path.cornerRadius +
                           ", стопов " + stops + ", длина " + path.Length.ToString("0") + " м]: " + pts);
        }
    }

    private static void ReportRenderers(StringBuilder log)
    {
        foreach (string n in new[] { "City_Static", "City_Dynamic", "CurbChamfers" })
        {
            GameObject go = GameObject.Find(n);
            if (go == null) continue;
            int renderers = go.GetComponentsInChildren<Renderer>(true).Length;
            int colliders = go.GetComponentsInChildren<Collider>(true).Length;
            log.AppendLine("Рендереров в " + n + ": " + renderers + ", коллайдеров: " + colliders);
        }
    }

    // ---------- Отпечаток ----------

    // Иерархия, трансформы, компоненты и их сериализованные поля (ссылки — по имени объекта, а не по id).
    private static string Fingerprint(Transform root)
    {
        StringBuilder sb = new StringBuilder();
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            sb.Append(PathOf(t, root)).Append(" p").Append(V(t.localPosition)).Append(" r").Append(V(t.localEulerAngles))
              .Append(" s").Append(V(t.localScale)).Append(t.gameObject.activeSelf ? "" : " off").Append(" L").Append(t.gameObject.layer).Append('\n');
            // Порядок компонентов на объекте не важен (компонент мог быть добавлен отдельной правкой сцены).
            List<string> components = new List<string>();
            foreach (Component c in t.GetComponents<Component>())
            {
                if (c == null || c is Transform) continue;
                StringBuilder line = new StringBuilder("  ").Append(c.GetType().Name).Append(':');
                SerializedProperty it = new SerializedObject(c).GetIterator();
                bool enter = true;
                while (it.Next(enter))
                {
                    enter = it.propertyType != SerializedPropertyType.String && it.propertyType != SerializedPropertyType.ObjectReference;
                    if (it.name == "m_GameObject" || it.name == "m_Script" || it.name == "m_CorrespondingSourceObject" ||
                        it.name == "m_PrefabInstance" || it.name == "m_PrefabAsset") { enter = false; continue; }
                    string value = Value(it);
                    if (value != null) line.Append(' ').Append(it.name).Append('=').Append(value);
                }
                components.Add(line.ToString());
            }
            components.Sort(string.CompareOrdinal);
            foreach (string line in components) sb.Append(line).Append('\n');
        }
        return sb.ToString();
    }

    private static string Value(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.Integer: return p.longValue.ToString();
            case SerializedPropertyType.Boolean: return p.boolValue ? "1" : "0";
            case SerializedPropertyType.Float: return p.floatValue.ToString("0.####");
            case SerializedPropertyType.String: return p.stringValue;
            case SerializedPropertyType.Enum: return p.enumValueIndex.ToString();
            case SerializedPropertyType.ObjectReference: return p.objectReferenceValue != null ? p.objectReferenceValue.name : "null";
            default: return null;
        }
    }

    private static string TerrainFingerprint()
    {
        StringBuilder sb = new StringBuilder();
        foreach (Terrain terrain in Object.FindObjectsOfType<Terrain>())
        {
            TerrainData data = terrain.terrainData;
            sb.Append(terrain.name).Append(" pos").Append(V(terrain.transform.position));
            if (data == null) { sb.Append(" без TerrainData\n"); continue; }
            sb.Append(" size").Append(V(data.size)).Append(" res").Append(data.heightmapResolution)
              .Append(" alpha").Append(data.alphamapResolution).Append(" layers").Append(data.terrainLayers.Length);
            float[,] h = data.GetHeights(0, 0, data.heightmapResolution, data.heightmapResolution);
            double sum = 0;
            for (int i = 0; i < h.GetLength(0); i++)
                for (int j = 0; j < h.GetLength(1); j++) sum += h[i, j] * (1 + (i * 31 + j) % 97);
            sb.Append(" heights").Append(sum.ToString("0.000")).Append('\n');
        }
        return sb.ToString();
    }

    private static string StandCurbFingerprint()
    {
        Vector3 stand = MechanismStandBuilder.StandPosition;
        List<string> lines = new List<string>();
        foreach (BoxCollider box in Object.FindObjectsOfType<BoxCollider>())
        {
            bool chamfer = box.name == "CurbChamfer";
            if (!chamfer && !CurbChamferBuilder.IsCurbSlab(box)) continue;
            Bounds b = box.bounds;
            Vector3 closest = b.ClosestPoint(stand);
            if (Vector2.Distance(new Vector2(closest.x, closest.z), new Vector2(stand.x, stand.z)) > StandCurbRadius) continue;
            lines.Add(box.name + " c" + V(b.center) + " s" + V(b.size) + " r" + V(box.transform.eulerAngles));
        }
        lines.Sort(string.CompareOrdinal);
        return string.Join("\n", lines.ToArray()) + "\n";
    }

    // ---------- Вспомогательное ----------

    private static string Hash(string text)
    {
        using (MD5 md5 = MD5.Create())
        {
            byte[] bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(text));
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 6; i++) sb.Append(bytes[i].ToString("x2"));
            return sb.ToString();
        }
    }

    private static string PathOf(Transform t, Transform root)
    {
        string path = t.name;
        while (t != root && t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

    private static int Count(GameObject go)
    {
        return go != null ? go.GetComponentsInChildren<Transform>(true).Length : 0;
    }

    private static int CountNamed(string name)
    {
        int n = 0;
        foreach (Transform t in Object.FindObjectsOfType<Transform>()) if (t.name == name) n++;
        return n;
    }

    private static int CountPrefix(string prefix)
    {
        int n = 0;
        foreach (Transform t in Object.FindObjectsOfType<Transform>()) if (t.name.StartsWith(prefix)) n++;
        return n;
    }

    private static int CountChildren(string rootName)
    {
        GameObject go = GameObject.Find(rootName);
        return go != null ? go.transform.childCount : 0;
    }

    private static string Rect(Bounds b)
    {
        return "x " + b.min.x.ToString("0.#") + "…" + b.max.x.ToString("0.#") + ", z " + b.min.z.ToString("0.#") + "…" + b.max.z.ToString("0.#") +
               ", верх " + b.max.y.ToString("0.00");
    }

    private static string V(Vector3 v)
    {
        return "(" + v.x.ToString("0.###") + "," + v.y.ToString("0.###") + "," + v.z.ToString("0.###") + ")";
    }
}
