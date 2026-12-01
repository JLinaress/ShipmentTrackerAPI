namespace ShipmentTracker.Models;

public static class ShipmentStatusRules
{
    //The discard pattern ensures any invalid or unexpected enum values are safely rejected.
    public static bool CanTransition(
        ShipmentStatus current,
        ShipmentStatus next)
    {
        return (current, next) switch
        {
            (ShipmentStatus.Created, ShipmentStatus.InTransit) => true,
            (ShipmentStatus.InTransit, ShipmentStatus.Delivered) => true,
            _ => false
        };
    }
}