using UnityEditor;
using UnityEngine;

// Editor-инструмент: настройки проекта, которые нужны сценам.
// 1) создаёт слои физики (Granule, Debris, Machine, Wheel, Decor) в TagManager;
// 2) включает старый Input Manager (activeInputHandler = 0);
// 3) разрешает HTTP-запросы к локальному серверу двойника (http://localhost);
// 4) включает Run In Background.
public static class ProjectSetup
{
    public static void Apply()
    {
        EnsureLayers(PhysicsLayers.All);
        SetPlayerSetting("activeInputHandler", 0);
        SetPlayerSetting("insecureHttpOption", 2); // 2 = Always allowed
        PlayerSettings.runInBackground = true;      // Play не замирает, когда окно Unity неактивно
    }

    // Записывает имена слоёв в первые свободные пользовательские ячейки (8–31).
    private static void EnsureLayers(string[] layerNames)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
        {
            Debug.LogWarning("ProjectSetup: не найден TagManager.asset, слои не созданы (код будет работать на слое Default).");
            return;
        }

        SerializedObject tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        if (layers == null || !layers.isArray)
        {
            Debug.LogWarning("ProjectSetup: в TagManager нет массива layers.");
            return;
        }

        bool changed = false;
        for (int n = 0; n < layerNames.Length; n++)
        {
            string wanted = layerNames[n];
            bool exists = false;
            for (int i = 0; i < layers.arraySize; i++)
            {
                if (layers.GetArrayElementAtIndex(i).stringValue == wanted)
                {
                    exists = true;
                    break;
                }
            }
            if (exists) continue;

            bool placed = false;
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = wanted;
                    placed = true;
                    changed = true;
                    break;
                }
            }
            if (!placed) Debug.LogWarning("ProjectSetup: нет свободной ячейки для слоя " + wanted);
        }

        if (changed)
        {
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
    }

    // Меняет целочисленное поле в ProjectSettings.asset по имени (без обращения к API, которого может не быть).
    private static void SetPlayerSetting(string propertyName, int value)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (assets == null || assets.Length == 0) return;

        SerializedObject settings = new SerializedObject(assets[0]);
        SerializedProperty property = settings.FindProperty(propertyName);
        if (property == null)
        {
            Debug.LogWarning("ProjectSetup: в PlayerSettings нет поля " + propertyName);
            return;
        }
        if (property.intValue == value) return;
        property.intValue = value;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }
}
