namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // Devices sample the last settled field. Resolve conflicts with all
    // pending changes, including any queued after the device was sampled.
    private AirStep? _airStep;
    private MistOffers? _mist;
    private FanOffers? _fans;

    private List<FireSimChange>? _exhaust;
    public bool HasExhaust => _exhaust is { Count: > 0 };

    public void OfferExhaust(int index, ushort cell, WildfireTransportFieldState air)
    {
        if (_isTicking || _stateUncertain) throw new InvalidOperationException("Exhaust requires a settled field.");
        if ((uint)index >= _cellCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (Exhaust.Emit(index, cell, air) is { } pulse) (_exhaust ??= new()).Add(pulse);
    }

    public void ClearAirOffers()
    {
        _mist?.Clear();
        _fans?.Clear();
        _exhaust?.Clear();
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
        (_fans ??= new()).Add(current, power, line, commit);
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
        (_mist ??= new()).Add(current, strip, commit);
    }

    private AirReceipts? PrepareAir(ref FireSimChange[] changes, bool editable)
    {
        if (_mist is not { Pending: true } && _fans is not { Pending: true } && !HasExhaust) return null;
        var step = _airStep ??= new();
        try
        {
            step.Begin(changes, _changeCapacity);
            var receipts = new AirReceipts();
            // Towers claim their columns first. Fan drafts stop at those
            // edits just as they would at a pending material handoff.
            if (_mist is { Pending: true }) _mist.Stage(step, receipts, CurrentTick, editable);
            if (editable && _fans is { Pending: true }) _fans.Stage(step, receipts, CurrentTick);
            if (editable && _exhaust is { Count: > 0 })
            {
                // A fan may have emptied the outlet. Never overwrite a transfer
                // using the pressure observed before this step.
                foreach (var edit in step.Edits) step.Used.Add(edit.CellIndex);
                foreach (var pulse in _exhaust)
                {
                    if (step.Edits.Count >= step.Space) break;
                    if (step.Used.Add(pulse.CellIndex)) step.Edits.Add(pulse);
                }
            }
            changes = step.PrependTo(changes, _cellCount);
            return receipts;
        }
        finally
        {
            step.Clear();
            ClearAirOffers();
        }
    }
}
