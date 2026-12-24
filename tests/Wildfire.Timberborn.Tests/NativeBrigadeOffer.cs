using System.Reflection;

namespace Wildfire.Timberborn.Tests;

// Drive the native job with a bell signal, independent of QA commands or a loaded colony.
internal sealed class NativeBrigadeOffer
{
    internal object Job { get; }
    internal bool Ringing { get; set; }
    internal int Checks { get; private set; }

    internal NativeBrigadeOffer(Assembly mod, object workplace)
    {
        Func<object, bool> armed = donor =>
        {
            Checks++;
            return Ringing && ReferenceEquals(donor, workplace);
        };
        Func<object, object, bool> unexpectedTrip = (_, _) => throw new InvalidOperationException(
            "Updating workplace order must never start a trip.");
        var offers = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BrigadeOffers")!,
            armed, unexpectedTrip)!;
        Job = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyWorkplaceBehavior")!,
            BindingFlags.Instance | BindingFlags.NonPublic, null, [offers], null)!;
    }
}
