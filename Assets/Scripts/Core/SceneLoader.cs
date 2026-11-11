using UnityEngine;
using UnityEngine.SceneManagement;

// Общая система: безопасная загрузка сцены по имени.
// Если сцены нет в Build Settings, пишет понятную ошибку вместо падения.
public static class SceneLoader
{
    public static bool Load(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("SceneLoader: пустое имя сцены.");
            return false;
        }
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError("SceneLoader: сцена '" + sceneName +
                           "' не найдена в Build Settings. Выполните Tools → Build All Scenes.");
            return false;
        }
        SceneManager.LoadScene(sceneName);
        return true;
    }
}
