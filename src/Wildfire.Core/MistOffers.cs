namespace Wildfire.Core;

internal sealed class MistOffers
{
    private readonly List<MistOffer> _offers = new();
    private readonly AirSamples<MistColumn> _strips = new();
    private AirOfferRotation<MistOffer>? _turns;
    private Dictionary<int, MistOffer?>? _coverage;

    internal bool Pending => _offers.Count > 0;

    internal void Add(MistCurtain current, ReadOnlySpan<MistColumn> strip, Action<MistCurtain> commit) =>
        _offers.Add(new(current, _strips.Copy(_offers.Count, strip), commit));

    internal void Clear()
    {
        _offers.Clear();
        _coverage?.Clear();
    }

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

        public void ExcludeUnavailable(HashSet<int> used, bool editable)
        {
            for (int i = 0; i < Strip.Length; i++)
            {
                var c = Strip[i];
                if (!c.Exposed) continue;
                if (!editable || used.Contains(c.Lower) || used.Contains(c.Upper))
                    Strip[i] = default;
                for (int j = 0; j < i; j++)
                    if (Strip[j].Exposed && (Strip[j].Lower == c.Lower || Strip[j].Upper == c.Upper ||
                        Strip[j].Lower == c.Upper || Strip[j].Upper == c.Lower))
                        throw new ArgumentException("Mist columns overlap within a strip.");
            }
        }

        public bool NeedsCooling(HashSet<int> used)
        {
            foreach (var c in Strip)
                if (c.Hot && c.Exposed && !used.Contains(c.Lower) && !used.Contains(c.Upper)) return true;
            return false;
        }
    }

    internal void Stage(AirStep step, AirReceipts receipts, uint tick, bool editable)
    {
        if (_offers.Count > 1)
            (_turns ??= new()).Rotate(_offers, tick, static (order, i, mist) =>
            {
                foreach (var c in mist.Strip)
                {
                    if (!c.Exposed) continue;
                    order.Share(i, c.Lower);
                    order.Share(i, c.Upper);
                }
            });

        bool planned = editable && _offers.Count > 1 && PlanSprays(step.Used, step.Space);

        // Only fresh water cools a hot street. For smoke alone, let
        // droplets already in the air settle it before spending more.
        // Keep the local rotation within each pass.
        foreach (var offer in _offers)
        {
            if (offer.Current.Active) continue;
            if (offer.NeedsCooling(step.Used)) StageOne(offer);
            else offer.WaitForDroplets = true;
        }
        foreach (var offer in _offers)
            if (offer.Current.Active) StageOne(offer);
        foreach (var offer in _offers)
            if (offer.WaitForDroplets) StageOne(offer);

        void StageOne(MistOffer offer)
        {
            var edits = step.Edits;
            var strip = offer.Strip;
            offer.ExcludeUnavailable(step.Used, editable);
            if (planned && !offer.Current.Active && !offer.Selected) return;

            int start = edits.Count;
            var next = offer.Current.Advance(strip, edits);
            if (!step.TryKeep(start))
            {
                if (!offer.Current.Active) return;
                // A paid cloud still ages when the upload budget is full.
                Array.Clear(strip, 0, strip.Length);
                next = offer.Current.Advance(strip, edits);
            }
            if (!offer.Current.Active && !next.Active) return;
            for (int i = start; i < edits.Count; i++) step.Used.Add(edits[i].CellIndex);
            receipts.Accept(offer.Commit, next);
        }
    }

    // Plan which tanks to open before staging edits. A necessary spray
    // can also cover shared tiles that another tower would otherwise wet.
    private bool PlanSprays(HashSet<int> used, int space)
    {
        // Each floor identifies one column. Keep a unique supplier for
        // demand and use null for a tie or an unaffected part of a strip.
        var coverage = _coverage ??= new();
        foreach (var offer in _offers)
        {
            if (offer.Current.Active) continue;
            foreach (var c in offer.Strip)
            {
                if (!c.Exposed || used.Contains(c.Lower) || used.Contains(c.Upper)) continue;
                // All exposed columns count against the upload budget.
                if (!coverage.TryAdd(c.Lower, c.NeedsSpray ? offer : null)) coverage[c.Lower] = null;
            }
        }
        foreach (var offer in _offers)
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
        if (coverage.Count == 0 || 2 * coverage.Count > space) return false;
        foreach (var only in coverage.Values)
            if (only is { Current.Active: false }) only.Selected = true;

        foreach (var offer in _offers)
            if (offer.Selected) Cover(offer);

        // Prefer a single spray across several shared tiles. Each pass
        // can only shrink the remaining demand, so skip unused widths.
        // The rotated offer order breaks ties without sorting.
        int width = MistCurtain.Width;
        while (width > 0)
        {
            int next = 0;
            foreach (var offer in _offers)
            {
                if (offer.Current.Active || offer.Selected) continue;
                int count = offer.CountUncovered(coverage);
                if (count == width) Cover(offer);
                else next = Math.Max(next, count);
            }
            width = next;
        }

        return true;

        void Cover(MistOffer offer)
        {
            offer.Selected = true;
            foreach (var c in offer.Strip)
                if (c.NeedsSpray) coverage[c.Lower] = offer;
        }
    }
}
