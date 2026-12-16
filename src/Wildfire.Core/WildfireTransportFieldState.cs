namespace Wildfire.Core;

public readonly record struct WildfireTransportFieldState(
    byte Steam,
    byte Smoke,
    byte SmokeContamination,
    byte Ash,
    byte AshContamination,
    bool Source)
{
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

    // Path checks sample two cells per interval and only need the plume.
    internal static void ReadSmoke(uint packed, out byte density, out byte contamination)
    {
        density = (byte)((packed >> 3) & 0x7u);
        contamination = density == 0 ? (byte)0 : (byte)((packed >> 6) & 0x7u);
    }

    public static WildfireTransportFieldState Unpack(uint packed)
    {
        byte steam = (byte)(packed & 0x7u);
        ReadSmoke(packed, out byte smoke, out byte smokeContamination);
        byte ash = (byte)((packed >> 9) & 0x7u);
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
