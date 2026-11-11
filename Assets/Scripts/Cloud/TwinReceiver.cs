using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

// ПЗ 13–16: сцена цифрового двойника. Раз в pollInterval секунд запрашивает у облака
// последнее состояние площадки (GET) и двигает к этим координатам упрощённые копии машин.
// Реальная площадка (04_Construction) и двойник связаны только через облачный сервер.
public class TwinReceiver : MonoBehaviour
{
    public string serverUrl = "http://localhost:3000";
    public string statePath = "/api/state";
    public float pollInterval = 0.5f;
    public int timeoutSeconds = 5;
    public float moveSmoothing = 6f;
    public Camera labelCamera;

    private readonly Dictionary<string, Transform> proxies = new Dictionary<string, Transform>();
    private readonly Dictionary<string, MachineTelemetry> latest = new Dictionary<string, MachineTelemetry>();
    private string status = "ожидание данных";
    private float nextErrorLogTime;

    private void Start()
    {
        if (labelCamera == null) labelCamera = Camera.main;
        StartCoroutine(PollLoop());
    }

    private IEnumerator PollLoop()
    {
        while (true)
        {
            yield return Poll();
            yield return new WaitForSeconds(Mathf.Max(0.1f, pollInterval));
        }
    }

    private IEnumerator Poll()
    {
        string url = serverUrl.TrimEnd('/') + statePath;
        UnityWebRequest request = UnityWebRequest.Get(url);
        request.timeout = timeoutSeconds;

        UnityWebRequestAsyncOperation operation = null;
        try
        {
            operation = request.SendWebRequest();
        }
        catch (Exception exception)
        {
            ReportError(exception.Message);
        }

        if (operation != null)
        {
            yield return operation;
            if (request.result == UnityWebRequest.Result.Success)
            {
                ApplyState(request.downloadHandler.text);
            }
            else
            {
                ReportError(request.error);
            }
        }
        request.Dispose();
    }

    private void ApplyState(string json)
    {
        TelemetryPacket packet = null;
        try
        {
            packet = JsonUtility.FromJson<TelemetryPacket>(json);
        }
        catch (Exception exception)
        {
            ReportError("некорректный JSON: " + exception.Message);
            return;
        }

        if (packet == null || packet.machines == null || packet.machines.Length == 0)
        {
            status = "сервер на связи, данных от площадки пока нет";
            return;
        }

        status = "площадка " + packet.siteId + ", пакет №" + packet.sequence;

        for (int i = 0; i < packet.machines.Length; i++)
        {
            MachineTelemetry data = packet.machines[i];
            if (data == null || string.IsNullOrEmpty(data.id)) continue;
            latest[data.id] = data;
            if (!proxies.ContainsKey(data.id)) proxies[data.id] = CreateProxy(data);
        }
    }

    // Упрощённая копия машины: цветной блок со «стрелкой» курса.
    private Transform CreateProxy(MachineTelemetry data)
    {
        GameObject root = new GameObject("Twin_" + data.id);
        root.transform.SetParent(transform, false);
        root.transform.position = new Vector3(data.x, 0f, data.z);

        GameObject bodyObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bodyObject.transform.SetParent(root.transform, false);
        bodyObject.transform.localScale = new Vector3(2.4f, 1.6f, 4.5f);
        bodyObject.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        bodyObject.GetComponent<Renderer>().material.color = ColorForType(data.type);

        GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
        nose.transform.SetParent(root.transform, false);
        nose.transform.localScale = new Vector3(0.8f, 0.8f, 1.6f);
        nose.transform.localPosition = new Vector3(0f, 1f, 3f);
        nose.GetComponent<Renderer>().material.color = Color.white;

        return root.transform;
    }

    private static Color ColorForType(string type)
    {
        if (type == "bulldozer") return new Color(0.95f, 0.75f, 0.1f);
        if (type == "excavator") return new Color(0.95f, 0.5f, 0.1f);
        if (type == "crane") return new Color(0.85f, 0.2f, 0.2f);
        if (type == "truck") return new Color(0.2f, 0.5f, 0.9f);
        return Color.gray;
    }

    private void Update()
    {
        float k = Mathf.Clamp01(moveSmoothing * Time.deltaTime);
        foreach (KeyValuePair<string, Transform> pair in proxies)
        {
            MachineTelemetry data;
            if (!latest.TryGetValue(pair.Key, out data) || pair.Value == null) continue;
            Vector3 targetPosition = new Vector3(data.x, 0f, data.z);
            Quaternion targetRotation = Quaternion.Euler(0f, data.heading, 0f);
            pair.Value.position = Vector3.Lerp(pair.Value.position, targetPosition, k);
            pair.Value.rotation = Quaternion.Slerp(pair.Value.rotation, targetRotation, k);
        }
    }

    private void ReportError(string message)
    {
        status = "нет связи с облаком (" + message + ")";
        if (Time.unscaledTime >= nextErrorLogTime)
        {
            nextErrorLogTime = Time.unscaledTime + 10f;
            Debug.LogWarning("TwinReceiver: " + status);
        }
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(8f, 8f, 520f, 24f), "Цифровой двойник: " + status);

        if (labelCamera == null) return;
        foreach (KeyValuePair<string, Transform> pair in proxies)
        {
            MachineTelemetry data;
            if (!latest.TryGetValue(pair.Key, out data) || pair.Value == null) continue;

            Vector3 screen = labelCamera.WorldToScreenPoint(pair.Value.position + Vector3.up * 3f);
            if (screen.z <= 0f) continue;
            string label = data.name + "\n" + data.speed.ToString("0.0") + " м/с";
            if (!string.IsNullOrEmpty(data.toolLabel)) label += "\n" + data.toolLabel + ": " + data.tool.ToString("0.0");
            label += "\nгруз: " + data.load;
            GUI.Box(new Rect(screen.x - 75f, Screen.height - screen.y - 70f, 150f, 68f), label);
        }
    }
}
