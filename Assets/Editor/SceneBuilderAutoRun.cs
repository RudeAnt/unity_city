using System.IO;
using UnityEditor;
using UnityEngine;

// Editor-инструмент: при первом открытии проекта сам запускает сборку сцен,
// если сцен ещё нет. Флаг в EditorPrefs не даёт запускаться повторно
// (например, если сборка упала с ошибкой) — тогда используйте меню Tools → Build All Scenes.
[InitializeOnLoad]
public static class SceneBuilderAutoRun
{
    static SceneBuilderAutoRun()
    {
        EditorApplication.delayCall += TryAutoBuild;
    }

    private static string PrefsKey
    {
        get { return "UnityUniver.AutoBuildDone." + Application.dataPath.GetHashCode(); }
    }

    private static void TryAutoBuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            // Редактор ещё занят импортом — попробуем на следующем такте.
            EditorApplication.delayCall += TryAutoBuild;
            return;
        }
        if (File.Exists(BuildKit.ScenePath(SceneBuilder.SceneOrder[0]))) return;
        if (EditorPrefs.GetBool(PrefsKey, false)) return;

        EditorPrefs.SetBool(PrefsKey, true);
        Debug.Log("SceneBuilder: сцен ещё нет — собираю автоматически (Tools → Build All Scenes).");
        SceneBuilder.BuildAll();
    }
}
