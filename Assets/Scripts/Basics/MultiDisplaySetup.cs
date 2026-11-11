using UnityEngine;

// ПЗ 2: три камеры выводят картинку на три разных дисплея (Camera.targetDisplay).
// В редакторе дисплей выбирается в окне Game (список Display 1/2/3).
// В собранном приложении дополнительные мониторы нужно включить — это делает данный скрипт.
public class MultiDisplaySetup : MonoBehaviour
{
    public int maxDisplays = 3;

    private void Start()
    {
        int count = Mathf.Min(maxDisplays, Display.displays.Length);
        for (int i = 1; i < count; i++)
        {
            Display.displays[i].Activate();
        }
    }
}
