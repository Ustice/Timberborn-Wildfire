namespace Wildfire.Core;

public readonly record struct WildfireTransportFieldState(
    byte Steam,
    byte Smoke,
    byte SmokeContamination,
    byte Ash,
    byte AshContamination,
    bool Source)
{
    internal const uint SmokeMask = 7u << 3;
    private const uint AshMask = 7u << 9;

    public static readonly WildfireTransportFieldState Empty = new(
        Steam: 0,
        Smoke: 0,
        SmokeContamination: 0,
        Ash: 0,
        AshContamination: 0,
        Source: false);

    public uint Pack()
    {
        return ((uint)Math.Clamp((int)Steam, 0, 7) << 0) |
            ((uint)Math.Clamp((int)Smoke, 0, 7) << 3) |
            ((uint)Math.Clamp((int)SmokeContamination, 0, 7) << 6) |
            ((uint)Math.Clamp((int)Ash, 0, 3) << 9) |
            ((uint)Math.Clamp((int)AshContamination, 0, 7) << 12) |
            (Source ? 1u << 15 : 0u);
    }

    // Ignore active sources and keep the grade once a clean pile is tainted.
    public static bool HasSettledFertileAsh(uint packed)
    {
        const uint contaminationAndSource = (7u << 12) | (1u << 15);
        return (packed & AshMask) != 0 && (packed & contaminationAndSource) == 0;
    }

    // A tracer without smoke never contributes to an air reading.
    internal static void ReadSmoke(uint packed, out byte density, out byte contamination)
    {
        density = (byte)((packed & SmokeMask) >> 3);
        contamination = density == 0 ? (byte)0 : (byte)((packed >> 6) & 0x7u);
    }

    /// <summary>Skip ash-free pages, advancing start to the returned span or the end.
    /// Use FindAsh within the span to locate individual deposits.</summary>
    public static ReadOnlySpan<uint> NextAshPage(PublishedPages<uint> transport, ref int start)
    {
        if ((uint)start > (uint)transport.Count) throw new ArgumentOutOfRangeException(nameof(start));
        return transport.NextPage(ref start, transport.Count, AshMask * PackedFieldScan.TwoTransportCells);
    }

    /// <summary>First cell with deposited ash in storage order, or -1.</summary>
    public static int FindAsh(ReadOnlySpan<uint> transport, int start = 0)
    {
        if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
        if (start >= transport.Length) return -1;
        int stop = start + Math.Min(8, transport.Length - start);
        for (; start < stop; start++)
            if ((transport[start] & AshMask) != 0) return start;
        if (start == transport.Length) return -1;
        var pairs = System.Runtime.InteropServices.MemoryMarshal.Cast<uint, ulong>(transport);
        const ulong mask = AshMask * PackedFieldScan.TwoTransportCells;
        int pair = PackedFieldScan.Find(pairs, start / 2, mask);
        for (int i = Math.Max(pair * 2, start); i < transport.Length; i++)
            if ((transport[i] & AshMask) != 0) return i;
        return -1;
    }

    public static WildfireTransportFieldState Unpack(uint packed)
    {
        byte steam = (byte)(packed & 0x7u);
        ReadSmoke(packed, out byte smoke, out byte smokeContamination);
        byte ash = (byte)((packed & AshMask) >> 9);
        byte ashContamination = ash == 0 ? (byte)0 : (byte)((packed >> 12) & 0x7u);

        return new WildfireTransportFieldState(
            steam,
            smoke,
            smokeContamination,
            ash,
            ashContamination,
            ((packed >> 15) & 0x1u) != 0u);
    }
}
