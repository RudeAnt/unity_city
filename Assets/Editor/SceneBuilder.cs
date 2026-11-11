using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-инструмент (все ПЗ): меню Tools → Build All Scenes.
// Программно собирает материалы, префабы и три сцены из примитивов (стройплощадка ПЗ 12–16
// входит в сцену города 02_City), сохраняет их в Assets/Scenes и добавляет в Build Settings.
// Сцены можно пересобрать в любой момент. Для batch-режима: -executeMethod SceneBuilder.BuildAllBatch
public static class SceneBuilder
{
    public static readonly string[] SceneOrder =
    {
        BasicsSceneBuilder.SceneName,
        CitySceneBuilder.SceneName,
        RoomSceneBuilder.SceneName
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

            Step("Сцена 02_City (город и стройплощадка)", 0.5f);
            CitySceneBuilder.Build();

            Step("Сцена 03_Room", 0.8f);
            RoomSceneBuilder.Build();

            Step("Build Settings", 0.97f);
            RegisterScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorSceneManager.OpenScene(BuildKit.ScenePath(SceneOrder[0]));
            success = true;
            Debug.Log("SceneBuilder: все сцены собраны. Нажмите Play; F1–F3 переключают сцены.");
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

    // Точка входа для командной строки:
    // Unity -batchmode -projectPath . -executeMethod SceneBuilder.BuildAllBatch -logFile -
    // Код выхода 0 — всё собрано, 1 — была ошибка (подробности в логе).
    public static void BuildAllBatch()
    {
        bool ok = BuildAll();
        EditorApplication.Exit(ok ? 0 : 1);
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
