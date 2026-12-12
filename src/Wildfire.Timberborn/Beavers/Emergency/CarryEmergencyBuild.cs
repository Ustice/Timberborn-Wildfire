using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Beavers.Emergency;

/// <summary>Reject mixed and unreviewed native delivery stacks before accessing a walker.</summary>
public static class CarryEmergencyBuild
{
    public static void VerifyDirectory(string managedDirectory)
    {
        if (Identify(managedDirectory, BehaviorSystem, TickSystem, WalkingSystem, Carrying, InventorySystem,
                CharacterMovementSystem, EntitySystem, EnterableSystem, BaseComponentSystem) == NativeBuild.Unknown)
            throw new InvalidOperationException("Carrying emergency is not reviewed for this native build.");
    }
}
