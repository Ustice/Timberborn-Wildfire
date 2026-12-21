namespace Wildfire.Core;

public readonly record struct FanCell(int Index, WildfireTransportFieldState Air);

// A gust advances each parcel one cell at most, keeping its grade.
// Power is in thousandths of rated demand. Only fractional work carries over.
public readonly record struct FanDraft
{
    public const int Reach = 7;
    public const int FullPower = 1000;
    public int Remainder { get; }

    public FanDraft(int remainder)
    {
        if ((uint)remainder >= FullPower) throw new ArgumentOutOfRangeException(nameof(remainder));
        Remainder = remainder;
    }

    private static int Work(int power) => 2 * power;

    internal bool Charging(int power) => Remainder + Work(power) < FullPower;

    // An exact interval means each stroke takes the same number of fire steps.
    // Uneven strokes keep the ordinary per-step rotation.
    internal static uint StrokeInterval(int power)
    {
        int work = Work(power);
        return work > 0 && FullPower % work == 0 ? (uint)(FullPower / work) : 1u;
    }

    private static int Capacity(WildfireTransportFieldState inlet, WildfireTransportFieldState outlet)
    {
        if (outlet.Smoke > 0 && outlet.SmokeContamination != inlet.SmokeContamination) return 0;
        return Math.Min(inlet.Smoke, 7 - outlet.Smoke);
    }

    // One bit per cell in the seven-tile line. A transfer uses both endpoints.
    private static int Pair(int outlet) => 3 << (outlet - 1);

    internal static bool CanMove(ReadOnlySpan<FanCell> line, int blocked = 0)
    {
        for (int i = 1; i < line.Length; ++i)
            if ((blocked & Pair(i)) == 0 && Capacity(line[i - 1].Air, line[i].Air) > 0) return true;
        return false;
    }

    internal FanDraft Advance(int power, ReadOnlySpan<FanCell> line, int blocked,
        List<FireSimChange> edits, out int moved)
    {
        moved = 0;
        int work = Remainder + Work(power);
        int limit = work / FullPower;
        if (limit == 0) return new(work);
        Span<WildfireTransportFieldState> air = stackalloc WildfireTransportFieldState[line.Length];
        for (int i = 0; i < line.Length; i++) air[i] = line[i].Air;
        // Resolve downstream first. A saturated outlet backs up the line.
        for (int i = air.Length - 1; i > 0; i--)
        {
            if ((blocked & Pair(i)) != 0) continue;
            var inlet = air[i - 1];
            var outlet = air[i];
            int n = Math.Min(limit, Capacity(inlet, outlet));
            if (n == 0) continue;
            moved |= Pair(i);
            air[i] = outlet with { Smoke = (byte)(outlet.Smoke + n), SmokeContamination = inlet.SmokeContamination };
            air[i - 1] = inlet with { Smoke = (byte)(inlet.Smoke - n),
                SmokeContamination = n == inlet.Smoke ? (byte)0 : inlet.SmokeContamination };
        }
        for (int i = 0; i < line.Length; ++i)
            if (air[i] != line[i].Air)
                edits.Add(new(line[i].Index, SetSmoke: air[i].Smoke, SetSmokeContamination: air[i].SmokeContamination));
        return new(work % FullPower);
    }
}
