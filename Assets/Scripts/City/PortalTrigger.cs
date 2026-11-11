using UnityEngine;

// ПЗ 8–9: портал. Триггер-коллайдер: когда в него входит игрок,
// GameManager загружает целевую сцену и ставит игрока на точку targetSpawnId.
[RequireComponent(typeof(Collider))]
public class PortalTrigger : MonoBehaviour
{
    public string targetScene = "03_Room";
    public string targetSpawnId = "FromCity";

    private void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        FirstPersonController player = other.GetComponentInParent<FirstPersonController>();
        if (player == null) return;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.TravelTo(targetScene, targetSpawnId);
        }
        else
        {
            SceneLoader.Load(targetScene);
        }
    }
}
