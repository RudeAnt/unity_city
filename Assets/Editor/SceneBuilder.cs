using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-инструмент (все ПЗ): меню Tools → Build All Scenes.
// Программно собирает материалы, префабы и все пять сцен из примитивов, сохраняет их
// в Assets/Scenes и добавляет в Build Settings. Сцены можно пересобрать в любой момент.
public static class SceneBuilder
{
    public static readonly string[] SceneOrder =
    {
        BasicsSceneBuilder.SceneName,
        CitySceneBuilder.SceneName,
        RoomSceneBuilder.SceneName,
        ConstructionSceneBuilder.SceneName,
        TwinSceneBuilder.SceneName
    };

    [MenuItem("Tools/Build All Scenes")]
    public static void BuildAllFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Build All Scenes", "Сначала остановите режим Play.", "OK");
            return;
        }
        // Даём сохранить несохранённые изменения открытой сцены.
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildAll();
    }

    [MenuItem("Tools/Open Scene/01 Basics")]
    private static void OpenBasics() { OpenScene(BasicsSceneBuilder.SceneName); }

    [MenuItem("Tools/Open Scene/02 City")]
    private static void OpenCity() { OpenScene(CitySceneBuilder.SceneName); }

    [MenuItem("Tools/Open Scene/03 Room")]
    private static void OpenRoom() { OpenScene(RoomSceneBuilder.SceneName); }

    [MenuItem("Tools/Open Scene/04 Construction")]
    private static void OpenConstruction() { OpenScene(ConstructionSceneBuilder.SceneName); }

    [MenuItem("Tools/Open Scene/05 Digital Twin")]
    private static void OpenTwin() { OpenScene(TwinSceneBuilder.SceneName); }

    private static void OpenScene(string sceneName)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        string path = BuildKit.ScenePath(sceneName);
        if (!System.IO.File.Exists(path))
        {
            EditorUtility.DisplayDialog("Open Scene", "Сцена ещё не собрана. Выполните Tools → Build All Scenes.", "OK");
            return;
        }
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(path);
    }

    public static bool BuildAll()
    {
        bool success = false;
        try
        {
            Step("Настройки проекта и слои", 0.05f);
            ProjectSetup.Apply();
            BuildKit.EnsureFolders();

            Step("Префабы", 0.15f);
            PrefabFactory.BuildAll();

            Step("Сцена 01_Basics", 0.3f);
            BasicsSceneBuilder.Build();

            Step("Сцена 02_City", 0.45f);
            CitySceneBuilder.Build();

            Step("Сцена 03_Room", 0.6f);
            RoomSceneBuilder.Build();

            Step("Сцена 04_Construction", 0.75f);
            ConstructionSceneBuilder.Build();

            Step("Сцена 05_DigitalTwin", 0.9f);
            TwinSceneBuilder.Build();

            Step("Build Settings", 0.97f);
            RegisterScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorSceneManager.OpenScene(BuildKit.ScenePath(SceneOrder[0]));
            success = true;
            Debug.Log("SceneBuilder: все сцены собраны. Нажмите Play; F1–F5 переключают сцены.");
        }
        catch (Exception exception)
        {
            Debug.LogError("SceneBuilder: сборка сцен прервана из-за ошибки.");
            Debug.LogException(exception);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        return success;
    }

    private static void Step(string title, float progress)
    {
        EditorUtility.DisplayProgressBar("Build All Scenes", title, progress);
    }

    // Добавляет сцены в File → Build Settings, иначе SceneManager.LoadScene их не найдёт.
    private static void RegisterScenes()
    {
        EditorBuildSettingsScene[] scenes = new EditorBuildSettingsScene[SceneOrder.Length];
        for (int i = 0; i < SceneOrder.Length; i++)
        {
            scenes[i] = new EditorBuildSettingsScene(BuildKit.ScenePath(SceneOrder[i]), true);
        }
        EditorBuildSettings.scenes = scenes;
    }
}
