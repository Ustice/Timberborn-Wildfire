namespace Wildfire.Core;

internal sealed class FanOffers
{
    private readonly List<FanOffer> _offers = new();
    private AirOfferRotation<FanOffer>? _turns;
    private HashSet<int>? _claimed;

    internal bool Pending => _offers.Count > 0;

    internal void Add(FanDraft current, int power, ReadOnlySpan<FanCell> line, Action<FanDraft> commit) =>
        _offers.Add(new(current, power, line.ToArray(), commit));

    internal void Clear()
    {
        _offers.Clear();
        _claimed?.Clear();
    }

    private sealed record FanOffer(FanDraft Current, int Power, FanCell[] Line, Action<FanDraft> Commit);

    private static uint FanTurn(List<FanOffer> group, uint tick)
    {
        var first = group[0];
        foreach (var fan in group)
            if (fan.Power != first.Power || fan.Current != first.Current)
                return MixedFanTurn(group, tick);
        return first.Current.SynchronizedTurn(first.Power, tick);
    }

    private static uint MixedFanTurn(List<FanOffer> group, uint tick)
    {
        // At steady power, each motor repeats its stroke pattern once its
        // accumulated work is a multiple of a whole stroke. Find the first
        // such step for the group, including motors on different shafts.
        int divisor = FanDraft.FullPower;
        foreach (var fan in group)
            divisor = Gcd(divisor, FanDraft.Work(fan.Power));
        int period = FanDraft.FullPower / divisor;
        if (period == 1) return tick; // No fractional work can be delayed.

        // Retain only the factors shared with the turn order. At 25% and
        // 12.5%, both fans can push on every fourth step. Give each
        // first choice once per pair of four-step blocks.
        uint block = 1;
        int remaining = period;
        int common;
        while ((common = Gcd(remaining, group.Count)) > 1)
        {
            block *= (uint)common;
            remaining /= common;
        }

        // Losing the only plume holds the motor fraction. At 25% and 15%
        // this can bring both shafts back to the same winner indefinitely.
        // Keep each full rotation intact, but vary its starting fan using
        // the sum of the rotation's digits in base count. For two fans
        // the offsets start 0, 1, 1, 0, 1, 0, 0, 1. No extra saved state.
        uint count = (uint)group.Count;
        uint turn = (tick % block + tick / block) % count;
        for (uint rotation = tick / (uint)period / count; rotation > 0; rotation /= count)
            turn += rotation % count;
        return turn;

        static int Gcd(int a, int b)
        {
            while (b != 0) (a, b) = (b, a % b);
            return a;
        }
    }

    internal void Stage(AirStep step, AirReceipts receipts, uint tick)
    {
        if (_offers.Count > 1)
            (_turns ??= new()).Rotate(_offers, tick, static (order, i, fan) =>
            {
                foreach (var c in fan.Line) order.Share(i, c.Index);
            }, FanTurn);

        var edits = step.Edits;
        var claimed = _offers.Count > 1 ? _claimed ??= new() : null;
        foreach (var offer in _offers)
        {
            // World edits shorten even a charging draft. Other fans only
            // compete for parcels when a stroke will actually move smoke.
            bool charging = offer.Current.Charging(offer.Power);
            int count = 0;
            int blocked = 0;
            foreach (var cell in offer.Line)
            {
                if (step.Used.Contains(cell.Index)) break;
                if (!charging && claimed?.Contains(cell.Index) == true) blocked |= 1 << count;
                count++;
            }
            var open = offer.Line.AsSpan(0, count);
            if ((count < offer.Line.Length || blocked != 0) && !FanDraft.CanMove(open, blocked)) continue;
            int start = edits.Count;
            var next = offer.Current.Advance(offer.Power, open, blocked, edits, out int moved);
            if (!step.TryKeep(start)) continue;
            // A middle cell can exchange smoke with no net density change.
            if (claimed != null && moved != 0)
                for (int i = 0; i < count; i++)
                    if ((moved & (1 << i)) != 0) claimed.Add(open[i].Index);
            if (next != offer.Current) receipts.Accept(offer.Commit, next);
        }
    }
}
