using UnityEngine;

// Вешается на корень машины: связывает её с диспетчером, чтобы игрок мог сесть по E.
public class VehicleEntryTrigger : MonoBehaviour
{
    public ConstructionVehicle vehicle;
    public SiteVehicleManager manager;

    public string Prompt
    {
        get { return "[E] Сесть: " + (vehicle != null ? vehicle.vehicleTitle : "техника"); }
    }

    public bool CanEnter { get { return vehicle != null && manager != null && !manager.IsSeated; } }
}
