using UnityEngine;

// ПЗ 8–9: точка, на которой появляется игрок после перехода через портал.
// GameManager ищет точку с нужным spawnId в только что загруженной сцене.
public class PlayerSpawnPoint : MonoBehaviour
{
    public string spawnId = "Default";

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.4f);
        Gizmos.DrawRay(transform.position + Vector3.up * 0.9f, transform.forward);
    }
}
