using UnityEngine;
using UnityEngine.SceneManagement;

// Общая система (все ПЗ): один объект на всю игру, переживает смену сцен.
// Хранит состояние игрока между сценами (точка появления, свет в комнате),
// переключает сцены по F1–F5 и ставит игрока на нужную точку после загрузки.
public class GameManager : MonoBehaviour
{
    public static readonly string[] SceneNames =
    {
        "01_Basics", "02_City", "03_Room", "04_Construction", "05_DigitalTwin"
    };

    public static GameManager Instance { get; private set; }

    [Header("Состояние, которое переносится между сценами")]
    public string pendingSpawnId = "";
    public bool roomLightOn = true;
    public int portalTrips = 0;

    [Header("Настройки")]
    public int targetFrameRate = 60;
    public float portalCooldown = 1.5f;
    public bool showSceneBar = true;

    private float portalBlockedUntil;

    // Создаёт менеджер до загрузки первой сцены, поэтому его не нужно класть в сцены вручную.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("GameManager");
        go.AddComponent<GameManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Application.targetFrameRate = targetFrameRate;
        Application.runInBackground = true; // сцена не замирает, пока вы смотрите дашборд в браузере
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    private void Update()
    {
        for (int i = 0; i < SceneNames.Length; i++)
        {
            KeyCode key = (KeyCode)((int)KeyCode.F1 + i);
            if (Input.GetKeyDown(key))
            {
                pendingSpawnId = "";
                SceneLoader.Load(SceneNames[i]);
            }
        }
    }

    // Переход через портал: запоминаем, на какой точке появиться, и грузим сцену.
    public void TravelTo(string sceneName, string spawnId)
    {
        if (Time.unscaledTime < portalBlockedUntil) return;
        pendingSpawnId = spawnId;
        if (SceneLoader.Load(sceneName))
        {
            portalTrips++;
        }
        else
        {
            pendingSpawnId = "";
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Небольшая пауза, чтобы игрок не улетел обратно в портал сразу после появления.
        portalBlockedUntil = Time.unscaledTime + portalCooldown;

        FirstPersonController player = FindObjectOfType<FirstPersonController>();
        if (player == null)
        {
            // В сценах без игрока от первого лица курсор должен быть свободен.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (!string.IsNullOrEmpty(pendingSpawnId))
        {
            PlayerSpawnPoint[] points = FindObjectsOfType<PlayerSpawnPoint>();
            for (int i = 0; i < points.Length; i++)
            {
                if (points[i].spawnId == pendingSpawnId)
                {
                    player.Teleport(points[i].transform.position, points[i].transform.rotation);
                    break;
                }
            }
        }
        pendingSpawnId = "";
    }

    private void OnGUI()
    {
        if (!showSceneBar) return;
        string current = SceneManager.GetActiveScene().name;
        string text = "F1 Основы   F2 Город   F3 Комната   F4 Стройка   F5 Двойник   |   сцена: " + current;
        GUI.color = new Color(1f, 1f, 1f, 0.85f);
        GUI.Box(new Rect(Screen.width - 630, 6, 624, 24), text);
        GUI.color = Color.white;
    }
}
