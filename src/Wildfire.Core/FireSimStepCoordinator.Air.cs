namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // A host can offer a strip sampled from the last settled field. Resolve
    // against the actual batch (including later arrivals), never enqueue a
    // half-transfer, and leave the native receipt at the end of the upload.
    private List<MistOffer>? _mist;
    private Dictionary<int, MistOffer?>? _mistCoverage;
    private sealed record MistOffer(MistCurtain Current, MistColumn[] Strip, Action<MistCurtain> Commit)
    {
        public bool Selected { get; set; }
        public bool WaitForDroplets { get; set; }

        public int CountUncovered(Dictionary<int, MistOffer?> coverage)
        {
            int count = 0;
            foreach (var c in Strip)
                if (c.NeedsSpray && coverage.TryGetValue(c.Lower, out var source) && source is null)
                    count++;
            return count;
        }

        public bool NeedsCooling(HashSet<int> used)
        {
            foreach (var c in Strip)
                if (c.Hot && c.Exposed && !used.Contains(c.Lower) && !used.Contains(c.Upper)) return true;
            return false;
        }
    }

    private List<FanOffer>? _fans;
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

        // Retain only the factors shared with the turn order. At 25% and
        // 12.5%, both fans can push on every fourth step. Switch which
        // one gets first choice at the start of each four-step block.
        uint block = 1;
        int common;
        while ((common = Gcd(period, group.Count)) > 1)
        {
            block *= (uint)common;
            period /= common;
        }
        return tick % block + tick / block;

        static int Gcd(int a, int b)
        {
            while (b != 0) (a, b) = (b, a % b);
            return a;
        }
    }

    public void ClearAirOffers()
    {
        _mist?.Clear();
        _mistCoverage?.Clear();
        _fans?.Clear();
    }

    public void OfferFan(FanDraft current, int power, ReadOnlySpan<FanCell> line, Action<FanDraft> commit)
    {
        if (_isTicking || _stateUncertain) throw new InvalidOperationException("Fan requires a settled field.");
        if (commit is null) throw new ArgumentNullException(nameof(commit));
        if ((uint)power > FanDraft.FullPower) throw new ArgumentOutOfRangeException(nameof(power));
        if (line.Length > FanDraft.Reach) throw new ArgumentOutOfRangeException(nameof(line));
        for (int i = 0; i < line.Length; ++i)
        {
            if ((uint)line[i].Index >= _cellCount) throw new ArgumentOutOfRangeException(nameof(line));
            for (int j = 0; j < i; ++j)
                if (line[i].Index == line[j].Index) throw new ArgumentException("Repeated fan cell.");
        }
        if (power == 0 || !FanDraft.CanMove(line)) return;
        (_fans ??= new()).Add(new(current, power, line.ToArray(), commit));
    }

    public void OfferMist(MistCurtain current, ReadOnlySpan<MistColumn> strip, Action<MistCurtain> commit)
    {
        if (_isTicking || _stateUncertain) throw new InvalidOperationException("Mist requires a settled field.");
        if (commit is null) throw new ArgumentNullException(nameof(commit));
        if (strip.Length != MistCurtain.Width) throw new ArgumentException("Invalid mist width.", nameof(strip));
        foreach (var c in strip)
            if (c.Exposed && ((uint)c.Lower >= _cellCount || (uint)c.Upper >= _cellCount))
                throw new ArgumentOutOfRangeException(nameof(strip));
        if (!current.Active && MistCurtain.Assess(strip) != MistDemand.Spray) return;
        (_mist ??= new()).Add(new(current, strip.ToArray(), commit));
    }

    private AirOfferRotation<FanOffer>? _fanTurns;
    private AirOfferRotation<MistOffer>? _mistTurns;

    private void RotateAirOffers()
    {
        if (_fans is { Count: > 1 })
            (_fanTurns ??= new()).Rotate(_fans, CurrentTick, static (order, i, fan) =>
            {
                foreach (var c in fan.Line) order.Share(i, c.Index);
            }, FanTurn);
        if (_mist is { Count: > 1 })
            (_mistTurns ??= new()).Rotate(_mist, CurrentTick, static (order, i, mist) =>
            {
                foreach (var c in mist.Strip)
                {
                    if (!c.Exposed) continue;
                    order.Share(i, c.Lower);
                    order.Share(i, c.Upper);
                }
            });
    }

    private Action? PrepareAir(ref FireSimChange[] changes, bool editable)
    {
        if (_mist is not { Count: > 0 } && _fans is not { Count: > 0 }) return null;
        try
        {
            var used = new HashSet<int>();
            foreach (var change in changes)
            {
                if (change.MaterialHandoff is { } material)
                    foreach (var request in material.Requests) used.Add(request.CellIndex);
                else used.Add(change.CellIndex);
            }

            RotateAirOffers();
            var edits = new List<FireSimChange>();
            Action? commit = null;
            if (_mist is { Count: > 0 }) commit = StageMist(used, edits, changes.Length, editable);
            if (editable && _fans is { Count: > 0 }) commit += StageFans(used, edits, changes.Length);
            if (edits.Count > 0)
            {
                edits.AddRange(changes);
                FireSimGpuProtocol.ValidateStepBufferCapacity(_cellCount, edits.Count);
                changes = edits.ToArray();
            }
            return commit;
        }
        finally { ClearAirOffers(); }
    }

    // Plan which tanks to open before staging edits. A necessary spray
    // can also cover shared tiles that another tower would otherwise wet.
    private void PlanSprays(HashSet<int> used, int space)
    {
        // Each floor identifies one column. Keep a unique supplier for
        // demand and use null for a tie or an unaffected part of a strip.
        var coverage = _mistCoverage ??= new();
        foreach (var offer in _mist!)
        {
            if (offer.Current.Active) continue;
            foreach (var c in offer.Strip)
            {
                if (!c.Exposed || used.Contains(c.Lower) || used.Contains(c.Upper)) continue;
                // All exposed columns count against the upload budget.
                if (!coverage.TryAdd(c.Lower, c.NeedsSpray ? offer : null)) coverage[c.Lower] = null;
            }
        }
        foreach (var offer in _mist)
        {
            if (!offer.Current.Active) continue;
            for (int i = 0; i < offer.Strip.Length; ++i)
            {
                var c = offer.Strip[i];
                if (!c.Exposed || !c.CanSettle || !offer.Current.HasDroplets(i) ||
                    used.Contains(c.Lower) || used.Contains(c.Upper)) continue;
                // Paid droplets can settle smoke but never replace cooling.
                if (c.Hot) coverage.TryAdd(c.Lower, null);
                else coverage[c.Lower] = offer;
            }
        }

        // Don't rely on a later spray when it could exceed the upload budget.
        if (2 * coverage.Count > space)
        {
            coverage.Clear();
            return;
        }
        foreach (var only in coverage.Values)
            if (only is { Current.Active: false }) only.Selected = true;

        foreach (var offer in _mist)
            if (offer.Selected) Cover(offer);

        // Prefer a single spray across several shared tiles. Each pass
        // can only shrink the remaining demand, so skip unused widths.
        // The rotated offer order breaks ties without sorting.
        int width = MistCurtain.Width;
        while (width > 0)
        {
            int next = 0;
            foreach (var offer in _mist)
            {
                if (offer.Current.Active || offer.Selected) continue;
                int count = offer.CountUncovered(coverage);
                if (count == width) Cover(offer);
                else next = Math.Max(next, count);
            }
            width = next;
        }

        void Cover(MistOffer offer)
        {
            offer.Selected = true;
            foreach (var c in offer.Strip)
                if (c.NeedsSpray) coverage[c.Lower] = offer;
        }
    }

    private Action? StageMist(HashSet<int> used, List<FireSimChange> edits, int pending, bool editable)
    {
        Action? commit = null;
        if (editable && _mist!.Count > 1) PlanSprays(used, _changeCapacity - pending);
        // Only fresh water cools a hot street. For smoke alone, let
        // droplets already in the air settle it before spending more.
        // Keep the local rotation within each pass.
        foreach (var offer in _mist!)
        {
            if (offer.Current.Active) continue;
            if (offer.NeedsCooling(used)) Stage(offer);
            else offer.WaitForDroplets = true;
        }
        foreach (var offer in _mist)
            if (offer.Current.Active) Stage(offer);
        foreach (var offer in _mist)
            if (offer.WaitForDroplets) Stage(offer);
        return commit;

        void Stage(MistOffer offer)
        {
            var strip = offer.Strip;
            for (int i = 0; i < strip.Length; i++)
            {
                var c = strip[i];
                if (!c.Exposed) continue;
                if (!editable || used.Contains(c.Lower) || used.Contains(c.Upper))
                    strip[i] = default;
                for (int j = 0; j < i; j++)
                    if (strip[j].Exposed && (strip[j].Lower == c.Lower || strip[j].Upper == c.Upper ||
                        strip[j].Lower == c.Upper || strip[j].Upper == c.Lower))
                        throw new ArgumentException("Mist columns overlap within a strip.");
            }

            if (_mistCoverage is { Count: > 0 } && !offer.Current.Active && !offer.Selected) return;

            int start = edits.Count;
            var next = offer.Current.Advance(strip, edits);
            if (edits.Count > _changeCapacity - pending)
            {
                edits.RemoveRange(start, edits.Count - start);
                if (!offer.Current.Active) return;
                // A paid cloud still ages when the upload budget is full.
                Array.Clear(strip, 0, strip.Length);
                next = offer.Current.Advance(strip, edits);
            }
            if (!offer.Current.Active && !next.Active) return;
            for (int i = start; i < edits.Count; i++) used.Add(edits[i].CellIndex);
            commit += () => offer.Commit(next);
        }
    }

    private Action? StageFans(HashSet<int> pendingCells, List<FireSimChange> edits, int pending)
    {
        Action? commit = null;
        HashSet<int>? claimed = _fans!.Count > 1 ? new() : null;
        foreach (var offer in _fans)
        {
            // World edits shorten even a charging draft. Other fans only
            // compete for parcels when a stroke will actually move smoke.
            bool charging = offer.Current.Charging(offer.Power);
            int count = 0;
            int blocked = 0;
            foreach (var cell in offer.Line)
            {
                if (pendingCells.Contains(cell.Index)) break;
                if (!charging && claimed?.Contains(cell.Index) == true) blocked |= 1 << count;
                count++;
            }
            var open = offer.Line.AsSpan(0, count);
            if ((count < offer.Line.Length || blocked != 0) && !FanDraft.CanMove(open, blocked)) continue;
            int start = edits.Count;
            var next = offer.Current.Advance(offer.Power, open, blocked, edits, out int moved);
            if (edits.Count > _changeCapacity - pending)
            {
                edits.RemoveRange(start, edits.Count - start);
                continue;
            }
            // A middle cell can exchange smoke with no net density change.
            if (claimed != null && moved != 0)
                for (int i = 0; i < count; i++)
                    if ((moved & (1 << i)) != 0) claimed.Add(open[i].Index);
            if (next != offer.Current) commit += () => offer.Commit(next);
        }
        return commit;
    }
}
