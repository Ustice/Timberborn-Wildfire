namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // A host can offer a strip sampled from the last settled field. Resolve
    // against the actual batch (including later arrivals), never enqueue a
    // half-transfer, and leave the native receipt at the end of the upload.
    private List<MistOffer>? _mist;
    private sealed record MistOffer(MistCurtain Current, MistColumn[] Strip, Action<MistCurtain> Commit)
    {
        public bool WaitForDroplets { get; set; }

        public bool NeedsCooling(HashSet<int> used)
        {
            foreach (var c in Strip)
                if (c.Hot && c.Exposed && !used.Contains(c.Lower) && !used.Contains(c.Upper)) return true;
            return false;
        }
    }

    private List<FanOffer>? _fans;
    private sealed record FanOffer(FanDraft Current, int Power, FanCell[] Line, Action<FanDraft> Commit);

    public void ClearAirOffers()
    {
        _mist?.Clear();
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
            });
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

    private Action? StageMist(HashSet<int> used, List<FireSimChange> edits, int pending, bool editable)
    {
        Action? commit = null;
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
            // A pending world edit can shorten the draft. Another fan only
            // competes for the parcels it moved, leaving both sides open.
            int count = 0;
            int blocked = 0;
            foreach (var cell in offer.Line)
            {
                if (pendingCells.Contains(cell.Index)) break;
                if (claimed?.Contains(cell.Index) == true) blocked |= 1 << count;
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
