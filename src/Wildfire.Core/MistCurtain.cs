namespace Wildfire.Core;

public enum MistDemand { None, AshBlocked, Spray }

/// <summary>One discharge wets six columns once. Droplets catch up to two
/// deposits per column over three fire steps, even if the operator leaves.</summary>
public readonly record struct MistCurtain
{
    public const int Width = 6;
    public int Packed { get; }
    public bool Active => Packed != 0;
    private const int Shift = Width * 2;
    private int Steps => Packed >> Shift;

    public MistCurtain(int packed)
    {
        if ((uint)packed >= 3u << Shift || packed != 0 && packed >> Shift == 0)
            throw new ArgumentOutOfRangeException(nameof(packed));
        Packed = packed;
        for (int i = 0; i < Width; i++)
            if (Left(i) > 2) throw new ArgumentOutOfRangeException(nameof(packed));
    }

    public bool HasDroplets(int slot) => (uint)slot < Width && Left(slot) > 0;

    private int Left(int slot) => (Packed >> (slot * 2)) & 3;

    // A single useful column justifies the whole spray. Only explain a
    // blockage if clearing ash could actually start a stopped tower.
    public static MistDemand Assess(ReadOnlySpan<MistColumn> strip)
    {
        var demand = MistDemand.None;
        foreach (var column in strip)
        {
            if (!column.Exposed) continue;
            if (column.NeedsSpray) return MistDemand.Spray;
            if (column.HasFallout) demand = MistDemand.AshBlocked;
        }
        return demand;
    }

    internal MistCurtain Advance(ReadOnlySpan<MistColumn> strip, List<FireSimChange> edits)
    {
        bool spray = !Active;
        if (spray && Assess(strip) != MistDemand.Spray) return default;
        int next = spray ? 2 : Steps - 1;
        int state = next << Shift;
        byte? water = spray ? (byte)1 : null;
        for (int i = 0; i < Width; i++)
        {
            var column = strip[i];
            int left = spray ? (column.Exposed ? 2 : 0) : Left(i);
            bool settle = left > 0 && column.Exposed && column.CanSettle;
            if (column.Exposed && (spray || settle))
            {
                byte grade = column.Head.SmokeContamination;
                edits.Add(new(column.Lower, AddWater: water, AddAsh: settle ? (byte)1 : null,
                    SetAshContamination: settle ? grade : null));
                edits.Add(new(column.Upper, AddWater: water,
                    SetSmoke: settle ? (byte)(column.Head.Smoke - MistColumn.SmokePerDeposit) : null,
                    SetSmokeContamination: settle ? (column.Head.Smoke == MistColumn.SmokePerDeposit ? (byte)0 : grade) : null));
            }
            if (next > 0) state |= (left - (settle ? 1 : 0)) << (i * 2);
        }
        return new(state);
    }
}

// Leave unavailable slots at default so that pending charges stay in place
// when an obstruction appears or a path floods.
public readonly record struct MistColumn(int Lower, int Upper, WildfireTransportFieldState Floor,
    WildfireTransportFieldState Head, bool Hot, bool DepositAllowed)
{
    public const int SmokePerDeposit = 2;
    internal bool Exposed => Lower != Upper;
    internal bool NeedsSpray => Exposed && (Hot || CanSettle);
    internal bool HasFallout => DepositAllowed && !Floor.Source && Head.Smoke >= SmokePerDeposit;
    internal bool CanSettle => HasFallout && Floor.Ash < 3 && (Floor.Ash == 0 || Floor.AshContamination == Head.SmokeContamination);
}
