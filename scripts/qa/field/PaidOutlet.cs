using System;
using System.IO;

namespace Wildfire.Research;

// One completed withdrawal, with the outlet still shut. Native inventories
// and the water map already contain both sides of the transaction.
internal static class PaidOutlet
{
    public static string Capture(Guid tank, int start, int delay, int tick)
    {
        if (tank==Guid.Empty || start<=0 || start%4!=0 || (delay!=80 && delay!=480)
            || tick%4!=0 || start>=tick || tick-start>=delay)
            throw new InvalidDataException("Expected a paid pulse with a pending outlet");
        return FormattableString.Invariant($"{tank:N},{start},{delay}");
    }

    public static int Restore(string text, Guid tank, int delay, int tick)
    {
        var fields=text.Split(',');
        if (fields.Length!=3 || !int.TryParse(fields[1],out int start) ||
            text!=Capture(tank,start,delay,tick))
            throw new InvalidDataException("Tank or outlet schedule changed");
        return start;
    }
}
