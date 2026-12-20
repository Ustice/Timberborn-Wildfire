namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // A host can offer a strip sampled from the last settled field. Resolve
    // against the actual batch (including later arrivals), never enqueue a
    // half-transfer, and leave the native receipt at the end of the upload.
    private List<MistOffer>? _mist;
    private sealed record MistOffer(MistCurtain Current, MistColumn[] Strip, Action<MistCurtain> Commit);

    public void ClearMistOffers() => _mist?.Clear();

    public void OfferMist(MistCurtain current, ReadOnlySpan<MistColumn> strip, Action<MistCurtain> commit)
    {
        if (_isTicking || _stateUncertain) throw new InvalidOperationException("Mist requires a settled field.");
        if (commit is null) throw new ArgumentNullException(nameof(commit));
        if (strip.Length != MistCurtain.Width) throw new ArgumentException("Invalid mist width.", nameof(strip));
        foreach (var c in strip)
            if (c.Exposed && ((uint)c.Lower >= _cellCount || (uint)c.Upper >= _cellCount))
                throw new ArgumentOutOfRangeException(nameof(strip));
        if (!current.Active && !MistCurtain.NeedsSpray(strip)) return;
        (_mist ??= new()).Add(new(current, strip.ToArray(), commit));
    }

    private Action? PrepareMist(ref FireSimChange[] changes, bool editable)
    {
        if (_mist is not { Count: > 0 } offers) return null;
        try
        {
            var used = new HashSet<int>();
            foreach (var change in changes)
            {
                if (change.MaterialHandoff is { } material)
                    foreach (var request in material.Requests) used.Add(request.CellIndex);
                else used.Add(change.CellIndex);
            }

            var edits = new List<FireSimChange>();
            Action? commit = null;
            foreach (var offer in offers)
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
                if (edits.Count > _changeCapacity - changes.Length)
                {
                    edits.RemoveRange(start, edits.Count - start);
                    if (!offer.Current.Active) continue;
                    // A paid cloud still ages when the upload budget is full.
                    Array.Clear(strip, 0, strip.Length);
                    next = offer.Current.Advance(strip, edits);
                }
                if (!offer.Current.Active && !next.Active) continue;
                for (int i = start; i < edits.Count; i++) used.Add(edits[i].CellIndex);
                commit += () => offer.Commit(next);
            }
            if (edits.Count > 0)
            {
                edits.AddRange(changes);
                FireSimGpuProtocol.ValidateStepBufferCapacity(_cellCount, edits.Count);
                changes = edits.ToArray();
            }
            return commit;
        }
        finally { offers.Clear(); }
    }
}
