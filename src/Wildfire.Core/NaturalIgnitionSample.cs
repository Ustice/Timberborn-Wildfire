namespace Wildfire.Core;

/// <summary>Offsets in independently ordered workshop and vegetation registries.</summary>
public readonly record struct NaturalIgnitionSample(IgnitionWindow Workshops, IgnitionWindow Vegetation)
{
    public const int Limit = 64;
    private const int WorkshopReserve = 8;

    public static NaturalIgnitionSample At(uint opportunity, int workshops, int vegetation)
    {
        if (workshops < 0) throw new ArgumentOutOfRangeException(nameof(workshops));
        if (vegetation < 0) throw new ArgumentOutOfRangeException(nameof(vegetation));

        int plants = Math.Min(vegetation, Limit - Math.Min(WorkshopReserve, workshops));
        int buildings = Math.Min(workshops, Limit - plants);

        // With exact batches a workshop could be inspected at the same hour forever.
        // Start each complete sweep one batch further around the ring.
        ulong batch = opportunity;
        if (buildings > 0 && workshops > buildings && workshops % buildings == 0 && opportunity > 0)
            batch += (opportunity - 1) / (uint)(workshops / buildings);
        return new(Window(batch, buildings, workshops), Window(opportunity, plants, vegetation));
    }

    private static IgnitionWindow Window(ulong batch, int count, int total) =>
        new(count == total ? 0 : (int)(batch * (uint)count % (uint)total), count);
}

public readonly record struct IgnitionWindow(int Start, int Count);
