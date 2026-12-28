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

        return new(WorkshopWindow(opportunity, buildings, workshops),
            Window(opportunity, plants, vegetation));
    }

    private static IgnitionWindow WorkshopWindow(uint opportunity, int count, int total)
    {
        if (opportunity == 0 || count == total) return new(0, count);

        // The default interval is one day plus one hour. At a given hour
        // we advance 24 batches each visit, so the possible starts are
        // spaced gcd(total, 24 * count) owners apart around the ring.
        const int hours = 24;
        int spacing = CycleMath.Gcd(total, hours * count);
        ulong batch = opportunity;
        if (count % spacing != 0)
        {
            // Uneven coverage. Each time the hour and start would repeat,
            // back up one batch to reach other owners without skipping a group.
            ulong cycle = (ulong)hours * (uint)(total / spacing);
            batch -= (opportunity - 1) / cycle;
        }
        return Window(batch, count, total);
    }

    private static IgnitionWindow Window(ulong batch, int count, int total) =>
        new(count == total ? 0 : (int)(batch * (uint)count % (uint)total), count);
}

public readonly record struct IgnitionWindow(int Start, int Count);
