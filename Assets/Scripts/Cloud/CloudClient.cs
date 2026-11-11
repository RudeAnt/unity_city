using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// ПЗ 13–16: отправка телеметрии в облако. Раз в sendInterval секунд берёт пакет у TelemetryCollector,
// превращает в JSON и шлёт POST-запросом (UnityWebRequest) на сервер цифрового двойника.
// Если сервер недоступен, сцена продолжает работать — ошибка только пишется в лог (не чаще раза в 10 с).
public class CloudClient : MonoBehaviour
{
    public TelemetryCollector collector;
    public string serverUrl = "http://localhost:3000";
    public string telemetryPath = "/api/telemetry";
    public string apiKey = "";            // если на сервере задана переменная API_KEY
    public float sendInterval = 1f;
    public int timeoutSeconds = 5;
    public bool sendEnabled = true;
    public bool showStatus = true;
    public KeyCode toggleKey = KeyCode.C;

    private string status = "ожидание";
    private bool lastOk;
    private int sentCount;
    private int errorCount;
    private float nextErrorLogTime;

    public bool LastOk { get { return lastOk; } }
    public int SentCount { get { return sentCount; } }

    private void Start()
    {
        StartCoroutine(SendLoop());
    }

    private void Update()
    {
        if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
        {
            sendEnabled = !sendEnabled;
            if (!sendEnabled) status = "отправка выключена";
        }
    }

    private IEnumerator SendLoop()
    {
        // Небольшая пауза, чтобы сцена успела запуститься.
        yield return new WaitForSeconds(1f);
        while (true)
        {
            if (sendEnabled && collector != null)
            {
                yield return SendPacket(collector.BuildPacket());
            }
            yield return new WaitForSeconds(Mathf.Max(0.1f, sendInterval));
        }
    }

    private IEnumerator SendPacket(TelemetryPacket packet)
    {
        string json = JsonUtility.ToJson(packet);
        byte[] bodyBytes = Encoding.UTF8.GetBytes(json);
        string url = serverUrl.TrimEnd('/') + telemetryPath;

        UnityWebRequest request = new UnityWebRequest(url, "POST");
        request.uploadHandler = new UploadHandlerRaw(bodyBytes);
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        if (!string.IsNullOrEmpty(apiKey)) request.SetRequestHeader("X-Api-Key", apiKey);
        request.timeout = timeoutSeconds;

        // SendWebRequest может бросить исключение (например, запрещён HTTP) — ловим, чтобы цикл не оборвался.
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
                lastOk = true;
                sentCount++;
                status = "отправлено пакетов: " + sentCount;
            }
            else
            {
                ReportError(request.error);
            }
        }
        request.Dispose();
    }

    private void ReportError(string message)
    {
        lastOk = false;
        errorCount++;
        status = "сервер недоступен (" + message + ")";
        if (Time.unscaledTime >= nextErrorLogTime)
        {
            nextErrorLogTime = Time.unscaledTime + 10f;
            Debug.LogWarning("CloudClient: не удалось отправить телеметрию на " + serverUrl + " — " + message +
                             ". Сцена продолжает работать без облака.");
        }
    }

    private void OnGUI()
    {
        if (!showStatus) return;
        GUI.color = lastOk ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.8f, 0.5f);
        string text = "Облако: " + status + "   [" + toggleKey + " — вкл/выкл]";
        GUI.Box(new Rect(Screen.width - 520f, 36f, 514f, 24f), text);
        GUI.color = Color.white;
    }
}
